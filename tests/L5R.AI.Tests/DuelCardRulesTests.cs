using L5R.AI;
using L5R.Core;

// Issue #1677 (Highlander stage 5): three interview positions, each asked without the rule (the move Mendon ruled out) and with it. The Action search is off, so the rules alone decide, and so is hlSpare, which answers Q20 by itself.
internal static class DuelCardRulesTests
{
    public static readonly (string, Action)[] Tests =
    [
        ("hlDuel: at interview position Q20 the Ring of Air is not spent as a focus", () => Avoids("hlDuel", "practice-20261206-174344-167.l5r", 87, "focus card=Ring of Air")),
        ("hlRedraw: at interview position Q13 Contemplate the Void is not bought with one Personality and a playable hand", () => Avoids("hlRedraw", "practice-20261202-092207-954.l5r", 47, "equip card=Contemplate the Void")),
        ("hlLoad: at interview position Q15 the only Personality gets no fourth attachment against a free send-home", () => Avoids("hlLoad", "practice-20261130-135218.l5r", 61, "target=Asahina Yasutora")),
    ];

    private static void Avoids(string rule, string file, int at, string barred)
    {
        var game = HighlanderDecisions.Load(file, out var replay);
        foreach (var command in replay.Commands.Take(at)) if (!game.Execute(command).Accepted) throw new Exception($"the replay is refused before command {at}: {command.Type}");
        string Move(params string[] rules)
        {
            var bot = BotContext.Highlander(["-hlAct", "-hlKeep", "-hlRedraw", "-hlLoad", "-hlSpare", "-hlMore", .. rules]); bot.Sampler = sample => game.Sample(1, sample);
            return HumanReplayCompare.Ask(game.Clone(), 1, bot, roundTrip: false) is { } answer ? HumanReplayCompare.Describe(game, answer) : "(none)";
        }
        var (without, with) = (Move(), Move(rule));
        if (!without.Contains(barred)) throw new Exception($"the position no longer tests {rule}: without it the bot plays {without}");
        if (with == "(none)" || with.Contains(barred)) throw new Exception($"with {rule} the bot plays {with}");
    }
}
