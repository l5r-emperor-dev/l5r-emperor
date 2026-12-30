using L5R.Core;
using static Batch336Support;

// Issue #1751: Togashi Rikyou, "Battle: Even if Rikyou is bowed, if any enemy units are at the current battlefield: Move him there. Straighten his unit if he moved." and the lost end of a battle that
// offered his move with no battle in progress and crashed the engine.
internal static class RikyouMoveTests
{
    private const string Rikyou = "oracle-l5r-8568", RingOfFire = "oracle-l5r-6335", RingOfEarth = "oracle-l5r-6334", Move = "rikyou-move", Negate = "effortless-counterattack-negate";
    private static void Check(bool ok, string message) => Batch336Support.Check(ok, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null, string? parent = null) => Batch336Support.Add(s, def, owner, zone, bowed, province, parent);
    private static void Accept(MatchEngine e, GameCommand command) { var r = e.Execute(command); Check(r.Accepted, $"{command.Type}/{command.AbilityId}: {r.Error}"); }
    private static string Counterattack => CardCatalog.Cards.Values.First(c => !c.ScenarioOnly && c.Abilities?.Contains(Negate) == true).Id;

    public static void Run(TestRunner runner) => runner.Run("rikyou-move", [
        ("A Ring put into play after the battle and answered, or not, by Effortless Counterattack: the battle still ends", AfterBattleRingAnswered),
        ("The other player's own after-battle Ring is still offered once the answered one is over", SecondRingStillOffered),
        ("With no battle in progress a move to the battle is refused, never a crash", RefusedBetweenBattles),
        ("Either player, without a unit there, bowed or not, from home or another battlefield: he moves in and his whole unit straightens", MovesAndStraightens),
        ("With no enemy unit at the current battlefield he may not move, even when enemies are elsewhere; and once a turn", Conditions),
        ("If he left play before the action resolves he is not brought back", GoneBeforeResolution),
    ]);

    // Player 0 attacked and won at province 0; the after-battle window is open and he holds a grant for Ring of Fire.
    private static (MatchEngine Engine, CardInstance Ring, CardInstance Rikyou, CardInstance Counter) AfterBattle(bool secondBattlefield)
    {
        var s = Table(Phase.Battle, 0);
        if (secondBattlefield) s.UnresolvedBattlefields = [0, 1];
        var ring = Add(s, RingOfFire, 0, Zone.Hand); var rikyou = Add(s, Rikyou, 0, Zone.Home, bowed: true);
        var counter = Add(s, Counterattack, 1, Zone.Hand);
        Force(Add(s, "training-lion-veteran", 0, Zone.Battlefield, province: 0), 20);
        Force(Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0), 0);
        var e = MatchEngine.FromTestState(s);
        Accept(e, new("pass", e.State.PriorityPlayerId, e.Version)); Accept(e, new("pass", e.State.PriorityPlayerId, e.Version));
        Eq(e.State.PendingChoice?.Type, "battleRecruit", "the won battle opens the after-battle window");
        return (e, ring, rikyou, counter);
    }

    private static void AfterBattleRingAnswered()
    {
        foreach (var second in new[] { false, true })
            foreach (var negate in new[] { false, true })
            {
                var (e, ring, rikyou, counter) = AfterBattle(second);
                Accept(e, Enabled(e, 0, "ring-of-fire-recruit", ring.Id).Command!);
                Eq(e.State.PendingChoice?.Type, "additionalActionReaction", "Effortless Counterattack may answer the Ring");
                if (negate) Accept(e, Enabled(e, 1, Negate, counter.Id).Command!);
                for (var guard = 0; guard < 6 && e.State.PendingChoice is not null && e.State.Phase == Phase.Battle; guard++) Accept(e, new("declineReaction", e.State.PriorityPlayerId, e.Version));
                Eq(e.State.Phase, second ? Phase.BattleSelection : Phase.Dynasty, $"negated {negate}, second battlefield {second}: the battle ended");
                Eq(e.State.Cards[ring.Id].Zone, negate ? Zone.FateDiscard : Zone.Home, $"negated {negate}: the Ring");
                Check(!CanUse(e, 0, Move, rikyou.Id), "Rikyou's Battle action is not on offer");
            }
    }

    private static void SecondRingStillOffered()
    {
        var (e, ring, _, counter) = AfterBattle(false);
        e = Edit(e, st => { var earth = Add(st, RingOfEarth, 1, Zone.Hand); st.AdditionalActions.Add(new AdditionalActionGrant(1, [earth.Id], Battle: st.BattleNumber)); });
        Accept(e, Enabled(e, 0, "ring-of-fire-recruit", ring.Id).Command!);
        Accept(e, Enabled(e, 1, Negate, counter.Id).Command!);
        while (e.State.PendingChoice?.Type == "additionalActionReaction") Accept(e, new("declineReaction", e.State.PriorityPlayerId, e.Version));
        Check(CanUse(e, 1, "ring-of-earth-recruit"), $"the Defender may still put his Ring into play (window {e.State.PendingChoice?.Type})");
    }

    private static void RefusedBetweenBattles()
    {
        var s = Table(Phase.Battle, 0); s.CurrentBattleProvince = null;
        var rikyou = Add(s, Rikyou, 0, Zone.Home); Add(s, "training-lion-samurai", 1, Zone.Home);
        var e = MatchEngine.FromTestState(s);
        Check(!CanUse(e, 0, Move, rikyou.Id), "not offered");
        var refused = e.Execute(new("useAbility", 0, e.Version, CardId: rikyou.Id, AbilityId: Move));
        Check(!refused.Accepted && refused.Error == "There is no battle in progress.", $"refused with the reason: {refused.Error}");
    }

    private static void MovesAndStraightens()
    {
        foreach (var attacker in new[] { 0, 1 })
            foreach (var elsewhere in new[] { false, true })
                foreach (var bowed in new[] { false, true })
                {
                    var s = Table(Phase.Battle, attacker); s.PriorityPlayerId = 0; s.UnresolvedBattlefields = [0, 1];
                    int? from = elsewhere ? 1 : null;
                    var rikyou = Add(s, Rikyou, 0, elsewhere ? Zone.Battlefield : Zone.Home, bowed, from);
                    var follower = Add(s, "training-follower", 0, Zone.Attached, bowed: true, province: from, parent: rikyou.Id);
                    Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
                    var e = MatchEngine.FromTestState(s); var at = $"attacker {attacker}, from another battlefield {elsewhere}, bowed {bowed}";
                    Accept(e, Enabled(e, 0, Move, rikyou.Id).Command!);
                    Check(e.State.Cards[rikyou.Id] is { Zone: Zone.Battlefield, ProvinceIndex: 0, Bowed: false }, $"{at}: he is there, unbowed");
                    Check(e.State.Cards[follower.Id] is { Zone: Zone.Attached, ProvinceIndex: 0, Bowed: false }, $"{at}: his Follower came with him and straightened");
                }
    }

    private static void Conditions()
    {
        var s = Table(Phase.Battle, 0); s.UnresolvedBattlefields = [0, 1];
        var rikyou = Add(s, Rikyou, 0, Zone.Home, bowed: true);
        Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 1);
        var e = MatchEngine.FromTestState(s);
        var refused = e.Execute(new("useAbility", 0, e.Version, CardId: rikyou.Id, AbilityId: Move));
        Check(!refused.Accepted && e.State.Cards[rikyou.Id] is { Bowed: true, Zone: Zone.Home }, "the only enemy is at another battlefield: refused, nothing moved or straightened");
        s = Table(Phase.Battle, 0); rikyou = Add(s, Rikyou, 0, Zone.Home); Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        e = MatchEngine.FromTestState(s);
        Accept(e, Enabled(e, 0, Move, rikyou.Id).Command!);
        e = Edit(e, st => { st.PriorityPlayerId = 0; st.Cards[rikyou.Id].Zone = Zone.Home; st.Cards[rikyou.Id].ProvinceIndex = null; });
        Check(!CanUse(e, 0, Move, rikyou.Id), "once a turn");
    }

    private static void GoneBeforeResolution()
    {
        var s = Table(Phase.Battle, 0);
        var rikyou = Add(s, Rikyou, 0, Zone.Dead); Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        var e = MatchEngine.FromTestState(s);
        typeof(MatchEngine).GetMethod("ExecuteAbilityEffects", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(e, [new GameCommand("useAbility", 0, e.Version, CardId: rikyou.Id, AbilityId: Move), false]);
        Eq(e.State.Cards[rikyou.Id].Zone, Zone.Dead, "he stays in the discard pile");
    }
}
