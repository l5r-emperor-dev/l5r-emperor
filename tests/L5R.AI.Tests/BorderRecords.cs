using System.Collections.Concurrent;
using L5R.AI;
using L5R.Core;

// Issue #1774: when Border Keep's two abilities are used in the diagnosis games (never the held-out fifth), by the player and by an arm's rules alone (no search) on the same turns. Opt-in.
//   L5R_BORDER_RULES=<rule,rule>  the Contender's tuned rules plus these     dotnet run -c Release --project tests/L5R.AI.Tests -- --filter border-records
internal static class BorderRecords
{
    public static readonly (string, Action)[] Tests =
    [
        ("border-records: Border Keep's uses in the recorded games and by an arm's rules (opt-in, set L5R_BORDER_RULES; see BorderRecords.cs)", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_BORDER_RULES") is null) { Console.WriteLine("  SKIP: set L5R_BORDER_RULES"); return; }
            var rows = new ConcurrentBag<(int Seat, int Turn, string Ability, bool Used, bool Would)>();
            Parallel.ForEach(HighlanderDecisions.GamesFrom(), new ParallelOptions { MaxDegreeOfParallelism = 6 }, name => { foreach (var r in Of(name)) rows.Add(r); });
            foreach (var g in rows.GroupBy(r => (r.Seat, r.Ability, Turn: Math.Min(r.Turn, 5))).OrderBy(g => g.Key))
                Console.WriteLine($"  {(g.Key.Seat == 0 ? "Mendon" : "bot"),-6} {g.Key.Ability,-12} turn {g.Key.Turn}{(g.Key.Turn == 5 ? "+" : " ")} chances {g.Count(),4}  used {g.Count(r => r.Used),4}  arm {g.Count(r => r.Would),4}  both {g.Count(r => r.Used && r.Would),4}  same answer {100 * g.Count(r => r.Used == r.Would) / g.Count(),3}%");
        })
    ];

    // One row for each own turn and ability: the state is where the player used it, or, if not, the turn's last Action-phase decision at which it was still offered.
    private static List<(int Seat, int Turn, string Ability, bool Used, bool Would)> Of(string name)
    {
        var rows = new List<(int, int, string, bool, bool)>(); var game = HighlanderDecisions.Load(name, out var replay); var rules = HighlanderDecisions.RulesFrom("L5R_BORDER_RULES");
        var open = new Dictionary<string, (int Seat, int Turn, bool Would)>(); var at = -1;
        void Close() { foreach (var (ability, o) in open) rows.Add((o.Seat, o.Turn, ability, false, o.Would)); open.Clear(); }
        foreach (var c in replay.Commands)
        {
            if (game.TurnNumber != at) { Close(); at = game.TurnNumber; }
            if (game.Phase == Phase.Action && game.GetView(c.PlayerId) is var v && v.ActivePlayerId == c.PlayerId)
                foreach (var offer in game.QueryActions(c.PlayerId).Where(a => a.Enabled && a.Command?.AbilityId is "border-first" or "border-game").DistinctBy(a => a.Command!.AbilityId))
                {
                    var ability = offer.Command!.AbilityId!; var bot = BotContext.Contender(rules: [.. BotContext.TunedRules, .. rules]);
                    var pass = game.QueryActions(c.PlayerId).Where(a => a.Enabled && a.Type == "pass");
                    var would = TrainingOpponent.Choose(v, [offer, .. pass], bot).Command?.AbilityId == ability; var turn = v.Players.Single(p => p.Id == c.PlayerId).TurnsTaken;
                    if (c.AbilityId == ability) { rows.Add((c.PlayerId, turn, ability, true, would)); open.Remove(ability); } else open[ability] = (c.PlayerId, turn, would);
                }
            if (!game.Execute(c).Accepted) break;
        }
        Close(); return rows;
    }
}
