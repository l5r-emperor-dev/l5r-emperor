using L5R.Core;
using static Batch336Support;

// Issue #1382: Mendon used Yasuki Makoto's "Economic Home Battle" ability with no unit at the battle. Comprehensive Rules, Rules of Presence and Location: a Home ability "may be used when
// the card it is on is home, ignoring the second part of the Rule of Location, but not necessarily the first part, nor the Rule of Presence"; "Even if [the card] is home / not at the current
// battlefield" ignores only that same part. Only Absent actions, "even if you control no units at the current battlefield", and a Battle action whose costs or effects move, create or bring
// into play the player's own units at the current battlefield are free of the Rule of Presence.
internal static class HomePresenceTests
{
    public static void Run(TestRunner runner) => runner.Run("home-presence", [
        ("Home Battle and 'even if at home / not at the current battlefield' need presence: Yasuki Makoto, Moto Isul (both), Shinjo Junpei, Asahina Munefusa, Incite the Phantoms and Sudden Guardian are refused with no unit at the battle and offered from home once the player has one", HomeNeedsPresence),
        ("The Rules of Presence' own exceptions still need no unit at the battle: Kitsu Miro (Home Battle that creates a Personality there), Lao-she (Home Battle that moves him there if opposed), Yasuki Palaces ('even if you control no units')", ExceptionsStillAbsent),
    ]);

    private static void Check(bool ok, string message) => Batch336Support.Check(ok, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null, string? parent = null) => Batch336Support.Add(s, def, owner, zone, bowed, province, parent);

    private const string NoPresence = "You need a unit at the current battlefield.";

    // The deck-playable card printing the ability.
    private static string Def(string ability) =>
        CardCatalog.PlayableFromDecks.Where(c => (c.Abilities ?? []).Contains(ability)).Select(c => c.Id).OrderBy(i => i, StringComparer.Ordinal).First();

    // Player 1 attacks province 0 with one Personality; player 0 (the Defender, holding priority) has the card under test at home and, when `present`, a Personality at the battle.
    private static (MatchState S, CardInstance Card, CardInstance Attacker) Battle(string ability, bool present)
    {
        var s = Table(Phase.Battle, 1); s.PriorityPlayerId = 0;
        var attacker = Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        Add(s, "training-lion-samurai", 1, Zone.Home);
        if (present) Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0);
        Add(s, "training-crane-veteran", 0, Zone.Home);
        CardInstance card;
        if (ability is "incite-phantoms-bow" or "sudden-guardian-move")
        {
            // A Spell on a Shugenja at home, performed by a Spirit at home.
            var shugenja = Add(s, "training-crane-samurai", 0, Zone.Home);
            shugenja.GrantedKeywords.Add(new("Shugenja", "test", GrantDuration.Permanent));
            shugenja.GrantedKeywords.Add(new("Water", "test", GrantDuration.Permanent));
            card = Add(s, Def(ability), 0, Zone.Attached, parent: shugenja.Id);
            var spirit = Add(s, "training-crane-veteran", 0, Zone.Home);
            spirit.GrantedKeywords.Add(new("Spirit", "test", GrantDuration.Permanent));
        }
        else card = Add(s, Def(ability), 0, Zone.Home);
        return (s, card, attacker);
    }

    private static string Reasons(MatchEngine e, string ability, string cardId) =>
        string.Join("; ", Options(e, 0, ability, cardId).Select(a => $"[{(a.Enabled ? "on" : "off")}] {a.Reason}"));

    private static void HomeNeedsPresence()
    {
        var failures = new List<string>();
        foreach (var ability in new[] { "makoto-lock", "isul-bow", "isul-straighten", "junpei-attack", "munefusa-move", "incite-phantoms-bow", "sudden-guardian-move" })
        {
            var (s, card, attacker) = Battle(ability, present: false);
            var e = MatchEngine.FromTestState(s);
            var offered = Options(e, 0, ability, card.Id);
            if (offered.Any(a => a.Enabled)) failures.Add($"{ability}: offered with no unit at the battle ({Reasons(e, ability, card.Id)})");
            else if (!offered.Any(a => a.Reason == NoPresence)) failures.Add($"{ability}: not refused for presence ({Reasons(e, ability, card.Id)})");
            // A submitted command is refused too, whatever the client shows.
            var submitted = e.Execute(new GameCommand("useAbility", 0, e.Version, CardId: card.Id, AbilityId: ability, TargetId: attacker.Id));
            if (submitted.Accepted) failures.Add($"{ability}: a submitted command was accepted with no unit at the battle");

            (s, card, _) = Battle(ability, present: true);
            e = MatchEngine.FromTestState(s);
            if (!CanUse(e, 0, ability, card.Id)) failures.Add($"{ability}: not offered from home with a unit at the battle ({Reasons(e, ability, card.Id)})");
        }
        Check(failures.Count == 0, string.Join(" | ", failures));
    }

    private static void ExceptionsStillAbsent()
    {
        var failures = new List<string>();
        foreach (var ability in new[] { "miro-create", "tfp-laoshe-move" })
        {
            var (s, card, _) = Battle(ability, present: false);
            var e = MatchEngine.FromTestState(s);
            if (!CanUse(e, 0, ability, card.Id)) failures.Add($"{ability}: not offered from home with no unit at the battle ({Reasons(e, ability, card.Id)})");
        }
        // Yasuki Palaces is a Stronghold: the Defender's own, with Gold to pay its 3.
        var p = Table(Phase.Battle, 1); p.PriorityPlayerId = 0;
        var attacking = Add(p, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        var stronghold = p.Cards.Values.First(c => c.OwnerId == 0 && c.Zone == Zone.Stronghold);
        stronghold.DefinitionId = Def("yasuki-palaces-move");
        for (var i = 0; i < 3; i++) Add(p, "training-farm", 0, Zone.Home);
        var palaces = MatchEngine.FromTestState(p);
        if (!CanUse(palaces, 0, "yasuki-palaces-move", stronghold.Id)) failures.Add($"yasuki-palaces-move: not offered with no unit at the battle ({Reasons(palaces, "yasuki-palaces-move", stronghold.Id)})");
        Check(failures.Count == 0, string.Join(" | ", failures));
        Check(attacking.Zone == Zone.Battlefield, "fixture");
    }
}
