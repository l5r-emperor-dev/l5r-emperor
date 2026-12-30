using L5R.Core;
using static Support337;

/// <summary>Issue #1718: the compact form gives back exactly what was sent, and nothing a stranger can send does harm.</summary>
internal static class OnlineCodecTests
{
    public static void Run(TestRunner runner)
    {
        (string Name, Action Test)[] tests = [
            ("A match arrives exactly as it was sent, whatever cards and words the other end knows, and repeating a table costs almost nothing", Whole),
            ("Values of every kind survive: text that looks like numbers or hexadecimal digits, extremes, empty and missing things", Values),
            ("Damaged, cut and invented messages are refused with one kind of error, and what a small message may unfold to is limited", Refusals),
        ];
        runner.Run("online-codec", tests);
    }

    private static WireNode Table(MatchEngine match, int player) => OnlineMapper.Write(new { type = "state", view = match.GetView(player), actions = match.QueryActions(player).ToArray() });

    private static void Whole()
    {
        foreach (var (words, catalogue) in new[] { (int.MaxValue, true), (int.MaxValue, false), (0, false), (100, false) })
        {
            var match = MatchEngine.CreateStarterMatch(5); var random = new Random(5);
            var encoder = new OnlineEncoder(words) { SameCatalogue = catalogue }; var decoder = new OnlineDecoder(64 << 20);
            for (var move = 0; move < 60 && match.WinnerId is null; move++)
            {
                foreach (var player in new[] { 0, 1 })
                {
                    var sent = Table(match, player); var got = decoder.Decode(encoder.Encode(sent));
                    Expect(WireNode.Same(sent, got), $"move {move}, player {player}, {words} words: the table changed on the way");
                }
                var options = match.QueryActions(match.PriorityPlayerId).Where(a => a.Enabled && a.Command is not null && a.Type != "concede").ToArray();
                if (options.Length == 0 || !match.Execute(options[random.Next(options.Length)].Command!).Accepted) break;
            }
            var last = Table(match, 0); encoder.Encode(last); var again = encoder.Encode(last);
            Expect(again.Length == 64, $"the same table again takes {again.Length} bytes");
        }
        var view = MatchEngine.CreateStarterMatch(6).GetView(0); var web = System.Text.Json.JsonSerializerOptions.Web;
        Expect(System.Text.Json.JsonSerializer.Serialize(OnlineCodec.Unpack<MatchView>(OnlineCodec.Pack(view)), web) == System.Text.Json.JsonSerializer.Serialize(view, web), "a view read back is the same view");
    }

    private sealed record Everything(string? Text, string[] Texts, int Small, long Large, ulong Seed, int? Missing, bool Yes, byte[] Data, Dictionary<string, int> Named, Dictionary<int, string[]> Numbered, Zone Zone, DateTimeOffset Time);

    private static void Values()
    {
        string[] texts = ["", "0", "007", "00000000000", "1234567890123", "deadbeef", "DEADBEEF", "deadbee", "card-0001", "card-0001-discarded2", "a|b\n\"c\" \u00e9 \u5203 \U0001F600", new('9', 500), "Pass Pass", "\0"];
        foreach (var words in new[] { 0, int.MaxValue })
        {
            var sent = new Everything(null, texts, int.MinValue, long.MaxValue, ulong.MaxValue, null, true, [0, 255, 7], new() { ["card-0001"] = -1, [""] = 64 }, new() { [-3] = [], [3] = ["x"] }, Zone.Hand, new(2026, 12, 30, 1, 2, 3, 4, TimeSpan.Zero));
            var got = OnlineCodec.Unpack<Everything>(OnlineCodec.Pack(sent, words));
            Expect(got.Texts.SequenceEqual(texts), "every text is the same: " + string.Join(" / ", got.Texts.Zip(texts).Where(t => t.First != t.Second)));
            Expect(got is { Text: null, Small: int.MinValue, Large: long.MaxValue, Seed: ulong.MaxValue, Missing: null, Yes: true, Zone: Zone.Hand } && got.Time == sent.Time && got.Data.SequenceEqual(sent.Data), "every value is the same");
            Expect(got.Named.SequenceEqual(sent.Named) && got.Numbered.Count == 2 && got.Numbered[3][0] == "x", "so are maps");
        }
    }

    private static bool Refused(Action read) { try { read(); return false; } catch (InvalidDataException) { return true; } }

    private static void Refusals()
    {
        var good = new OnlineEncoder(int.MaxValue) { SameCatalogue = true }.Encode(Table(MatchEngine.CreateStarterMatch(7), 0));
        var random = new Random(1718); var refused = 0;
        for (var i = 0; i < 4000; i++)
        {
            var bad = i % 4 == 0 ? new byte[random.Next(1, 200)] : (byte[])good.Clone();
            if (i % 4 == 0) random.NextBytes(bad); else if (i % 4 == 1) bad = bad[..random.Next(bad.Length - 300)]; else for (var n = 0; n < i % 4; n++) bad[random.Next(bad.Length - 300)] ^= (byte)random.Next(1, 256);
            if (Refused(() => OnlineCodec.Unpack(bad))) refused++; // any other exception fails the test
        }
        Expect(refused == 4000, $"every damaged message is refused ({refused} of 4000)");

        WireNode big = new WireText(new string('x', 1000)); for (var i = 0; i < 20; i++) big = new WireList([big, big]);
        var bomb = OnlineCodec.Pack(big);
        Expect(bomb.Length < 4000 && Refused(() => OnlineCodec.Unpack(bomb, 256 * 1024)), $"{bomb.Length} bytes that unfold to a gigabyte are refused");
        // Each message lies around the last one, which it only points at: the depth must not add up.
        var encoder = new OnlineEncoder(0); var decoder = new OnlineDecoder(256 * 1024); WireNode inner = new WireList([WireNumber.Of(1)]); var stopped = 0;
        for (var i = 1; i <= 200 && stopped == 0; i++) { inner = new WireList([inner]); var bytes = encoder.Encode(inner); if (Refused(() => decoder.Decode(bytes))) stopped = i; }
        Expect(stopped is > 10 and < 70, $"nesting stops at {stopped}");

        var command = OnlineMapper.Write(new { type = "pass", playerId = 1, expectedVersion = 3L, extra = 1 });
        Expect(Refused(() => OnlineMapper.Read<GameCommand>(command, strict: true)) && OnlineMapper.Read<GameCommand>(command, strict: false).PlayerId == 1, "an unknown field is refused where the server reads, and ignored where the game does");
        Expect(Refused(() => OnlineMapper.Read<GameCommand>(OnlineMapper.Write(new { type = "pass" }), strict: true)), "a missing field is refused");
        Expect(Refused(() => OnlineMapper.Read<GameCommand>(OnlineMapper.Write(new { type = 5, playerId = 1, expectedVersion = 3L }), strict: false)), "so is a value of the wrong kind");
    }
}
