using System.Text.Json;
using L5R.AI;
using L5R.Core;

// #1633. Interview selection only. Both locked pilots follow the human's recorded
// trajectory. The response is never used to rank the questions.
internal static class ProxyInterview
{
    public static readonly (string, Action)[] Tests =
    [
        ("proxy-interview: collect diagnosis disagreements (opt-in, set L5R_PX_INTERVIEW)", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_PX_INTERVIEW") is not { Length: > 0 } output) return;
            using var split = JsonDocument.Parse(File.ReadAllText(Path.Combine("docs", "bots", "highlander", "holdout.json")));
            string[] Files(string part) => split.RootElement.GetProperty(part).EnumerateArray().Select(e => e.GetString()!).ToArray();
            var names = Files("diagnosis");
            if (names.Intersect(Files("heldOut")).Any() || names.Distinct().Count() != names.Length ||
                names.Any(n => n != Path.GetFileName(n) || !n.EndsWith(".json", StringComparison.Ordinal)))
                throw new InvalidDataException("Invalid diagnosis split");
            Directory.CreateDirectory(output);
            int done = 0;
            Parallel.ForEach(names, new ParallelOptions { MaxDegreeOfParallelism = 6 }, name =>
            {
                var dest = Path.Combine(output, Path.ChangeExtension(name, ".jsonl"));
                if (!File.Exists(dest))
                {
                    Collect(name, dest + ".part");
                    File.Move(dest + ".part", dest);
                }
                Console.WriteLine($"  {Interlocked.Increment(ref done)}/{names.Length} diagnosis games");
            });
        })
    ];

    private static void Collect(string name, string dest)
    {
        var game = HighlanderDecisions.Load(name, out var replay);
        var proxy = BotContext.Proxy();
        var search = BotContext.Proxy(search: true);
        search.Sampler = sample => game.Sample(0, sample);
        var observer = BotContext.Contender(rules: [.. BotContext.TunedRules, .. BotContext.HardRules]);
        using var writer = File.CreateText(dest);
        for (int i = 0; i < replay.Commands.Length; i++)
        {
            var recorded = replay.Commands[i];
            if (recorded.PlayerId == 0)
            {
                var view = game.GetView(0);
                var menu = TrainingOpponent.ProxyOptions(view, game.QueryActions(0), observer);
                var left = HumanReplayCompare.Ask(game, 0, proxy, false);
                var right = HumanReplayCompare.Ask(game, 0, search, false);
                if (left is not null && right is not null && !ProxyMoves.Equivalent(view, left, right))
                {
                    var log = TrainingOpponent.ProxyLogProbabilities(menu);
                    double? Score(GameCommand c)
                    {
                        var index = Array.FindIndex(menu.Options, o => HumanReplayCompare.Key(o.Command) == HumanReplayCompare.Key(c));
                        return index < 0 ? null : log[index];
                    }
                    var gap = Score(left) - Score(right);
                    writer.WriteLine(JsonSerializer.Serialize(new
                    {
                        name,
                        i,
                        gap,
                        turn = view.TurnNumber,
                        phase = view.Phase.ToString(),
                        honor = view.Players.Select(p => p.Honor).ToArray(),
                        provinces = view.Players.Select(p => p.Provinces.Count(q => !q.Destroyed)).ToArray(),
                        left = HumanReplayCompare.Describe(game, left),
                        right = HumanReplayCompare.Describe(game, right)
                    }));
                }
                TrainingOpponent.ProxyRemember(view, recorded, observer);
            }
            if (!game.Execute(recorded).Accepted) throw new InvalidDataException($"{name} refused command {i}");
        }
    }
}
