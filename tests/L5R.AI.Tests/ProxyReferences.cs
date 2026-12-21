using System.Text.Json;
using L5R.AI;
using L5R.Core;

// #1633. Reconstruct the five published Section 4 figures. The first is a counterfactual
// in Mendon's seat. The other four describe the play that actually occurred.
internal static class ProxyReferences
{
    public static readonly (string, Action)[] Tests =
    [
        ("proxy-references: audit the five diagnosis measures (opt-in, set L5R_PX_POSITIONS)", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_PX_POSITIONS") is not { Length: > 0 } dir)
            {
                Console.WriteLine("  SKIP: set L5R_PX_POSITIONS to the completed diagnosis extraction");
                return;
            }
            Check(dir);
        })
    ];

    private sealed class Totals
    {
        public int Passes, Cards, NoResult, UnitsLost;
        public readonly List<int> Hand = [], Personalities = [];
    }

    private static void Check(string dir)
    {
        using var split = JsonDocument.Parse(File.ReadAllText(Path.Combine("docs", "bots", "highlander", "holdout.json")));
        string[] Files(string part) => split.RootElement.GetProperty(part).EnumerateArray().Select(e => e.GetString()!).ToArray();
        var diagnosis = Files("diagnosis");
        if (diagnosis.Intersect(Files("heldOut")).Any()) throw new InvalidDataException("Diagnosis and holdout overlap");
        var totals = new Totals[] { new(), new() };
        int ahead = 0, losses = 0;
        foreach (var name in diagnosis)
        {
            var game = HighlanderDecisions.Load(name, out var replay);
            using var lines = File.ReadLines(Path.Combine(dir, Path.ChangeExtension(name, ".jsonl"))).GetEnumerator();
            JsonElement Next() => lines.MoveNext() ? JsonSerializer.Deserialize<JsonElement>(lines.Current) : throw new InvalidDataException(name);
            var header = Next();
            if (header.GetProperty("game").GetString() != name || !header.GetProperty("search").GetBoolean()) throw new InvalidDataException(name);
            var measures = new ProxyMeasures();
            int index = 0;
            foreach (var command in replay.Commands)
            {
                var row = Next();
                if (row.GetProperty("i").GetInt32() != index++ || row.GetProperty("seat").GetInt32() != command.PlayerId ||
                    row.GetProperty("type").GetString() != command.Type) throw new InvalidDataException(name);
                var view = game.GetView(command.PlayerId);
                var result = game.Execute(command);
                if (!result.Accepted) throw new InvalidDataException($"{name} refused command {index - 1}");
                if (measures.Accepted(view, command, row.GetProperty("options").GetInt32(), result.Events) &&
                    command.PlayerId == 0 && row.GetProperty("hardType").GetString() is "pass" or "passAllBattles")
                    totals[1].Passes++;
            }
            var seats = measures.Finish();
            ahead += seats[0].Ahead;
            totals[0].Passes += seats[0].Passes;
            for (int seat = 0; seat < 2; seat++)
            {
                totals[seat].Cards += seats[seat].Cards;
                totals[seat].NoResult += seats[seat].NoResult;
                if (seats[seat].Personalities is int bodies) totals[seat].Personalities.Add(bodies);
            }
            if (Next().GetProperty("digest").GetString() != game.Digest() || lines.MoveNext()) throw new InvalidDataException(name);
            if (game.GetView(0).WinnerId != 0) continue;
            losses++;
            for (int seat = 0; seat < 2; seat++)
            {
                if (seats[seat].Hand is int hand) totals[seat].Hand.Add(hand);
                totals[seat].UnitsLost += seats[seat].UnitsLost;
            }
        }
        Console.WriteLine($"Diagnosis {diagnosis.Length}, Hard losses {losses}");
        foreach (int seat in new[] { 1, 0 })
        {
            var t = totals[seat];
            Console.WriteLine($"{(seat == 1 ? "Hard" : "Mendon")} ahead passes {t.Passes}/{ahead}, " +
                $"no Province result {t.NoResult}/{t.Cards}, T10 hand {t.Hand.Sum()}/{t.Hand.Count}, " +
                $"T8 Personalities {t.Personalities.Sum()}/{t.Personalities.Count}, units lost {t.UnitsLost}/{losses}");
        }
    }
}
