using System.Collections.Concurrent;
using System.Globalization;
using Azure;
using Azure.Data.Tables;
using L5R.Core;

namespace L5R.Server;

/// <summary>Issue #1731: matches in Azure Table Storage. A match is one partition: a <c>head</c> row (setup, seats, the number of moves and the copy of the server that owns it) and one row
/// per accepted command, so a save costs the same early and late in a game.
/// <para>Every save replaces the head only if nobody else has changed it, in one transaction with the new command. Taking a match over also changes the head, so the copy that lost it can
/// never save to it again. Loading takes the match over first and reads it second: after that, nobody else can add to what is being read.</para></summary>
public sealed class TableRoomStore(TableClient table) : IRoomStore
{
    private const string Head = "head", Deleted = "deleted", Bad = "bad";
    private const int MaximumBatch = 100;
    private readonly string owner = Guid.NewGuid().ToString("N");
    private readonly ConcurrentDictionary<string, Mark> marks = new(StringComparer.Ordinal);

    /// <summary>The head as this copy last wrote or read it.</summary>
    private sealed record Mark(ETag ETag, int Moves, byte[] Data, DateTimeOffset Written, int Game);
    private sealed record Move(GameCommand Command, CommandReceipt Receipt);

    public bool Shared => true;

    public DateTimeOffset? LastWritten(string code) => marks.GetValueOrDefault(code)?.Written;

    public Task SaveAsync(PersistedRoom room, CancellationToken cancellationToken = default) => Reaching(async () =>
    {
        var code = room.RoomCode;
        if (!RoomManager.IsValidCode(code)) throw new InvalidDataException("Invalid room code.");
        var mark = marks.GetValueOrDefault(code);
        var commands = room.Replay.Commands;
        var added = commands.Length - (mark?.Game == room.Game ? mark.Moves : 0);
        if (added < 0 || added >= MaximumBatch || room.Receipts.Length < added) throw new InvalidOperationException($"Room {code} does not follow what was last saved.");
        var next = new Mark(default, commands.Length, OnlineCodec.Pack(room with { Replay = room.Replay with { Commands = [] }, Receipts = [] }), DateTimeOffset.UtcNow, room.Game);
        var head = HeadRow(code, next, "");
        var actions = new List<TableTransactionAction> { mark is null ? new(TableTransactionActionType.Add, head) : new(TableTransactionActionType.UpdateReplace, head, mark.ETag) };
        for (var i = 0; i < added; i++)
        {
            var move = new Move(commands[commands.Length - added + i], room.Receipts[room.Receipts.Length - added + i]);
            actions.Add(new(TableTransactionActionType.Add, new TableEntity(code, MoveKey(room.Game, commands.Length - added + i)) { ["Data"] = OnlineCodec.Pack(move) }));
        }
        try
        {
            var saved = await table.SubmitTransactionAsync(actions, cancellationToken);
            marks[code] = next with { ETag = saved.Value[0].Headers.ETag!.Value };
        }
        catch (RequestFailedException e) when (e.Status is 409 or 412)
        {
            // Refused because the head has changed. It may be our own save: the first attempt arrived, its answer did not, and the client library sent it again.
            var found = await ReadHeadAsync(code, cancellationToken);
            if (found?.GetString("Owner") != owner) { marks.TryRemove(code, out _); throw new RoomLostException(code); }
            if (found.GetInt32("Moves") != next.Moves || !next.Data.AsSpan().SequenceEqual(found.GetBinary("Data"))) throw new IOException($"Room {code} differs from what was last saved.", e);
            marks[code] = next with { ETag = found.ETag };
        }
        return true;
    });

    public Task<PersistedRoom?> LoadAsync(string code, CancellationToken cancellationToken = default) => Reaching(async () =>
        RoomManager.IsValidCode(code) && await ReadHeadAsync(code, cancellationToken) is { } head && head.GetString("State") == "" ? await TakeOverAsync(head, cancellationToken) : null);

    public Task<PersistedRoom[]> LoadAllAsync(CancellationToken cancellationToken = default, Action<string, Exception>? unreadable = null) => Reaching(async () =>
    {
        await table.CreateIfNotExistsAsync(cancellationToken);
        var rooms = new System.Collections.Concurrent.ConcurrentBag<PersistedRoom>();
        var heads = new List<TableEntity>();
        await foreach (var head in table.QueryAsync<TableEntity>($"RowKey eq '{Head}'", cancellationToken: cancellationToken))
        {
            if (head.GetString("State") == Deleted) { try { await PurgeAsync(head.PartitionKey); } catch (RequestFailedException) { } continue; } // a removal that was cut short: finish it now, or at the next start
            if (head.GetString("State") != Bad) heads.Add(head);
        }
        // Several at a time: each match takes at least two requests, and the server answers nobody until all are read (issue #1806).
        await Parallel.ForEachAsync(heads, new ParallelOptions { MaxDegreeOfParallelism = 16, CancellationToken = cancellationToken }, async (head, _) =>
        {
            try { if (await TakeOverAsync(head, cancellationToken) is { } room) rooms.Add(room); }
            catch (Exception e) when (e is InvalidDataException or NotSupportedException)
            {
                await SetAsideAsync(head.PartitionKey);
                unreadable?.Invoke(head.PartitionKey, e);
            }
        });
        return rooms.ToArray();
    });

    public Task SetAsideAsync(string code) => Reaching(async () =>
    {
        if (await ReadHeadAsync(code, default) is not { } head) return false;
        head["State"] = Bad;
        try { await table.UpdateEntityAsync(head, head.ETag, TableUpdateMode.Replace); }
        catch (RequestFailedException e) when (e.Status is 404 or 412) { return false; } // another copy changed it, so it is not ours to judge
        marks.TryRemove(code, out _);
        return true;
    });

    public Task DeleteAsync(string code) => Reaching(async () =>
    {
        if (!marks.TryRemove(code, out var mark)) return false;
        try { await table.UpdateEntityAsync(HeadRow(code, mark, Deleted), mark.ETag, TableUpdateMode.Replace); }
        catch (RequestFailedException e) when (e.Status is 404 or 412) { return false; } // another copy runs this match now, or has already removed it
        await PurgeAsync(code);
        return true;
    });

    private async Task<PersistedRoom?> TakeOverAsync(TableEntity head, CancellationToken cancellationToken)
    {
        var code = head.PartitionKey;
        for (var attempt = 0; ; attempt++)
        {
            var setup = Parse<PersistedRoom>(head);
            if (setup.StorageVersion != PersistedRoom.Format || !RoomManager.IsValidCode(setup.RoomCode) || setup.RoomCode != code) throw new InvalidDataException($"Unsupported or invalid room {code}.");
            var mark = new Mark(head.ETag, head.GetInt32("Moves") ?? throw new InvalidDataException($"Room {code} has no move count."), head.GetBinary("Data"), head.GetDateTimeOffset("Written") ?? setup.CreatedAt, setup.Game);
            // A match from another version of the game cannot be played here, so it is not taken from a copy that can.
            if (setup.Replay.ContentVersion != Protocol.ContentVersion) { marks[code] = mark; return setup; }
            try
            {
                var taken = await table.UpdateEntityAsync(HeadRow(code, mark, ""), mark.ETag, TableUpdateMode.Replace, cancellationToken);
                marks[code] = mark with { ETag = taken.Headers.ETag!.Value };
            }
            catch (RequestFailedException e) when (e.Status == 412 && attempt < 5)
            {
                if (await ReadHeadAsync(code, cancellationToken) is not { } newer || newer.GetString("State") != "") return null;
                head = newer; // the other copy saved a move meanwhile
                continue;
            }
            var moves = new List<Move>();
            await foreach (var row in table.QueryAsync<TableEntity>($"PartitionKey eq '{code}'", cancellationToken: cancellationToken))
            {
                if (row.RowKey == Head || !row.RowKey.StartsWith(MovesOf(setup.Game), StringComparison.Ordinal)) continue; // earlier games in this room stay until the room is removed
                if (row.RowKey != MoveKey(setup.Game, moves.Count)) throw new InvalidDataException($"Room {code} is missing move {moves.Count}.");
                moves.Add(Parse<Move>(row));
            }
            if (moves.Count != mark.Moves) throw new InvalidDataException($"Room {code} has {moves.Count} moves and should have {mark.Moves}.");
            return setup with { Replay = setup.Replay with { Commands = moves.Select(m => m.Command).ToArray() }, Receipts = moves.TakeLast(1024).Select(m => m.Receipt).ToArray() };
        }
    }

    /// <summary>Removes a match already marked as deleted: its moves, then its head, so an interrupted removal is finished at the next start.</summary>
    private async Task PurgeAsync(string code)
    {
        var rows = new List<TableEntity>();
        await foreach (var row in table.QueryAsync<TableEntity>($"PartitionKey eq '{code}'")) if (row.RowKey != Head) rows.Add(row);
        foreach (var batch in rows.Chunk(MaximumBatch)) await table.SubmitTransactionAsync(batch.Select(row => new TableTransactionAction(TableTransactionActionType.Delete, row)));
        await table.DeleteEntityAsync(code, Head, ETag.All);
    }

    private async Task<TableEntity?> ReadHeadAsync(string code, CancellationToken cancellationToken)
    {
        try { return (await table.GetEntityAsync<TableEntity>(code, Head, cancellationToken: cancellationToken)).Value; }
        catch (RequestFailedException e) when (e.Status == 404) { return null; }
    }

    private TableEntity HeadRow(string code, Mark mark, string state) => new(code, Head) { ["Owner"] = owner, ["State"] = state, ["Moves"] = mark.Moves, ["Written"] = mark.Written, ["Data"] = mark.Data };
    /// <summary>What the moves of one game in a room are stored under: "m" for the first, as before there were rematches (issue #1759), then "g2m", "g3m".</summary>
    private static string MovesOf(int game) => game == 1 ? "m" : string.Create(CultureInfo.InvariantCulture, $"g{game}m");
    private static string MoveKey(int game, int index) => MovesOf(game) + index.ToString("D8", CultureInfo.InvariantCulture);
    private static T Parse<T>(TableEntity row) => OnlineCodec.Unpack<T>(row.GetBinary("Data") ?? throw new InvalidDataException($"Row {row.PartitionKey}/{row.RowKey} is empty."));

    /// <summary>Storage that cannot be reached, or does not answer in time, is an <see cref="IOException"/> to every caller, as with files.</summary>
    private static async Task<T> Reaching<T>(Func<Task<T>> work)
    {
        try { return await work(); }
        catch (Exception e) when (e is RequestFailedException or AggregateException or TaskCanceledException or Azure.Identity.AuthenticationFailedException) { throw new IOException("Match storage did not complete the request.", e); }
    }
}
