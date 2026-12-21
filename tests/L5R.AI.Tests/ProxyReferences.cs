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
            int[] lost = new int[2];
            PlayerView[]? turnTen = null;
            int lastTurn = -1, index = 0;
            var cards = new int[2];
            int? province = null;
            int attacker = 0;
            bool fell = false;
            void CloseBattle()
            {
                int unsuccessful = fell ? 1 - attacker : attacker;
                totals[unsuccessful].NoResult += cards[unsuccessful];
                Array.Clear(cards);
                province = null;
                fell = false;
            }

            foreach (var command in replay.Commands)
            {
                var row = Next();
                if (row.GetProperty("i").GetInt32() != index++ || row.GetProperty("seat").GetInt32() != command.PlayerId ||
                    row.GetProperty("type").GetString() != command.Type) throw new InvalidDataException(name);
                var view = game.GetView(0);
                if (view.TurnNumber != lastTurn)
                {
                    lastTurn = view.TurnNumber;
                    if (lastTurn == 10) turnTen = view.Players;
                    if (lastTurn == 8)
                        foreach (var p in view.Players)
                            totals[p.Id].Personalities.Add(p.Home.Concat(p.Army).Count(c => c.Definition?.Type == CardType.Personality));
                }
                if (command.PlayerId == 0 && view.Phase == Phase.Battle && HighlanderDecisions.CountedBattle(game, command) &&
                    BattlePolicy.Assess(view) is { Satisfied: true })
                {
                    ahead++;
                    if (HighlanderDecisions.IsPass(command)) totals[0].Passes++;
                    if (row.GetProperty("hardType").GetString() is "pass" or "passAllBattles") totals[1].Passes++;
                }
                var result = game.Execute(command);
                if (!result.Accepted) throw new InvalidDataException($"{name} refused command {index - 1}");
                foreach (var e in result.Events)
                {
                    if (e.Type == "battleStarted") CloseBattle();
                    if (e.PlayerId is not int seat) continue;
                    if (e.Type == "unitDestroyed") lost[seat]++;
                    if (view.Phase == Phase.Battle && e.Type == "cardResolving")
                    {
                        // Only a standing Province can have a result. Exclude extra battlefields,
                        // post-destruction plays and reactions between battles.
                        if (view.CurrentBattleProvince is not int at || !view.Players[1 - view.ActivePlayerId].Provinces
                            .Any(q => q.Index == at && !q.Destroyed)) continue;
                        province = at;
                        attacker = view.ActivePlayerId;
                        totals[seat].Cards++;
                        cards[seat]++;
                    }
                    if (e.Type == "provinceDestroyed" && seat != attacker && province is int p &&
                        e.Message.EndsWith($"province {p + 1} was destroyed.", StringComparison.Ordinal)) fell = true;
                }
            }
            CloseBattle();
            if (Next().GetProperty("digest").GetString() != game.Digest() || lines.MoveNext()) throw new InvalidDataException(name);
            if (game.GetView(0).WinnerId != 0) continue;
            losses++;
            for (int seat = 0; seat < 2; seat++)
            {
                if (turnTen is not null) totals[seat].Hand.Add(turnTen[seat].HandCount);
                totals[seat].UnitsLost += lost[seat];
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
