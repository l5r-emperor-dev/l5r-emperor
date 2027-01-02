using L5R.AI;
using L5R.Core;

// Issue #1856, at positions of Mendon's games against Hard. hlRide: in the Min-Hee game (turn 9) her Cavalry unit of 19 faces Provinces of 9 and 27 Force of Infantry and no Cavalry: without the rule
// Hard does not attack; with it, it declares. hlStay: on turn 8 of another game a 4 Force Cavalry unit faces 10: the search weighs "no defence" exactly as defending, because its playout rode out
// after all; with the rule it stays home. A last stand still defends.
internal static class PressTests
{
    private const string MinHee = "practice-20261231-202709-145.l5r", FalsePath = "practice-20261231-200244-879.l5r";

    public static readonly (string, Action)[] Tests =
    [
        ("hlRide: Cavalry that beats a Province attacks past Infantry it need not meet", () => Differs(ToAttack(At(MinHee, 9, Phase.Action)), "hlRide", "pass", "declareAttack")),
        ("hlStay: a lone Cavalry unit that cannot hold stays home", () => Differs(At(FalsePath, 8, Phase.DefenseAssignment), "hlStay", "assignDefense", "pass")),
        ("hlStay: a last stand is still made", () => { if (Move(At(MinHee, 14, Phase.DefenseAssignment), "hlStay") is var move and not "assignDefense") throw new Exception($"the last stand became {move}"); }),
    ];

    private static MatchEngine At(string name, int turn, Phase phase)
    {
        var game = HighlanderDecisions.Load(name, out var replay);
        foreach (var command in replay.Commands)
        {
            if (game.TurnNumber == turn && game.Phase == phase && command.PlayerId == 1) return game;
            if (!game.Execute(command).Accepted) break;
        }
        throw new Exception($"{name} never reaches the bot's {phase} on turn {turn}");
    }

    /// <summary>Both players pass the Action phase, so the attack is declared with the units as they stand.</summary>
    private static MatchEngine ToAttack(MatchEngine game)
    {
        for (var n = 0; n < 10 && game.Phase == Phase.Action; n++)
        {
            var seat = game.PendingChoicePlayerId ?? game.PriorityPlayerId;
            if (!game.Execute(game.QueryActions(seat).First(a => a.Enabled && a.Type == "pass").Command!).Accepted) break;
        }
        return game.Phase == Phase.AttackDeclaration ? game : throw new Exception($"passing ended in {game.Phase}");
    }

    private static string Move(MatchEngine game, params string[] rules)
    {
        var bot = BotContext.Highlander(["lkT=120", "lkTD=120", .. rules]); bot.Sampler = sample => game.Sample(1, sample); // limits no CI machine reaches: the values decide
        return HumanReplayCompare.Ask(game.Clone(), 1, bot, roundTrip: false)?.Type ?? "nothing";
    }

    private static void Differs(MatchEngine game, string rule, string without, string with)
    {
        var (before, after) = (Move(game, "-" + rule), Move(game, rule));
        if (before != without) throw new Exception($"the position no longer tests {rule}: without it the bot plays {before}");
        if (after != with) throw new Exception($"with {rule} the bot plays {after}, not {with}");
    }
}
