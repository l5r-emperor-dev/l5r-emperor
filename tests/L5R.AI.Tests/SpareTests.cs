using L5R.AI;
using L5R.Core;

// Issue #1773: which cards hlSpare keeps out of a duel, and hlSpare and hlWon at positions of Mendon's thirty decisions. A duel inside a battle must not be handed to the search, which overruled the rule at T18.
internal static class SpareTests
{
    public static readonly (string, Action)[] Tests =
    [
        ("hlSpare: a card that bows a Personality, a Ring and an item that draws are kept; a card that only adds Force is a focus", () =>
        {
            foreach (var (name, kept) in new[] { ("Revenge", true), ("Ring of Air", true), ("Discovering a Conspiracy", true), ("Celestial Sword of the Dragon", true), ("Void Tattoo", false) })
                if (CardCatalog.Cards.Values.First(c => c.Name == name) is var card && TrainingOpponent.WorthMoreThanAFocus(card) != kept) throw new Exception($"{name}: wanted {(kept ? "kept" : "a focus")}");
        }),
        ("hlSpare: at T18 the lost duel is struck, not focused by the search", () => Expect("practice-20261212-231344-951.json", 127, c => c.Type == "strike", "hlSpare")),
        ("hlSpare: at T7 the focus comes from the deck", () => Expect("practice-20261206-181003-298.json", 97, c => c is { Type: "focus", Choice: "deck" }, "hlSpare")),
        ("hlWon: at T12, 9 Force against 2, no card is used up", () => Expect("practice-20261129-232249.json", 158, c => c.Type is "pass" or "passAllBattles", "hlWon")),
    ];

    private static void Expect(string name, int at, Func<GameCommand, bool> wanted, params string[] rules)
    {
        var game = HighlanderDecisions.Load(name, out var replay);
        foreach (var command in replay.Commands.Take(at)) if (!game.Execute(command).Accepted) throw new Exception($"the replay is refused before command {at}: {command.Type}");
        var bot = BotContext.Highlander(rules); bot.Sampler = sample => game.Sample(0, sample);
        var answer = HumanReplayCompare.Ask(game, 0, bot, roundTrip: false);
        if (answer is null || !wanted(answer)) throw new Exception($"got {(answer is null ? "nothing" : HumanReplayCompare.Describe(game, answer))}");
    }
}
