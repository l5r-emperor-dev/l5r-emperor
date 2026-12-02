using System.Text.RegularExpressions;
using L5R.Core;
using static RegressionAssertions;

// Issue #1426 (Mendon, rules lead, 2026-12-02): "a card without attachments" is any card of a unit that has none -- a Personality without attachments, or an attached Follower, Item or Spell (an
// attachment never carries attachments of its own). Pillar Tattoo offered only Followers and bare Personalities; the audit found ten more abilities with the same narrower reading. Each case below
// drives a real ability through QueryActions and the commands the engine offers, with an enemy Personality carrying a Follower, an Item and a Spell, and a bare enemy Personality beside him.
internal static class BareCardTargetTests
{
    private const string PillarTattoo = "oracle-l5r-5956", EliteSentry = "oracle-l5r-2304", FiresOfTurmoil = "oracle-l5r-10552", Samurai = "oracle-l5r-3636";

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null, string? parent = null) => Batch336Support.Add(s, def, owner, zone, bowed, province, parent);

    public static void Run(TestRunner runner) => runner.Run("bare-card-targets", [
        ("Pillar Tattoo: an Earth Tattooed Monk may bow an attached Follower, Item or Spell, or a bare Personality, at the battlefield; not a Personality with attachments, nor anything at home", PillarTattoo_),
        ("Elite Sentry: 'Destroy a target enemy card without attachments' offers the attached Follower, Item and Spell and the bare Personality, and destroys an Item", EliteSentry_),
        ("Fires of Turmoil: 'Target a card without attachments' offers the attached Follower, Item and Spell and the bare Personality", FiresOfTurmoil_),
        ("Audit: no target rule in Core reads 'a card without attachments' as only a Follower or a Personality without attachments", NoNarrowReading),
    ]);

    // An enemy unit at the battlefield: a Personality carrying a Follower, an Item and a Spell; and a bare enemy Personality.
    // Presence still applies (Mendon, issue #1426): the same kinds of card at home -- a bare Personality, and an Item and a Spell on another Personality -- are not at the battlefield and are never offered.
    private sealed record Enemy(CardInstance Equipped, CardInstance Follower, CardInstance Item, CardInstance Spell, CardInstance Bare, string[] AtHome)
    {
        public string[] Bare_ => [Follower.Id, Item.Id, Spell.Id, Bare.Id];
    }

    private static Enemy EnemyUnits(MatchState s, int owner)
    {
        var equipped = Add(s, Samurai, owner, Zone.Battlefield, province: 0);
        var home = Add(s, Samurai, owner, Zone.Home);
        var homeBare = Add(s, Samurai, owner, Zone.Home);
        string[] atHome = [homeBare.Id, Add(s, "training-item", owner, Zone.Attached, parent: home.Id).Id, Add(s, "training-spell", owner, Zone.Attached, parent: home.Id).Id];
        return new(equipped, Add(s, "training-follower", owner, Zone.Attached, province: 0, parent: equipped.Id), Add(s, "training-item", owner, Zone.Attached, province: 0, parent: equipped.Id),
            Add(s, "training-spell", owner, Zone.Attached, province: 0, parent: equipped.Id), Add(s, Samurai, owner, Zone.Battlefield, province: 0), atHome);
    }

    private static void Offers(ActionOption option, Enemy enemy, string what)
    {
        var targets = option.TargetIds ?? [];
        Check(enemy.Bare_.All(targets.Contains) && !targets.Contains(enemy.Equipped.Id), $"{what}: the Follower, Item, Spell and bare Personality, not the equipped one; offered {string.Join(",", targets)}");
        Check(!enemy.AtHome.Any(targets.Contains), $"{what}: presence -- nothing at home is offered; offered {string.Join(",", targets)}");
    }

    private static void PillarTattoo_()
    {
        var s = Batch336Support.Table(Phase.Battle, 1);
        var monk = Add(s, Samurai, 1, Zone.Battlefield, province: 0);
        foreach (var k in new[] { "Tattooed", "Monk", "Earth" }) monk.GrantedKeywords.Add(new(k, "test-fixture", GrantDuration.Permanent));
        var enemy = EnemyUnits(s, 0);
        var card = Add(s, PillarTattoo, 1, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        Accept(e, Batch336Support.Use(e, 1, EmperorP4Abilities.PillarTattoo, card.Id, performerId: monk.Id));
        var choices = e.QueryActions(1).Where(a => a.Type == "chooseEffect").Select(a => a.Command!.Choice!).ToArray();
        Check(enemy.Bare_.All(id => choices.Contains("bow-" + id)) && !choices.Contains("bow-" + enemy.Equipped.Id), "every card without attachments may be bowed: " + string.Join(",", choices));
        Check(!enemy.AtHome.Any(id => choices.Contains("bow-" + id)), "presence: nothing at home may be bowed: " + string.Join(",", choices));
        // Issue #1428: each answer names the card it bows, so a client can take a click on that card on the table (the attached Spell included).
        Check(e.QueryActions(1).Where(a => a.Type == "chooseEffect" && a.Command!.Choice!.StartsWith("bow-", StringComparison.Ordinal))
            .All(a => a.DecisionCandidateIds is [var id] && a.Command!.Choice == "bow-" + id), "each bow answer names its card");
        Accept(e, new GameCommand("chooseEffect", 1, e.Version, Choice: "bow-" + enemy.Spell.Id));
        Check(e.State.Cards[enemy.Spell.Id].Bowed && !e.State.Cards[enemy.Equipped.Id].Bowed, "the Spell bowed, not its Personality");
    }

    private static void EliteSentry_()
    {
        var s = Batch336Support.Table(Phase.Battle, 1);
        var lord = Add(s, Samurai, 1, Zone.Battlefield, province: 0);
        var sentry = Add(s, EliteSentry, 1, Zone.Attached, province: 0, parent: lord.Id);
        var enemy = EnemyUnits(s, 0);
        var e = MatchEngine.FromTestState(s);
        var option = Batch336Support.Enabled(e, 1, "elite-sentry-destroy", sentry.Id);
        Offers(option, enemy, "Elite Sentry");
        Accept(e, option.Command! with { TargetId = enemy.Item.Id });
        Batch336Support.RunUntil(e, () => e.State.Cards[enemy.Item.Id].Zone != Zone.Attached);
        Check(e.State.Cards[enemy.Item.Id].Zone != Zone.Attached && e.State.Cards[enemy.Equipped.Id].Zone == Zone.Battlefield, "the Item destroyed, its Personality stays");
    }

    private static void FiresOfTurmoil_()
    {
        var s = Batch336Support.Table(Phase.Battle, 1);
        Add(s, Samurai, 1, Zone.Battlefield, province: 0);
        var enemy = EnemyUnits(s, 0);
        var card = Add(s, FiresOfTurmoil, 1, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        Offers(Batch336Support.Enabled(e, 1, "fires-of-turmoil", card.Id), enemy, "Fires of Turmoil");
    }

    // The narrower reading this issue removed: "type == CardType.Follower || ... Personality && !HasAttachments" with no Item or Spell alongside. Core's every target rule is read for it.
    private static void NoNarrowReading()
    {
        var narrow = new Regex(@"Follower[^;\n]{0,90}\|\|[^;\n]{0,60}(personality|CardType\.Personality)[^;\n]{0,40}!HasAttachments", RegexOptions.Compiled);
        var found = Directory.GetFiles(Path.Combine(Batch336Support.RepoRoot(), "src", "L5R.Core"), "*.cs")
            .SelectMany(f => File.ReadAllLines(f).Select((line, i) => (File: Path.GetFileName(f), Line: i + 1, Text: line)))
            .Where(l => narrow.IsMatch(l.Text) && !l.Text.Contains("CardType.Item", StringComparison.Ordinal) && !l.Text.Contains("Personality without attachments, or ", StringComparison.Ordinal)
                && !l.Text.Contains("printed: \"a Follower, or Personality without attachments\"", StringComparison.Ordinal)).ToArray(); // a card that names those two kinds itself
        Check(found.Length == 0, "target rules reading 'without attachments' as Follower or bare Personality only: " + string.Join("; ", found.Select(l => $"{l.File}:{l.Line}")));
    }
}
