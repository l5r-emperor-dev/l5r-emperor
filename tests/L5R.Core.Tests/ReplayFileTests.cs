using L5R.Core;
using static Support337;

/// <summary>Issue #1718: a replay as a compact file, and issue #1262: what the replay check lets into the public repository.</summary>
internal static class ReplayFileTests
{
    private static ReplayRecord Sample()
    {
        Deck deck = new("Emperor", [new("Ebisu's Honesty", 3)]);
        return new(MatchEngine.ContentVersion, "custom-practice-v1", ulong.MaxValue - 5,
            [new GameCommand("useAbility", 1, 3, CardId: "card-1077", SourceIds: ["card-12#reaction"], Assignments: new() { ["card-5"] = 1 }, Selections: [new("target", ["card-9"])]), new("pass", 0, 4)],
            [deck, deck], true, new("Mendon's Crane", "Scottish Lion", "Hard"), "d1:" + new string('a', 32), MatchEngine.CurrentRulesRevision);
    }

    public static void Run(TestRunner runner) => runner.Run("replay-file", Tests);

    private static readonly (string, Action)[] Tests =
    [
        ("A replay comes back from its file whole, and anything else is refused", () =>
        {
            var replay = Sample(); var bytes = ReplayFile.Write(replay);
            Expect(System.Text.Json.JsonSerializer.Serialize(ReplayFile.Read(bytes)) == System.Text.Json.JsonSerializer.Serialize(replay), "the replay comes back whole");
            Expect(ReplayShape.Problem(bytes, out _) is null, "and is a plain replay: " + ReplayShape.Problem(bytes, out _));
            foreach (var (what, bad) in new (string, byte[])[] { ("JSON", "{}"u8.ToArray()), ("nothing", []), ("a cut file", bytes[..^3]), ("more after the end", [.. bytes, 7]), ("a changed byte", [.. bytes[..40], (byte)(bytes[40] ^ 1), .. bytes[41..]]) })
                Expect(ReplayShape.Problem(bad, out _) is not null, what + " is refused");
            var node = (WireObject)ReplayFile.Contents(bytes);
            byte[] extra = [.. bytes[..4], .. OnlineCodec.Pack(new WireObject([.. node.Names, "note"], [.. node.Values, WireFixed.True]))];
            Expect(ReplayShape.Problem(extra, out _) is { } unknown && unknown.Contains("note"), "a field no replay has is refused and named");
        }),
        ("No path, address or link in any text, and no impossible counts", () =>
        {
            var good = Sample();
            foreach (var text in new[] { "C:\\Users\\me\\deck.txt", "/Users/me/x", "me@example.org", "https://example.org", "www.example.org", "run.exe", "a\nb", new string('x', 81) })
                foreach (var bad in new[] { good with { Commands = [good.Commands[0] with { Choice = text }] }, good with { Practice = new(text, null, null) }, good with { CustomDecks = [good.CustomDecks![0], new(text, good.CustomDecks[1].Entries)] },
                    good with { Commands = [good.Commands[0] with { Assignments = new() { [text] = 1 } }] } })
                    Expect(ReplayShape.Problem(ReplayFile.Write(bad), out _)?.Contains("outside the allowed form") == true, "refused: " + text);
            foreach (var bad in new[] { good with { Commands = [] }, good with { Commands = [good.Commands[1], good.Commands[0]] }, good with { Commands = [new("pass", 2, 0)] }, good with { FinalDigest = "abc" }, good with { CustomDecks = [good.CustomDecks![0]] },
                good with { CustomDecks = [good.CustomDecks[0], new("Emperor", [new("x", 0)])] } })
                Expect(ReplayShape.Problem(ReplayFile.Write(bad), out _) is not null, "refused: impossible counts");
            Expect(ReplayShape.Name.IsMatch("practice-20261113-183409.l5r") && !ReplayShape.Name.IsMatch("Practice 1.l5r") && !ReplayShape.Name.IsMatch("a.json") && !ReplayShape.Name.IsMatch("a.l5r\n"), "names are plain");
        }),
    ];
}
