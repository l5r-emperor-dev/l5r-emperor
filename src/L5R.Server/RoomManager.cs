using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using L5R.Core;

namespace L5R.Server;

public sealed class RoomManager(IRoomStore store, ILogger<RoomManager> logger, ServerLimits limits, IConfiguration? configuration = null)
{
    // Issue #1394 (V2): a room ends. One finished this long ago, or untouched this long (no command, no join) with nobody connected, is removed from memory and disk.
    private readonly TimeSpan finishedKept = TimeSpan.FromHours(configuration?.GetValue("L5R:FinishedRoomHours", 24.0) ?? 24);
    private readonly TimeSpan idleKept = TimeSpan.FromDays(configuration?.GetValue("L5R:IdleRoomDays", 30.0) ?? 30);
    // Issue #1780: three ways the server saves work, each of which can be turned off by a setting. None of them changes what a player is sent.
    private readonly bool shareTables = configuration?.GetValue("L5R:ShareTables", true) ?? true;
    private readonly bool forkMatches = configuration?.GetValue("L5R:ForkMatches", true) ?? true;
    /// <summary>A match nobody is connected to for this long keeps only its saved record in memory; 0 keeps every match ready.</summary>
    private readonly TimeSpan unloadAfter = TimeSpan.FromMinutes(configuration?.GetValue("L5R:UnloadIdleMinutes", 10.0) ?? 10);
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private readonly ConcurrentDictionary<string, Room> rooms = new(StringComparer.Ordinal);
    /// <summary>Stored matches this build cannot run, so that asking again does not replay them again.</summary>
    private readonly ConcurrentDictionary<string, bool> unusable = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim creationGate = new(1, 1);
    /// <summary>Stored matches not played since the server started (issue #1806).</summary>
    internal int Unchecked => rooms.Values.Count(r => !r.Checked);

    /// <summary>Tests only (issue #1394, V4): an exception to throw in place of executing a command, so the failure path can be shown without a real engine fault.</summary>
    internal static Func<GameCommand, Exception?>? ExecuteFaultForTests { get; set; }

    public static bool IsValidCode(string? code) => code is { Length: 8 }
        && code.All(CodeAlphabet.Contains);

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        foreach (var record in await store.LoadAllAsync(cancellationToken, (file, e) => logger.LogError("Room journal {File} could not be read and was set aside as .bad: {Reason}", file, e.Message)))
            await RecoverAsync(record, play: false);
        logger.LogInformation("Recovered {RoomCount} private rooms", rooms.Count);
        await SweepAsync(cancellationToken); // those untouched for weeks; the ones that have ended follow once they are checked
    }

    /// <summary>Issue #1806: plays the stored matches once, after the server has opened its port. App Service stops a server that does not answer within 230 seconds, and a few hundred matches take
    /// longer than that. A match this build cannot run is then left out, and matches that have ended are removed. It rests as long as it works, so players keep half of a single processor.</summary>
    public async Task CheckStoredAsync(CancellationToken cancellationToken = default)
    {
        var all = System.Diagnostics.Stopwatch.StartNew(); var played = 0;
        foreach (var (code, room) in rooms.ToArray())
        {
            if (room.Checked) continue;
            var work = System.Diagnostics.Stopwatch.StartNew();
            await room.Gate.WaitAsync(cancellationToken);
            try
            {
                if (room.Checked || room.Lost || room.Unsure) continue; // a player came back to it first
                room.Engine = MatchEngine.Replay(room.Record.Replay, room.Record.MatchKey);
                room.Checked = true; played++;
                if (IsIdle(room)) room.Unload();
            }
            catch (Exception e) when (e is not OutOfMemoryException) { LeaveOut(room.Record, e); room.Lost = true; rooms.TryRemove(code, out _); unusable[code] = true; }
            finally { room.Gate.Release(); }
            await Task.Delay(work.Elapsed, cancellationToken);
        }
        if (played > 0) logger.LogInformation("Checked {Count} stored matches in {Seconds:0} seconds", played, all.Elapsed.TotalSeconds);
        await SweepAsync(cancellationToken);
    }

    // Saved commands the rules no longer accept in the same order (a decision the engine now makes itself, issue #894, for example): leave the file on disk and keep the server running.
    private void LeaveOut(PersistedRoom record, Exception e) => logger.LogWarning("Skipping room {RoomCode}: its saved commands no longer replay on this build ({Reason}).", record.RoomCode, e.Message);

    /// <summary>Takes a saved match into memory. With <paramref name="play"/> it is replayed now, and a match this build cannot run is left out; without, <see cref="CheckStoredAsync"/> or the
    /// first player to return does that.</summary>
    private async Task RecoverAsync(PersistedRoom record, bool play = true)
    {
        if (record.Replay.ContentVersion != Protocol.ContentVersion)
        {
            if (DateTimeOffset.UtcNow - store.LastWritten(record.RoomCode) > idleKept) { await store.DeleteAsync(record.RoomCode); logger.LogInformation("Removed room {RoomCode}: saved under other content and untouched for {Days} days.", record.RoomCode, idleKept.TotalDays); return; }
            // Saved under other content (e.g. before card ids became opaque, issue #611): leave the file on disk, do not load it,
            // and keep the server starting. There is no migration of saved match semantics.
            logger.LogWarning("Skipping room {RoomCode}: saved under incompatible content {SavedVersion}, this build is {Version}.", record.RoomCode, record.Replay.ContentVersion, Protocol.ContentVersion);
            return;
        }
        if (record.Seats.Length is < 1 or > 2 || record.Seats[0].PlayerId != 0
            || (record.Seats.Length == 2 && record.Seats[1].PlayerId != 1)
            || record.Seats.Any(s => s.TokenHash.Length != 64 || !s.TokenHash.All(Uri.IsHexDigit)))
        {
            // Issue #1394 (V1): one bad room no longer stops the server.
            await store.SetAsideAsync(record.RoomCode);
            logger.LogError("Room {RoomCode} has invalid seat credentials; its journal was set aside as .bad.", record.RoomCode);
            return;
        }
        var dealt = record is not { Deal: not null, MatchKey: null };
        MatchEngine? engine;
        try { engine = play && dealt ? MatchEngine.Replay(record.Replay, record.MatchKey) : null; }
        catch (Exception e) when (e is not OutOfMemoryException) // issue #1394 (V1): not only ArgumentException; any failure to replay skips this room alone
        {
            LeaveOut(record, e);
            return;
        }
        var room = new Room(record, engine) { LastActivity = store.LastWritten(record.RoomCode) ?? record.CreatedAt };
        if (dealt && !play) { room.Checked = false; room.Unload(); }
        else if (IsIdle(room)) room.Unload(); // checked, but not kept ready
        if (!rooms.TryAdd(record.RoomCode, room))
            logger.LogError("Duplicate room {RoomCode} ignored.", record.RoomCode);
    }

    /// <summary>Issue #1394 (V2): removes rooms that have ended: finished longer ago than <see cref="finishedKept"/>, or untouched longer than <see cref="idleKept"/>. A room with a
    /// player connected is never removed. Runs at start-up and then hourly.</summary>
    public async Task<int> SweepAsync(CancellationToken cancellationToken = default)
    {
        var removed = 0;
        foreach (var (code, room) in rooms.ToArray())
        {
            await room.Gate.WaitAsync(cancellationToken);
            try
            {
                if (room.Connections.Count > 0) continue;
                var quiet = DateTimeOffset.UtcNow - room.LastActivity;
                var finished = room.Finished;
                if (!(finished && quiet > finishedKept) && quiet <= idleKept) continue;
                rooms.TryRemove(code, out _);
                room.Lost = true;
                try { await store.DeleteAsync(code); } catch (IOException e) { logger.LogWarning("Room {RoomCode} was removed from memory but its journal could not be deleted: {Reason}", code, e.Message); }
                logger.LogInformation("Removed room {RoomCode}: {Why}.", code, finished ? "finished" : $"untouched for {quiet.TotalDays:0} days");
                removed++;
            }
            finally { room.Gate.Release(); }
        }
        return removed;
    }

    /// <summary>Issue #1780: drops the engine of every match nobody has been connected to for a while. <see cref="EnsureCurrentAsync"/> plays the saved moves again before the match is next used.</summary>
    public async Task<int> UnloadIdleAsync(CancellationToken cancellationToken = default)
    {
        var unloaded = 0;
        foreach (var room in rooms.Values)
        {
            await room.Gate.WaitAsync(cancellationToken);
            try
            {
                if (!IsIdle(room)) continue;
                room.Unload();
                unloaded++;
            }
            finally { room.Gate.Release(); }
        }
        if (unloaded > 0) logger.LogInformation("Unloaded {Count} idle matches", unloaded);
        return unloaded;
    }

    private bool IsIdle(Room room) => unloadAfter > TimeSpan.Zero && room.Engine is not null && room.Connections.Count == 0 && !room.Unsure && !room.Lost && DateTimeOffset.UtcNow - room.LastActivity >= unloadAfter;

    private void Reload(Room room)
    {
        if (!room.Unloaded) return;
        try { room.Engine = MatchEngine.Replay(room.Record.Replay, room.Record.MatchKey); room.Checked = true; } // checked against the digest of the position that was saved
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            logger.LogError(e, "Room {RoomCode} could not be made ready again; its saved moves are unchanged", room.Record.RoomCode);
            throw new RoomException("room_unavailable", "The server could not reopen this match. Its moves are saved. Try again later.", 503);
        }
    }

    public async Task<SeatReservation> CreateAsync(CancellationToken cancellationToken = default, string scenario = "starter", string? deviceId = null)
    {
        CheckDevice(deviceId);
        if (scenario is not ("starter" or PublishedContent.Scenario or CustomPractice.Scenario)) throw new RoomException("unsupported_scenario", "This server does not offer that kind of match.");
        if (scenario == CustomPractice.Scenario && deviceId is null) throw new RoomException("device_required", "A match with your own decks needs a player with a device key.", 403);
        await creationGate.WaitAsync(cancellationToken);
        try
        {
            var recent = DateTimeOffset.UtcNow.AddMinutes(-10);
            limits.CheckNewMatch(rooms.Values.Count(r => r.Connections.Count > 0 || r.Record.CreatedAt > recent), rooms.Count);
            string code;
            do { code = string.Concat(Enumerable.Range(0, 8).Select(_ => CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)])); }
            while (rooms.ContainsKey(code));
            var token = NewToken();
            // Issue #1717: with a device key, both players contribute to the key and there are no cards until they have. Without one the player is on this computer (unsealed play is
            // refused elsewhere), and the server picks the key.
            var deal = deviceId is null ? null : new SharedDeal(FairDeal.NewSecret(), [null, null], [null, null], scenario == CustomPractice.Scenario ? [null, null] : null);
            var matchKey = deal is null ? RandomNumberGenerator.GetBytes(MatchEngine.MatchKeyBytes) : null;
            var engine = matchKey is null ? null : MatchEngine.CreateKeyedMatch(scenario, matchKey);
            var record = new PersistedRoom(PersistedRoom.Format, code, DateTimeOffset.UtcNow,
                [new SeatCredential(0, Hash(token), deviceId)], engine?.ExportReplay() ?? new ReplayRecord(Protocol.ContentVersion, scenario, 0, []), [], matchKey, deal);
            limits.CountSave();
            try { await store.SaveAsync(record, CancellationToken.None); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RoomLostException)
            {
                logger.LogError(ex, "Could not store a new room");
                throw new RoomException("storage_unavailable", "The server could not store the room. Try again later.", 503);
            }
            rooms[code] = new Room(record, engine);
            return new SeatReservation(code, 0, token);
        }
        finally { creationGate.Release(); }
    }

    public async Task<SeatReservation> JoinAsync(string code, CancellationToken cancellationToken = default, string? deviceId = null)
    {
        CheckDevice(deviceId);
        var room = await GetRoomAsync(code, cancellationToken);
        await room.Gate.WaitAsync(cancellationToken);
        try
        {
            await EnsureCurrentAsync(room, play: !room.Checked); // a code alone never makes the server play a match a second time
            if (room.Record.Seats.Length == 2) throw new RoomException("room_full", "Both player seats are reserved.", 409);
            if (room.Record.Deal is not null && deviceId is null) throw new RoomException("device_required", "This match needs a player with a device key.", 403);
            var token = NewToken();
            var updated = room.Record with { Seats = [.. room.Record.Seats, new SeatCredential(1, Hash(token), deviceId)] };
            await SaveLockedAsync(room, updated);
            room.Record = updated;
            room.LastActivity = DateTimeOffset.UtcNow;
            return new SeatReservation(room.Record.RoomCode, 1, token);
        }
        finally { room.Gate.Release(); }
    }

    public async Task<AuthorizedSeat> AuthorizeAsync(string code, string? token, CancellationToken cancellationToken = default)
    {
        var room = await GetRoomAsync(code, cancellationToken);
        if (string.IsNullOrEmpty(token) || token.Length > 128)
            throw new RoomException("unauthorized", "A valid seat token is required.", 401);
        var candidate = Convert.FromHexString(Hash(token));
        var seat = room.Record.Seats.FirstOrDefault(s => CryptographicOperations.FixedTimeEquals(candidate, Convert.FromHexString(s.TokenHash)));
        if (seat is null) throw new RoomException("unauthorized", "A valid seat token is required.", 401);
        return new AuthorizedSeat(room.Record.RoomCode, seat.PlayerId, seat.DeviceId);
    }

    public async Task AttachAsync(AuthorizedSeat seat, ClientConnection connection, CancellationToken cancellationToken = default)
    {
        var room = await GetRoomAsync(seat.RoomCode, cancellationToken);
        await room.Gate.WaitAsync(cancellationToken);
        try
        {
            await EnsureCurrentAsync(room);
            if (room.Connections.Remove(seat.PlayerId, out var previous)) previous.Abort();
            room.Connections[seat.PlayerId] = connection; room.LastActivity = DateTimeOffset.UtcNow;
            room.Names[seat.PlayerId] = connection.PlayerName; room.Left[seat.PlayerId] = false;
            if (room.Record.Deal is not null && room.Engine is not null) await connection.SendAsync(DealOf(room.Record, seat.PlayerId)); // the finished deal, so a returning player can check it is still theirs
            await BroadcastLockedAsync(room);
            await TellRoomLockedAsync(room);
        }
        finally { room.Gate.Release(); }
    }

    /// <summary>Runs one message from a seat under its room's gate. A message about another game than the present one came too late, and is dropped.</summary>
    private async Task ForGameAsync(AuthorizedSeat seat, ClientConnection connection, int? game, Func<Room, Task> work, CancellationToken cancellationToken)
    {
        var room = await GetRoomAsync(seat.RoomCode, cancellationToken);
        await room.Gate.WaitAsync(cancellationToken);
        try
        {
            await EnsureCurrentAsync(room);
            if (room.Connections.GetValueOrDefault(seat.PlayerId) != connection) throw new RoomException("session_replaced", "This seat has reconnected in another session.", 409);
            if (game is null || game == room.Record.Game) await work(room);
        }
        finally { room.Gate.Release(); }
    }

    /// <summary>Issue #1717: keeps a player's commitment. Once made it never changes, and it is stored before anyone else sees it.</summary>
    public Task CommitAsync(AuthorizedSeat seat, ClientConnection connection, ClientCommit message, CancellationToken cancellationToken = default) => ForGameAsync(seat, connection, message.Game, async room =>
    {
        if (room.Record.Deal is not { } deal) return;
        var (player, commitment) = (seat.PlayerId, message.Commitment);
        if (!FairDeal.IsCommitment(commitment) || (deal.Commitments[player] is { } earlier && earlier != commitment))
            throw new RoomException("deal_commitment", "This match needs one commitment to the deal, always the same.");
        if (deal.Commitments[player] is not null) return;
        string?[] commitments = [.. deal.Commitments];
        commitments[player] = commitment;
        var updated = room.Record with { Deal = deal with { Commitments = commitments } };
        await SaveLockedAsync(room, updated);
        room.Record = updated;
        await BroadcastLockedAsync(room);
    }, cancellationToken);

    /// <summary>Issue #1759: the deck a player brings to this game. It can be replaced until both have chosen, and never after: from then on the players open their parts of the shuffle.</summary>
    public Task ChooseDeckAsync(AuthorizedSeat seat, ClientConnection connection, ClientDeck message, CancellationToken cancellationToken = default) => ForGameAsync(seat, connection, message.Game, async room =>
    {
        if (room.Engine is not null || room.Record.Deal is not { Decks: { } chosen } deal || chosen.All(d => d is not null)) return;
        var review = CustomPractice.Review(message.Deck);
        if (!review.Ready || message.Deck.Legality is not { Length: <= 40 }) throw new RoomException("deck_not_ready", "This deck cannot be played: " + string.Join(" ", review.Issues.Take(3)));
        Deck?[] decks = [.. chosen];
        decks[seat.PlayerId] = message.Deck;
        var updated = room.Record with { Deal = deal with { Decks = decks } };
        await SaveLockedAsync(room, updated);
        room.Record = updated; room.LastActivity = DateTimeOffset.UtcNow;
        await BroadcastLockedAsync(room);
    }, cancellationToken);

    /// <summary>Issue #1759: what a player wants after a finished game. Both offers are kept here, under the room's gate: whichever arrives second and matches the first starts the next game, so
    /// two players who click at the same moment never have to answer each other.</summary>
    public Task RematchAsync(AuthorizedSeat seat, ClientConnection connection, ClientRematch message, CancellationToken cancellationToken = default) => ForGameAsync(seat, connection, message.Game, async room =>
    {
        if (room.Engine?.WinnerId is null || room.Record.Deal is null) return;
        var (me, other) = (seat.PlayerId, 1 - seat.PlayerId);
        if (message.Choice == Rematch.Decline)
        {
            if (room.Offers[other] is not { } offer || offer != message.Declines) return; // withdrawn, or changed to one this player has not seen
            room.Offers[other] = null;
            await TellRoomLockedAsync(room, declinedBy: me);
            return;
        }
        if (message.Choice is not (Rematch.Same or Rematch.NewDeck)) throw new RoomException("invalid_rematch", "Offer a rematch with the same decks or with new ones.");
        if (message.Choice == Rematch.NewDeck && room.Record.Replay.CustomDecks is null) throw new RoomException("fixed_decks", "This room plays with fixed decks.");
        if (room.Offers[other] == message.Choice)
        {
            limits.CheckNewMatch(0, 0); // the day's limit: a rematch is a new match, in a room that already exists
            await NextGameLockedAsync(room, sameDecks: message.Choice == Rematch.Same);
        }
        else room.Offers[me] = message.Choice;
        room.LastActivity = DateTimeOffset.UtcNow;
        await TellRoomLockedAsync(room);
    }, cancellationToken);

    private async Task NextGameLockedAsync(Room room, bool sameDecks)
    {
        var last = room.Record;
        Deck?[]? decks = last.Replay.CustomDecks is not { } played ? null : sameDecks ? [.. played] : [null, null];
        var next = last with
        {
            Game = last.Game + 1,
            Replay = new ReplayRecord(Protocol.ContentVersion, last.Replay.Scenario, 0, []),
            Receipts = [],
            MatchKey = null,
            Deal = new SharedDeal(FairDeal.NewSecret(), [null, null], [null, null], decks)
        };
        await SaveLockedAsync(room, next);
        room.Record = next; room.Engine = null;
        StartGameLocked(room);
        await BroadcastLockedAsync(room);
    }

    private static void StartGameLocked(Room room)
    {
        Array.Clear(room.Offers);
        foreach (var connection in room.Connections.Values) connection.StartGame();
    }

    /// <summary>A player leaves the room for good, and the other is told so. A lost connection is not this.</summary>
    public Task LeaveAsync(AuthorizedSeat seat, ClientConnection connection, CancellationToken cancellationToken = default) => ForGameAsync(seat, connection, null, async room =>
    {
        room.Left[seat.PlayerId] = true; room.Offers[seat.PlayerId] = null;
        await TellRoomLockedAsync(room);
    }, cancellationToken);

    private static Task TellRoomLockedAsync(Room room, int? declinedBy = null)
    {
        var message = new RoomMessage("room", room.Record.RoomCode, room.Record.Game, [.. room.Names], [room.Connections.ContainsKey(0), room.Connections.ContainsKey(1)], [.. room.Left], [.. room.Offers], declinedBy);
        return Task.WhenAll(room.Connections.Values.Select(connection => connection.SendAsync(message)));
    }

    /// <summary>A name as the opponent may be shown it: one line of ordinary characters, at most 24, as the game's own name field allows.</summary>
    public static string? CleanName(string? name)
    {
        var plain = string.Concat((name ?? "").EnumerateRunes().Where(r => System.Text.Rune.GetUnicodeCategory(r) is not (System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format
            or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator or System.Globalization.UnicodeCategory.PrivateUse)).Take(24).Select(r => r.ToString())).Trim();
        return plain.Length == 0 ? null : plain;
    }

    /// <summary>A player opens their commitment. The second one deals the cards.</summary>
    public Task RevealAsync(AuthorizedSeat seat, ClientConnection connection, ClientReveal message, CancellationToken cancellationToken = default) => ForGameAsync(seat, connection, message.Game, async room =>
    {
        var value = message.Value;
        if (room.Engine is not null || room.Record.Deal is not { } deal) return; // sent again, or overtaken by a reconnection
        if (deal.Commitments.Any(c => c is null) || deal.Decks?.Any(d => d is null) == true) throw new RoomException("deal_too_early", "Wait for both commitments and both decks before revealing.");
        var match = FairDeal.MatchName(seat.RoomCode, room.Record.Game);
        if (!FairDeal.Opens(deal.Commitments[seat.PlayerId], match, seat.PlayerId, value)) throw new RoomException("deal_mismatch", "This is not the value that was committed to.");
        if (deal.Values[seat.PlayerId] is not null) return;
        byte[]?[] values = [.. deal.Values];
        values[seat.PlayerId] = value;
        var updated = room.Record with { Deal = deal with { Values = values } };
        MatchEngine? engine = null;
        if (values is [{ } first, { } second])
        {
            var key = FairDeal.MatchKey(match, updated.Replay.Scenario, deal.Secret, [first, second], DeckCommitments(updated)!);
            engine = deal.Decks is [{ } one, { } two] ? MatchEngine.CreateKeyedMatch(key, one, two) : MatchEngine.CreateKeyedMatch(updated.Replay.Scenario, key);
            updated = updated with { MatchKey = key, Replay = engine.ExportReplay(), Deal = updated.Deal! with { Decks = null } };
        }
        await SaveLockedAsync(room, updated);
        room.Record = updated;
        room.Engine = engine;
        room.LastActivity = DateTimeOffset.UtcNow;
        if (engine is null) return; // the other player is told nothing until both have revealed
        foreach (var (player, other) in room.Connections) await other.SendAsync(DealOf(updated, player));
        await BroadcastLockedAsync(room);
    }, cancellationToken);

    private static DealMessage DealOf(PersistedRoom room, int player)
    {
        var deal = room.Deal!; var match = FairDeal.MatchName(room.RoomCode, room.Game);
        var decks = DeckCommitments(room);
        return new("deal", room.RoomCode, room.Replay.Scenario, FairDeal.Commitment(match, FairDeal.Referee, deal.Secret), deal.Commitments, room.MatchKey is null ? null : deal.Values, room.Game,
            decks, decks is null ? null : FairDeal.DeckSalt(deal.Secret, match, player));
    }

    private static string?[]? DeckCommitments(PersistedRoom room)
    {
        var match = FairDeal.MatchName(room.RoomCode, room.Game);
        return (room.Replay.CustomDecks ?? room.Deal!.Decks)?.Select((deck, player) => deck is null ? null : FairDeal.DeckCommitment(match, player, deck, FairDeal.DeckSalt(room.Deal!.Secret, match, player))).ToArray();
    }

    // Cleanup, not the request the connection was serving: called from a `finally` once the socket is closing, so
    // it must run to completion even when the caller's own token (context.RequestAborted) is already canceled --
    // callers should pass CancellationToken.None, never the token that triggered the detach.
    public async Task DetachAsync(AuthorizedSeat seat, ClientConnection connection, CancellationToken cancellationToken = default)
    {
        if (!rooms.TryGetValue(seat.RoomCode, out var room)) return; // removed, or run by another copy of the server
        await room.Gate.WaitAsync(cancellationToken);
        try
        {
            if (room.Connections.GetValueOrDefault(seat.PlayerId) == connection)
            {
                room.Connections.Remove(seat.PlayerId); room.LastActivity = DateTimeOffset.UtcNow;
                await BroadcastLockedAsync(room);
                await TellRoomLockedAsync(room);
            }
        }
        finally { room.Gate.Release(); }
    }

    public async Task SubmitAsync(AuthorizedSeat seat, ClientConnection connection, CommandEnvelope envelope, CancellationToken cancellationToken = default)
    {
        var room = await GetRoomAsync(seat.RoomCode, cancellationToken);
        await room.Gate.WaitAsync(cancellationToken);
        try
        {
            try { await EnsureCurrentAsync(room); }
            catch (RoomException ex) when (ex.StatusCode == 503)
            {
                await RejectAsync(connection, envelope.CommandId, room.Engine?.Version ?? 0, ex.Code, ex.Message);
                return;
            }
            var version = room.Engine?.Version ?? 0;
            if (room.Connections.GetValueOrDefault(seat.PlayerId) != connection)
                throw new RoomException("session_replaced", "This seat has reconnected in another session.", 409);
            if (envelope.Type != "command" || !Guid.TryParseExact(envelope.CommandId, "N", out _)
                || envelope.Command is null || string.IsNullOrWhiteSpace(envelope.Command.Type))
            {
                logger.LogDebug("Rejected command from player {PlayerId} in room {RoomCode}: invalid_command", seat.PlayerId, seat.RoomCode);
                await RejectAsync(connection, envelope.CommandId, version, "invalid_command", "A command requires a commandId of 32 hexadecimal digits and a command type.");
                return;
            }

            var fingerprint = Hash(OnlineCodec.Pack(envelope with { CommandId = "" }));
            var previous = room.Record.Receipts.FirstOrDefault(r => r.PlayerId == seat.PlayerId && r.CommandId == envelope.CommandId);
            if (previous is not null)
            {
                if (previous.PayloadHash != fingerprint)
                {
                    logger.LogDebug("Rejected command from player {PlayerId} in room {RoomCode}: command_id_reused", seat.PlayerId, seat.RoomCode);
                    await RejectAsync(connection, envelope.CommandId, version, "command_id_reused", "This commandId was already accepted with a different payload.");
                }
                else
                {
                    await connection.SendAsync(new CommandReply("commandResult", envelope.CommandId, true, true, previous.Version));
                    await connection.SendAsync(CreateState(room, seat.PlayerId, connection));
                }
                return;
            }

            if (envelope.ExpectedVersion != version)
            {
                logger.LogDebug("Rejected command from player {PlayerId} in room {RoomCode}: stale_version", seat.PlayerId, seat.RoomCode);
                await RejectAsync(connection, envelope.CommandId, version, "stale_version", "The match changed; use the latest state before acting.");
                await connection.SendAsync(CreateState(room, seat.PlayerId, connection));
                return;
            }
            if (room.Record.Seats.Length != 2 || room.Engine is null)
            {
                logger.LogDebug("Rejected command from player {PlayerId} in room {RoomCode}: waiting_for_opponent", seat.PlayerId, seat.RoomCode);
                await RejectAsync(connection, envelope.CommandId, version, "waiting_for_opponent", "The second player must join before play begins.");
                return;
            }

            // Apply to an isolated clone so persistence failure cannot leave a half-committed room. Execute()
            // already validates atomically against a detached copy of _state; Clone() (issue #550) gets the
            // same isolation directly from the live engine instead of replaying every prior command from turn one.
            MatchEngine trial; CommandResult result;
            try
            {
                trial = forkMatches ? room.Engine.Fork() : room.Engine.Clone();
                var bound = envelope.Command.BindToSeat(seat.PlayerId, envelope.ExpectedVersion);
                if (ExecuteFaultForTests?.Invoke(bound) is { } injected) throw injected;
                // Issue #1717: players know cards by other numbers than the engine does.
                if (trial.HasSeals) bound = OnlineMapper.Read<GameCommand>(trial.NamesInside(OnlineMapper.Write(bound)), strict: true);
                result = trial.Execute(bound);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Issue #1394 (V4): the trial copy is discarded, so the room is unchanged; the player gets an answer instead of a dropped connection.
                logger.LogError(ex, "Engine failure on a command from player {PlayerId} in room {RoomCode}; the room is unchanged", seat.PlayerId, seat.RoomCode);
                await RejectAsync(connection, envelope.CommandId, version, "internal_error", "The server failed on this action. The match is unchanged; you can choose again.");
                return;
            }
            if (!result.Accepted)
            {
                logger.LogDebug("Rejected command from player {PlayerId} in room {RoomCode}: illegal_action: {Reason}", seat.PlayerId, seat.RoomCode, result.Error);
                await RejectAsync(connection, envelope.CommandId, version, "illegal_action", trial.NamesOutside(result.Error ?? "The action is not legal."));
                return;
            }

            var receipt = new CommandReceipt(seat.PlayerId, envelope.CommandId, fingerprint, result.Version);
            var updated = room.Record with
            {
                Replay = trial.ExportReplay(),
                Receipts = room.Record.Receipts.Append(receipt).TakeLast(1024).ToArray()
            };
            try { await SaveLockedAsync(room, updated); }
            catch (RoomException ex) when (ex.StatusCode == 503)
            {
                await RejectAsync(connection, envelope.CommandId, version, ex.Code, ex.Message);
                return;
            }
            room.Record = updated;
            room.Engine = trial;
            room.LastActivity = DateTimeOffset.UtcNow;
            await connection.SendAsync(new CommandReply("commandResult", envelope.CommandId, true, false, result.Version));
            await BroadcastLockedAsync(room);
        }
        finally { room.Gate.Release(); }
    }

    private static Task RejectAsync(ClientConnection connection, string commandId, long version, string code, string message)
        => connection.SendAsync(new CommandReply("commandResult", commandId, false, false, version, new ServerError(code, message)));

    private static WireNode CreateState(Room room, int playerId, ClientConnection connection)
        => CreateState(room.Record, room.Engine!, [room.Connections.ContainsKey(0), room.Connections.ContainsKey(1)], playerId, connection);

    /// <summary>The table as one player may see it, as it crosses the wire. The traffic check (OnlineTraffic.cs) measures what this writes.</summary>
    internal static WireNode CreateState(PersistedRoom record, MatchEngine engine, bool[] connected, int playerId, ClientConnection connection)
    {
        var view = engine.GetView(playerId);
        // Issue #1394 (E1): late in a long game the event log was most of every state message (377 KB of it per seat per command). A client that keeps the log is sent only
        // the events after the ones this connection already has; a new connection (a reconnect) gets the whole log once.
        var from = connection.EventDeltas && connection.EventsSent > 0 && connection.EventsSent <= view.Events.Length ? connection.EventsSent : 0;
        connection.EventsSent = view.Events.Length;
        var message = new StateMessage("state", record.RoomCode, playerId, view.Version, view with { Events = [.. view.Events[from..].Select(e => e with { CardId = e.CardId is null ? null : engine.NamesOutside(e.CardId, e.Sequence), Message = engine.NamesOutside(e.Message, e.Sequence) })] },
            engine.QueryActions(playerId).Select(AvailableAction.FromCore).ToArray(),
            connected, EventsFrom: from, Game: record.Game);
        if (!engine.HasSeals) return engine.WriteOutside(message);
        // Issue #1717: the seals made since the last state, and the proof of every card shown for the first time. They are found in the view as it is sent, so no card in it is missed.
        var code = FairDeal.MatchName(record.RoomCode, record.Game);
        var shown = engine.WriteOutside(message with { View = message.View with { Events = [] } })["view"]!;
        var seals = engine.SealsFrom(code, connection.SealsSent); connection.SealsSent += seals.Length;
        var openings = DeckSealing.ShownCards(shown).Select(c => c.Id).Distinct(StringComparer.Ordinal).Where(connection.CardsProved.Add).Select(id => engine.OpeningOf(code, id, playerId)).OfType<CardOpening>().ToArray();
        return engine.WriteOutside(message with { Seals = seals, Openings = openings });
    }

    // Issue #1394 (V4): one seat's state failing to build no longer stops the other seat's, and is answered with an error instead of escaping after a command was committed.
    private Task BroadcastLockedAsync(Room room)
    {
        // Both tables are built, one after the other, before this returns; only the sending goes on after it.
        Task[] sending;
        using (shareTables && room.Connections.Count > 1 ? room.Engine?.ShareTables() : null) sending = [.. room.Connections.Select(pair => TellTable(room, pair))];
        return Task.WhenAll(sending);
    }

    private Task TellTable(Room room, KeyValuePair<int, ClientConnection> pair)
    {
        try { return room.Engine is null ? pair.Value.SendAsync(DealOf(room.Record, pair.Key)) : pair.Value.SendAsync(CreateState(room, pair.Key, pair.Value)); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogError(ex, "Could not build the state for player {PlayerId} in room {RoomCode}", pair.Key, room.Record.RoomCode);
            return pair.Value.SendAsync(new ErrorMessage("error", new ServerError("internal_error", "The server could not prepare the table. Reconnect to try again.")));
        }
    }

    private async Task<Room> GetRoomAsync(string code, CancellationToken cancellationToken)
    {
        code = code.ToUpperInvariant();
        if (IsValidCode(code))
        {
            if (rooms.TryGetValue(code, out var room)) return room;
            // Issue #1731: with shared storage, another copy of the server may have created this match (App Service runs two copies while it replaces one).
            if (store.Shared && !unusable.ContainsKey(code))
            {
                await creationGate.WaitAsync(cancellationToken);
                try
                {
                    if (rooms.TryGetValue(code, out room)) return room;
                    if (await store.LoadAsync(code, CancellationToken.None) is { } record)
                    {
                        await RecoverAsync(record);
                        if (rooms.TryGetValue(code, out room)) return room;
                        unusable[code] = true;
                    }
                }
                catch (IOException ex) { throw Unavailable(ex, code); }
                catch (Exception ex) when (ex is InvalidDataException or NotSupportedException) { unusable[code] = true; logger.LogError(ex, "Room {RoomCode} could not be read", code); }
                finally { creationGate.Release(); }
            }
        }
        throw new RoomException("room_not_found", "This room does not exist.", 404);
    }

    /// <summary>Saves under the room's gate. The save is never cancelled with the request that caused it: a save cut short may still have arrived.</summary>
    private async Task SaveLockedAsync(Room room, PersistedRoom updated)
    {
        limits.CountSave();
        try { await store.SaveAsync(updated, CancellationToken.None); }
        catch (RoomLostException) { throw LetGo(room); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { room.Unsure = true; throw Unavailable(ex, room.Record.RoomCode); }
    }

    /// <summary>Issue #1731: after a save whose outcome is unknown, reads the match back before anything else happens to it. A move that did arrive is then part of the match, and the
    /// player's own repeat of it is answered as a duplicate.</summary>
    /// <param name="play">The engine is needed, so an unloaded match is made ready (issue #1780).</param>
    private async Task EnsureCurrentAsync(Room room, bool play = true)
    {
        var code = room.Record.RoomCode;
        if (room.Lost) throw Moved();
        if (!room.Unsure) { if (play) Reload(room); return; }
        try
        {
            var saved = await store.LoadAsync(code, CancellationToken.None) ?? throw new IOException($"Room {code} is not in storage.");
            var nextGame = saved.Game != room.Record.Game;
            if (nextGame || saved.Replay.Commands.Length != room.Record.Replay.Commands.Length || (saved.MatchKey is null) != (room.Record.MatchKey is null)) room.Engine = saved is { Deal: not null, MatchKey: null } ? null : MatchEngine.Replay(saved.Replay, saved.MatchKey);
            room.Record = saved;
            room.Unsure = false;
            if (nextGame) { StartGameLocked(room); await BroadcastLockedAsync(room); await TellRoomLockedAsync(room); } // the rematch had started after all
        }
        catch (RoomLostException) { throw LetGo(room); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) { throw Unavailable(ex, code); }
    }

    private RoomException Unavailable(Exception exception, string code)
    {
        logger.LogError(exception, "Storage did not confirm a request for room {RoomCode}", code);
        return new RoomException("storage_unavailable", "The server could not confirm that the action was saved. Try again.", 503);
    }

    /// <summary>Another copy of the server runs this match now: forget it here and close its connections, so both players reconnect to the copy that has it.</summary>
    private RoomException LetGo(Room room)
    {
        room.Lost = true;
        rooms.TryRemove(room.Record.RoomCode, out _);
        foreach (var connection in room.Connections.Values) connection.Abort();
        room.Connections.Clear();
        logger.LogWarning("Room {RoomCode} is now run by another copy of the server", room.Record.RoomCode);
        return Moved();
    }

    private static RoomException Moved() => new("room_moved", "This match moved to another copy of the server. Reconnect to continue.", 409);

    private static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string Hash(byte[] value) => Convert.ToHexString(SHA256.HashData(value));

    public sealed record AuthorizedSeat(string RoomCode, int PlayerId, string? DeviceId = null);

    private static void CheckDevice(string? deviceId)
    {
        if (deviceId is not null && !SealedConnection.IsKeyId(deviceId)) throw new RoomException("invalid_device", "The device key id is not valid.");
    }

    private sealed class Room(PersistedRoom record, MatchEngine? engine)
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public PersistedRoom Record { get; set; } = record;
        /// <summary>Null until the cards are dealt (issue #1717).</summary>
        public MatchEngine? Engine { get => ready; set { ready = value; Unloaded = false; } }
        private MatchEngine? ready = engine;
        /// <summary>Issue #1780: the cards are dealt, and the engine is rebuilt from the record when it is next needed.</summary>
        public bool Unloaded { get; private set; }
        /// <summary>False for a stored match that has not been played since the server started (issue #1806): whether it has ended is not known yet, and counts as not ended.</summary>
        public bool Checked { get; set; } = true;
        private bool over;
        public bool Finished => Unloaded ? over : ready?.WinnerId is not null;
        public void Unload() { over = Finished; ready = null; Unloaded = true; }
        public Dictionary<int, ClientConnection> Connections { get; } = [];
        // Issue #1759: who is here and what they offer after a game. Only in memory: after a restart the players offer again.
        public string?[] Names { get; } = new string?[2];
        public bool[] Left { get; } = new bool[2];
        public string?[] Offers { get; } = new string?[2];
        /// <summary>The last save may or may not have arrived: read the match back before using it.</summary>
        public bool Unsure { get; set; }
        /// <summary>No longer this server's match; anyone still holding this object must stop.</summary>
        public bool Lost { get; set; }
        public DateTimeOffset LastActivity { get; set; } = DateTimeOffset.UtcNow;
    }
}
