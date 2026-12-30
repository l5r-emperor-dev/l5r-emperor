using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Net.WebSockets;
using System.Text.Json;
using Azure;
using Azure.Core;
using Azure.Data.Tables;
using Azure.Data.Tables.Models;
using L5R.Core;
using L5R.Server;

/// <summary>Issue #1731: matches in Azure Table Storage. The first two cases run against Microsoft's storage emulator when L5R_TABLES_TEST holds its connection string (CI does this);
/// without it, and for the faults no emulator can produce, a table in memory stands in.</summary>
static class TableRoomStoreTests
{
    private static async Task<TableClient> NewTable()
    {
        if (Environment.GetEnvironmentVariable("L5R_TABLES_TEST") is not { Length: > 0 } emulator) return new MemoryTable();
        var table = new TableClient(emulator, "t" + Guid.NewGuid().ToString("N"));
        await table.CreateIfNotExistsAsync();
        Console.WriteLine("  using the storage emulator");
        return table;
    }

    public static async Task Settings()
    {
        const string Endpoint = "https://example.table.core.windows.net", Key = "c2VjcmV0", Connection = $"DefaultEndpointsProtocol=https;AccountName=example;AccountKey={Key};EndpointSuffix=core.windows.net";
        Check(ServerApplication.MatchTable(null, " ") is null, "With neither setting, matches are kept in files.");
        Check(ServerApplication.MatchTable(Endpoint, null)!.Uri == ServerApplication.MatchTable("", Connection + "\n")!.Uri, "Both settings reach the same table.");
        Check(Refusal(Endpoint, Connection) is { } both && both.Contains("not both", StringComparison.Ordinal), "Both at once are refused.");
        foreach (var bad in new[] { Key, Connection.Replace("AccountName=example;", "", StringComparison.Ordinal), Connection.Replace(Key, Key + "!", StringComparison.Ordinal) })
            Check(Refusal(null, bad) is { } reason && !reason.Contains(Key, StringComparison.Ordinal), "A bad connection string is refused, and never quoted.");
        if (Environment.GetEnvironmentVariable("L5R_TABLES_TEST") is not { Length: > 0 } emulator) return;
        await using var server = await TestServer.StartAsync(refereeKey: SealedConnection.NewKey(), settings: ["--L5R:TablesConnection", emulator]); // start-up creates and reads the table
        Check((await server.Http.GetAsync("/health")).IsSuccessStatusCode, "A server started with a connection string is healthy.");
    }

    private static string? Refusal(string? endpoint, string? connection)
    {
        try { ServerApplication.MatchTable(endpoint, connection); return null; }
        catch (InvalidOperationException e) { return e.ToString(); }
    }

    public static async Task Store()
    {
        var table = await NewTable();
        TableRoomStore first = new(table), second = new(table);
        await first.LoadAllAsync();
        var engine = MatchEngine.CreatePublishedMatch(1731);
        var room = new PersistedRoom(1, "ABCDEFGH", DateTimeOffset.UtcNow, [new SeatCredential(0, new string('A', 64), "device")], engine.ExportReplay(), []);
        await first.SaveAsync(room);
        room = room with { Seats = [.. room.Seats, new SeatCredential(1, new string('B', 64))] };
        await first.SaveAsync(room);
        for (var i = 0; i < 12; i++) await first.SaveAsync(room = Play(engine, room));
        Check(Same(await second.LoadAsync("ABCDEFGH"), room), "Another copy reads back exactly what was saved.");

        var next = Play(engine, room);
        Check(await Throws<RoomLostException>(() => first.SaveAsync(next)), "The copy that lost the match cannot save to it.");
        await second.SaveAsync(next);
        TableRoomStore third = new(table);
        Check(Same((await third.LoadAllAsync()).Single(), next), "The refused save left nothing behind, and the new owner's save is there.");

        // Issue #1759: a rematch in the same room starts its own moves, and the first game's stay out of it.
        var rematch = MatchEngine.CreatePublishedMatch(1759);
        next = next with { Game = 2, Replay = rematch.ExportReplay(), Receipts = [] };
        await third.SaveAsync(next);
        for (var i = 0; i < 3; i++) await third.SaveAsync(next = Play(rematch, next));
        second = new(table);
        Check(Same(await second.LoadAsync("ABCDEFGH"), next), "The second game in a room is read back without the first one's moves.");
        await second.SaveAsync(next = Play(rematch, next));

        await first.DeleteAsync("ABCDEFGH");
        Check(await new TableRoomStore(table).LoadAsync("ABCDEFGH") is not null, "A copy that no longer has the match cannot remove it.");
        TableRoomStore last = new(table);
        await last.LoadAllAsync();
        await last.DeleteAsync("ABCDEFGH");
        Check((await new TableRoomStore(table).LoadAllAsync()).Length == 0 && await Rows(table) == 0, "A removed match leaves no rows.");

        await last.SaveAsync(room);
        await table.DeleteEntityAsync("ABCDEFGH", "m00000003");
        var reported = "";
        Check((await new TableRoomStore(table).LoadAllAsync(default, (code, _) => reported = code)).Length == 0 && reported == "ABCDEFGH", "A match with a missing move is reported, not played.");
        Check(await new TableRoomStore(table).LoadAsync("ABCDEFGH") is null && await Rows(table) > 0, "It stays set aside and is kept for inspection.");
        await table.DeleteAsync();
    }

    public static async Task TwoServers()
    {
        var table = await NewTable();
        await using var old = await TestServer.StartAsync(store: new TableRoomStore(table));
        var host = await old.CreateAsync();
        var guest = await old.JoinAsync(host.RoomCode);
        using var before = await Players.Connect(old, host, guest);
        await before.Send(before.Choose());
        var result = await before.Result();
        Check(result.GetProperty("accepted").GetBoolean(), "A move is accepted.");
        await before.States(Sequence(result));

        await using var fresh = await TestServer.StartAsync(store: new TableRoomStore(table));
        var late = await old.CreateAsync(); // after the new copy started, so it can only be found in storage
        using var after = await Players.Connect(fresh, host, guest);
        Check(after.Sequence == before.Sequence, "The new copy continues from the last confirmed move.");
        await before.Send(before.Choose());
        Check(await before.Closed(), "The old copy lets go of the match when it tries to save, for both players.");
        await after.Send(after.Choose());
        Check((await after.Result()).GetProperty("accepted").GetBoolean(), "The same move is accepted by the copy that has the match, so the old copy saved nothing.");

        using var found = await Players.Connect(fresh, late, await fresh.JoinAsync(late.RoomCode));
        await table.DeleteAsync();
    }

    public static async Task UnansweredSaves()
    {
        var table = new MemoryTable();
        await using var server = await TestServer.StartAsync(store: new TableRoomStore(table));
        var host = await server.CreateAsync();
        using var players = await Players.Connect(server, host, await server.JoinAsync(host.RoomCode));

        table.Next = Fault.Refused;
        var move = players.Choose();
        await players.Send(move);
        Check(Error(await players.Result()) == "storage_unavailable", "A move that was not saved is not confirmed.");
        await players.Send(move);
        var result = await players.Result();
        Check(result.GetProperty("accepted").GetBoolean() && !result.GetProperty("duplicate").GetBoolean(), "The same move can be sent again.");
        await players.States(Sequence(result));

        table.Next = Fault.SavedWithoutAnswer;
        var start = players.Sequence;
        await players.Send(move = players.Choose());
        Check(Error(await players.Result()) == "storage_unavailable", "A save without an answer is not confirmed.");
        await players.Send(move);
        result = await players.Result();
        Check(result.GetProperty("accepted").GetBoolean() && result.GetProperty("duplicate").GetBoolean(), "Sent again, the move is recognised as already played.");
        await players.Reconnect(); // both players see the recovered table
        Check(players.Sequence == Sequence(result) && players.Sequence > start, "It was played once.");

        table.Next = Fault.SavedThenSentAgain;
        await players.Send(players.Choose());
        result = await players.Result();
        Check(result.GetProperty("accepted").GetBoolean() && !result.GetProperty("duplicate").GetBoolean(), "A save the client library repeated by itself is confirmed at once.");
        var stored = (await new TableRoomStore(table).LoadAllAsync()).Single();
        Check(stored.Replay.Commands.Length == 3 && MatchEngine.Replay(stored.Replay, stored.MatchKey).Version == Sequence(result), "Storage holds exactly the three moves.");
    }

    /// <summary>Both seats of one match, each with the newest table it was sent.</summary>
    private sealed class Players(TestServer server, SeatReservation[] seats) : IDisposable
    {
        private ClientWebSocket[] sockets = [];
        private readonly JsonElement[] tables = new JsonElement[2];
        private int actor;
        public long Sequence => TableRoomStoreTests.Sequence(tables[0]);

        public static async Task<Players> Connect(TestServer server, params SeatReservation[] seats)
        {
            var players = new Players(server, seats);
            await players.Reconnect();
            return players;
        }

        public async Task Reconnect()
        {
            Dispose();
            sockets = [await server.ConnectAsync(seats[0]), await server.ConnectAsync(seats[1])];
            await States();
        }

        /// <summary>Waits until both seats have the table as it is at a sequence, or later.</summary>
        public async Task States(long sequence = 0)
        {
            for (var i = 0; i < 2; i++) do tables[i] = await Read(sockets[i], "state"); while (TableRoomStoreTests.Sequence(tables[i]) < sequence);
        }

        /// <summary>A plain move by whichever player has one.</summary>
        public CommandEnvelope Choose()
        {
            for (actor = 0; actor < 2; actor++)
                foreach (var option in tables[actor].GetProperty("actions").EnumerateArray())
                    if (option.GetProperty("enabled").GetBoolean() && option.GetProperty("command").ValueKind == JsonValueKind.Object && option.GetProperty("type").GetString() != "concede")
                        return new("command", Guid.NewGuid().ToString(), Sequence, option.GetProperty("command").Deserialize<WireGameCommand>(Protocol.Json)!);
            throw new InvalidOperationException("Neither player has a plain move.");
        }

        public Task Send(CommandEnvelope move) => sockets[actor].SendAsync(JsonSerializer.SerializeToUtf8Bytes(move, Protocol.Json), WebSocketMessageType.Text, true, CancellationToken.None);
        public Task<JsonElement> Result() => Read(sockets[actor], "commandResult");
        public async Task<bool> Closed() => await TableRoomStoreTests.Closed(sockets[0]) && await TableRoomStoreTests.Closed(sockets[1]);
        public void Dispose() { foreach (var socket in sockets) socket.Dispose(); }
    }

    private static PersistedRoom Play(MatchEngine engine, PersistedRoom room)
    {
        for (var player = 0; player < 2; player++)
        {
            if (engine.QueryActions(player).FirstOrDefault(a => a is { Enabled: true, Command: not null } && a.Type != "concede") is not { Command: { } option } action) continue;
            if (!engine.Execute(option with { PlayerId = player, ExpectedVersion = engine.Version }).Accepted) continue;
            return room with { Replay = engine.ExportReplay(), Receipts = [.. room.Receipts, new CommandReceipt(player, Guid.NewGuid().ToString(), action.Type, engine.Version)] };
        }
        throw new InvalidOperationException("No simple move is available.");
    }

    private static long Sequence(JsonElement state) => state.GetProperty("sequence").GetInt64();
    private static string? Error(JsonElement reply) => reply.GetProperty("error") is { ValueKind: JsonValueKind.Object } error ? error.GetProperty("code").GetString() : null;

    private static async Task<JsonElement> Read(ClientWebSocket socket, string type)
    {
        while (true)
        {
            var message = await Next(socket) ?? throw new InvalidOperationException($"The server closed instead of sending '{type}'.");
            if (message.GetProperty("type").GetString() == type) return message;
        }
    }

    private static async Task<bool> Closed(ClientWebSocket socket)
    {
        try { while (await Next(socket) is not null) { } return true; }
        catch (WebSocketException) { return true; }
    }

    private static async Task<JsonElement?> Next(ClientWebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var message = new MemoryStream();
        var buffer = new byte[16384];
        while (true)
        {
            var part = await socket.ReceiveAsync(buffer.AsMemory(), timeout.Token);
            if (part.MessageType == WebSocketMessageType.Close) return null;
            message.Write(buffer, 0, part.Count);
            if (part.EndOfMessage) return JsonSerializer.Deserialize<JsonElement>(message.ToArray());
        }
    }

    private static bool Same(PersistedRoom? actual, PersistedRoom expected) => JsonSerializer.Serialize(actual, Protocol.Json) == JsonSerializer.Serialize(expected, Protocol.Json);
    private static async Task<int> Rows(TableClient table) { var count = 0; await foreach (var _ in table.QueryAsync<TableEntity>((string?)null)) count++; return count; }
    private static async Task<bool> Throws<T>(Func<Task> work) where T : Exception { try { await work(); return false; } catch (T) { return true; } }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    private enum Fault { None, Refused, SavedWithoutAnswer, SavedThenSentAgain }

    /// <summary>As much of Table Storage as the store relies on: unique keys, versions that change with every write, and transactions that apply wholly or not at all.</summary>
    private sealed class MemoryTable : TableClient
    {
        private readonly SortedDictionary<(string, string), TableEntity> rows = [];
        private long version;
        /// <summary>What goes wrong with the next transaction.</summary>
        public Fault Next { get; set; }

        public override Task<Response<TableItem>> CreateIfNotExistsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Response.FromValue(new TableItem("matches"), new Answer(204)));
        public override Task<Response> DeleteAsync(CancellationToken cancellationToken = default) { lock (rows) rows.Clear(); return Task.FromResult<Response>(new Answer(204)); }

        public override Task<Response<IReadOnlyList<Response>>> SubmitTransactionAsync(IEnumerable<TableTransactionAction> transactionActions, CancellationToken cancellationToken = default)
        {
            var (fault, actions) = (Next, transactionActions.ToArray());
            Next = Fault.None;
            if (fault == Fault.Refused) throw new RequestFailedException(503, "Server busy");
            var answers = Apply(actions);
            if (fault == Fault.SavedWithoutAnswer) throw new RequestFailedException(0, "No answer");
            if (fault == Fault.SavedThenSentAgain) answers = Apply(actions);
            return Task.FromResult(Response.FromValue<IReadOnlyList<Response>>(answers, new Answer(202)));
        }

        public override Task<Response> UpdateEntityAsync<T>(T entity, ETag ifMatch, TableUpdateMode mode = TableUpdateMode.Merge, CancellationToken cancellationToken = default)
            => Task.FromResult(Apply([new TableTransactionAction(TableTransactionActionType.UpdateReplace, entity, ifMatch)])[0]);

        public override Task<Response> DeleteEntityAsync(string partitionKey, string rowKey, ETag ifMatch = default, CancellationToken cancellationToken = default)
            => Task.FromResult(Apply([new TableTransactionAction(TableTransactionActionType.Delete, new TableEntity(partitionKey, rowKey))])[0]);

        public override Task<Response<T>> GetEntityAsync<T>(string partitionKey, string rowKey, IEnumerable<string>? select = null, CancellationToken cancellationToken = default)
        {
            lock (rows) return rows.TryGetValue((partitionKey, rowKey), out var row) ? Task.FromResult(Response.FromValue((T)(object)Copy(row), new Answer(200))) : throw new RequestFailedException(404, "Not found");
        }

        public override AsyncPageable<T> QueryAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(string? filter = null, int? maxPerPage = null, IEnumerable<string>? select = null, CancellationToken cancellationToken = default)
        {
            var parts = filter?.Split('\'');
            lock (rows)
            {
                var found = rows.Values.Where(r => parts is null || (parts[0] == "RowKey eq " ? r.RowKey : r.PartitionKey) == parts[1]).Select(r => (T)(object)Copy(r)).ToArray();
                return AsyncPageable<T>.FromPages([Page<T>.FromValues(found, null, new Answer(200))]);
            }
        }

        public override AsyncPageable<T> QueryAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(Expression<Func<T, bool>> filter, int? maxPerPage = null, IEnumerable<string>? select = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        private Response[] Apply(TableTransactionAction[] actions)
        {
            lock (rows)
            {
                foreach (var action in actions)
                {
                    var exists = rows.TryGetValue((action.Entity.PartitionKey, action.Entity.RowKey), out var row);
                    if (action.ActionType == TableTransactionActionType.Add ? exists : !exists) throw new RequestFailedException(exists ? 409 : 404, exists ? "Already exists" : "Not found");
                    if (action.ActionType == TableTransactionActionType.UpdateReplace && action.ETag != ETag.All && action.ETag != row!.ETag) throw new RequestFailedException(412, "Changed");
                }
                return actions.Select(action =>
                {
                    var key = (action.Entity.PartitionKey, action.Entity.RowKey);
                    if (action.ActionType == TableTransactionActionType.Delete) { rows.Remove(key); return (Response)new Answer(204); }
                    var tag = new ETag($"W/\"{++version}\"");
                    var copy = Copy((TableEntity)action.Entity);
                    copy.ETag = tag;
                    rows[key] = copy;
                    return new Answer(204, tag);
                }).ToArray();
            }
        }

        private static TableEntity Copy(TableEntity entity) => new(new Dictionary<string, object>(entity.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value))) { ETag = entity.ETag };
    }

    private sealed class Answer(int status, ETag? tag = null) : Response
    {
        public override int Status => status;
        public override string ReasonPhrase => "";
        public override Stream? ContentStream { get; set; }
        public override string ClientRequestId { get; set; } = "";
        public override void Dispose() { }
        protected override bool ContainsHeader(string name) => tag is not null && name.Equals("ETag", StringComparison.OrdinalIgnoreCase);
        protected override IEnumerable<HttpHeader> EnumerateHeaders() => tag is { } value ? [new HttpHeader("ETag", value.ToString())] : [];
        protected override bool TryGetHeader(string name, [NotNullWhen(true)] out string? value) { value = ContainsHeader(name) ? tag!.Value.ToString() : null; return value is not null; }
        protected override bool TryGetHeaderValues(string name, [NotNullWhen(true)] out IEnumerable<string>? values) { values = TryGetHeader(name, out var value) ? [value] : null; return values is not null; }
    }
}
