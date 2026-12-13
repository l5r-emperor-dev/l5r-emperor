using L5R.Core;
using static Batch336Support;

// Issue #1538 (Mendon, 2026-12-12 and 2026-12-13): "If a trait doesn't say 'may' it is not optional", and with no legal target an automatic effect does not resolve and is skipped. A trait
// that needs a choice (Thick Marsh's enemy card) stays in its window with its own picker, but its controller may not pass the window while it can be used.
internal static class MandatoryChoiceTraitTests
{
    private const string ThickMarsh = "oracle-l5r-8445";

    public static void Run(TestRunner runner) => runner.Run("mandatory-choice-traits", [
        ("Thick Marsh with an enemy card at the battlefield: the pass is listed disabled, a pass is refused, and the bow resolves", MustResolve),
        ("Thick Marsh with no enemy card at the battlefield: the trait is not offered and the window is passed, so it does not resolve", SkippedWithoutTarget),
        ("A game recorded before rules revision 7 may still pass the trait, as it was played", OlderGamesMayPass),
    ]);

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);

    private static (MatchEngine E, CardInstance? Enemy) Played(bool enemyHere, int revision = MatchEngine.CurrentRulesRevision)
    {
        var s = Table(Phase.Battle, 0); s.RulesRevision = revision;
        Batch336Support.Add(s, "training-water-personality", 0, Zone.Battlefield, province: 0);
        var marsh = Batch336Support.Add(s, ThickMarsh, 0, Zone.Hand);
        var enemy = enemyHere ? Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0) : null;
        Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 1);
        var e = MatchEngine.FromTestState(s);
        var played = e.Execute(new GameCommand("playStrategy", 0, e.Version, CardId: marsh.Id));
        Check(played.Accepted, $"Thick Marsh played: {played.Error}");
        return (e, enemy);
    }

    private static ActionOption? PassOption(MatchEngine e) => e.QueryActions(0).FirstOrDefault(o => o.Type == "declineReaction");

    private static void MustResolve()
    {
        var (e, enemy) = Played(enemyHere: true);
        Check(e.State.PendingChoice?.Type == "entryReaction", "the entry window is open");
        var pass = PassOption(e);
        Check(pass is { Enabled: false } && pass.Reason!.Contains("not optional", StringComparison.Ordinal), $"the pass is listed disabled with its reason: {pass?.Reason}");
        var refused = e.Execute(new GameCommand("declineReaction", 0, e.Version));
        Check(!refused.Accepted && refused.Error!.Contains("Thick Marsh", StringComparison.Ordinal), $"a pass is refused: {refused.Error}");
        var offer = e.QueryActions(0).First(o => o.Enabled && o.Command?.AbilityId == "thick-marsh-entry");
        Check(e.Execute(offer.Command! with { TargetId = enemy!.Id }).Accepted, "the bow is accepted");
        Check(e.State.Cards[enemy.Id].Bowed, "the enemy card at the battlefield was bowed");
    }

    private static void SkippedWithoutTarget()
    {
        var (e, _) = Played(enemyHere: false);
        var bowedBefore = e.State.Cards.Values.Where(c => c.OwnerId == 1 && c.Bowed).Select(c => c.Id).ToHashSet();
        Check(!e.QueryActions(0).Any(o => o.Enabled && o.Command?.AbilityId == "thick-marsh-entry"), "with no enemy card there, the trait is not offered");
        if (e.State.PendingChoice?.Type == "entryReaction")
        {
            Check(PassOption(e) is { Enabled: true }, "the window may be passed");
            Check(e.Execute(new GameCommand("declineReaction", 0, e.Version)).Accepted, "the pass is accepted");
        }
        Check(e.State.Cards.Values.Where(c => c.OwnerId == 1 && c.Bowed).All(c => bowedBefore.Contains(c.Id)), "nothing was bowed");
    }

    private static void OlderGamesMayPass()
    {
        var (e, enemy) = Played(enemyHere: true, revision: 6);
        Check(PassOption(e) is { Enabled: true }, "the pass is offered as it was");
        Check(e.Execute(new GameCommand("declineReaction", 0, e.Version)).Accepted, "and accepted");
        Check(!e.State.Cards[enemy!.Id].Bowed, "the trait did not resolve");
    }
}
