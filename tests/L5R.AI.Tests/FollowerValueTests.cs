using L5R.AI;
using L5R.Core;

// Issue #1820 (Mendon, 2026-12-31): one more attachment on a Personality against the next Personality, on the game he described ("Shinjo Min-Hee is overloaded but the bot also bowed her
// to take the favor instead of pressing its advantage"). Each position is asked without the rule (the bot does what he ruled out) and with it. The Action search is off, so the rules decide.
internal static class FollowerValueTests
{
    private const string Game = "practice-20261231-202709-145.l5r";

    public static readonly (string, Action)[] Tests =
    [
        ("hlMore: the only Personality, with eight attachments, does not get a ninth", () => Differs("hlMore", 121, "equip")),
        ("hlFavor: the only unit that beats a Province is not bowed for the Favor, and the search does not weigh it", NotForTheFavor),
        ("hlSpread: with two Personalities the attachment goes to the one with fewer", Spreads),
    ];

    private static MatchEngine At(int at)
    {
        var game = HighlanderDecisions.Load(Game, out var replay);
        foreach (var command in replay.Commands.Take(at)) if (!game.Execute(command).Accepted) throw new Exception($"the replay is refused before command {at}: {command.Type}");
        return game;
    }

    private static string Move(MatchEngine game, params string[] rules)
    {
        var bot = BotContext.Highlander(["-hlAct", "-hlLoad", "-lobby", "-hlSpread", "-hlMore", "-hlFavor", .. rules]); bot.Sampler = sample => game.Sample(1, sample);
        return HumanReplayCompare.Ask(game.Clone(), 1, bot, roundTrip: false) is { } answer ? HumanReplayCompare.Describe(game, answer) : "(none)";
    }

    private static void Differs(string rule, int at, string barred)
    {
        var game = At(at); var (without, with) = (Move(game), Move(game, rule));
        if (!without.Contains(barred)) throw new Exception($"the position no longer tests {rule}: without it the bot plays {without}");
        if (with == "(none)" || with.Contains(barred)) throw new Exception($"with {rule} the bot plays {with}");
    }

    /// <summary>The search chose this Lobby in the game, so its log is read: every move it weighed is named there.</summary>
    private static void NotForTheFavor()
    {
        var game = At(123);
        string Weighed(params string[] rules)
        {
            var bot = BotContext.Highlander(["lkT=60", "hlActN=1", .. rules]); bot.Sampler = sample => game.Sample(1, sample);
            HumanReplayCompare.Ask(game.Clone(), 1, bot, roundTrip: false);
            return string.Join("\n", bot.LookLog);
        }
        var (without, with) = (Weighed("-hlFavor"), Weighed("hlFavor"));
        if (!without.Contains("lobby")) throw new Exception($"the position no longer tests hlFavor: without it the search weighs {without}");
        if (with.Contains("lobby")) throw new Exception($"with hlFavor the search weighs {with}");
    }

    private static void Spreads()
    {
        var state = At(30).State;
        state.Cards["spread-second"] = new CardInstance { Id = "spread-second", DefinitionId = "training-lion-samurai", OwnerId = 1, Zone = Zone.Home, FaceUp = true };
        var game = MatchEngine.FromTestState(state);
        var (without, with) = (Move(game), Move(game, "hlSpread"));
        if (!without.Contains("target=Shinjo Min-Hee")) throw new Exception($"the position no longer tests hlSpread: without it the bot plays {without}");
        if (!with.StartsWith("equip") || with.Contains("target=Shinjo Min-Hee")) throw new Exception($"with hlSpread the bot plays {with}");
    }
}
