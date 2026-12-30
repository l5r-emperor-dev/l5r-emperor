using L5R.AI;
using L5R.Core;

// Issue #1695 (Highlander stage 6), at positions of Mendon's thirty decisions. hlWhy: at T8 two units of 2 Force face an army of 24 and the search sent one of them; nothing the bot could send
// beats what can defend, so it does not attack; at T27 its two units beat the lone 0-Force defender and it still does. hlCav: at T22 every unit is Cavalry, so the Infantry step sends nobody.
internal static class AttackReasonTests
{
    public static readonly (string, Action)[] Tests =
    [
        ("hlWhy: at T8 no army beats the defenders, so there is no attack", () => Expect("practice-20261126-083205.json", 71, "pass", "hlWhy")),
        ("hlWhy: at T27 the army beats the lone defender, so the attack is still made", () => Expect("practice-20261210-095729-210.json", 44, "declareAttack", "hlWhy")),
        ("hlCav: at T22 the whole army is Cavalry, so the Infantry step passes", () => Expect("practice-20261124-115409.json", 214, "pass", "hlCav")),
        ("hlAim: at T13 every Province has the same Strength, so the attack goes to the one with the face-up Personality, not the first", () =>
            Expect("practice-20261204-214551-346.json", 45, "attack", a => a.Assignments!.Values.All(p => p == 1), "hlAim")),
        ("hlAim: with every attack valued alike (none razes on paper), the army goes to the Province with the face-up Personality, as Mendon's did, not to the first of the row (issue #1740)", () =>
            Expect("practice-20261209-163739-292.json", 37, "attack", a => a.Assignments!.Values.All(p => p == 3), "hlAim")),
    ];

    private static void Expect(string name, int at, string wanted, params string[] rules) => Expect(name, at, wanted, _ => true, rules);
    private static void Expect(string name, int at, string wanted, Func<GameCommand, bool> also, params string[] rules)
    {
        var game = HighlanderDecisions.Load(name, out var replay);
        foreach (var command in replay.Commands.Take(at)) if (!game.Execute(command).Accepted) throw new Exception($"the replay is refused before command {at}: {command.Type}");
        var bot = BotContext.Highlander(rules); bot.Sampler = sample => game.Sample(0, sample);
        var answer = HumanReplayCompare.Ask(game, 0, bot, roundTrip: false);
        if (answer?.Type != wanted || !also(answer)) throw new Exception($"wanted {wanted}, got {(answer is null ? "nothing" : HumanReplayCompare.Describe(game, answer))}");
    }
}
