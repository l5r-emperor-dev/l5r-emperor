using L5R.Core;
using static Batch336Support;

// Issue #1546 (Mendon, 2026-12-14): Ring of Earth's "if there were ever any enemy units at that battlefield" counts an enemy unit destroyed by a battle action before the resolution. With Pass all
// battles taken, the after-battle recruit window opens and holds the player, as every window but the Engage Reactions does.
internal static class RingOfEarthOpposedTests
{
    private const string RingOfEarth = "oracle-l5r-6334";

    public static void Run(TestRunner runner) => runner.Run("ring-of-earth-opposed", [
        ("The enemy unit is destroyed by an Attack during the battle, the player takes Pass all battles and wins: Ring of Earth's window opens and holds the pass", DestroyedEnemyStillCounts),
        ("No enemy unit was ever at the battlefield: no recruit", NeverOpposed),
        ("A game recorded before rules revision 9 replays with the armies at the resolution, as it was played", OlderGamesAsPlayed),
    ]);

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);

    // Player 0 attacks two battlefields; at the first, an enemy courtier (Force 2) faces his veteran and its Melee 2 Weapon.
    private static (MatchEngine E, CardInstance Ring, CardInstance Weapon, CardInstance? Foe) Battle(bool foe, int revision = MatchEngine.CurrentRulesRevision)
    {
        var s = Table(Phase.Battle, 0); s.RulesRevision = revision; s.UnresolvedBattlefields = [0, 1];
        var ring = Batch336Support.Add(s, RingOfEarth, 0, Zone.Hand);
        var veteran = Batch336Support.Add(s, "training-lion-veteran", 0, Zone.Battlefield, province: 0);
        var weapon = Batch336Support.Add(s, "training-weapon-with-attack", 0, Zone.Attached, province: 0, parent: veteran.Id);
        Batch336Support.Add(s, "training-lion-veteran", 0, Zone.Battlefield, province: 1);
        var enemy = foe ? Batch336Support.Add(s, "training-crane-courtier", 1, Zone.Battlefield, province: 0) : null;
        return (MatchEngine.FromTestState(s), ring, weapon, enemy);
    }

    // The enemy is destroyed by the Weapon's Attack, the opponent passes, and the player takes Pass all battles: the battle resolves as won.
    private static void KillThenPassAll(MatchEngine e, CardInstance weapon, CardInstance foe)
    {
        Check(e.Execute(new GameCommand("useAbility", 0, e.Version, CardId: weapon.Id, TargetId: foe.Id, AbilityId: "training-weapon-attack")).Accepted, "the Attack is accepted");
        Eq(e.State.Cards[foe.Id].Zone, Zone.Dead, "the enemy unit was destroyed");
        if (e.State.PriorityPlayerId == 1) Check(e.Execute(new GameCommand("pass", 1, e.Version)).Accepted, "the opponent passes");
        Check(e.Execute(new GameCommand("passAllBattles", 0, e.Version)).Accepted, "Pass all battles is taken");
    }

    private static bool RecruitOffered(MatchEngine e, CardInstance ring) =>
        e.State.PendingChoice?.Type == "battleRecruit" && e.QueryActions(0).Any(o => o.Enabled && o.Command is { AbilityId: "ring-of-earth-recruit" } c && c.CardId == ring.Id);

    private static void DestroyedEnemyStillCounts()
    {
        var (e, ring, weapon, foe) = Battle(foe: true);
        KillThenPassAll(e, weapon, foe!);
        Check(RecruitOffered(e, ring), $"the recruit window is open with Ring of Earth offered (pending {e.State.PendingChoice?.Type})");
        Eq(e.State.PriorityPlayerId, 0, "the window waits for the player, Pass all battles notwithstanding");
        Check(e.Execute(e.QueryActions(0).First(o => o.Enabled && o.Command?.AbilityId == "ring-of-earth-recruit").Command!).Accepted, "the Ring is put into play");
        Check(e.State.Cards[ring.Id].Zone != Zone.Hand, "it left the hand");
    }

    private static void NeverOpposed()
    {
        var (e, ring, _, _) = Battle(foe: false);
        Check(e.Execute(new GameCommand("passAllBattles", 0, e.Version)).Accepted, "Pass all battles is taken");
        for (var i = 0; i < 4 && e.State.Phase == Phase.Battle && e.State.BattleNumber == 0 && e.State.PendingChoice is null; i++)
            Check(e.Execute(new GameCommand("pass", e.State.PriorityPlayerId, e.Version)).Accepted, "a pass");
        Check(!RecruitOffered(e, ring) && !e.State.AdditionalActions.Any(g => g.ScopeCardIds?.Contains(ring.Id) == true), "an unopposed win offers no recruit");
    }

    private static void OlderGamesAsPlayed()
    {
        var (e, ring, weapon, foe) = Battle(foe: true, revision: 8);
        KillThenPassAll(e, weapon, foe!);
        Check(!RecruitOffered(e, ring), "the recruit is not offered, as it was played");
    }
}
