using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using L5R.Core;
using L5R.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

if (args.Contains("--record-online-traffic")) return OnlineTraffic.Record();
if (args.Contains("--road-test")) return await RoadTest.Run(args);
if (args.Contains("--card-games")) return await CardGames.Run(args);

var cases = new (string Name, Func<Task> Test)[]
{
    ("every kind of online message is measured, none has grown past its recorded size, and all of them use the compact form (issue #1718)", () => { OnlineTraffic.Check(); return Task.CompletedTask; }),
    ("both players are sent the same bytes whether or not the server shares its work, a trial move leaves the match alone, and reopening an idle match changes nothing (issue #1780)", () => { RoadTest.Quick(); return Task.CompletedTask; }),
    ("matches whose players come and go while idle ones are unloaded end exactly as their saved moves do (issue #1780)", () => RoadTest.Churn(6, 45, 1780)),
    ("two-seat authorization, version handshake and hidden information", AuthorizationAndPrivacy),
    ("a game too old, too new, of other content or without a version is refused before it takes a seat or opens a room, and an older one that is accepted plays (issue #1764)", VersionTests.Seats),
    ("/health names the versions and the build, and what a build could not find out reads as unknown (issue #1764)", VersionTests.Health),
    ("a sealed seat plays across a restart, and nothing of the game is readable between the two ends (issue #1729)", SealedConnectionTests.PlaysUnreadably),
    ("a false referee, another device's key, a token without its key and unsealed play on a hosted server are refused (issue #1729)", SealedConnectionTests.Refusals),
    ("both players' values make the deal, neither sees the other's before giving their own, and a restart in the middle loses nothing (issue #1717)", FairDealTests.Deals),
    ("a changed commitment, a wrong or early value and a player without a commitment are refused, and nothing is dealt (issue #1717)", FairDealTests.Refusals),
    ("each player brings a deck of their own: the server checks it, the opponent learns only that it was chosen, and the cards are dealt from both (issue #1759)", RematchTests.OwnDecks),
    ("a finished game leads to another in the same room when both players want the same one, whoever asks first; a late or outdated answer changes nothing (issue #1759)", RematchTests.Offers),
    ("the server refuses new matches when it is full or at its daily limit, and matches in progress go on (issue #1723)", ServerLimitsTests.NewMatches),
    ("a flood of messages or connections is cut off, by the visitor's own address behind a front end (issue #1723)", ServerLimitsTests.Floods),
    ("matches kept in table storage come back exactly, belong to one copy of the server at a time, and are removed completely (issue #1731)", TableRoomStoreTests.Store),
    ("a match moves to a new copy of the server without losing a move, and a match created by another copy is found (issue #1731)", TableRoomStoreTests.TwoServers),
    ("table storage is reached by identity or by a secret connection string, never both, and a bad one is refused without repeating it (issue #1746)", TableRoomStoreTests.Settings),
    ("a move whose save got no answer is neither lost nor played twice (issue #1731)", TableRoomStoreTests.UnansweredSaves),
    ("duplicate commands, stale versions and recovery across restart", IdempotencyAndRecovery),
    ("concurrent commands serialize into exactly one accepted change", ConcurrentCommands),
    ("persistence failures leave gameplay unchanged", PersistenceRollback),
    ("a room saved under other content is skipped, left on disk, and does not stop the server or the current rooms (issue #611)", IncompatibleRoomSkipped),
    ("the server opens without playing its stored matches again; it checks them afterwards, and a returning player does not wait for that (issue #1806)", StoredMatchesWait),
    ("a room file that cannot be read is set aside and does not stop the server; stale temporary files are swept (issue #1394, V1 V7)", UnreadableRoomSetAside),
    ("an engine fault on a command is answered with an error, leaves the room unchanged and keeps the connection (issue #1394, V4)", EngineFaultAnswered),
    ("finished rooms and rooms idle for weeks are removed from memory and disk; active ones stay (issue #1394, V2)", OldRoomsRemoved),
    ("reconnect replaces old connection and rejects malformed messages", ReconnectAndMalformedInput),
    ("every command field and every Gold quote cross the wire intact (issue #303)", GoldWire),
    ("a deck search survives a server restart: the journal recovers the shuffle exactly, and each seat sees only what it may (issue #312)", SearchAndShuffleSurviveRestart),
    ("a look at the opponent's top cards survives a server restart: the viewer's ordered cards reach only the viewer's seat, the arrangement is journaled (issue #322)", LookSurvivesRestart),
    ("a seeded match played through the server stays equal to its authoritative replay: every seat's view and action list as received over the wire equals the engine's (desync soak, issue #905)", DesyncSoak),
};
var failures = 0;
foreach (var (name, test) in cases)
{
    Console.WriteLine($"RUN  {name}");
    try { await test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception exception) { failures++; Console.Error.WriteLine($"FAIL {name}\n{exception}"); }
}
Console.WriteLine($"{cases.Length - failures}/{cases.Length} server integration checks passed.");
return failures == 0 ? 0 : 1;

static async Task AuthorizationAndPrivacy()
{
    await using var server = await TestServer.StartAsync();
    var host = await server.CreateAsync();
    var guest = await server.JoinAsync(host.RoomCode);
    Check(host.PlayerId == 0 && guest.PlayerId == 1 && host.SeatToken != guest.SeatToken, "Unique seats are issued.");
    var extra = await server.Http.PostAsync($"/rooms/{host.RoomCode}/join", null);
    Check(extra.StatusCode == HttpStatusCode.Conflict, "A third player cannot claim a seat.");
    var unauthorized = false;
    using (var invalid = new ClientWebSocket())
    {
        invalid.Options.SetRequestHeader("Authorization", "Bearer invalid-token");
        try { await invalid.ConnectAsync(server.SocketUri(host.RoomCode), CancellationToken.None); }
        catch (WebSocketException) { unauthorized = true; }
    }
    Check(unauthorized, "Invalid seat token is rejected before upgrade.");

    using (var incompatible = await server.ConnectAsync(host, hello: false))
    {
        await SendAsync(incompatible, new { type = "hello", protocolVersion = 999, contentVersion = Protocol.ContentVersion });
        var error = await ReadTypeAsync(incompatible, "error");
        Check(error.GetProperty("error").GetProperty("code").GetString() == "server_too_old", "A version mismatch is explicit.");
    }

    using var first = await server.ConnectAsync(host);
    var firstState = await ReadTypeAsync(first, "state");
    using var second = await server.ConnectAsync(guest);
    var secondState = await ReadTypeAsync(second, "state");
    firstState = await ReadTypeAsync(first, "state");
    Check(firstState.GetProperty("playersConnected").EnumerateArray().All(v => v.GetBoolean()), "Presence updates reach both players.");
    VerifyPrivacy(firstState, 0);
    VerifyPrivacy(secondState, 1);
    foreach (var hidden in secondState.GetProperty("view").GetProperty("players")[1].GetProperty("hand").EnumerateArray())
        Check(!firstState.GetRawText().Contains('"' + hidden.GetProperty("id").GetString() + '"', StringComparison.Ordinal),
            "Opponent hand identities do not appear in snapshots, events, or action queries.");

    await SendAsync(first, new
    {
        type = "command",
        commandId = Guid.NewGuid().ToString("N"),
        expectedVersion = 0,
        command = new { type = "concede", playerId = 1 }
    });
    var spoof = await ReadTypeAsync(first, "error");
    Check(spoof.GetProperty("error").GetProperty("code").GetString() == "invalid_message", "Command actors cannot be spoofed.");
    await SendAsync(first, Envelope("concede", 0));
    Check((await ReadTypeAsync(first, "commandResult")).GetProperty("accepted").GetBoolean(), "Authorized player may concede.");
    var final = await ReadTypeAsync(first, "state");
    Check(final.GetProperty("view").GetProperty("winnerId").GetInt32() == 1, "The token owner's player conceded.");
}

static async Task StoredMatchesWait()
{
    var storage = NewStorage();
    try
    {
        static string Hash(string token) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
        var store = new RoomStore(storage);
        PersistedRoom Stored(string code, ulong seed, params GameCommand[] commands) => new(PersistedRoom.Format, code, DateTimeOffset.UtcNow, [new(0, Hash("host-" + code)), new(1, Hash("guest-" + code))], MatchEngine.CreateStarterMatch(seed).ExportReplay() with { Commands = commands }, []);
        await store.SaveAsync(Stored("JKLMNPQR", 6)); var ended = MatchEngine.CreateStarterMatch(7); ended.Execute(new GameCommand("concede", 0, 0)); await store.SaveAsync(Stored("KLMNPQRS", 7) with { Replay = ended.ExportReplay() }); await store.SaveAsync(Stored("STUVWXYZ", 8, new GameCommand("pass", 0, 999)));
        // BuildAsync is everything the server does before it opens its port.
        await using (var app = await ServerApplication.BuildAsync(["--urls", "http://127.0.0.1:0", "--L5R:StoragePath", storage, "--L5R:FinishedRoomHours", "0", "--Logging:LogLevel:Default", "Critical"]))
        {
            var manager = app.Services.GetRequiredService<RoomManager>();
            Check(manager.Unchecked == 3, "No stored match is played before the port is open.");
            await app.StartAsync();
            for (var i = 0; manager.Unchecked > 0 && i < 400; i++) await Task.Delay(25);
            Check(manager.Unchecked == 0, "All are checked afterwards.");
            for (var i = 0; File.Exists(Path.Combine(storage, "KLMNPQRS.room")) && i < 400; i++) await Task.Delay(25);
            Check(!File.Exists(Path.Combine(storage, "KLMNPQRS.room")), "A match found to have ended is then removed.");
            Check(File.Exists(Path.Combine(storage, "STUVWXYZ.room")), "One that no longer replays stays on disk.");
            await app.StopAsync();
        }
        await using var server = await TestServer.StartAsync(storage);
        using var socket = await server.ConnectAsync(new SeatReservation("JKLMNPQR", 0, "host-JKLMNPQR"));
        Check((await ReadTypeAsync(socket, "state")).GetProperty("view").GetProperty("winnerId").ValueKind == JsonValueKind.Null, "A returning player gets the match.");
    }
    finally { if (Directory.Exists(storage)) Directory.Delete(storage, true); }
}

static async Task IncompatibleRoomSkipped()
{
    var storage = NewStorage();
    try
    {
        static string Hash(string token) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
        var seats = new[] { new SeatCredential(0, Hash("old-host")) };
        var store = new RoomStore(storage);
        var old = MatchEngine.CreateStarterMatch(5).ExportReplay() with { ContentVersion = "emperor-lion-crane-0.2.0" };
        await store.SaveAsync(new PersistedRoom(PersistedRoom.Format, "ABCDEFGH", DateTimeOffset.UtcNow, seats, old, []));
        await store.SaveAsync(new PersistedRoom(PersistedRoom.Format, "JKLMNPQR", DateTimeOffset.UtcNow, seats, MatchEngine.CreateStarterMatch(6).ExportReplay(), []));
        // Current content, but commands the engine refuses (a pass nobody could make): skipped like the other, not a failed start.
        await store.SaveAsync(new PersistedRoom(PersistedRoom.Format, "STUVWXYZ", DateTimeOffset.UtcNow, seats, MatchEngine.CreateStarterMatch(7).ExportReplay() with { Commands = [new GameCommand("pass", 0, 999)] }, []));
        await using (var server = await TestServer.StartAsync(storage))
        {
            Check((await server.Http.PostAsync("/rooms/JKLMNPQR/join", null)).IsSuccessStatusCode, "The current-content room is recovered.");
            Check(!(await server.Http.PostAsync("/rooms/ABCDEFGH/join", null)).IsSuccessStatusCode, "The incompatible room is not loaded.");
            Check(!(await server.Http.PostAsync("/rooms/STUVWXYZ/join", null)).IsSuccessStatusCode, "A room whose commands no longer replay is not loaded either.");
        }
        Check(File.Exists(Path.Combine(storage, "ABCDEFGH.room")), "The incompatible room file stays on disk.");
        Check(File.Exists(Path.Combine(storage, "STUVWXYZ.room")), "So does the one that no longer replays.");
    }
    finally { if (Directory.Exists(storage)) Directory.Delete(storage, true); }
}

static async Task UnreadableRoomSetAside()
{
    var storage = NewStorage();
    try
    {
        static string Hash(string token) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
        var store = new RoomStore(storage);
        await store.SaveAsync(new PersistedRoom(PersistedRoom.Format, "GDDDRMMM", DateTimeOffset.UtcNow, [new SeatCredential(0, Hash("host"))], MatchEngine.CreateStarterMatch(3).ExportReplay(), []));
        await store.SaveAsync(new PersistedRoom(PersistedRoom.Format, "BADSEATS", DateTimeOffset.UtcNow, [new SeatCredential(0, "not-a-hash")], MatchEngine.CreateStarterMatch(4).ExportReplay(), []));
        var good = await File.ReadAllBytesAsync(Path.Combine(storage, "GDDDRMMM.room"));
        await File.WriteAllBytesAsync(Path.Combine(storage, "TRUNCATE.room"), good[..(good.Length / 2)]);
        var newer = (WireObject)OnlineCodec.Unpack(good).WithNames(n => n);
        await File.WriteAllBytesAsync(Path.Combine(storage, "NEWFHELD.room"), OnlineCodec.Pack(new WireObject([.. newer.Names, "fieldFromANewerBuild"], [.. newer.Values.Select(v => v is WireText { Text: "GDDDRMMM" } ? new WireText("NEWFHELD") : v), WireNumber.Of(1)])));
        await File.WriteAllTextAsync(Path.Combine(storage, "WASJSQNA.room"), "{\"storageVersion\":1,\"roomCode\":\"WASJSQNA\"}"); // the form of a match before issue #1718
        var stale = Path.Combine(storage, "GDDDRMMM.room." + Guid.NewGuid().ToString("N") + ".tmp"); File.WriteAllText(stale, "half"); File.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddHours(-2));
        TestServer server;
        try { server = await TestServer.StartAsync(storage); }
        catch (Exception e) { throw new Exception("V1: one unreadable room file stopped the server from starting: " + e.GetType().Name + ": " + e.Message); }
        await using (server)
        {
            Check((await server.Http.PostAsync("/rooms/GDDDRMMM/join", null)).IsSuccessStatusCode, "The readable room is recovered.");
            Check(!(await server.Http.PostAsync("/rooms/BADSEATS/join", null)).IsSuccessStatusCode, "A room with invalid seats is not loaded.");
        }
        foreach (var code in new[] { "BADSEATS", "TRUNCATE", "NEWFHELD", "WASJSQNA" })
            Check(!File.Exists(Path.Combine(storage, code + ".room")) && File.Exists(Path.Combine(storage, code + ".room.bad")), $"{code} is set aside as .bad, kept for inspection and not read again.");
        Check(!File.Exists(stale), "A stale temporary file from a cut-short write is swept (V7).");
    }
    finally { if (Directory.Exists(storage)) Directory.Delete(storage, true); }
}

static async Task EngineFaultAnswered()
{
    await using var server = await TestServer.StartAsync();
    var host = await server.CreateAsync(); var guest = await server.JoinAsync(host.RoomCode);
    using var first = await server.ConnectAsync(host); var state = await ReadTypeAsync(first, "state");
    using var second = await server.ConnectAsync(guest); await ReadTypeAsync(second, "state");
    var socket = state.GetProperty("view").GetProperty("priorityPlayerId").GetInt32() == 0 ? first : second;
    RoomManager.ExecuteFaultForTests = _ => new InvalidOperationException("engine fault");
    JsonElement reply;
    try
    {
        await SendAsync(socket, Envelope("pass", 0));
        try { reply = await ReadTypeAsync(socket, "commandResult"); }
        catch (Exception e) when (e is InvalidOperationException or WebSocketException or OperationCanceledException) { throw new Exception("V4: an engine fault on a command dropped the connection without a reply (" + e.Message + ")"); }
    }
    finally { RoomManager.ExecuteFaultForTests = null; }
    Check(!reply.GetProperty("accepted").GetBoolean() && ErrorCode(reply) == "internal_error", "The player is told the server failed on the command.");
    Check(socket.State == WebSocketState.Open, "The connection stays open.");
    await SendAsync(socket, Envelope("pass", 0));
    Check((await ReadTypeAsync(socket, "commandResult")).GetProperty("accepted").GetBoolean(), "The same move is accepted afterwards: the room was left unchanged.");
}

static async Task OldRoomsRemoved()
{
    var storage = NewStorage();
    try
    {
        static string Hash(string token) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
        SeatCredential[] seats = [new(0, Hash("host")), new(1, Hash("guest"))];
        var store = new RoomStore(storage);
        await store.SaveAsync(new PersistedRoom(PersistedRoom.Format, "ACTVEAAA", DateTimeOffset.UtcNow, seats, MatchEngine.CreateStarterMatch(3).ExportReplay(), []));
        await store.SaveAsync(new PersistedRoom(PersistedRoom.Format, "HDLEBBBB", DateTimeOffset.UtcNow.AddDays(-60), seats, MatchEngine.CreateStarterMatch(4).ExportReplay(), []));
        File.SetLastWriteTimeUtc(Path.Combine(storage, "HDLEBBBB.room"), DateTime.UtcNow.AddDays(-45));
        var finished = MatchEngine.CreateStarterMatch(5);
        var concede = finished.QueryActions(finished.PriorityPlayerId).First(a => a.Type == "concede").Command!;
        Check(finished.Execute(concede).Accepted && finished.WinnerId is not null, "The finished room's match has a winner.");
        await store.SaveAsync(new PersistedRoom(PersistedRoom.Format, "DXNECCCC", DateTimeOffset.UtcNow.AddDays(-3), seats, finished.ExportReplay(), []));
        File.SetLastWriteTimeUtc(Path.Combine(storage, "DXNECCCC.room"), DateTime.UtcNow.AddDays(-2));
        await using (var server = await TestServer.StartAsync(storage))
        {
            Check((await server.Http.PostAsync("/rooms/ACTVEAAA/join", null)).StatusCode == HttpStatusCode.Conflict, "An active room stays (its seats are full, not missing).");
            var idle = (await server.Http.PostAsync("/rooms/HDLEBBBB/join", null)).StatusCode;
            for (var i = 0; File.Exists(Path.Combine(storage, "DXNECCCC.room")) && i < 400; i++) await Task.Delay(25); // known to have ended once it is checked, just after the start (issue #1806)
            var done = (await server.Http.PostAsync("/rooms/DXNECCCC/join", null)).StatusCode;
            if (idle != HttpStatusCode.NotFound || done != HttpStatusCode.NotFound) throw new Exception($"V2: a room idle for 45 days answered {(int)idle} and a room finished two days ago answered {(int)done}; both should be gone (404)");
        }
        Check(File.Exists(Path.Combine(storage, "ACTVEAAA.room")), "The active room's file stays.");
        Check(!File.Exists(Path.Combine(storage, "HDLEBBBB.room")) && !File.Exists(Path.Combine(storage, "DXNECCCC.room")), "The idle and finished rooms' files are removed.");
    }
    finally { if (Directory.Exists(storage)) Directory.Delete(storage, true); }
}

static async Task IdempotencyAndRecovery()
{
    var storage = NewStorage();
    SeatReservation host;
    SeatReservation guest;
    CommandEnvelope command;
    int actor;
    try
    {
        await using (var server = await TestServer.StartAsync(storage))
        {
            host = await server.CreateAsync();
            guest = await server.JoinAsync(host.RoomCode);
            using var first = await server.ConnectAsync(host);
            var firstState = await ReadTypeAsync(first, "state");
            using var second = await server.ConnectAsync(guest);
            await ReadTypeAsync(second, "state");
            actor = firstState.GetProperty("view").GetProperty("priorityPlayerId").GetInt32();
            var socket = actor == 0 ? first : second;
            command = Envelope("pass", 0);
            await SendAsync(socket, command);
            var accepted = await ReadTypeAsync(socket, "commandResult");
            Check(accepted.GetProperty("accepted").GetBoolean(), "The priority player's initial pass is accepted.");
            await ReadTypeAsync(socket, "state", state => state.GetProperty("sequence").GetInt64() == 1);
            await SendAsync(socket, command);
            var duplicate = await ReadTypeAsync(socket, "commandResult");
            Check(duplicate.GetProperty("accepted").GetBoolean() && duplicate.GetProperty("duplicate").GetBoolean()
                && duplicate.GetProperty("sequence").GetInt64() == 1, "An identical retry is acknowledged without reapplying it.");
            await SendAsync(socket, command with { Command = new WireGameCommand("concede") });
            var reused = await ReadTypeAsync(socket, "commandResult");
            Check(ErrorCode(reused) == "command_id_reused", "An accepted ID cannot be reused for another command.");
            await SendAsync(socket, Envelope("pass", 0));
            Check(ErrorCode(await ReadTypeAsync(socket, "commandResult")) == "stale_version", "A new command with an old version is rejected.");
        }

        var journal = JsonSerializer.Serialize(OnlineCodec.Unpack<PersistedRoom>(await File.ReadAllBytesAsync(Path.Combine(storage, host.RoomCode + ".room"))));
        Check(!journal.Contains(host.SeatToken, StringComparison.Ordinal) && !journal.Contains(guest.SeatToken, StringComparison.Ordinal),
            "Recovery stores token hashes, never plaintext tokens.");
        await using (var recovered = await TestServer.StartAsync(storage))
        {
            using var resumed = await recovered.ConnectAsync(actor == 0 ? host : guest);
            var state = await ReadTypeAsync(resumed, "state");
            Check(state.GetProperty("sequence").GetInt64() == 1, "Accepted gameplay survives server restart.");
            VerifyPrivacy(state, actor);
            await SendAsync(resumed, command);
            var duplicate = await ReadTypeAsync(resumed, "commandResult");
            Check(duplicate.GetProperty("duplicate").GetBoolean(), "Accepted command IDs survive restart.");
        }
    }
    finally { Directory.Delete(storage, recursive: true); }
}

static async Task ConcurrentCommands()
{
    await using var server = await TestServer.StartAsync();
    var host = await server.CreateAsync();
    var guest = await server.JoinAsync(host.RoomCode);
    using var first = await server.ConnectAsync(host);
    await ReadTypeAsync(first, "state");
    using var second = await server.ConnectAsync(guest);
    await ReadTypeAsync(second, "state");
    await Task.WhenAll(SendAsync(first, Envelope("concede", 0)), SendAsync(second, Envelope("concede", 0)));
    var replies = await Task.WhenAll(ReadTypeAsync(first, "commandResult"), ReadTypeAsync(second, "commandResult"));
    Check(replies.Count(r => r.GetProperty("accepted").GetBoolean()) == 1, "Exactly one concurrent change is accepted.");
    Check(replies.Count(r => !r.GetProperty("accepted").GetBoolean() && ErrorCode(r) == "stale_version") == 1,
        "The other concurrent change is rejected as stale.");
    Check(replies.All(r => r.GetProperty("sequence").GetInt64() == 1), "Both players observe the same authoritative version.");
}

static async Task PersistenceRollback()
{
    var storage = NewStorage();
    try
    {
        await using var server = await TestServer.StartAsync(storage);
        var host = await server.CreateAsync();
        await server.JoinAsync(host.RoomCode);
        using var socket = await server.ConnectAsync(host);
        await ReadTypeAsync(socket, "state");
        Directory.Move(storage, storage + ".backup");
        await File.WriteAllTextAsync(storage, "Simulate an unavailable storage directory.");
        var command = Envelope("concede", 0);
        await SendAsync(socket, command);
        var rejected = await ReadTypeAsync(socket, "commandResult");
        Check(ErrorCode(rejected) == "storage_unavailable" && rejected.GetProperty("sequence").GetInt64() == 0,
            "An unsaved command does not commit game state.");
        File.Delete(storage);
        Directory.Move(storage + ".backup", storage);
        await SendAsync(socket, command);
        var retried = await ReadTypeAsync(socket, "commandResult");
        Check(retried.GetProperty("accepted").GetBoolean() && !retried.GetProperty("duplicate").GetBoolean(),
            "The unchanged command can be retried after storage recovers.");
    }
    finally
    {
        if (File.Exists(storage)) File.Delete(storage);
        if (Directory.Exists(storage)) Directory.Delete(storage, recursive: true);
        if (Directory.Exists(storage + ".backup")) Directory.Delete(storage + ".backup", recursive: true);
    }
}

static async Task ReconnectAndMalformedInput()
{
    await using var server = await TestServer.StartAsync();
    var host = await server.CreateAsync();
    await server.JoinAsync(host.RoomCode);
    using var first = await server.ConnectAsync(host);
    await ReadTypeAsync(first, "state");
    using var second = await server.ConnectAsync(host);
    Check((await ReadTypeAsync(second, "state")).GetProperty("playerId").GetInt32() == 0, "A token resumes its existing seat.");
    await SendAsync(second, new { type = "command", command = new { type = "concede" } });
    Check((await ReadTypeAsync(second, "error")).GetProperty("error").GetProperty("code").GetString() == "invalid_message",
        "Missing command IDs and versions are rejected.");
    var oversized = new byte[Protocol.MaximumMessageBytes + 1];
    Array.Fill(oversized, (byte)' ');
    await second.SendAsync(oversized.AsMemory(), WebSocketMessageType.Binary, true, CancellationToken.None);
    Check((await ReadTypeAsync(second, "error")).GetProperty("error").GetProperty("code").GetString() == "message_too_large",
        "Oversized messages are rejected without changing state.");
}

// Issue #312: the server persists a room as its journal (seed + accepted commands) and recovers it with MatchEngine.Replay, so a
// shuffle that used a persisted, deterministic generator is reproduced exactly -- and one that did not would come back different.
// A room is written to disk mid-search (a Terrain found, the discard still to choose), a server is started on it, the seats connect,
// the search finishes, the server is RESTARTED, and the turn is played out; the cards player 0 then draws depend on the shuffled
// Fate deck, so they must equal those of a reference match that never restarted. Three seeds keep a coincidence from passing.
static async Task SearchAndShuffleSurviveRestart()
{
    foreach (var seed in new ulong[] { 11, 22, 33 }) await SearchAndShuffleSurviveRestartFor(seed);
}

static async Task SearchAndShuffleSurviveRestartFor(ulong seed)
{
    var storage = NewStorage();
    try
    {
        var hostToken = "host-token-" + seed; var guestToken = "guest-token-" + seed; const string room = "SRCHTEST";
        static string HashToken(string token) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
        // Issue #1717: one of the seeds plays as online matches now do, from a secret key.
        var key = seed == 33 ? System.Security.Cryptography.SHA256.HashData("a match key"u8) : null;
        MatchEngine Deal() => key is null ? MatchEngine.CreateDeckSearchShowcase(seed) : MatchEngine.CreateKeyedMatch(MatchEngine.DeckSearchScenario, key);
        var journal = Deal(); var reference = Deal();
        var shizuka = journal.State.Cards.Values.First(c => c.OwnerId == 0 && c.DefinitionId == "oracle-l5r-10292").Id;
        foreach (var engine in new[] { journal, reference })
            foreach (var command in new[] { new GameCommand("useAbility", 0, 0, shizuka, AbilityId: "shizuka-search"), new GameCommand("chooseSearchDeck", 0, 1, Choice: "Fate"), new GameCommand("selectSearchCard", 0, 2, Choice: "training-terrain") })
                if (!engine.Execute(command).Accepted) throw new InvalidOperationException("Setup command rejected: " + command.Type);
        var store = new RoomStore(storage);
        await store.SaveAsync(new PersistedRoom(PersistedRoom.Format, room, DateTimeOffset.UtcNow, [new SeatCredential(0, HashToken(hostToken)), new SeatCredential(1, HashToken(guestToken))], journal.ExportReplay(), [], key));

        JsonElement[] latest = new JsonElement[2];
        async Task Connect(TestServer server, ClientWebSocket[] sockets)
        {
            sockets[0] = await server.ConnectAsync(new SeatReservation(room, 0, hostToken));
            latest[0] = await ReadTypeAsync(sockets[0], "state");
            sockets[1] = await server.ConnectAsync(new SeatReservation(room, 1, guestToken));
            latest[1] = await ReadTypeAsync(sockets[1], "state");
            latest[0] = await ReadTypeAsync(sockets[0], "state", s => s.GetProperty("playersConnected").EnumerateArray().All(v => v.GetBoolean()));
        }
        async Task Act(ClientWebSocket[] sockets, int seat, WireGameCommand command)
        {
            var version = latest[seat].GetProperty("sequence").GetInt64();
            await SendAsync(sockets[seat], new CommandEnvelope("command", Guid.NewGuid().ToString("N"), version, command));
            var reply = await ReadTypeAsync(sockets[seat], "commandResult");
            Check(reply.GetProperty("accepted").GetBoolean(), $"The server rejected {command.Type}: {reply.GetRawText()}");
            var sequence = reply.GetProperty("sequence").GetInt64();
            for (var s = 0; s < 2; s++) latest[s] = await ReadTypeAsync(sockets[s], "state", state => state.GetProperty("sequence").GetInt64() == sequence);
            var mirrored = reference.Execute(OnlineMapper.Read<GameCommand>(reference.NamesInside(OnlineMapper.Write(command.BindToSeat(seat, reference.Version))), strict: true)); // issue #1717: players use other card numbers
            Check(mirrored.Accepted && mirrored.Version == sequence, "The reference match rejected what the server accepted: " + mirrored.Error);
        }
        static string? Pick(IEnumerable<(string Type, bool Enabled)> actions) => actions.Where(a => a.Enabled).Select(a => a.Type).FirstOrDefault(t => t == "endDynasty") ?? actions.Where(a => a.Enabled).Select(a => a.Type).FirstOrDefault(t => t is "pass" or "discardHand");

        // ---- first server: the recovered mid-search room ----
        var sockets = new ClientWebSocket[2];
        await using (var first = await TestServer.StartAsync(storage))
        {
            await Connect(first, sockets);
            var host = latest[0].GetProperty("view"); var guest = latest[1].GetProperty("view");
            Check(latest[0].GetProperty("sequence").GetInt64() == 3, "The room recovered at the journal's version");
            Check(host.GetProperty("pendingSearch").ValueKind == JsonValueKind.Object && host.GetProperty("pendingSearch").GetProperty("stage").GetString() == "ChooseDiscard", "The searcher's recovered view holds the search");
            Check(guest.GetProperty("pendingSearch").ValueKind == JsonValueKind.Null, "The opponent's view has no deck viewer");
            Check(host.GetProperty("shownCards").GetArrayLength() == 1 && guest.GetProperty("shownCards").GetArrayLength() == 1
                && host.GetProperty("shownCards").GetRawText() == guest.GetProperty("shownCards").GetRawText(), "The shown-cards record is public and recovered");
            var foundId = reference.State.Players[0].Hand.Select(id => reference.State.Cards[id]).Single(c => c.DefinitionId == "training-terrain").Id;
            Check(latest[0].GetRawText().Contains('"' + reference.NamesOutside(foundId) + '"', StringComparison.Ordinal), "The searcher sees the card that was found");
            Check(!latest[1].GetRawText().Contains('"' + reference.NamesOutside(foundId) + '"', StringComparison.Ordinal) && !latest[1].GetRawText().Contains('"' + foundId + '"', StringComparison.Ordinal), "The recovered opponent envelope holds no id of the hand card that was found");
            Check(!latest[1].GetRawText().Contains("rngState", StringComparison.OrdinalIgnoreCase), "No generator state on the wire");
            var actionTypes = latest[0].GetProperty("actions").EnumerateArray().Where(a => a.GetProperty("enabled").GetBoolean()).Select(a => a.GetProperty("type").GetString()).ToArray();
            Check(actionTypes.Contains("chooseSearchDiscard") && actionTypes.All(t => t is "chooseSearchDiscard" or "concede"), "The recovered searcher is offered exactly the discard choice");
            // A stray command mid-search is rejected by the server-side engine, atomically.
            await SendAsync(sockets[0], new CommandEnvelope("command", Guid.NewGuid().ToString("N"), 3, new WireGameCommand("passSearch")));
            Check(ErrorCode(await ReadTypeAsync(sockets[0], "commandResult")) == "illegal_action", "The wrong search command is refused");
            var discard = host.GetProperty("players")[0].GetProperty("hand")[0].GetProperty("id").GetString()!;
            await Act(sockets, 0, new WireGameCommand("chooseSearchDiscard", TargetId: discard));
            Check(latest[0].GetProperty("view").GetProperty("pendingSearch").ValueKind == JsonValueKind.Null && latest[0].GetProperty("view").GetProperty("events").EnumerateArray().Any(e => e.GetProperty("type").GetString() == "deckShuffled"), "The search finished and the deck was shuffled");
            foreach (var socket in sockets) socket.Dispose();
        }

        // ---- second server: restart, then play the turn out until player 0 has drawn ----
        sockets = new ClientWebSocket[2];
        await using (var second = await TestServer.StartAsync(storage))
        {
            await Connect(second, sockets);
            Check(latest[0].GetProperty("sequence").GetInt64() == reference.Version, "Accepted gameplay, the search included, survives the restart");
            for (var step = 0; step < 40 && latest[0].GetProperty("view").GetProperty("activePlayerId").GetInt32() == 0; step++)
            {
                var seat = latest[0].GetProperty("view").GetProperty("priorityPlayerId").GetInt32();
                var type = Pick(latest[seat].GetProperty("actions").EnumerateArray().Select(a => (a.GetProperty("command").ValueKind == JsonValueKind.Object ? a.GetProperty("command").GetProperty("type").GetString()! : "", a.GetProperty("enabled").GetBoolean())));
                Check(type is not null, "No way to continue the turn");
                await Act(sockets, seat, new WireGameCommand(type!));
            }
            Check(latest[0].GetProperty("view").GetProperty("activePlayerId").GetInt32() == 1, "Player 0's turn ended");
            var serverHand = latest[0].GetProperty("view").GetProperty("players")[0].GetProperty("hand").EnumerateArray().Select(c => c.GetProperty("id").GetString()).ToArray();
            var referenceHand = reference.GetView(0).Players[0].Hand.Select(c => reference.NamesOutside(c.Id)).ToArray();
            Check(serverHand.SequenceEqual(referenceHand), $"Seed {seed}: the cards drawn from the shuffled Fate deck differ after a restart");
            Check(latest[0].GetProperty("view").GetProperty("events").GetRawText() == JsonSerializer.Serialize(EventsOutside(reference, reference.GetView(0)).Events, Wire.Json), "The public event log survives the restart unchanged");
            foreach (var socket in sockets) socket.Dispose();
        }
    }
    finally { Directory.Delete(storage, recursive: true); }
}

// Issue #322: a room journaled while a player is looking at the OPPONENT's deck is recovered by a restarted server with the look intact --
// the viewer's ordered cards reach only the viewer's seat, the deck owner's seat gets nothing but the public log, the arrangement command
// (CardIds tokens) is accepted over the wire, and the rearranged deck survives a second restart (the cards the owner then draws are the
// ones the arrangement put on top).
static async Task LookSurvivesRestart()
{
    var storage = NewStorage();
    try
    {
        const string room = "LCKTEST2"; var hostToken = "look-host-token"; var guestToken = "look-guest-token";
        static string HashToken(string token) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
        var journal = MatchEngine.CreateDeckSearchShowcase(77); var reference = MatchEngine.CreateDeckSearchShowcase(77);
        var source = journal.State.Cards.Values.First(c => c.OwnerId == 0 && c.DefinitionId == "training-look-source").Id;
        foreach (var engine in new[] { journal, reference })
            foreach (var command in new[] { new GameCommand("useAbility", 0, 0, source, AbilityId: "training-look-any"), new GameCommand("chooseLookDeck", 0, 1, Choice: "Fate", TargetPlayerId: 1) })
                if (!engine.Execute(command).Accepted) throw new InvalidOperationException("Setup command rejected: " + command.Type);
        var opponentTop = reference.State.Players[1].FateDeck.Take(3).Select(id => reference.State.Cards[id].DefinitionId).ToArray();
        await new RoomStore(storage).SaveAsync(new PersistedRoom(PersistedRoom.Format, room, DateTimeOffset.UtcNow, [new SeatCredential(0, HashToken(hostToken)), new SeatCredential(1, HashToken(guestToken))], journal.ExportReplay(), []));

        var latest = new JsonElement[2];
        async Task<ClientWebSocket[]> Connect(TestServer server)
        {
            var sockets = new ClientWebSocket[2];
            sockets[0] = await server.ConnectAsync(new SeatReservation(room, 0, hostToken)); latest[0] = await ReadTypeAsync(sockets[0], "state");
            sockets[1] = await server.ConnectAsync(new SeatReservation(room, 1, guestToken)); latest[1] = await ReadTypeAsync(sockets[1], "state");
            latest[0] = await ReadTypeAsync(sockets[0], "state", s => s.GetProperty("playersConnected").EnumerateArray().All(v => v.GetBoolean()));
            return sockets;
        }
        // ---- first server: the recovered mid-look room ----
        ClientWebSocket[] sockets;
        await using (var first = await TestServer.StartAsync(storage))
        {
            sockets = await Connect(first);
            var host = latest[0].GetProperty("view"); var guest = latest[1].GetProperty("view");
            Check(latest[0].GetProperty("sequence").GetInt64() == 2, "The room recovered at the journal's version");
            var look = host.GetProperty("pendingLook");
            Check(look.ValueKind == JsonValueKind.Object && look.GetProperty("stage").GetString() == "Arrange" && !look.GetProperty("ownDeck").GetBoolean() && look.GetProperty("deckOwnerId").GetInt32() == 1, "The viewer's recovered seat holds the look at the opponent's deck");
            Check(look.GetProperty("cards").EnumerateArray().Select(c => c.GetProperty("definitionId").GetString()).SequenceEqual(opponentTop), "The opponent's top cards, in order");
            Check(guest.GetProperty("pendingLook").ValueKind == JsonValueKind.Null, "The deck owner's seat has no viewer");
            var ownerText = latest[1].GetRawText();
            // Showcase decks share common definitions with the owner's own hand, so the leak test is on the cards' instance ids.
            foreach (var id in reference.State.Players[1].FateDeck.Take(3)) Check(!ownerText.Contains('"' + id + '"', StringComparison.Ordinal), $"The deck owner's recovered envelope carries the id of {id}, a card being looked at");
            Check(!ownerText.Contains("rngState", StringComparison.OrdinalIgnoreCase), "No generator state on the wire");
            // A wrong arrangement is refused by the engine behind the server; the right one is accepted.
            await SendAsync(sockets[0], new CommandEnvelope("command", Guid.NewGuid().ToString("N"), 2, new WireGameCommand("arrangeTopCards", CardIds: ["0:hand", "1:top", "2:top"])));
            Check(ErrorCode(await ReadTypeAsync(sockets[0], "commandResult")) == "illegal_action", "Taking a card from the opponent's deck into the hand is refused");
            // Discard the first card, send the second to the bottom, keep the third: the owner's top card becomes the third.
            await SendAsync(sockets[0], new CommandEnvelope("command", Guid.NewGuid().ToString("N"), 2, new WireGameCommand("arrangeTopCards", CardIds: ["2:top", "0:discard", "1:bottom"])));
            var reply = await ReadTypeAsync(sockets[0], "commandResult"); Check(reply.GetProperty("accepted").GetBoolean(), reply.GetRawText());
            for (var s = 0; s < 2; s++) latest[s] = await ReadTypeAsync(sockets[s], "state", state => state.GetProperty("sequence").GetInt64() == 3);
            Check(reference.Execute(new GameCommand("arrangeTopCards", 0, 2, CardIds: ["2:top", "0:discard", "1:bottom"])).Accepted, "The reference match accepts the same arrangement");
            Check(latest[0].GetProperty("view").GetProperty("pendingLook").ValueKind == JsonValueKind.Null, "The look is over");
            foreach (var seat in latest) Check(!seat.GetRawText().Contains("cardsremaining", StringComparison.OrdinalIgnoreCase), "No seat's look carries a stand-alone deck count");
            // Issue #1479: the deck sizes themselves are public -- both seats are sent the same four numbers for each player.
            string Sizes(JsonElement state) => string.Join(";", state.GetProperty("view").GetProperty("players").EnumerateArray().Select(p => $"{p.GetProperty("dynastyDeckCount")}/{p.GetProperty("dynastyDeckStart")},{p.GetProperty("fateDeckCount")}/{p.GetProperty("fateDeckStart")}"));
            Check(Sizes(latest[0]) == Sizes(latest[1]) && !Sizes(latest[0]).Contains("/0"), "Both seats are sent the same deck sizes: " + Sizes(latest[0]) + " vs " + Sizes(latest[1]));
            foreach (var socket in sockets) socket.Dispose();
        }
        // ---- second server: restart; the arrangement is part of the journal ----
        await using (var second = await TestServer.StartAsync(storage))
        {
            sockets = await Connect(second);
            Check(latest[0].GetProperty("sequence").GetInt64() == 3 && latest[0].GetProperty("view").GetProperty("events").GetRawText() == JsonSerializer.Serialize(reference.GetView(0).Events, Wire.Json), "The arrangement and its public events survive the restart");
            var ownerView = latest[1].GetProperty("view");
            Check(ownerView.GetProperty("events").EnumerateArray().Any(e => e.GetProperty("type").GetString() == "topCardsLooked" && e.GetProperty("message").GetString()!.Contains("Lion's Fate deck")), "The deck owner was told a look happened");
            foreach (var socket in sockets) socket.Dispose();
        }
    }
    finally { Directory.Delete(storage, recursive: true); }
}

// Issue #303: a command field or quote missing from the wire records is silently dropped online (DeckPosition and
// TargetPlayerId were), so compare the wire command with GameCommand by reflection and round-trip real quotes.
static Task GoldWire()
{
    var command = new GameCommand("useAbility", 1, 9, "card", ["source"], 2, true, true, new() { ["unit"] = 1 }, ["card-a"], "target",
        "ability", "performer", "choice", "Top", 1, 4, "destroy", [new SlotSelection("slot", ["card-b"], 1)], "created-scan", new() { ["source"] = "hand-card" }, [1, 3]); // Provinces: Hidden Falls Dojo (issue #486)
    var properties = typeof(GameCommand).GetProperties().Where(p => p.Name is not ("PlayerId" or "ExpectedVersion" or "EqualityContract")).ToArray();
    foreach (var property in properties)
    {
        Check(typeof(WireGameCommand).GetProperty(property.Name) is not null, $"WireGameCommand has no {property.Name}: it would be dropped online.");
        var value = property.GetValue(command);
        Check(value is not null && !(property.PropertyType.IsValueType && Equals(value, Activator.CreateInstance(property.PropertyType))),
            $"The sample command leaves {property.Name} at its default, so this test would not notice it being dropped.");
    }
    var bound = Wire.Cross(WireGameCommand.FromCore(command)).BindToSeat(1, 9);
    Check(JsonSerializer.Serialize(bound) == JsonSerializer.Serialize(command), "Every GameCommand field survives the wire and the seat binding.");

    var quote = new GoldQuote(3, GoldCostKind.Variable, "You choose", null, [new PaymentOption(["a"], 4, 3, 1)], 0, 6,
        new Dictionary<int, PaymentOption[]> { [0] = [new PaymentOption([], 0, 0, 0)], [3] = [new PaymentOption(["a"], 4, 3, 1)] });
    var option = new ActionOption("useAbility", "Pay", true, null, command, "card", ["t1", "t2"], null, null, quote,
        new Dictionary<string, GoldQuote> { ["t1"] = quote, ["t2"] = quote with { Cost = 5, Kind = GoldCostKind.Derived } },
        [new TargetSlotOption("attachments", "One to three attachments", TargetSlotKinds.Card, 1, 3, ["t1", "t2"], []), new TargetSlotOption("player", "A player", TargetSlotKinds.Player, 1, 1, [], [0, 1]),
            new TargetSlotOption("honor", "If he is dishonorable: a player gains or loses 2 Honor", TargetSlotKinds.FollowUp, 0, 0, [], [], TargetSlotTimings.AtResolution, BranchCondition.TargetDishonorable, ["You gain 2 Honor", "Your opponent loses 2 Honor"])],
        NoTarget: true);
    var action = AvailableAction.FromCore(option);
    var back = Wire.Cross(action);
    Check(back.Gold is { Cost: 3, Kind: GoldCostKind.Variable, MinAmount: 0, MaxAmount: 6 } && back.Gold.PaymentsByAmount![3][0].SourceIds[0] == "a", "The Gold quote and its per-amount payments cross the wire.");
    Check(back.TargetGold!["t2"].Cost == 5 && back.TargetGold["t2"].Kind == GoldCostKind.Derived, "Per-target quotes cross the wire.");
    Check(back.Command!.GoldAmount == 4, "The chosen amount is part of the wire command.");
    Check(back.Command!.Selections is [{ Slot: "slot", PlayerId: 1 }] && back.Command.Selections[0].CardIds![0] == "card-b", "Multi-target selections are part of the wire command (issue #336).");
    Check(back.Slots is [{ Slot: "attachments", Min: 1, Max: 3 }, { Slot: "player", Kind: TargetSlotKinds.Player }, _] && back.Slots[0].CardIds.SequenceEqual(new[] { "t1", "t2" }) && back.Slots[1].PlayerIds.SequenceEqual(new[] { 0, 1 }), "The slots of a multi-target action cross the wire with their candidates (issue #336).");
    Check(back.Slots![2] is { Kind: TargetSlotKinds.FollowUp, Timing: TargetSlotTimings.AtResolution, Condition: BranchCondition.TargetDishonorable } && back.Slots[2].OptionLabels!.SequenceEqual(new[] { "You gain 2 Honor", "Your opponent loses 2 Honor" }), "A conditional follow-up slot (its timing, condition and the answers it will offer) crosses the wire (issue #336).");
    Check(back.NoTarget, "An Attack that may be taken with no target says so on the wire (issue #335), beside the slots of a multi-target action (issue #336).");
    return Task.CompletedTask;
}

// Issue #905 (Forge's network desync testing): play random enabled choices through the real server and sockets, and at checkpoints rebuild the match from the room's saved commands. The view and the
// action list each seat last received must equal what the authoritative engine produces for that seat, in the wire's own JSON (strict: unmapped members fail), so a projection, a mapping or a
// serialization that drops or changes anything is a failure here, and so is a live engine that disagrees with its own replay.
static async Task DesyncSoak()
{
    var storage = NewStorage();
    try
    {
        await using var server = await TestServer.StartAsync(storage);
        var host = await server.CreateAsync(); var guest = await server.JoinAsync(host.RoomCode);
        using var sockets = new DisposableSockets(await server.ConnectAsync(host), await server.ConnectAsync(guest));
        var latest = new StateMessage?[2]; SealedTable[] tables = [new(host.RoomCode, 0), new(host.RoomCode, 1)];
        async Task Refresh(long sequence)
        {
            for (var seat = 0; seat < 2; seat++)
            {
                var element = await ReadTypeAsync(sockets[seat], "state", state => state.GetProperty("sequence").GetInt64() >= sequence);
                latest[seat] = element.Deserialize<StateMessage>(Wire.Json) ?? throw new InvalidOperationException("Empty state message.");
                var problem = tables[seat].Problem(latest[seat]!.Seals, latest[seat]!.Openings, Wire.Node<MatchView>(element.GetProperty("view"))); // issue #1717: every card shown in the whole match is proved
                Check(problem is null, $"Seat {seat} cannot accept the cards at {sequence}: {problem}");
            }
        }
        await Refresh(0);
        var random = new Random(905); var accepted = 0; var rejected = 0; var checkpoints = 0;
        async Task CompareWithReplay()
        {
            var room = (await new RoomStore(storage).LoadAllAsync()).Single(r => r.RoomCode == host.RoomCode);
            var engine = MatchEngine.Replay(room.Replay, room.MatchKey);
            for (var seat = 0; seat < 2; seat++)
            {
                var wire = latest[seat]!;
                Check(JsonSerializer.Serialize(wire.View, Wire.Json) == engine.NamesOutside(JsonSerializer.Serialize(EventsOutside(engine, engine.GetView(seat)), Wire.Json)), $"After {accepted} commands the view seat {seat} received differs from the authoritative engine's.");
                var expectedActions = engine.QueryActions(seat).Select(AvailableAction.FromCore).ToArray();
                Check(JsonSerializer.Serialize(wire.Actions, Wire.Json) == engine.NamesOutside(JsonSerializer.Serialize(expectedActions, Wire.Json)), $"After {accepted} commands the action list seat {seat} received differs from the authoritative engine's.");
            }
            checkpoints++;
        }
        await CompareWithReplay();
        for (var step = 0; step < 160 && latest[0]!.View.WinnerId is null; step++)
        {
            var view = latest[0]!.View;
            var seat = view.PendingChoice?.PlayerId ?? view.PriorityPlayerId;
            var options = latest[seat]!.Actions.Where(a => a.Enabled && a.Command is not null && a.Type != "concede").ToArray();
            if (options.Length == 0) { seat = 1 - seat; options = latest[seat]!.Actions.Where(a => a.Enabled && a.Command is not null && a.Type != "concede").ToArray(); }
            Check(options.Length > 0, $"Neither seat had a legal action after {accepted} commands.");
            var choice = options[random.Next(options.Length)];
            await SendAsync(sockets[seat], new CommandEnvelope("command", Guid.NewGuid().ToString("N"), latest[seat]!.View.Version, choice.Command!));
            var reply = await ReadTypeAsync(sockets[seat], "commandResult");
            if (!reply.GetProperty("accepted").GetBoolean()) { Check(++rejected <= 12, "The server refused too many actions it had listed as enabled."); continue; }
            accepted++;
            await Refresh(reply.GetProperty("sequence").GetInt64());
            if (accepted % 25 == 0) await CompareWithReplay();
        }
        await CompareWithReplay();
        Check(accepted >= 60, $"Only {accepted} commands were played; the soak did not exercise the server.");
        Console.WriteLine($"  desync soak: {accepted} commands accepted, {rejected} refused, {checkpoints} replay comparisons");
    }
    finally { if (Directory.Exists(storage)) Directory.Delete(storage, true); }
}

// Issue #1717: an event keeps the card numbers of its own time, so a card shuffled into a deck afterwards cannot be found through the log.
static MatchView EventsOutside(MatchEngine engine, MatchView view) => view with { Events = [.. view.Events.Select(e => e with { CardId = e.CardId is null ? null : engine.NamesOutside(e.CardId, e.Sequence), Message = engine.NamesOutside(e.Message, e.Sequence) })] };

static void VerifyPrivacy(JsonElement state, int playerId)
{
    var text = state.GetRawText();
    foreach (var privateField in new[] { "seed", "replay", "tokenHash", "seats" })
        Check(!text.Contains('"' + privateField + '"', StringComparison.OrdinalIgnoreCase), $"No private {privateField} is transmitted.");
    var players = state.GetProperty("view").GetProperty("players");
    Check(players[1 - playerId].GetProperty("hand").GetArrayLength() == 0, "Opponent hands are redacted.");
    Check(players[playerId].GetProperty("hand").GetArrayLength() == players[playerId].GetProperty("handCount").GetInt32(),
        "A player receives their own hand.");
}

static CommandEnvelope Envelope(string type, long version) => new("command", Guid.NewGuid().ToString("N"), version, new WireGameCommand(type));
static string? ErrorCode(JsonElement reply) => reply.GetProperty("error").GetProperty("code").GetString();
static string NewStorage() => Path.Combine(Path.GetTempPath(), "l5r-server-tests-" + Guid.NewGuid().ToString("N"));
static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
static Task SendAsync(ClientWebSocket socket, object message) => Wire.Send(socket, message);
static Task<JsonElement> ReadTypeAsync(ClientWebSocket socket, string type, Func<JsonElement, bool>? predicate = null) => Wire.Read(socket, type, predicate);

sealed class TestServer(WebApplication app, string storage, bool ownsStorage) : IAsyncDisposable
{
    // As the game does, it names its versions with every request (issue #1764).
    public HttpClient Http { get; } = new()
    {
        BaseAddress = new Uri(app.Urls.Single()),
        Timeout = TimeSpan.FromSeconds(10),
        DefaultRequestHeaders = { { OnlineVersion.ProtocolHeader, Protocol.Version.ToString() }, { OnlineVersion.ContentHeader, Protocol.ContentVersion } }
    };
    public static async Task<TestServer> StartAsync(string? storage = null, string? refereeKey = null, IRoomStore? store = null, ServerVersions? versions = null, params string[] settings)
    {
        var owns = storage is null;
        storage ??= Path.Combine(Path.GetTempPath(), "l5r-server-tests-" + Guid.NewGuid().ToString("N"));
        var app = await ServerApplication.BuildAsync(["--urls", "http://127.0.0.1:0", "--L5R:StoragePath", storage,
            "--Logging:LogLevel:Default", Environment.GetEnvironmentVariable("L5R_TEST_LOG_LEVEL") ?? "Critical", "--Logging:LogLevel:L5R.Server.RoomManager", Environment.GetEnvironmentVariable("L5R_TEST_LOG_LEVEL") ?? "Warning",
            .. refereeKey is null ? Array.Empty<string>() : ["--L5R:RefereeKey", refereeKey], .. RoadTest.AlwaysUnload ? ["--L5R:UnloadIdleMinutes", "0.0000001"] : Array.Empty<string>(), .. settings], store, versions);
        await app.StartAsync();
        if (RoadTest.AlwaysUnload) RoadTest.KeepUnloading(app.Services.GetRequiredService<RoomManager>(), app.Lifetime.ApplicationStopping);
        return new TestServer(app, storage, owns);
    }
    public async Task<SeatReservation> CreateAsync(string scenario = "starter") => await ReservationAsync("/rooms?scenario=" + Uri.EscapeDataString(scenario));
    public async Task<SeatReservation> JoinAsync(string code) => await ReservationAsync($"/rooms/{code}/join");
    private async Task<SeatReservation> ReservationAsync(string path)
    {
        using var response = await Http.PostAsync(path, null);
        response.EnsureSuccessStatusCode();
        return await Wire.Body<SeatReservation>(response);
    }
    public RoomManager Manager => app.Services.GetRequiredService<RoomManager>();
    public Uri SocketUri(string code) => new UriBuilder(Http.BaseAddress!) { Scheme = "ws", Path = $"/rooms/{code}/play" }.Uri;
    public async Task<ClientWebSocket> ConnectAsync(SeatReservation reservation, bool hello = true)
    {
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", "Bearer " + reservation.SeatToken);
        await socket.ConnectAsync(SocketUri(reservation.RoomCode), CancellationToken.None);
        if (hello)
            await Wire.Send(socket, new ClientHello("hello", Protocol.Version, Protocol.ContentVersion));
        return socket;
    }
    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await app.StopAsync(timeout.Token);
        await app.DisposeAsync();
        if (ownsStorage && Directory.Exists(storage)) Directory.Delete(storage, recursive: true);
    }
}

sealed class DisposableSockets(params ClientWebSocket[] sockets) : IDisposable
{
    public ClientWebSocket this[int seat] => sockets[seat];
    public void Dispose() { foreach (var socket in sockets) socket.Dispose(); }
}
