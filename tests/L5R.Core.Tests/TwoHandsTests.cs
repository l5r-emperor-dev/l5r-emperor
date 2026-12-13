using L5R.Core;
using static Batch336Support;

// Issue #1540 (Mendon, 2026-12-13): Two Hands gives its player two Battle actions in a row before the opponent acts, from cards in the Kensai's unit or Strategies he performs. Played on Mirumoto
// Gobashi with the Dragon Destruction deck's cards: a Strategy he performed used to end the two actions as an ordinary one.
internal static class TwoHandsTests
{
    private const string TwoHands = "oracle-l5r-10175", Gobashi = "oracle-l5r-5087", NightingaleBlade = "oracle-l5r-5556";
    private static readonly string[] DeckStrategies = ["oracle-l5r-7656", "oracle-l5r-9020", "oracle-l5r-3513", "oracle-l5r-1880", "oracle-l5r-2342"];

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);

    public static void Run(TestRunner runner) => runner.Run("two-hands", [
        ("A Strategy Gobashi performs takes the first of Two Hands' actions, his Weapon the second; only then does the opponent get priority", StrategyThenWeapon),
        ("A Strategy another Personality performs is an ordinary action: it ends Two Hands' actions and passes priority", OtherPerformerEndsIt),
        ("A game recorded before rules revision 8 replays Gobashi's Strategy as an ordinary action, as it was played", OlderGamesAsPlayed),
    ]);

    private static (MatchEngine E, CardInstance Gobashi, CardInstance Blade, CardInstance Other) Played(int revision = MatchEngine.CurrentRulesRevision)
    {
        var s = Table(Phase.Battle, 0); s.RulesRevision = revision;
        var gobashi = Batch336Support.Add(s, Gobashi, 0, Zone.Battlefield, province: 0);
        var blade = Batch336Support.Add(s, NightingaleBlade, 0, Zone.Attached, province: 0, parent: gobashi.Id);
        var other = Batch336Support.Add(s, Gobashi, 0, Zone.Battlefield, province: 0);
        var two = Batch336Support.Add(s, TwoHands, 0, Zone.Hand);
        foreach (var id in DeckStrategies) Batch336Support.Add(s, id, 0, Zone.Hand);
        Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        var e = MatchEngine.FromTestState(s);
        var grant = e.QueryActions(0).First(o => o.Enabled && o.Command is { AbilityId: "two-hands-grant" } c && c.PerformerId == gobashi.Id);
        Check(e.Execute(grant.Command!).Accepted, "Two Hands is played on Gobashi");
        Eq(e.State.AdditionalActions.Count(g => g.PlayerId == 0), 2, "two actions are held");
        return (e, gobashi, blade, other);
    }

    // A Strategy from the hand, performed by the given Personality, that the engine offers now.
    private static GameCommand StrategyBy(MatchEngine e, CardInstance performer) =>
        e.QueryActions(0).FirstOrDefault(o => o.Enabled && o.Command is { Type: "useAbility" } c && c.PerformerId == performer.Id && e.State.Players[0].Hand.Contains(c.CardId!))?.Command
        ?? throw new Exception($"no Strategy from the hand is offered with {performer.Id} performing");

    private static void StrategyThenWeapon()
    {
        var (e, gobashi, blade, _) = Played();
        Check(e.GetView(0).HeldActions is [{ HisStrategies: true }], "the held box says his Strategies count");
        var played = e.Execute(StrategyBy(e, gobashi));
        Check(played.Accepted, $"the Strategy is played: {played.Error}");
        Eq(e.State.AdditionalActions.Count(g => g.PlayerId == 0), 1, "the Strategy took one of the two actions");
        Eq(e.State.PriorityPlayerId, 0, "the player keeps priority for the second");
        var weapon = e.QueryActions(0).First(o => o.Enabled && o.Command?.CardId == blade.Id).Command!;
        Check(e.Execute(weapon).Accepted, "the Weapon takes the second");
        Check(!e.State.AdditionalActions.Any(g => g.PlayerId == 0), "both are used");
        Eq(e.State.PriorityPlayerId, 1, "now the opponent acts");
    }

    private static void OtherPerformerEndsIt()
    {
        var (e, _, _, other) = Played();
        Check(e.Execute(StrategyBy(e, other)).Accepted, "the Strategy is played");
        Check(!e.State.AdditionalActions.Any(g => g.PlayerId == 0), "Two Hands' actions are over");
        Eq(e.State.PriorityPlayerId, 1, "priority passes");
    }

    private static void OlderGamesAsPlayed()
    {
        var (e, gobashi, _, _) = Played(revision: 7);
        Check(e.Execute(StrategyBy(e, gobashi)).Accepted, "the Strategy is played");
        Check(!e.State.AdditionalActions.Any(g => g.PlayerId == 0), "it ended the actions, as before");
        Eq(e.State.PriorityPlayerId, 1, "priority passed, as before");
    }
}
