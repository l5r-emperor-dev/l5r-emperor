using System.Globalization;
using System.Reflection;
using System.Text;
using L5R.Core;
using L5R.Server;

/// <summary>Issue #1718: what online play puts on the wire, measured with the server's own code and compared with online-traffic.txt. It fails when a message has grown, when a kind of message has no
/// measurement, when the word list changed without a new online version, and when something is sent in another form than the compact one. The skill online-message-review says what to do then.</summary>
internal static class OnlineTraffic
{
    private const string Help = "\nFollow .claude/skills/online-message-review/SKILL.md. When the growth is needed and cannot be made smaller, record it: dotnet run -c Release --project tests/L5R.Server.Tests -- --record-online-traffic";
    /// <summary>Different moves are played after a change of the rules, so averages may move a little by themselves.</summary>
    private const double Allowed = 1.10; private const int AllowedBytes = 16;
    private const int Matches = 6, Moves = 160;
    internal readonly record struct Row(int Count, int Average, int Large, int Worst);

    /// <summary>One example of every small message; the tables, replies and commands are measured in played matches.</summary>
    private static IEnumerable<object> Samples()
    {
        string hash = new('a', 64), code = "ABCDEFGH"; var value = Bytes(32); var deck = CustomPractice.Preset("Lion");
        yield return new ClientHello("hello", Protocol.Version, Protocol.ContentVersion, true, "Player name", OnlineWords.CatalogueId);
        yield return new ClientCommit("commit", 1, Hash(1)); yield return new ClientDeck("deck", 1, deck); yield return new ClientReveal("reveal", 1, value);
        yield return new ClientRematch("rematch", 1, Rematch.Decline, Rematch.Same); yield return new ClientLeave("leave");
        yield return new DealMessage("deal", code, CustomPractice.Scenario, Hash(2), [Hash(3), Hash(4)], [value, Bytes(33)], 1, [Hash(5), Hash(6)], Bytes(34));
        yield return new RoomMessage("room", code, 1, ["Player name", "Another name"], [true, true], [false, false], [Rematch.Same, null]);
        yield return new ErrorMessage("error", new ServerError("too_many_messages", "This connection sent too many messages. Reconnect to continue."));
        static byte[] Bytes(int seed) { var bytes = new byte[32]; new Random(seed).NextBytes(bytes); return bytes; }
        static string Hash(int seed) => Convert.ToHexStringLower(Bytes(seed));
    }

    internal static (SortedDictionary<string, Row> Rows, string Spelled) Measure()
    {
        var sizes = new SortedDictionary<string, List<int>>(StringComparer.Ordinal); var spelled = new Dictionary<string, int>(StringComparer.Ordinal);
        void Add(string kind, int length) { lock (sizes) { if (!sizes.TryGetValue(kind, out var list)) sizes[kind] = list = []; list.Add(length); } }
        OnlineEncoder New(Dictionary<string, int>? heard) => new(OnlineWords.Count) { SameCatalogue = true, Spelled = heard is null ? null : text => heard[text] = heard.GetValueOrDefault(text) + 1 };
        foreach (var sample in Samples()) Add(sample.GetType().Name, New(null).Encode(OnlineMapper.Write(sample)).Length);
        Add("SeatReservation", OnlineCodec.Pack(new SeatReservation("ABCDEFGH", 1, new string('b', 64)), OnlineWords.CountFor(OnlineVersion.FirstCompact)).Length);
        Add("ServerReport", new ServerReport(7, 7, Protocol.ContentVersion, new string('a', 64), new string('b', 40), false, new(2026, 12, 30)).ToBytes().Length);
        Parallel.For(0, Matches, number =>
        {
            var random = new Random(1718 + number); var key = new byte[32]; random.NextBytes(key);
            string[] clans = ["Lion", "Crane"];
            var match = MatchEngine.CreateKeyedMatch(key, CustomPractice.Preset(clans[number % 2]), CustomPractice.Preset(clans[number / 2 % 2]));
            var record = new PersistedRoom(PersistedRoom.Format, "ABCDEFGH", default, [], match.ExportReplay(), []); var heard = new Dictionary<string, int>(StringComparer.Ordinal);
            ClientConnection[] seats = [new(null!, 0) { EventDeltas = true }, new(null!, 1) { EventDeltas = true }];
            OnlineEncoder[] down = [New(heard), New(heard)], up = [New(heard), New(heard)];
            void Tables(string kind) { for (var seat = 0; seat < 2; seat++) Add(kind, down[seat].Encode(RoomManager.CreateState(record, match, [true, true], seat, seats[seat])).Length); }
            string Id() { var id = new byte[16]; random.NextBytes(id); return Convert.ToHexStringLower(id); }
            Tables("StateMessage, first");
            for (var move = 0; move < Moves && match.WinnerId is null; move++)
            {
                var player = match.GetView(0).PendingChoice?.PlayerId ?? match.PriorityPlayerId;
                ActionOption[] Options(int seat) => [.. match.QueryActions(seat).Where(a => a.Enabled && a.Command is not null && a.Type != "concede")];
                var options = Options(player); if (options.Length == 0) options = Options(player = 1 - player);
                if (options.Length == 0) break;
                // Mostly something other than passing, or a match would be over before much is on the table.
                var plays = options.Where(a => a.Type is not ("pass" or "endDynasty")).ToArray();
                var command = (plays.Length > 0 && random.Next(4) > 0 ? plays : options)[random.Next(plays.Length > 0 ? Math.Min(plays.Length, options.Length) : options.Length)].Command!;
                var id = Id();
                Add("CommandEnvelope", up[player].Encode(match.NamesOutside(OnlineMapper.Write(new CommandEnvelope("command", id, match.Version, WireGameCommand.FromCore(command))))).Length);
                var result = match.Execute(command with { PlayerId = player, ExpectedVersion = match.Version });
                Add("CommandReply", down[player].Encode(OnlineMapper.Write(new CommandReply("commandResult", id, result.Accepted, false, match.Version, result.Accepted ? null : new("illegal_action", match.NamesOutside(result.Error ?? ""))))).Length);
                if (result.Accepted) Tables("StateMessage, later");
            }
            lock (spelled) foreach (var (text, count) in heard) spelled[text] = spelled.GetValueOrDefault(text) + count;
        });
        var rows = new SortedDictionary<string, Row>(StringComparer.Ordinal);
        foreach (var (kind, list) in sizes) { list.Sort(); rows[kind] = new(list.Count, (int)Math.Ceiling(list.Average()), list[(int)(list.Count * 0.95)], list[^1]); }
        return (rows, string.Join("\n", spelled.OrderByDescending(s => (long)s.Value * s.Key.Length).ThenBy(s => s.Key, StringComparer.Ordinal).Take(12).Select(s => $"    {s.Value} times: {s.Key}")));
    }

    public static void Check()
    {
        CheckForm(); CheckWords();
        var recorded = Read(); var (measured, spelled) = Measure(); var problems = new List<string>();
        foreach (var (kind, now) in measured)
        {
            if (!recorded.TryGetValue(kind, out var before)) { problems.Add($"{kind} has no recorded size (now {now.Average} bytes on average)."); continue; }
            foreach (var (what, had, has) in new[] { ("on average", before.Average, now.Average), ("for the largest twentieth", before.Large, now.Large) })
                if (has > had * Allowed + AllowedBytes) problems.Add($"{kind} takes {has} bytes {what}, and took {had}.");
        }
        problems.AddRange(recorded.Keys.Where(k => !measured.ContainsKey(k)).Select(k => $"{k} is recorded and no longer measured."));
        // A new message is a record with a Type, and has to be measured here before it can be used.
        var kinds = typeof(Protocol).Assembly.GetTypes().Where(t => t.IsPublic && t.GetConstructors().Any(c => c.GetParameters() is [{ Name: "Type" }, ..])).Where(t => t != typeof(WireGameCommand) && t != typeof(AvailableAction)).Select(t => t.Name);
        problems.AddRange(kinds.Where(k => !measured.Keys.Any(m => m == k || m.StartsWith(k + ",", StringComparison.Ordinal))).Select(k => $"{k} is a message that is not measured. Add an example of it to OnlineTraffic.Samples."));
        if (problems.Count > 0) throw new InvalidOperationException("Online traffic:\n  " + string.Join("\n  ", problems) + "\n  Texts most often spelled out in full:\n" + spelled + Help);
    }

    /// <summary>Whatever is sent goes through the compact form: the server and the game's connection code write nothing else.</summary>
    private static void CheckForm()
    {
        var root = Root(); var problems = new List<string>();
        string[] files = [.. Directory.GetFiles(Path.Combine(root, "src", "L5R.Server"), "*.cs"), .. Directory.Exists(Path.Combine(root, "src", "L5R.Client")) ? new[] { Path.Combine(root, "src", "L5R.Client", "MatchSession.cs") } : []]; // the storage job checks out no client; every other run of these tests has it
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file); var name = Path.GetFileName(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (new[] { "JsonSerializer.", "Results.Json", "Results.Text", "Results.Ok", "AsJsonAsync", "FromJsonAsync", "WebSocketMessageType.Text", "WriteAsync(\"" }.FirstOrDefault(lines[i].Contains) is { } other && !lines[i].Contains("// not sent", StringComparison.Ordinal))
                    problems.Add($"{name}:{i + 1} uses {other.TrimEnd('.', '(', '"')}.");
                if (lines[i].Contains("WebSocketMessageType.Binary, true", StringComparison.Ordinal) && !lines[i].Contains("Encode(", StringComparison.Ordinal) && !(name == "ClientConnection.cs" && lines[i - 1].Contains("encoder.Encode(", StringComparison.Ordinal)))
                    problems.Add($"{name}:{i + 1} sends bytes that OnlineEncoder did not write.");
            }
        }
        if (problems.Count > 0) throw new InvalidOperationException("Online messages are sent only in the compact form (OnlineCodec):\n  " + string.Join("\n  ", problems) + Help);
    }

    /// <summary>A word's number means the same in every game, so words are only added, at the end, together with a new online version.</summary>
    private static void CheckWords()
    {
        foreach (var (version, count, fingerprint) in OnlineWords.Recorded)
            if (count > OnlineWords.Count || OnlineWords.Fingerprint(count) != fingerprint) throw new InvalidOperationException($"OnlineWords.txt: the first {count} words are not the ones recorded for online version {version}. Words may only be added at the end." + Help);
        if (OnlineWords.Recorded is not [.., var last] || last.Version != Protocol.Version || last.Count != OnlineWords.Count)
            throw new InvalidOperationException($"OnlineWords.txt has {OnlineWords.Count} words, which is not what is recorded for online version {Protocol.Version}. New words need a new MatchEngine.ProtocolVersion; then add this line above the first word:\n# version {Protocol.Version}: {OnlineWords.Count} words {OnlineWords.Fingerprint(OnlineWords.Count)}" + Help);
    }

    private static string Root()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent) if (File.Exists(Path.Combine(folder.FullName, "tests", "L5R.Server.Tests", "online-traffic.txt"))) return folder.FullName;
        throw new DirectoryNotFoundException("The repository was not found above the tests.");
    }
    private static string Budget => Path.Combine(Root(), "tests", "L5R.Server.Tests", "online-traffic.txt");
    private static Dictionary<string, Row> Read() => File.ReadAllLines(Budget).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t', StringSplitOptions.RemoveEmptyEntries)).ToDictionary(p => p[0].Trim(), p => new Row(int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]), int.Parse(p[4])));

    public static int Record()
    {
        CheckForm(); CheckWords();
        var (rows, spelled) = Measure();
        var text = new StringBuilder("# What every online message takes, in bytes (OnlineTraffic.cs, issue #1718). Written by --record-online-traffic; a larger number here needs a reason in the pull request.\n# message\tmeasured\taverage\t95 of 100 are at most\tlargest\n");
        foreach (var (kind, row) in rows) text.Append(CultureInfo.InvariantCulture, $"{kind}\t{row.Count}\t{row.Average}\t{row.Large}\t{row.Worst}\n");
        File.WriteAllText(Budget, text.ToString()); Console.WriteLine(text + "Texts most often spelled out in full:\n" + spelled);
        return 0;
    }
}
