using System.Text.Json;
using L5R.AI;
using L5R.Core;

// #1633. Training labels are attached here, never in the policy. Export numeric features,
// match indicators and the frozen comparator. Never supply the label as an extra candidate.
internal static class ProxyExport
{
    public static readonly (string, Action)[] Tests =
    [
        ("proxy-export: export diagnosis decisions for grouped validation (opt-in, set L5R_PX_OUT)", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_PX_OUT") is not { Length: > 0 } output)
            {
                Console.WriteLine("  SKIP: set L5R_PX_OUT and L5R_PX_POSITIONS");
                return;
            }
            var input = Environment.GetEnvironmentVariable("L5R_PX_POSITIONS") ?? throw new Exception("Supply the Stage 0 positions");
            if (Path.GetFullPath(input) == Path.GetFullPath(output)) throw new InvalidDataException("Use a separate output directory");
            using var split = JsonDocument.Parse(File.ReadAllText(Path.Combine("docs", "bots", "highlander", "holdout.json")));
            string[] Files(string part) => split.RootElement.GetProperty(part).EnumerateArray().Select(e => e.GetString()!).ToArray();
            var games = Files("diagnosis");
            if (games.Intersect(Files("heldOut")).Any() || games.Distinct().Count() != games.Length)
                throw new InvalidDataException("Invalid diagnosis split");
            Directory.CreateDirectory(output);
            int done = 0, choices = 0;
            Parallel.ForEach(games, new ParallelOptions { MaxDegreeOfParallelism = 3 }, name =>
            {
                var count = Export(name, input, output);
                Interlocked.Add(ref choices, count);
                int number = Interlocked.Increment(ref done);
                if (number % 10 == 0) Console.WriteLine($"  {number}/{games.Length} games");
            });
            Console.WriteLine($"  {done} diagnosis games, {choices} real choices");
        })
    ];

    // Reporting partitions are based on the action taken. The model instead sees an
    // opportunity context, e.g. equip, Favor and pass can compete at a single Action priority.
    private static string Report(MatchView view, GameCommand c, string context)
    {
        if (view.PendingDuel is not null) return context;
        if (c.AbilityId is "lobby" or "favor-cycle" or "favor-battle") return "favor";
        if (c.Type is "discardHand" or "discardProvince") return "discard";
        if (c.Type is "equip" or "proclaim") return c.Type;
        if (c.Type is "purchase" or "endDynasty" or "overlay") return "buy";
        if (c.Type is "attack" or "assignDefense" or "declareAttack" or "selectBattle" or "pass" or "passAllBattles") return context;
        if (view.Phase == Phase.Battle && c.Type is "useAbility" or "playStrategy") return "battle";
        if (view.Phase == Phase.Action && c.Type is "useAbility" or "playStrategy") return "action";
        return "other";
    }

    private static int Export(string name, string input, string output)
    {
        var file = Path.ChangeExtension(name, ".jsonl");
        var dest = Path.Combine(output, file);
        using var lines = File.ReadLines(Path.Combine(input, file)).GetEnumerator();
        JsonElement Next() => lines.MoveNext() ? JsonSerializer.Deserialize<JsonElement>(lines.Current) : throw new InvalidDataException(name);
        var header = Next();
        if (header.GetProperty("game").GetString() != name || !header.GetProperty("search").GetBoolean()) throw new InvalidDataException(name);
        var game = HighlanderDecisions.Load(name, out var replay);
        var fold = header.GetProperty("humanStronghold").GetString();
        if (string.IsNullOrEmpty(fold) || fold != game.GetView(0).Players[0].Stronghold.Definition?.Name)
            throw new InvalidDataException("Stronghold mismatch " + name);
        var memory = BotContext.Contender(rules: [.. BotContext.TunedRules, .. BotContext.HardRules]);
        int count = 0;
        using (var writer = File.CreateText(dest + ".part"))
        {
            for (int i = 0; i < replay.Commands.Length; i++)
            {
                var row = Next();
                var command = replay.Commands[i];
                if (row.GetProperty("i").GetInt32() != i || row.GetProperty("seat").GetInt32() != command.PlayerId ||
                    row.GetProperty("type").GetString() != command.Type) throw new InvalidDataException(name);
                if (command.PlayerId == 0)
                {
                    var view = game.GetView(0);
                    var decision = TrainingOpponent.ProxyOptions(view, game.QueryActions(0), memory);
                    if (!row.GetProperty("forced").GetBoolean())
                    {
                        var key = HumanReplayCompare.Key(command);
                        bool pass = HighlanderDecisions.IsPass(command);
                        bool raw = row.GetProperty("agree").GetBoolean();
                        bool hist = raw || pass && row.GetProperty("hardType").GetString() is "pass" or "passAllBattles";
                        var options = decision.Options.Select(option =>
                        {
                            var proposed = option.Command;
                            bool exact = key == HumanReplayCompare.Key(proposed);
                            bool same = exact || pass && HighlanderDecisions.IsPass(proposed);
                            // The clone is an audit only. No rejection or hidden state goes into ranking or fitting.
                            var accepted = game.Clone().Execute(proposed).Accepted;
                            return new
                            {
                                score = option.HardScore,
                                f = option.Features,
                                raw = exact,
                                hist = same,
                                eq = same || ProxyMoves.Equivalent(view, command, proposed),
                                accepted
                            };
                        }).ToArray();
                        writer.WriteLine(JsonSerializer.Serialize(new
                        {
                            game = name,
                            fold,
                            i,
                            context = decision.Family,
                            family = Report(view, command, decision.Family),
                            type = command.Type,
                            hard = new { raw, hist, eq = row.GetProperty("equivalent").GetBoolean() },
                            policyChoice = TrainingOpponent.ProxyChoice(decision),
                            options
                        }));
                        count++;
                    }
                    TrainingOpponent.ProxyRemember(view, command, memory);
                }
                if (!game.Execute(command).Accepted) throw new InvalidDataException($"{name} refused command {i}");
            }
            if (Next().GetProperty("digest").GetString() != game.Digest() || lines.MoveNext()) throw new InvalidDataException(name);
        }
        File.Move(dest + ".part", dest, true);
        return count;
    }
}
