using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using L5R.Core;
using L5R.Server;

/// <summary>Issue #1780: the server's savings (tables shared by both players, a forked trial move, unloaded idle matches) must not change anything a player is sent or a match becomes.
/// The short forms run with the server tests; <c>--road-test games|replays|churn|cost</c> runs the long ones.</summary>
internal static class RoadTest
{
    /// <summary>With L5R_ROAD_UNLOAD=1 every server the tests start unloads each match the moment nobody is connected to it, over and over, so the whole suite runs against reopened matches.</summary>
    public static bool AlwaysUnload { get; } = Environment.GetEnvironmentVariable("L5R_ROAD_UNLOAD") == "1";
    private static long unloads;

    public static void KeepUnloading(RoomManager manager, CancellationToken stopping) => _ = Task.Run(async () =>
    {
        try { while (!stopping.IsCancellationRequested) { Interlocked.Add(ref unloads, await manager.UnloadIdleAsync(stopping)); await Task.Delay(2, stopping); } }
        catch (OperationCanceledException) { }
    }, CancellationToken.None);

    public static void Quick()
    {
        var tally = new Tally();
        for (var number = 0; number < 2; number++) RandomGame(1780 + number, 45, tally);
        tally.Report("quick");
        Check(tally.Moves >= 60 && tally.Refused > 0 && tally.Reopened > 0, "The short road test did not play enough.");
    }

    public static async Task<int> Run(string[] args)
    {
        var at = Array.IndexOf(args, "--road-test"); int N(int i) => int.Parse(args[at + 1 + i]);
        var tally = new Tally(); var began = Stopwatch.StartNew();
        switch (args[at + 1])
        {
            case "games": for (var number = N(1); number < N(1) + N(2); number++) RandomGame(number, N(3), tally); break;
            case "replays":
                var files = Directory.GetFiles("replays/games", "*.l5r").Order(StringComparer.Ordinal).Where((_, i) => i % N(2) == N(1)).ToArray();
                foreach (var file in files) RecordedGame(file, tally);
                break;
            case "churn": await Churn(N(1), N(2), N(3), N(4)); break;
            case "cost": Cost(N(1)); break;
            case "memory": await Memory(N(1), N(2)); break;
            default: throw new ArgumentException("games <first> <count> <moves> | replays <part> <parts> | churn <matches> <moves> <seed> <restarts> | cost <matches> | memory <matches> <moves>");
        }
        if (tally.Moves > 0) tally.Report(string.Join(' ', args[(at + 1)..]));
        Console.WriteLine($"ROAD done in {began.Elapsed.TotalSeconds:0} s");
        return 0;
    }

    private sealed class Tally
    {
        public int Games, Moves, Refused, Faults, Reopened, Positions, Finished; public long Bytes;
        public readonly HashSet<string> Cards = []; public readonly IncrementalHash Sent = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        public void Report(string what) => Console.WriteLine($"ROAD {what}: {Games} games ({Finished} finished), {Moves} moves, {Refused} refused and {Faults} faulting commands, {Reopened} reopenings, {Positions} positions, {Bytes / 1_000_000.0:0.0} MB compared, {Cards.Count} cards in play, sent {Convert.ToHexString(Sent.GetCurrentHash())[..16]}");
    }

    /// <summary>The two players' connections and what each has been sent so far.</summary>
    private sealed class Ends
    {
        private readonly ClientConnection[] seats = [new(null!, 0) { EventDeltas = true }, new(null!, 1) { EventDeltas = true }];
        private readonly OnlineEncoder[] encoders = [new(OnlineWords.Count) { SameCatalogue = true }, new(OnlineWords.Count) { SameCatalogue = true }];
        public WireNode?[] Last { get; } = new WireNode?[2];
        public byte[] Send(PersistedRoom record, MatchEngine match, int seat) => encoders[seat].Encode(Last[seat] = RoomManager.CreateState(record, match, [true, true], seat, seats[seat]));
    }

    private static void SameTables(PersistedRoom record, MatchEngine match, Ends plain, Ends shared, bool secondFirst, Tally tally, string where)
    {
        // Reading the actions once notes a printed "will not straighten" on its card, which rewords that restriction (PrintedHoldsSeeded). It is noted first here, so both ways start alike.
        for (var seat = 0; seat < 2; seat++) match.QueryActions(seat);
        var before = Position(match);
        var expected = new[] { plain.Send(record, match, 0), plain.Send(record, match, 1) }; var got = new byte[2][];
        using (match.ShareTables()) foreach (var seat in secondFirst ? new[] { 1, 0 } : [0, 1]) got[seat] = shared.Send(record, match, seat);
        Check(Position(match) == before, $"{where}: building the tables changed the match: {Difference(before, Position(match))}");
        for (var seat = 0; seat < 2; seat++)
        {
            Check(expected[seat].AsSpan().SequenceEqual(got[seat]), $"{where}: seat {seat} is sent something else when the tables are shared.{Unlike(plain.Last[seat]!, shared.Last[seat]!)}");
            tally.Bytes += expected[seat].Length; tally.Sent.AppendData(expected[seat]);
        }
        tally.Positions++;
    }

    private static string Unlike(WireNode a, WireNode b)
    {
        static string Text(WireNode node) => JsonSerializer.Serialize(OnlineMapper.Read<StateMessage>(node, strict: true), Wire.Json);
        return WireNode.Same(a, b) ? " The values are the same; only their writing differs." : Difference(Text(a), Text(b));
    }

    private static (bool Accepted, string Text, MatchEngine Engine) Try(MatchEngine trial, GameCommand command)
    {
        try { var result = trial.Execute(command); return (result.Accepted, JsonSerializer.Serialize(result), trial); }
        catch (Exception e) when (e is not OutOfMemoryException) { return (false, "fault " + e.GetType().Name + e.Message, trial); }
    }

    /// <summary>One command on a copy and on a fork: the same answer, the same position, and the match itself untouched. Returns the fork when the command was accepted.</summary>
    private static MatchEngine? SameTrial(MatchEngine match, GameCommand command, string before, Tally tally, string where)
    {
        var copy = Try(match.Clone(), command); var fork = Try(match.Fork(), command);
        Check(copy.Text == fork.Text, $"{where}: a fork answers a command otherwise than a copy.");
        Check(Position(match) == before, $"{where}: a trial command changed the match ({command.Type} {command.AbilityId}, {(copy.Accepted ? "accepted" : "refused")}): {Difference(before, Position(match))}");
        Check(Position(copy.Engine) == Position(fork.Engine), $"{where}: a fork reaches another position than a copy.");
        if (copy.Text.StartsWith("fault ", StringComparison.Ordinal)) tally.Faults++; else if (!copy.Accepted) tally.Refused++;
        return fork.Accepted ? fork.Engine : null;
    }

    // The digest names only the lasting facts, so the whole position is compared: every field of the state, private to the engine and written out in full.
    private static readonly FieldInfo State = typeof(MatchEngine).GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static readonly JsonSerializerOptions Everything = new() { IncludeFields = true };
    private static string Position(MatchEngine match) => JsonSerializer.Serialize(State.GetValue(match), State.FieldType, Everything) + match.ExportReplay().Commands.Length;

    /// <summary>A match played again from its saved moves shows a returning player exactly what the kept one does.</summary>
    private static string Difference(string a, string b)
    {
        var at = 0; while (at < a.Length && at < b.Length && a[at] == b[at]) at++;
        string Near(string text) => text[Math.Max(0, at - 160)..Math.Min(text.Length, at + 120)];
        return $"\n  was {Near(a)}\n  now {Near(b)}";
    }

    private static MatchEngine Reopen(PersistedRoom record, MatchEngine match, Tally tally, string where)
    {
        var saved = OnlineCodec.Unpack<PersistedRoom>(OnlineCodec.Pack(record));
        var again = MatchEngine.Replay(saved.Replay, saved.MatchKey); Ends kept = new(), reopened = new();
        for (var seat = 0; seat < 2; seat++) Check(kept.Send(record, match, seat).AsSpan().SequenceEqual(reopened.Send(saved, again, seat)), $"{where}: seat {seat} sees something else after the match is reopened.");
        tally.Reopened++;
        return again;
    }

    /// <summary>Commands a broken or cheating game could send: another seat's, for another card, without its card, out of time.</summary>
    private static GameCommand Spoil(GameCommand command, string[] cards, Random random) => random.Next(5) switch
    {
        0 => command with { PlayerId = 1 - command.PlayerId },
        1 => command with { CardId = cards[random.Next(cards.Length)] },
        2 => command with { CardId = null },
        3 => command with { ExpectedVersion = command.ExpectedVersion + 1 },
        _ => command with { Type = new[] { "pass", "endDynasty", "attack", "activateAbility", "resolveChoice", "nonsense" }[random.Next(6)] }
    };

    private static readonly Lazy<SoakPool> Pool = new(() => new SoakPool());

    private static ActionOption[] Options(MatchEngine match, int seat) => [.. match.QueryActions(seat).Where(a => a.Enabled && a.Command is not null && a.Type != "concede")];

    private static void RandomGame(int number, int moves, Tally tally)
    {
        var random = new Random(number); var key = new byte[32]; random.NextBytes(key);
        Deck Deck(int seat) { var deck = Pool.Value.Build((ulong)number, seat, out var review); return review.Ready ? deck : CustomPractice.Preset(seat == 0 ? "Lion" : "Crane"); }
        var match = MatchEngine.CreateKeyedMatch(key, Deck(0), Deck(1));
        var record = new PersistedRoom(PersistedRoom.Format, "ABCDEFGH", default, [], match.ExportReplay(), [], key);
        Ends plain = new(), shared = new(); tally.Games++;
        SameTables(record, match, plain, shared, false, tally, $"game {number}, start");
        for (var move = 0; move < moves && match.WinnerId is null; move++)
        {
            var where = $"game {number}, move {move}"; var player = match.PendingChoicePlayerId ?? match.PriorityPlayerId;
            var options = Options(match, player); if (options.Length == 0) options = Options(match, player = 1 - player); if (options.Length == 0) break;
            var plays = options.Where(a => a.Type is not ("pass" or "endDynasty")).ToArray();
            var from = plays.Length > 0 && random.Next(4) > 0 ? plays : options;
            var command = from[random.Next(from.Length)].Command! with { PlayerId = player, ExpectedVersion = match.Version };
            var before = Position(match); var cards = match.GetView(player).Players.SelectMany(p => p.Hand.Concat(p.Army)).Select(c => c.Id).Append("card-0001").ToArray();
            for (var bad = 0; bad < 2; bad++) SameTrial(match, Spoil(command, cards, random), before, tally, where);
            if (SameTrial(match, command, before, tally, where) is not { } next) continue;
            match = next; tally.Moves++; record = record with { Replay = match.ExportReplay() };
            SameTables(record, match, plain, shared, random.Next(2) == 0, tally, where);
            if (move % 30 == 29) match = Reopen(record, match, tally, where); // and play goes on from the reopened match
        }
        foreach (var command in record.Replay.Commands) if (command.CardId is { } id) tally.Cards.Add(number + id);
        if (match.WinnerId is not null) tally.Finished++;
        Reopen(record, match, tally, $"game {number}, end");
    }

    private static void RecordedGame(string file, Tally tally)
    {
        var replay = ReplayFile.Load(file); var match = MatchEngine.Setup(replay); var name = Path.GetFileName(file);
        var record = new PersistedRoom(PersistedRoom.Format, "ABCDEFGH", default, [], replay, []);
        Ends plain = new(), shared = new(); tally.Games++; var move = 0;
        foreach (var command in replay.Commands)
        {
            var where = $"{name}, move {move}";
            match = SameTrial(match, command, Position(match), tally, where) ?? throw new InvalidOperationException($"{where}: a recorded move was refused.");
            tally.Moves++; record = record with { Replay = match.ExportReplay() };
            SameTables(record, match, plain, shared, move++ % 2 == 0, tally, where);
        }
        if (match.WinnerId is not null) tally.Finished++;
        Reopen(record, match, tally, name + ", end");
    }

    /// <summary>Real servers and connections: many matches at once, players who drop out and return, repeated and outdated commands, both players acting at once, idle matches unloaded all the time and
    /// the server restarted. A second engine plays the accepted moves by itself, and every table a player receives must be the one it gives.</summary>
    public static Task Churn(int matches, int moves, int seed) => Churn(matches, moves, seed, 1);

    private static async Task Churn(int matches, int moves, int seed, int restarts)
    {
        var storage = Path.Combine(Path.GetTempPath(), "l5r-road-" + Guid.NewGuid().ToString("N"));
        var start = unloads; var counts = new ConcurrentDictionary<string, int>(StringComparer.Ordinal); var players = new List<Player>();
        try
        {
            for (var round = 0; round <= restarts; round++)
            {
                await using var server = await TestServer.StartAsync(storage, settings: ["--L5R:UnloadIdleMinutes", "0.0000001", "--L5R:MaxConnectionsPerMinute", "1000000", "--L5R:MaxMessagesPerTenSeconds", "1000000", "--L5R:MaxMatchesInPlay", "100000"]);
                using var stop = new CancellationTokenSource();
                if (!AlwaysUnload) KeepUnloading(server.Manager, stop.Token);
                if (round == 0) for (var i = 0; i < matches; i++)
                {
                    var host = await server.Manager.CreateAsync(scenario: i % 3 == 0 ? "starter" : PublishedContent.Scenario);
                    var guest = await server.Manager.JoinAsync(host.RoomCode);
                    var record = (await new RoomStore(storage).LoadAsync(host.RoomCode))!;
                    players.Add(new(server, [host, guest], record, MatchEngine.Replay(record.Replay, record.MatchKey), new Random(seed + i), counts));
                }
                await Task.WhenAll(players.Select(p => Task.Run(() => p.Play(server, moves / (restarts + 1)))));
                foreach (var player in players) await player.Compare(storage);
                await stop.CancelAsync();
            }
        }
        finally { foreach (var player in players) player.Dispose(); if (Directory.Exists(storage)) Directory.Delete(storage, true); }
        Console.WriteLine($"ROAD churn: {matches} matches, {restarts} restarts, {unloads - start} unloadings; " + string.Join(", ", counts.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Value} {c.Key}")));
        Check(unloads > start && counts.GetValueOrDefault("moves") > 0, "The churn did not unload or play anything.");
    }

    private sealed class Player(TestServer first, SeatReservation[] seats, PersistedRoom record, MatchEngine mirror, Random random, ConcurrentDictionary<string, int> counts) : IDisposable
    {
        private TestServer server = first;
        private readonly ClientWebSocket?[] sockets = new ClientWebSocket?[2];
        private (int Seat, CommandEnvelope Envelope)? last;
        private void Count(string what) => counts.AddOrUpdate(what, 1, (_, n) => n + 1);
        public void Dispose() { foreach (var socket in sockets) socket?.Dispose(); }

        /// <summary>What this seat's table must be, by the engine that never left memory.</summary>
        private string Expected(int seat) => Table(JsonSerializer.SerializeToElement(OnlineMapper.Read<StateMessage>(RoomManager.CreateState(record, mirror, [true, true], seat, new ClientConnection(null!, seat)), strict: true), Wire.Json));
        private static string Table(JsonElement state) => state.GetProperty("view").GetRawText() + state.GetProperty("actions").GetRawText();

        private async Task See(int seat)
        {
            var state = await Wire.Read(sockets[seat]!, "state", s => s.GetProperty("sequence").GetInt64() >= mirror.Version);
            Check(state.GetProperty("sequence").GetInt64() == mirror.Version && Table(state) == Expected(seat), $"Room {record.RoomCode}, position {mirror.Version}: seat {seat} received another table than the match has.");
            Count("tables compared");
        }

        private async Task Connect(int seat)
        {
            var known = sockets[seat] is not null;
            sockets[seat] = await server.ConnectAsync(seats[seat]);
            await See(seat);
            Count(known ? "returns" : "connections");
        }

        private async Task Drop(int seat)
        {
            var socket = sockets[seat]!;
            if (random.Next(2) == 0) socket.Abort(); // a lost line
            else { using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)); await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", timeout.Token); }
            socket.Dispose(); sockets[seat] = null; Count("drops");
        }

        public async Task Play(TestServer present, int moves)
        {
            server = present;
            for (var seat = 0; seat < 2; seat++) { sockets[seat]?.Dispose(); sockets[seat] = null; await Connect(seat); }
            for (var move = 0; move < moves && mirror.WinnerId is null; move++)
            {
                switch (random.Next(12))
                {
                    case 0: var one = random.Next(2); await Drop(one); await Connect(one); break;
                    case 1: await Drop(0); await Drop(1); await Task.Delay(random.Next(40)); await Connect(0); await Connect(1); break; // the match is unloaded while nobody is here
                    case 2 when last is { } sent: // the same command once more
                        await Wire.Send(sockets[sent.Seat]!, sent.Envelope);
                        var repeated = await Wire.Read(sockets[sent.Seat]!, "commandResult");
                        Check(repeated.GetProperty("duplicate").GetBoolean(), "A repeated command was not recognized."); await See(sent.Seat); Count("repeats"); break;
                    case 3 when mirror.Version > 0:
                        await Wire.Send(sockets[0]!, new CommandEnvelope("command", Guid.NewGuid().ToString("N"), mirror.Version - 1, new WireGameCommand("pass")));
                        Check((await Wire.Read(sockets[0]!, "commandResult")).GetProperty("error").GetProperty("code").GetString() == "stale_version", "An outdated command was not refused."); await See(0); Count("outdated"); break;
                }
                var player = mirror.PendingChoicePlayerId ?? mirror.PriorityPlayerId;
                var options = Options(mirror, player); if (options.Length == 0) options = Options(mirror, player = 1 - player); if (options.Length == 0) return;
                var command = options[random.Next(options.Length)].Command!;
                var envelope = new CommandEnvelope("command", Guid.NewGuid().ToString("N"), mirror.Version, OnlineMapper.Read<WireGameCommand>(mirror.NamesOutside(OnlineMapper.Write(AvailableAction.FromCore(options.First(o => o.Command == command)).Command!)), strict: true));
                var both = random.Next(8) == 0; // the other player acts at the same moment
                await Task.WhenAll(Wire.Send(sockets[player]!, envelope), both ? Wire.Send(sockets[1 - player]!, new CommandEnvelope("command", Guid.NewGuid().ToString("N"), mirror.Version, new WireGameCommand("nonsense"))) : Task.CompletedTask);
                var reply = await Wire.Read(sockets[player]!, "commandResult");
                var bound = OnlineMapper.Read<GameCommand>(mirror.NamesInside(OnlineMapper.Write(envelope.Command.BindToSeat(player, envelope.ExpectedVersion))), strict: true);
                var result = mirror.Execute(bound);
                Check(reply.GetProperty("accepted").GetBoolean() == result.Accepted, $"The server and the match disagree about a move ({result.Error}).");
                if (both) { Check(!(await Wire.Read(sockets[1 - player]!, "commandResult")).GetProperty("accepted").GetBoolean(), "Nonsense was accepted."); Count("at once"); }
                if (!result.Accepted) { Count("refused"); continue; }
                last = (player, envelope); Count("moves");
                if (both) { await Drop(1 - player); await Connect(1 - player); await See(player); } // its replies may have crossed the move
                else { await See(0); await See(1); }
            }
            if (mirror.WinnerId is not null) Count("finished");
        }

        /// <summary>What was saved is the match that was played.</summary>
        public async Task Compare(string storage)
        {
            var saved = (await new RoomStore(storage).LoadAsync(record.RoomCode))!;
            Check(saved.Replay.FinalDigest == mirror.Digest() && saved.Replay.Commands.Length == mirror.ExportReplay().Commands.Length, $"Room {record.RoomCode} was saved as another match than was played.");
        }
    }

    /// <summary>The processor time and memory of a move's own work, as it was and as it is.</summary>
    private static void Cost(int matches)
    {
        double[] time = new double[2], memory = new double[2]; var moves = 0;
        for (var number = -1; number < matches; number++)
        {
            var random = new Random(1718 + number); var key = new byte[32]; random.NextBytes(key);
            var match = MatchEngine.CreateKeyedMatch(key, CustomPractice.Preset("Lion"), CustomPractice.Preset("Crane"));
            var record = new PersistedRoom(PersistedRoom.Format, "ABCDEFGH", default, [], match.ExportReplay(), [], key); Ends[] ends = [new(), new()];
            for (var move = 0; move < 260 && match.WinnerId is null; move++)
            {
                var player = match.PendingChoicePlayerId ?? match.PriorityPlayerId; var options = Options(match, player); if (options.Length == 0) options = Options(match, player = 1 - player); if (options.Length == 0) break;
                var plays = options.Where(a => a.Type is not ("pass" or "endDynasty")).ToArray(); var from = plays.Length > 0 && random.Next(4) > 0 ? plays : options;
                var command = from[random.Next(from.Length)].Command! with { PlayerId = player, ExpectedVersion = match.Version }; MatchEngine? next = null;
                foreach (var way in move % 2 == 0 ? new[] { 0, 1 } : [1, 0])
                {
                    var allocated = GC.GetAllocatedBytesForCurrentThread(); var began = Stopwatch.GetTimestamp();
                    var trial = way == 0 ? match.Clone() : match.Fork();
                    if (!trial.Execute(command).Accepted) break;
                    var after = record with { Replay = trial.ExportReplay() };
                    using (way == 0 ? null : trial.ShareTables()) for (var seat = 0; seat < 2; seat++) ends[way].Send(after, trial, seat);
                    if (number >= 0) { time[way] += Stopwatch.GetElapsedTime(began).TotalMilliseconds; memory[way] += GC.GetAllocatedBytesForCurrentThread() - allocated; }
                    next = trial;
                }
                if (next is null) continue;
                match = next; record = record with { Replay = match.ExportReplay() }; if (number >= 0) moves++;
            }
        }
        Console.WriteLine($"ROAD cost over {moves} moves: before {time[0] / moves:0.00} ms and {memory[0] / moves / 1024:0} KB a move, now {time[1] / moves:0.00} ms and {memory[1] / moves / 1024:0} KB ({100 - 100 * time[1] / time[0]:0}% less time, {100 - 100 * memory[1] / memory[0]:0}% less memory)");
    }

    /// <summary>What waiting matches hold on a server, ready and unloaded, and how long a returning player waits for one.</summary>
    private static async Task Memory(int matches, int moves)
    {
        var storage = Path.Combine(Path.GetTempPath(), "l5r-road-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RoomStore(storage); var seats = new List<SeatReservation>(); var played = 0;
            for (var number = 0; number < matches; number++)
            {
                var random = new Random(number); var key = new byte[32]; random.NextBytes(key); var match = MatchEngine.CreateKeyedMatch(PublishedContent.Scenario, key);
                for (var move = 0; move < moves && match.WinnerId is null; move++)
                {
                    var player = match.PendingChoicePlayerId ?? match.PriorityPlayerId; var options = Options(match, player); if (options.Length == 0) options = Options(match, 1 - player); if (options.Length == 0) break;
                    match.Execute(options[random.Next(options.Length)].Command!);
                }
                var code = "MEMAAA" + (char)('A' + number / 8) + (char)('A' + number % 8); var token = "token" + number; played += match.ExportReplay().Commands.Length;
                await store.SaveAsync(new PersistedRoom(PersistedRoom.Format, code, DateTimeOffset.UtcNow, [new SeatCredential(0, Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token))))], match.ExportReplay(), [], key));
                seats.Add(new(code, 0, token));
            }
            var before = GC.GetTotalMemory(true);
            await using var server = await TestServer.StartAsync(storage, settings: ["--L5R:UnloadIdleMinutes", "0.005", "--L5R:MaxConnectionsPerMinute", "100000"]);
            using (var warm = await server.ConnectAsync(seats[0])) await Wire.Read(warm, "state");
            foreach (var seat in seats.Skip(1)) { using var socket = await server.ConnectAsync(seat); await Wire.Read(socket, "state"); }
            await Task.Delay(200); var ready = GC.GetTotalMemory(true); await Task.Delay(400); var unloaded = await server.Manager.UnloadIdleAsync(); var idle = GC.GetTotalMemory(true);
            var began = Stopwatch.StartNew(); foreach (var seat in seats) { using var socket = await server.ConnectAsync(seat); await Wire.Read(socket, "state"); }
            Console.WriteLine($"ROAD memory: {matches} matches of {played / matches} moves hold {(ready - before) / 1024 / matches} KB each while ready and {(idle - before) / 1024 / matches} KB unloaded ({unloaded} unloaded); a returning player waits {began.ElapsedMilliseconds / matches} ms");
        }
        finally { if (Directory.Exists(storage)) Directory.Delete(storage, true); }
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
