using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using L5R.Core;
using L5R.Server;

/// <summary>Issue #1786: a kept set of saved games (replays/cards) that together use every ability random play can reach, of every playable card. <c>--card-games check</c> plays them in the rules engine,
/// <c>check --server</c> through a real server and its connections too, and <c>build SECONDS</c> plays new games for whatever is missing or no longer works. Run it from the repository root.
/// A recorded result is what the engine did when it was recorded. It is not proof that the card is right.</summary>
internal static class CardGames
{
    private const string Folder = "replays/cards", Listing = Folder + "/coverage.json";
    private const int LogLines = 8, ChangeLines = 10, LogCommands = 8, LongestGame = 400;
    private static readonly FieldInfo StateField = typeof(MatchEngine).GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly int Workers = Math.Clamp(Environment.ProcessorCount * 3 / 4, 2, 12);

    /// <summary>One thing the set must show: a card's ability used, or, with no ability, a card without one in play.</summary>
    private sealed record Need(string Card, string Ability);
    /// <summary>Where the set shows it: the game, the number of the move (from 1), what the match log said until everything the move opened was decided, and what was then different on the table.</summary>
    private sealed record Shown(string Card, string Name, string Ability, string? Game, int Move, string[] Log, string[] Changed);
    private sealed record Candidate(string? File, ReplayRecord Replay, Dictionary<Need, int> Shows);

    private static MatchState State(MatchEngine match) => (MatchState)StateField.GetValue(match)!;
    private static string Name(string card) => CardCatalog.Cards[card].Name;

    /// <summary>Every playable card with each of its abilities, or with none when it has no ability.</summary>
    private static readonly Lazy<HashSet<Need>> Needs = new(() => [.. CardCatalog.PlayableFromDecks.SelectMany(c => c.Abilities is { Length: > 0 } own ? own.Select(a => new Need(c.Id, a)) : [new Need(c.Id, "")])]);

    public static async Task<int> Run(string[] args)
    {
        var at = Array.IndexOf(args, "--card-games"); var rest = args[(at + 1)..];
        string? Value(string name) { var i = Array.IndexOf(rest, name); return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : null; }
        switch (rest.FirstOrDefault())
        {
            case "build": return Build(double.Parse(rest[1]), Value("--output"));
            case "check": return await Check(rest.Contains("--server"), Value("--part"), Value("--game"), Value("--output"));
            default: Console.Error.WriteLine("--card-games build SECONDS [--output DIR] | check [--server] [--part I/N | --game NAME.l5r] [--output DIR]"); return 2;
        }
    }

    // ---- what a move shows ----

    /// <summary>Follows a match move by move and reports what each accepted move is the first to show.</summary>
    private sealed class Watcher
    {
        private readonly HashSet<Need> seen = [];
        private long duel = -1; private int events;

        public List<Need> After(MatchState before, MatchEngine match, GameCommand command)
        {
            var now = State(match); var found = new List<Need>();
            void Note(string card, string ability) { var need = new Need(card, ability); if (Needs.Value.Contains(need) && seen.Add(need)) found.Add(need); }
            string Definition(string id) => (now.Cards.TryGetValue(id, out var card) ? card : before.Cards[id]).DefinitionId;
            if (command.CardId is { } played && before.Cards.TryGetValue(played, out var source)) { Note(source.DefinitionId, command.AbilityId ?? ""); Note(source.DefinitionId, ""); }
            // A Gold source is used inside a payment: the card is named among what pays. One that also produces Gold as printed shows the ability only when it pays although bowed.
            foreach (var id in command.SourceIds ?? [])
                if (before.Cards.TryGetValue(id, out var payer) && (CardCatalog.Get(payer.DefinitionId).GoldProduction == 0 || payer.Bowed))
                    foreach (var ability in Gold(payer.DefinitionId)) Note(payer.DefinitionId, ability);
            // "Coin Pouch", "Profits" and their like pay beside a card or from the hand: a source of their own, which the engine names with its ability.
            foreach (var id in command.SourceIds ?? [])
                if (id.Split('#') is [var owner, var kind] && before.Cards.TryGetValue(owner, out var beside) && PaidWith(beside.DefinitionId, kind) is { } used) Note(beside.DefinitionId, used);
            // The kinds of ability no player announces: the Focus Effects of a duel that was fought, the traits that apply before a battle resolves, and the traits the engine applies by itself.
            if (now.LastDuel?.Result is { Kind: "Resolved" } result && result.ResolutionVersion != duel)
            {
                duel = result.ResolutionVersion;
                foreach (var id in result.EffectOrder) foreach (var ability in Timed(Definition(id), "FocusEffect")) Note(Definition(id), ability);
            }
            foreach (var entry in now.Events.Skip(events))
                if (entry is { Type: "beforeBattleEffect" or "traitApplied", CardId: { } id } && now.Cards.ContainsKey(id))
                    foreach (var ability in entry.Type == "traitApplied" ? Applied(Definition(id)) : Timed(Definition(id), "BeforeResolution")) Note(Definition(id), ability);
            events = now.Events.Count;
            foreach (var card in now.Cards.Values)
                if (card.Zone is Zone.Stronghold or Zone.Home or Zone.Battlefield or Zone.Attached or Zone.EventInPlay or Zone.Region or Zone.Celestial) Note(card.DefinitionId, "");
            return found;
        }

        private static IEnumerable<string> Applied(string card) => (CardCatalog.Get(card).Abilities ?? []).Where(MandatoryTraits.Is);
        private static IEnumerable<string> Gold(string card) => (CardCatalog.Get(card).Abilities ?? []).Where(a => AbilityCatalog.All.TryGetValue(a, out var ability) && (ability.PaymentProduction is not null || ability.PaymentDiscardsFocus));
        /// <summary>The payment ability a source's name stands for: the only one of its card, or the one with the most of the source's name in its own.</summary>
        private static string? PaidWith(string card, string kind) => (CardCatalog.Get(card).Abilities ?? []).Where(a => AbilityCatalog.All.TryGetValue(a, out var ability) && ability.Trigger == "paying-gold-cost")
            .OrderByDescending(a => kind.Split(':')[0].Split('-').Count(word => a.Split('-').Contains(word))).FirstOrDefault();
        private static IEnumerable<string> Timed(string card, string timing) => (CardCatalog.Get(card).Abilities ?? []).Where(a => AbilityCatalog.All.TryGetValue(a, out var ability) && ability.Timing == timing);
    }

    private static bool Settled(MatchState state) => state is { PendingChoice: null, PendingAttack: null, PendingDuel: null };

    // ---- playing a saved game ----

    private sealed record Played(string? Problem, Dictionary<Need, int> Shows, Dictionary<int, (string[] Log, string[] Changed)> Logs, int Good, MatchEngine? End);

    /// <summary>Plays a saved game in the rules engine. <paramref name="wanted"/> are the moves whose log is needed.</summary>
    private static Played Play(ReplayRecord replay, IReadOnlySet<int> wanted)
    {
        var shows = new Dictionary<Need, int>(); var logs = new Dictionary<int, (string[] Log, string[] Changed)>(); var open = new List<(int Move, MatchState From)>(); MatchEngine match;
        try { match = MatchEngine.Setup(replay); } catch (ArgumentException e) { return new($"cannot be set up: {e.Message}", shows, logs, 0, null); }
        var watch = new Watcher();
        void Close(bool all)
        {
            var state = State(match);
            foreach (var one in open.ToArray())
                if (all || Settled(state) || match.ExportReplay().Commands.Length - one.Move >= LogCommands - 1)
                { logs[one.Move] = ([.. state.Events.Skip(one.From.Events.Count).Take(LogLines).Select(e => e.Message)], Changes(one.From, state)); open.Remove(one); }
        }
        for (var i = 0; i < replay.Commands.Length; i++)
        {
            var command = replay.Commands[i]; var before = State(match); CommandResult result;
            try { result = match.Execute(command); }
            catch (Exception e) when (e is not OutOfMemoryException) { return new($"move {i + 1} ({Say(command, before)}) made the engine fail: {e.GetType().Name}: {e.Message}", shows, logs, i, null); }
            if (!result.Accepted) { Close(true); return new($"move {i + 1} ({Say(command, before)}) is refused: {result.Error?.TrimEnd('.')}", shows, logs, i, null); }
            foreach (var need in watch.After(before, match, command)) shows[need] = i + 1;
            if (wanted.Contains(i + 1)) open.Add((i + 1, before));
            if (open.Count > 0) Close(false);
        }
        Close(true);
        var problem = replay.FinalDigest is { } digest && digest != match.Digest() ? "every move is accepted, but the game ends differently than recorded" : null;
        return new(problem, shows, logs, replay.Commands.Length, match);
    }

    private static string Result(string[] log, string[] changed) => string.Join(" | ", log) + " => " + string.Join(" | ", changed);

    /// <summary>What is different on the table, in words: Honor and hands, and for each card its place, control, bowing, dishonor, bonuses and keywords. Written from the position, not from the
    /// log, because a card's log line often repeats its text and not what happened.</summary>
    private static string[] Changes(MatchState was, MatchState now)
    {
        var lines = new List<string>();
        foreach (var (a, b) in was.Players.Zip(now.Players))
        {
            if (a.Honor != b.Honor) lines.Add($"{b.Name}: Honor {b.Honor - a.Honor:+0;-0}");
            if (a.Hand.Count != b.Hand.Count) lines.Add($"{b.Name}: cards in hand {b.Hand.Count - a.Hand.Count:+0;-0}");
            foreach (var (p, q) in a.Provinces.Zip(b.Provinces))
            {
                if (p.Destroyed != q.Destroyed) lines.Add($"{b.Name}: province {q.Index + 1} destroyed");
                if (p.Strength != q.Strength) lines.Add($"{b.Name}: province {q.Index + 1} Strength {q.Strength - p.Strength:+0;-0}");
            }
        }
        string Host(MatchState state, CardInstance card) => card.AttachedTo is { } id && state.Cards.TryGetValue(id, out var host) ? $" to {Name(host.DefinitionId)}" : card.Zone == Zone.Battlefield ? $" {card.ProvinceIndex + 1}" : "";
        foreach (var (id, card) in now.Cards.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            var name = Name(card.DefinitionId); if (!was.Cards.TryGetValue(id, out var old)) { lines.Add($"{name}: created, {card.Zone}{Host(now, card)}"); continue; }
            var said = new List<string>();
            var from = $"{old.Zone}{Host(was, old)}"; var to = $"{card.Zone}{Host(now, card)}"; if (from != to) said.Add($"{from} to {to}");
            if (old.OwnerId != card.OwnerId) said.Add($"now {now.Players[card.OwnerId].Name}'s");
            if (old.Bowed != card.Bowed) said.Add(card.Bowed ? "bowed" : "straightened");
            if (old.Dishonorable != card.Dishonorable) said.Add(card.Dishonorable ? "dishonored" : "rehonored");
            if (old.FaceUp != card.FaceUp && old.Zone == card.Zone) said.Add(card.FaceUp ? "turned face up" : "turned face down");
            foreach (var stat in old.Modifiers.Concat(card.Modifiers).Select(m => m.Stat).Distinct().Order(StringComparer.Ordinal))
                if (card.Modifiers.Where(m => m.Stat == stat).Sum(m => m.Amount) - old.Modifiers.Where(m => m.Stat == stat).Sum(m => m.Amount) is not 0 and var by) said.Add($"{stat} {by:+0;-0}");
            foreach (var word in card.GrantedKeywords.Select(k => k.Keyword).Except(old.GrantedKeywords.Select(k => k.Keyword))) said.Add($"gains {word}");
            foreach (var word in card.GrantedAbilities.Select(k => k.AbilityId).Except(old.GrantedAbilities.Select(k => k.AbilityId))) said.Add($"gains {word}");
            if (said.Count > 0) lines.Add($"{name}: {string.Join(", ", said)}");
        }
        return lines.Count <= ChangeLines ? [.. lines] : [.. lines.Take(ChangeLines), $"and {lines.Count - ChangeLines} more"];
    }

    private static string Say(GameCommand command, MatchState state) =>
        command.Type + (command.CardId is { } id && state.Cards.TryGetValue(id, out var card) ? $", {Name(card.DefinitionId)}" : "") + (command.AbilityId is { } ability ? $", {ability}" : "");

    private static ReplayRecord Cut(ReplayRecord replay, int moves)
    {
        var match = MatchEngine.Setup(replay);
        foreach (var command in replay.Commands.Take(moves)) if (!match.Execute(command).Accepted) throw new InvalidOperationException("A game does not play the same twice.");
        return match.ExportReplay();
    }

    // ---- the files ----

    private static Shown[] Listed() => File.Exists(Listing) ? JsonSerializer.Deserialize<Shown[]>(File.ReadAllText(Listing), Json)! : [];
    /// <summary>One line for each ability, so that what a rules fix changes reads as a short difference.</summary>
    private static void Save(IEnumerable<Shown> shown) => File.WriteAllText(Listing, "[\n" + string.Join(",\n", shown.OrderBy(s => s.Name, StringComparer.Ordinal).ThenBy(s => s.Card, StringComparer.Ordinal).ThenBy(s => s.Ability, StringComparer.Ordinal).Select(s => JsonSerializer.Serialize(s, Json))) + "\n]\n");
    private static string[] Files() => Directory.Exists(Folder + "/games") ? [.. Directory.GetFiles(Folder + "/games", "*" + ReplayFile.Extension).Order(StringComparer.Ordinal)] : [];
    private static ParallelOptions Side => new() { MaxDegreeOfParallelism = Workers };

    private static string Missing(IReadOnlyCollection<Shown> shown)
    {
        var text = new StringBuilder(); var lacking = shown.Where(s => s.Game is null).ToArray(); var abilities = shown.Count(s => s.Ability != "");
        text.AppendLine($"{abilities - lacking.Count(s => s.Ability != "")} of {abilities} abilities and {shown.Count(s => s.Ability == "") - lacking.Count(s => s.Ability == "")} of {shown.Count(s => s.Ability == "")} cards without one are played.");
        foreach (var s in lacking) text.AppendLine($"- not yet played: {s.Name}{(s.Ability == "" ? "" : $", {s.Ability} ({(AbilityCatalog.All.TryGetValue(s.Ability, out var a) ? a.Timing : "?")})")}");
        return text.ToString();
    }

    private static void Write(string? folder, string file, string text) { if (folder is null) return; Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, file), text); }

    // ---- check ----

    private static async Task<int> Check(bool server, string? part, string? game, string? output)
    {
        var clock = Stopwatch.StartNew(); var shown = Listed(); var findings = new ConcurrentBag<string>(); var games = new ConcurrentDictionary<string, ReplayRecord>(); long moves = 0;
        var byGame = shown.Where(s => s.Game is not null).ToLookup(s => s.Game!);
        if (shown.Length == 0) findings.Add($"{Listing} is missing or empty.");
        var share = part?.Split('/').Select(int.Parse).ToArray() ?? [1, 1]; var files = Files().Where((f, i) => game is null ? i % share[1] == share[0] - 1 : Path.GetFileName(f) == game).ToArray();
        Parallel.ForEach(files, Side, path =>
        {
            var name = Path.GetFileName(path); ReplayRecord replay;
            try { replay = ReplayFile.Load(path); } catch (Exception e) when (e is InvalidDataException or IOException) { findings.Add($"{name}: cannot be read: {e.Message}"); return; }
            if (!byGame.Contains(name)) findings.Add($"{name}: no ability is listed for it in {Listing}.");
            var played = Play(replay, byGame[name].Select(s => s.Move).ToHashSet()); Interlocked.Add(ref moves, played.Good);
            if (played.Problem is { } problem) findings.Add($"{name}: {problem}."); else games[name] = replay;
            foreach (var s in byGame[name])
                if (s.Move > played.Good) continue; // the refused move is the finding
                else if (played.Shows.GetValueOrDefault(new(s.Card, s.Ability)) != s.Move) findings.Add($"{name}, move {s.Move}: {s.Name}{(s.Ability == "" ? " is no longer in play" : $" no longer uses {s.Ability}")}.");
                else if (played.Logs[s.Move] is var now && !(now.Log.SequenceEqual(s.Log) && now.Changed.SequenceEqual(s.Changed))) findings.Add($"{name}, move {s.Move}: {s.Name}{(s.Ability == "" ? "" : $", {s.Ability}")}: the result changed.\n    was: {Result(s.Log, s.Changed)}\n    now: {Result(now.Log, now.Changed)}");
        });
        foreach (var lost in byGame.Select(g => g.Key).Except(Files().Select(f => Path.GetFileName(f)!))) findings.Add($"{lost}: listed, but there is no such file.");
        foreach (var added in Needs.Value.Except(shown.Select(s => new Need(s.Card, s.Ability)))) findings.Add($"{Name(added.Card)}{(added.Ability == "" ? "" : $", {added.Ability}")}: a new card or ability that is not listed yet; run the builder.");
        foreach (var gone in shown.Where(s => !Needs.Value.Contains(new(s.Card, s.Ability)))) findings.Add($"{gone.Name}, {gone.Ability}: listed, but the card or ability is no longer in the game; run the builder.");
        var report = new StringBuilder($"Rules engine: {files.Length} games, {moves:N0} moves in {clock.Elapsed.TotalSeconds:0} s.\n");
        if (server)
        {
            clock.Restart(); var tables = await Serve(games, findings);
            report.Append($"Server: {games.Count} games, {tables:N0} tables compared in {clock.Elapsed.TotalSeconds:0} s.\n");
        }
        report.Append(Missing(shown));
        report.Insert(0, findings.IsEmpty ? "Every kept game plays as recorded.\n" : $"{findings.Count} finding(s):\n{string.Join('\n', findings.Order(StringComparer.Ordinal).Select(f => "- " + f))}\n\n");
        Console.WriteLine(report); Write(output, "summary.md", report.ToString());
        return findings.IsEmpty ? 0 : 1;
    }

    /// <summary>The same games, each move sent by its player over a real connection. After every move both players must be sent exactly the table and the choices the engine gives.</summary>
    private static async Task<long> Serve(IReadOnlyDictionary<string, ReplayRecord> games, ConcurrentBag<string> findings)
    {
        long tables = 0; const int perServer = 60; string[] tokens = ["first-player", "second-player"];
        string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        foreach (var batch in games.OrderBy(g => g.Key, StringComparer.Ordinal).Chunk(perServer))
        {
            var store = new KeptInMemory(); var rooms = new List<(string Name, ReplayRecord Replay, PersistedRoom Room)>();
            foreach (var (name, replay) in batch)
            {
                var code = Code(rooms.Count);
                var room = new PersistedRoom(PersistedRoom.Format, code, DateTimeOffset.UtcNow, [new(0, Hash(tokens[0] + code)), new(1, Hash(tokens[1] + code))], replay with { Commands = [], FinalDigest = null }, []);
                await store.SaveAsync(room); rooms.Add((name, replay, room));
            }
            await using var server = await TestServer.StartAsync(store: store, settings: ["--L5R:MaxConnectionsPerMinute", "1000000", "--L5R:MaxMessagesPerTenSeconds", "1000000", "--L5R:MaxMatchesInPlay", "100000", "--L5R:MaxSavesPerDay", "100000000", "--L5R:MaxBytesPerDay", "100000000000000"]);
            await Parallel.ForEachAsync(rooms, Side, async (one, _) =>
            {
                var move = 0;
                try
                {
                    var mirror = MatchEngine.Setup(one.Room.Replay); var sockets = new ClientWebSocket[2];
                    for (var seat = 0; seat < 2; seat++) { sockets[seat] = await server.ConnectAsync(new(one.Room.RoomCode, seat, tokens[seat] + one.Room.RoomCode)); await See(seat); }
                    using var closing = new DisposableSockets(sockets);
                    foreach (var command in one.Replay.Commands)
                    {
                        move++;
                        await Wire.Send(sockets[command.PlayerId], new CommandEnvelope("command", Guid.NewGuid().ToString("N"), mirror.Version, WireGameCommand.FromCore(command)));
                        var reply = await Next(sockets[command.PlayerId], "commandResult");
                        if (OnlineMapper.Read<CommandReply>(reply, strict: true) is { Accepted: false } no) throw new InvalidOperationException($"the server refused it: {no.Error}");
                        if (!mirror.Execute(command).Accepted) throw new InvalidOperationException("the engine refused it");
                        await See(0); await See(1);
                    }
                    if (one.Replay.FinalDigest is { } digest && (await store.LoadAsync(one.Room.RoomCode))!.Replay.FinalDigest != digest) throw new InvalidOperationException("the server saved another match than was played");

                    async Task See(int seat)
                    {
                        WireNode state;
                        do state = await Next(sockets[seat], "state"); while ((state["sequence"] as WireNumber)!.Value < mirror.Version);
                        var expected = RoomManager.CreateState(one.Room, mirror, [true, true], seat, new ClientConnection(null!, seat));
                        foreach (var part in new[] { "view", "actions" })
                            if (state[part] is not { } sent || !Alike(sent, expected[part])) throw new InvalidOperationException($"player {seat + 1} was sent other {(part == "view" ? "cards or facts" : "choices")} than the engine gives:{Unlike(state[part], expected[part], part)}");
                        Interlocked.Increment(ref tables);
                    }
                }
                catch (Exception e) when (e is not OutOfMemoryException) { findings.Add($"{one.Name}, server, move {move}: {e.Message}"); }
            });
        }
        return tables;
    }

    /// <summary>The same table.</summary>
    private static bool Alike(WireNode? a, WireNode? b)
    {
        if (WireNode.Same(a, b)) return true;
        return (a, b) switch
        {
            (WireObject x, WireObject y) => x.Names.AsSpan().SequenceEqual(y.Names) && Enumerable.Range(0, x.Names.Length).All(i => Alike(x.Values[i], y.Values[i])),
            (WireList x, WireList y) => x.Items.Length == y.Items.Length && x.Items.Zip(y.Items).All(v => Alike(v.First, v.Second)),
            _ => false,
        };
    }

    /// <summary>The first place where two tables differ, with both values.</summary>
    private static string Unlike(WireNode? got, WireNode? expected, string where)
    {
        if (got is WireObject a && expected is WireObject b && a.Names.AsSpan().SequenceEqual(b.Names)) { for (var i = 0; i < a.Names.Length; i++) if (!Alike(a.Values[i], b.Values[i])) return Unlike(a.Values[i], b.Values[i], $"{where}.{a.Names[i]}"); }
        else if (got is WireList x && expected is WireList y && x.Items.Length == y.Items.Length) { for (var i = 0; i < x.Items.Length; i++) if (!Alike(x.Items[i], y.Items[i])) return Unlike(x.Items[i], y.Items[i], $"{where}[{i}]"); }
        static string Say(WireNode? node) => node switch { WireText t => $"\"{t.Text}\"", WireNumber n => $"{n.Value}", WireList l => $"a list of {l.Items.Length}", WireObject o => $"{{{string.Join(", ", o.Names)}}}", null => "nothing", _ => node.GetType().Name };
        return $" {where} was {Say(got)}, expected {Say(expected)}";
    }

    private static async Task<WireNode> Next(ClientWebSocket socket, string type)
    {
        while (true)
        {
            var node = await Wire.NextNode(socket) ?? throw new InvalidOperationException($"the server closed instead of sending '{type}'");
            if (((WireText)node["type"]!).Text == type) return node;
        }
    }

    /// <summary>Saves are written out and read back in full, as files are, but not to the disk, which would take most of the time. RoomStore's own tests and the road test use files.</summary>
    private sealed class KeptInMemory : IRoomStore
    {
        private readonly ConcurrentDictionary<string, (byte[] Saved, DateTimeOffset At)> rooms = new();
        public bool Shared => false;
        public Task<PersistedRoom[]> LoadAllAsync(CancellationToken cancellationToken = default, Action<string, Exception>? unreadable = null) => Task.FromResult(rooms.Values.Select(r => OnlineCodec.Unpack<PersistedRoom>(r.Saved)).ToArray());
        public Task<PersistedRoom?> LoadAsync(string code, CancellationToken cancellationToken = default) => Task.FromResult(rooms.TryGetValue(code, out var room) ? OnlineCodec.Unpack<PersistedRoom>(room.Saved) : null);
        public Task SaveAsync(PersistedRoom room, CancellationToken cancellationToken = default) { rooms[room.RoomCode] = (OnlineCodec.Pack(room), DateTimeOffset.UtcNow); return Task.CompletedTask; }
        public Task DeleteAsync(string code) { rooms.TryRemove(code, out _); return Task.CompletedTask; }
        public Task SetAsideAsync(string code) => DeleteAsync(code);
        public DateTimeOffset? LastWritten(string code) => rooms.TryGetValue(code, out var room) ? room.At : null;
    }

    private static string Code(int number)
    {
        const string letters = "ABCDEFGH"; var code = new char[8];
        for (var i = 7; i >= 0; i--) { code[i] = letters[number % 8]; number /= 8; }
        return new(code);
    }

    // ---- build ----

    private static readonly Lazy<SoakPool> Pool = new(() => new SoakPool());

    /// <summary>Keeps every saved game that still plays as recorded, keeps the good start of one that does not, and plays new games for what is then missing.</summary>
    private static int Build(double seconds, string? output)
    {
        var clock = Stopwatch.StartNew(); var listed = Listed(); var kept = new ConcurrentBag<Candidate>(); var broken = new ConcurrentBag<string>();
        Parallel.ForEach(Files(), Side, path =>
        {
            var name = Path.GetFileName(path); var replay = ReplayFile.Load(path); var played = Play(replay, new HashSet<int>());
            if (played.Problem is null) { kept.Add(new(name, replay, played.Shows)); return; }
            broken.Add($"{name}: {played.Problem}");
            if (played.Good > 0) kept.Add(new(name, Cut(replay, played.Good), played.Shows));
        });
        // An ability that was used and did nothing (a straight card straightened) is looked for again; its game stays until a better one is found.
        var idle = listed.Where(s => s.Game is not null && s.Ability != "" && DidNothing(s.Name, s.Log, s.Changed)).Select(s => new Need(s.Card, s.Ability)).ToHashSet();
        var open = new ConcurrentDictionary<Need, int>(Needs.Value.Where(n => idle.Contains(n) || !kept.Any(k => k.Shows.ContainsKey(n))).Select(n => KeyValuePair.Create(n, 0)));
        Console.WriteLine($"{kept.Count} games kept, {broken.Count} of them cut short, {open.Count} abilities and cards to find, {idle.Count} of them used before without doing anything.");
        var faults = new ConcurrentDictionary<string, int>(); var refusals = new ConcurrentDictionary<string, int>(); var made = new ConcurrentBag<Candidate>(); var examples = new ConcurrentDictionary<string, ReplayRecord>(); var until = clock.Elapsed.TotalSeconds + seconds;
        var first = Random.Shared.Next(1, int.MaxValue / 2); var number = first; var said = clock.Elapsed.TotalSeconds; var gate = new Lock(); var games = 0;
        Parallel.For(0, Workers, Side, _ =>
        {
            while (clock.Elapsed.TotalSeconds < until && !open.IsEmpty)
            {
                if (NewGame(Interlocked.Increment(ref number), open, idle, refusals, faults, examples) is { } game) made.Add(game);
                Interlocked.Increment(ref games);
                lock (gate) if (clock.Elapsed.TotalSeconds > said + 30) { said = clock.Elapsed.TotalSeconds; Console.WriteLine($"{said:0} s: {games} games, {open.Count} left"); }
            }
        });
        var better = made.SelectMany(m => m.Shows.Keys).Where(idle.Contains).ToHashSet();
        // What the list says of an ability stays while that game still shows it: another game may use the same ability without doing anything.
        var home = listed.Where(s => s.Game is not null && kept.Any(k => k.File == s.Game && k.Shows.GetValueOrDefault(new(s.Card, s.Ability)) == s.Move)).ToDictionary(s => new Need(s.Card, s.Ability), s => s.Game!);
        var set = Choose([.. kept.Select(k => k with { Shows = k.Shows.Where(s => !better.Contains(s.Key) && home.GetValueOrDefault(s.Key, k.File!) == k.File).ToDictionary() })], [.. made]);
        Directory.CreateDirectory(Folder + "/games"); var taken = set.Where(c => c.File is not null).Select(c => c.File!).ToHashSet(); var last = Files().Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..])).DefaultIfEmpty(0).Max();
        var shown = new ConcurrentDictionary<Need, Shown>(); var named = set.Select(c => c.File is null ? c with { File = $"card-{++last:0000}{ReplayFile.Extension}" } : c).ToArray();
        foreach (var path in Files()) if (!taken.Contains(Path.GetFileName(path))) File.Delete(path); // nothing needs it any more
        Parallel.ForEach(named, Side, one =>
        {
            var played = Play(one.Replay, one.Shows.Values.ToHashSet());
            if (played.Problem is { } problem) throw new InvalidOperationException($"{one.File}: {problem}");
            var path = Path.Combine(Folder, "games", one.File!); var bytes = ReplayFile.Write(one.Replay);
            if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) File.WriteAllBytes(path, bytes);
            foreach (var (need, move) in one.Shows) shown[need] = new(need.Card, Name(need.Card), need.Ability, one.File, move, played.Logs[move].Log, played.Logs[move].Changed);
        });
        var now = Needs.Value.Select(n => shown.GetValueOrDefault(n) ?? new(n.Card, Name(n.Card), n.Ability, null, 0, [], [])).ToArray(); Save(now);
        var report = new StringBuilder($"{named.Length} games, {named.Sum(c => c.Replay.Commands.Length):N0} moves, {Files().Sum(f => new FileInfo(f).Length):N0} bytes; {games} games were tried in {clock.Elapsed.TotalSeconds:0} s.\n").Append(Missing(now));
        void Section(string title, IEnumerable<string> lines) { var all = lines.ToArray(); if (all.Length > 0) report.Append($"\n{title}\n{string.Join('\n', all.Select(l => "- " + l))}\n"); }
        var old = listed.Where(s => s.Game is not null).ToDictionary(s => new Need(s.Card, s.Ability));
        Section("Games the present rules changed:", broken.Order(StringComparer.Ordinal));
        Section("Results that changed (review each one):", now.Where(s => old.TryGetValue(new(s.Card, s.Ability), out var was) && !(was.Game == s.Game && was.Move == s.Move && was.Log.SequenceEqual(s.Log) && was.Changed.SequenceEqual(s.Changed))).Select(s => $"{s.Name}, {s.Ability}: was {(old[new(s.Card, s.Ability)] is var was ? Result(was.Log, was.Changed) : "")}; now {Result(s.Log, s.Changed)}"));
        var saved = 0; string Saved(string what)
        {
            if (output is null || !examples.TryGetValue(what, out var example)) return "";
            var file = $"example-{++saved:000}{ReplayFile.Extension}"; Directory.CreateDirectory(output); File.WriteAllBytes(Path.Combine(output, file), ReplayFile.Write(example)); return $" ({file})";
        }
        Section("Moves that made the engine fail:", faults.OrderByDescending(r => r.Value).ThenBy(r => r.Key, StringComparer.Ordinal).Select(r => $"{r.Value} times: {r.Key}{Saved(r.Key)}"));
        Section("Moves the engine offered and then refused:", refusals.OrderByDescending(r => r.Value).ThenBy(r => r.Key, StringComparer.Ordinal).Select(r => $"{r.Value} times: {r.Key}{Saved(r.Key)}"));
        Console.WriteLine(report); Write(output, "build.md", report.ToString());
        return 0;
    }

    /// <summary>The saved games first, unchanged; then as few and as short new ones as show the rest. Each thing is listed once, in one game, and a new game ends soon after the last thing it is kept for.</summary>
    private static List<Candidate> Choose(Candidate[] kept, Candidate[] made)
    {
        var covered = new HashSet<Need>(); var set = new List<Candidate>();
        foreach (var one in kept.OrderBy(c => c.File, StringComparer.Ordinal))
        {
            var own = one.Shows.Where(s => covered.Add(s.Key)).ToDictionary();
            if (own.Count > 0) set.Add(one with { Shows = own });
        }
        var rest = made.ToList(); var chosen = new List<Candidate>();
        while (rest.Count > 0)
        {
            var best = rest.MaxBy(c => Worth(c, covered))!; var own = best.Shows.Where(s => covered.Add(s.Key)).ToDictionary(); rest.Remove(best);
            if (own.Count == 0) break;
            chosen.Add(best with { Shows = own });
        }
        var cut = new Candidate[chosen.Count];
        Parallel.For(0, cut.Length, Side, i => { var one = chosen[i]; cut[i] = one with { Replay = Cut(one.Replay, Math.Min(one.Replay.Commands.Length, one.Shows.Values.Max() + LogCommands)) }; });
        return [.. set, .. cut];
    }

    private static double Worth(Candidate game, HashSet<Need> covered)
    {
        var fresh = game.Shows.Where(s => !covered.Contains(s.Key)).ToArray();
        return fresh.Length == 0 ? 0 : fresh.Length / (60.0 + fresh.Max(s => s.Value));
    }

    private static Candidate? NewGame(int number, ConcurrentDictionary<Need, int> open, HashSet<Need> idle, ConcurrentDictionary<string, int> refusals, ConcurrentDictionary<string, int> faults, ConcurrentDictionary<string, ReplayRecord> examples)
    {
        var random = new Random(number); var targets = new HashSet<string>(); Deck[] decks = [Deck(random, open, targets), Deck(random, open, targets)];
        var match = MatchEngine.Setup(new(MatchEngine.ContentVersion, CustomPractice.Scenario, (ulong)number, [], decks, RulesRevision: MatchEngine.CurrentRulesRevision));
        var shows = new Dictionary<Need, int>(); var watch = new Watcher(); var move = 0; var barren = 0; var refused = new HashSet<string>(); var useful = false; var watched = new List<(Need Need, int Move, MatchState From)>();
        // The first game that meets a refusal or a failure is kept as an example, with the move as its last.
        void Example(ConcurrentDictionary<string, int> counts, string what, GameCommand command)
        {
            counts.AddOrUpdate(what, 1, (_, n) => n + 1); if (examples.Count < 200) examples.TryAdd(what, match.ExportReplay() is var played ? played with { Commands = [.. played.Commands, command], FinalDigest = null } : null!);
        }
        while (move < LongestGame && match.WinnerId is null && barren < 220 && refused.Count < 40)
        {
            var state = State(match); var player = match.PendingChoicePlayerId ?? match.PriorityPlayerId;
            ActionOption[] Offers(int seat) => [.. match.QueryActions(seat).Where(a => a.Enabled && a.Command is not null && a.Type != "concede" && (refused.Count == 0 || !refused.Contains(Key(a.Command))))];
            var offers = Offers(player); if (offers.Length == 0) offers = Offers(player = 1 - player); if (offers.Length == 0) break;
            var working = offers.Select(o => Wanted(o, state, open) is { } need && idle.Contains(need) ? Working(match, o, player, state) : null).ToArray();
            var weights = offers.Select((o, i) => Wanted(o, state, open) is { } need && idle.Contains(need) ? working[i] is null ? 0.5 : 400 : Weight(o, state, open, targets)).ToArray(); var at = random.NextDouble() * weights.Sum(); var pick = 0;
            while (pick < offers.Length - 1 && (at -= weights[pick]) > 0) pick++;
            var offered = offers[pick].Command!; refused.Add(Key(offered)); var command = (working[pick] ?? PayWithWanted(offers[pick], state, open) ?? Vary(offers[pick], random)) with { PlayerId = player, ExpectedVersion = match.Version }; CommandResult result;
            try { result = match.Execute(command); if (!result.Accepted && command != offered) { command = offered with { PlayerId = player, ExpectedVersion = match.Version }; result = match.Execute(command); } }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                var frame = e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("L5R.Core.", StringComparison.Ordinal))?.Trim().Split('(')[0];
                Example(faults, $"{Say(command, state)}: {e.GetType().Name}: {e.Message} ({frame})", command); continue;
            }
            if (!result.Accepted) { Example(refusals, $"{Say(command, state)}: {result.Error}", command); continue; }
            refused.Clear(); move++; barren++;
            foreach (var need in watch.After(state, match, command))
                if (idle.Contains(need)) { if (open.ContainsKey(need)) watched.Add((need, move, state)); }
                else { shows[need] = move; if (open.TryRemove(need, out _)) { useful = true; barren = 0; } }
            foreach (var one in watched.ToArray())
            {
                if (!Settled(State(match)) && move - one.Move < LogCommands - 1) continue;
                watched.Remove(one); var after = State(match);
                if (shows.ContainsKey(one.Need) || DidNothing(Name(one.Need.Card), [.. after.Events.Skip(one.From.Events.Count).Take(LogLines).Select(e => e.Message)], Changes(one.From, after))) continue;
                shows[one.Need] = one.Move; if (open.TryRemove(one.Need, out _)) { useful = true; barren = 0; }
            }
        }
        return useful ? new(null, match.ExportReplay(), shows) : null;
    }

    private static readonly System.Text.RegularExpressions.Regex Routine = new("took an action|resolution area|window opened|passed the reaction|window closed|Both players passed| paid [0-9]+ Gold|^No reaction| discarded |has no choice to make| — ");

    /// <summary>Nothing came of the ability but what it cost: no line in the log beyond its own text, and no other card, Honor or province is different.</summary>
    private static bool DidNothing(string name, string[] log, string[] changed) =>
        log.All(Routine.IsMatch) && changed.All(c => c.Contains("cards in hand", StringComparison.Ordinal) || c.EndsWith(": bowed", StringComparison.Ordinal) && (c.StartsWith(name + ":", StringComparison.Ordinal) || log.Any(l => l.Contains(" paid ", StringComparison.Ordinal)))
            || c.StartsWith(name + ":", StringComparison.Ordinal) && c.EndsWith(" to FateDiscard", StringComparison.Ordinal));

    private static Need? Wanted(ActionOption offer, MatchState state, ConcurrentDictionary<Need, int> open) =>
        offer.Command is { CardId: { } id, AbilityId: { } ability } && state.Cards.TryGetValue(id, out var card) && new Need(card.DefinitionId, ability) is var need && open.ContainsKey(need) ? need : null;

    /// <summary>The offered move on a target where something comes of it, tried on a copy of the match; null when none is found. A move that opens a choice counts: what it does is seen later.</summary>
    private static GameCommand? Working(MatchEngine match, ActionOption offer, int player, MatchState state)
    {
        var name = Name(state.Cards[offer.Command!.CardId!].DefinitionId);
        foreach (var target in offer is { TargetIds: { Length: > 1 } targets, Command.TargetId: not null } ? targets.Take(12).Cast<string?>() : [offer.Command.TargetId])
        {
            var command = offer.Command with { TargetId = target, PlayerId = player, ExpectedVersion = match.Version }; var copy = match.Clone();
            try { if (!copy.Execute(command).Accepted) continue; } catch (Exception e) when (e is not OutOfMemoryException) { continue; }
            var after = State(copy);
            if (!Settled(after) || !DidNothing(name, [.. after.Events.Skip(state.Events.Count).Take(LogLines).Select(e => e.Message)], Changes(state, after))) return command;
        }
        return null;
    }

    private static string Key(GameCommand command) => JsonSerializer.Serialize(command, Json);

    /// <summary>What is still wanted comes first, then anything that gets a wanted card played, then battles, where most abilities are used.</summary>
    private static double Weight(ActionOption offer, MatchState state, ConcurrentDictionary<Need, int> open, HashSet<string> targets)
    {
        var command = offer.Command!; var card = command.CardId is { } id && state.Cards.TryGetValue(id, out var found) ? found.DefinitionId : null;
        if (card is not null && open.ContainsKey(new(card, command.AbilityId ?? ""))) return 400;
        if (command.AbilityId is { } ability && AbilityCatalog.All.TryGetValue(ability, out var facts) && facts.IssuesDuel) return 14;
        if (card is not null && targets.Contains(card)) return 25;
        if (PayWithWanted(offer, state, open) is not null) return 200;
        if (card is not null && offer.Type is "equip" or "purchase" or "playStrategy" or "useAbility" && Partners(targets).Contains(card!)) return 12;
        return offer.Type is "pass" or "endDynasty" ? 1 : offer.Type.Contains("ttack", StringComparison.Ordinal) || offer.Type.Contains("ssign", StringComparison.Ordinal) ? 8 : offer.Type.StartsWith("decline", StringComparison.Ordinal) ? 1 : 4;
    }

    /// <summary>The same move paid with a Gold source still wanted: the source first, then the suggested ones until the cost is met. Null when none can pay for it.</summary>
    private static GameCommand? PayWithWanted(ActionOption offer, MatchState state, ConcurrentDictionary<Need, int> open)
    {
        if ((offer.Quote?.Sources ?? offer.Gold?.Sources) is not { Length: > 0 } sources || offer.Command is not { } command) return null;
        var cost = offer.Quote?.Cost ?? offer.Gold!.Cost; if (cost <= 0) return null;
        bool Wanted(PaymentSource source) => state.Cards.TryGetValue(source.Id.Split('#')[0], out var card)
            && (source.Id.Contains('#') || CardCatalog.Get(card.DefinitionId).GoldProduction == 0 || card.Bowed)
            && (CardCatalog.Get(card.DefinitionId).Abilities ?? []).Any(a => AbilityCatalog.All.TryGetValue(a, out var ability) && ability.Trigger == "paying-gold-cost" && open.ContainsKey(new(card.DefinitionId, a)));
        if (sources.FirstOrDefault(Wanted) is not { } wanted) return null;
        var chosen = new List<string> { wanted.Id }; var paid = wanted.Produced;
        foreach (var source in sources.Where(s => s.Id != wanted.Id && !s.Id.Contains('#') && s.Id != wanted.Id.Split('#')[0]).OrderByDescending(s => s.Produced))
            if (paid < cost || chosen.Count == 1 && wanted.Id.Contains('#')) { chosen.Add(source.Id); paid += source.Produced; }
        if (paid < cost) return null;
        var discards = wanted.Discards?.FirstOrDefault(d => d.CardId != command.CardId)?.CardId;
        return command with { SourceIds = [.. chosen], PaymentDiscards = discards is null ? command.PaymentDiscards : new() { [wanted.Id] = discards } };
    }

    private static readonly ConcurrentDictionary<string, string[]> PartnerWords = new();
    /// <summary>The keywords and kinds of card the printed text of a card's abilities asks for ("your target Ring", "performing Kensai", "Weapons or Armor").</summary>
    private static string[] AsksFor(string card) => PartnerWords.GetOrAdd(card, id =>
    {
        var text = string.Join(' ', (CardCatalog.Get(id).Abilities ?? []).Select(a => AbilityCatalog.All.TryGetValue(a, out var ability) ? ability.Label + " " + string.Join(' ', ability.RequiredKeywords ?? []) : ""));
        return [.. Words.Value.Where(w => System.Text.RegularExpressions.Regex.IsMatch(text, $@"\b{System.Text.RegularExpressions.Regex.Escape(w)}s?\b"))];
    });
    private static readonly Lazy<string[]> Words = new(() => [.. CardCatalog.Cards.Values.SelectMany(c => c.Keywords ?? []).Where(k => k.Length > 2 && k is not ("Unique" or "Singular" or "Reaction" or "Battle" or "Open" or "Limited")).Distinct(), "Spell", "Follower", "Item", "Ring", "Holding"]);
    private static bool Fits(string card, string word) => CardCatalog.Get(card) is var d && ((d.Keywords ?? []).Contains(word) || d.Type.ToString() == word);
    private static HashSet<string> Partners(HashSet<string> targets)
    {
        lock (PartnerSets) return PartnerSets.TryGetValue(targets, out var known) ? known : PartnerSets.GetValue(targets, t => [.. Pool.Value.All.Select(c => c.Id).Where(c => t.Any(wanted => AsksFor(wanted).Any(w => Fits(c, w))))]);
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<HashSet<string>, HashSet<string>> PartnerSets = [];

    /// <summary>Sometimes another of the targets the engine names for the same move.</summary>
    private static GameCommand Vary(ActionOption offer, Random random) =>
        offer is { TargetIds: { Length: > 1 } targets, Command: { TargetId: not null } command } && random.Next(2) == 0 ? command with { TargetId = targets[random.Next(targets.Length)] } : offer.Command!;

    /// <summary>A legal deck round a few of the cards still wanted, the least tried first, with the clan of the first of them.</summary>
    private static Deck Deck(Random random, ConcurrentDictionary<Need, int> open, HashSet<string> targets)
    {
        var pool = Pool.Value; var cards = pool.All.ToDictionary(c => c.Id);
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var wanted = open.OrderBy(o => o.Value + random.NextDouble() * 3).Select(o => o.Key).Where(n => cards.ContainsKey(n.Card)).Take(open.Count < 100 ? 6 : 14).ToArray(); var ids = wanted.Select(w => w.Card).Distinct().ToArray();
            var lead = ids.FirstOrDefault(i => CardCatalog.Cards[i].Clan is not ("Unaligned" or "")); var clan = lead is null ? null : CardCatalog.Cards[lead].Clan;
            DeckCardInfo Setup(DeckCardInfo[] choices, Func<DeckCardInfo, bool> fits) => choices.FirstOrDefault(c => ids.Contains(c.Id)) ?? (choices.Where(fits).ToArray() is { Length: > 0 } some ? some[random.Next(some.Length)] : choices[random.Next(choices.Length)]);
            var stronghold = Setup(pool.Strongholds, c => CardCatalog.Cards[c.Id].Clan == clan); clan = CardCatalog.Cards[stronghold.Id].Clan;
            var entries = new List<DeckEntry> { new(stronghold.DeckName, 1), new(Setup(pool.BorderKeeps, _ => true).DeckName, 1), new(Setup(pool.Bamboo, _ => true).DeckName, 1) };
            var duels = wanted.Any(w => AbilityCatalog.All.TryGetValue(w.Ability, out var a) && a.Timing == "FocusEffect");
            foreach (var family in new[] { pool.Dynasty, pool.Fate })
            {
                var counts = new Dictionary<string, int>(StringComparer.Ordinal);
                static int Most(DeckCardInfo c) => c.Keywords.Contains("Unique", StringComparer.Ordinal) ? 1 : Math.Min(3, c.CopyLimit ?? 3);
                void Add(DeckCardInfo c, int copies) => counts[c.DeckName] = Math.Min(Most(c), counts.GetValueOrDefault(c.DeckName) + copies);
                foreach (var card in family.Where(c => ids.Contains(c.Id))) Add(card, 3);
                // What the texts of the first few ask for: a deck of its Ring, Weapon or Ancestor, not one of each.
                foreach (var word in ids.Take(4).SelectMany(AsksFor).Distinct().OrderBy(_ => random.Next()).Take(3))
                    foreach (var card in family.Where(c => Fits(c.Id, word) && CardCatalog.Cards[c.Id] is var d && (d.Clan is "Unaligned" or "" || d.Clan == clan)).OrderBy(_ => random.Next()).Take(3)) Add(card, 3);
                if (duels) foreach (var card in family.Where(Duels).OrderBy(_ => random.Next()).Take(4)) Add(card, 3);
                var own = family.Where(c => CardCatalog.Cards[c.Id] is var d && (d.Clan is "Unaligned" or "" || d.Clan == clan || (d.Clans?.Contains(clan) ?? false))).ToArray();
                // A deck that can pay: a quarter of the Dynasty side produces Gold.
                foreach (var holding in own.Where(c => CardCatalog.Cards[c.Id] is { Type: CardType.Holding, GoldProduction: > 1 }).OrderBy(_ => random.Next()).Take(4)) Add(holding, 3);
                for (var guard = 0; counts.Values.Sum() < 40 && guard < 4000; guard++) { var from = random.Next(6) == 0 ? family : own; Add(from[random.Next(from.Length)], 1 + random.Next(2)); }
                entries.AddRange(counts.Select(p => new DeckEntry(p.Key, p.Value)));
            }
            var deck = new Deck("Emperor", [.. entries]);
            if (!CustomPractice.Review(deck).Ready) continue;
            foreach (var need in wanted) { targets.Add(need.Card); if (open.TryGetValue(need, out var tried)) open.TryUpdate(need, tried + 1, tried); }
            return deck;
        }
        return CustomPractice.Preset("Lion");

        static bool Duels(DeckCardInfo card) => (CardCatalog.Cards[card.Id].Abilities ?? []).Any(a => AbilityCatalog.All.TryGetValue(a, out var facts) && facts.IssuesDuel);
    }
}
