using L5R.Core;
using static RegressionAssertions;
using static Batch336Support;

// Issue #1790 (OfferRefusals.cs): what the engine offers, it accepts. Each case is a choice that was offered and then refused, found by the card games.
internal static class OfferRefusalTests
{
    private const string Infiltrator = "oracle-l5r-1595";

    public static void Run(TestRunner runner) => runner.Run("offer-refusals", [
        ("Michi, Takasho and Rikyou: listed disabled with the reason at a battlefield with no enemy unit, and offered where there is one", ConditionalMoves),
        ("A Personality who may not be assigned this turn is not named in the defenders' assignment that is offered", LockedDefender),
        ("Pass all battles is not offered while a discard is still owed", PassAllWhileOwed),
        ("A Terrain is listed disabled while a named Personality must take the battle's first action", FirstAction),
        ("Two Cultist Infiltrators on one Personality with 1 Chi: the first token destroys him and the next turn begins", TwoInfiltrators),
        ("A second copy of a Unique attachment is listed disabled, and an attack by a player who may not declare one", UniqueAndNoAttack),
        ("A game recorded before the change is offered what it was offered then", EarlierGames),
    ]);

    private static string Holder(string ability) => CardCatalog.Cards.Values.First(c => !c.ScenarioOnly && c.Abilities?.Contains(ability) == true).Id;

    private static void ConditionalMoves()
    {
        foreach (var ability in new[] { "michi-move", "takasho-move", "rikyou-move" })
        {
            var s = Table(Phase.Battle, 0); var mover = Batch336Support.Add(s, Holder(ability), 0, Zone.Home);
            var refused = Options(MatchEngine.FromTestState(s), 0, ability, mover.Id).Single();
            Batch336Support.Check(!refused.Enabled && refused.Reason!.Contains("may only reinforce"), $"{ability}: nobody to oppose him: {refused.Reason}");
            Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
            var e = MatchEngine.FromTestState(s);
            Accept(e, Options(e, 0, ability, mover.Id).Single(o => o.Enabled).Command!);
        }
    }

    private static void UniqueAndNoAttack()
    {
        ActionOption Equip(bool copyInPlay)
        {
            var s = Table(Phase.Action, 0); s.PriorityPlayerId = 0; for (var i = 0; i < 4; i++) Batch336Support.Add(s, "training-marketplace", 0, Zone.Home);
            var mantle = CardCatalog.Cards.Values.First(c => !c.ScenarioOnly && c.Name == "Mantle of the Jade Champion").Id;
            var host = Batch336Support.Add(s, "training-lion-samurai", 0, Zone.Home); Batch336Support.Add(s, "training-lion-samurai", 0, Zone.Home);
            if (copyInPlay) Batch336Support.Add(s, mantle, 0, Zone.Home).AttachedTo = host.Id;
            var held = Batch336Support.Add(s, mantle, 0, Zone.Hand);
            return MatchEngine.FromTestState(s).QueryActions(0).First(o => o.Type == "equip" && o.Command?.CardId == held.Id);
        }
        Batch336Support.Check(Equip(false).Enabled, "the first copy may be attached: " + Equip(false).Reason);
        Batch336Support.Check(Equip(true) is { Enabled: false, Reason: "You already control this Unique card." }, "the second is not: " + Equip(true).Reason);

        var t = Table(Phase.InfantryDeclaration, 0); t.PriorityPlayerId = 0; Batch336Support.Add(t, "training-lion-samurai", 0, Zone.Home);
        Batch336Support.Check(MatchEngine.FromTestState(t).QueryActions(0).Any(o => o.Type == "attack" && o.Enabled), "an attack is offered");
        t.Players[0].MayNotAttackThisTurn = true;
        Batch336Support.Check(!MatchEngine.FromTestState(t).QueryActions(0).Any(o => o.Type == "attack" && o.Enabled && o.Command?.Assignments?.Count > 0), "and is not once he may not declare one");
    }

    private static void LockedDefender()
    {
        var s = Table(Phase.DefenseAssignment, 1); s.PriorityPlayerId = 0; s.UnresolvedBattlefields = [0, 1, 2, 3];
        var held = Batch336Support.Add(s, "training-lion-samurai", 0, Zone.Home); var free = Batch336Support.Add(s, "training-lion-samurai", 0, Zone.Home);
        held.MovementLocks.Add(new("test", s.TurnNumber, MovementKinds.Assign));
        var e = MatchEngine.FromTestState(s);
        var offer = e.QueryActions(0).First(o => o.Type == "assignDefense" && o.Enabled);
        Batch336Support.Check(offer.Command!.Assignments!.ContainsKey(free.Id) && !offer.Command.Assignments.ContainsKey(held.Id) && !offer.TargetIds!.Contains(held.Id), "only the one who may go is named");
        Accept(e, offer.Command);
    }

    private static void PassAllWhileOwed()
    {
        var s = Table(Phase.BattleSelection, 0); s.UnresolvedBattlefields = [0, 1];
        Batch336Support.Check(MatchEngine.FromTestState(s).QueryActions(0).Any(o => o.Type == "passAllBattles" && o.Enabled), "offered with nothing owed");
        s.PendingForcedDiscards.Add(new(0, "test"));
        var e = MatchEngine.FromTestState(s);
        Batch336Support.Check(!e.QueryActions(0).Any(o => o.Type == "passAllBattles" && o.Enabled), "not while the discard is owed");
        Batch336Support.Check(e.QueryActions(0).Any(o => o.Type == "selectBattle" && o.Enabled), "the battles can still be chosen");
    }

    private static void FirstAction()
    {
        var s = Table(Phase.Battle, 0);
        var performer = Batch336Support.Add(s, "training-lion-samurai", 0, Zone.Battlefield, province: 0);
        var terrain = Batch336Support.Add(s, CardCatalog.Cards.Values.First(c => !c.ScenarioOnly && c.Type == CardType.Strategy && c.Name == "Rocky Terrain").Id, 0, Zone.Hand);
        ActionOption Play() => MatchEngine.FromTestState(s).QueryActions(0).Single(o => o.Type == "playStrategy" && o.CardId == terrain.Id);
        Batch336Support.Check(Play().Enabled, "playable in an ordinary battle: " + Play().Reason);
        s.FirstActionRestriction = new(0, performer.Id, false);
        Batch336Support.Check(!Play().Enabled && Play().Reason!.Contains("barred by"), "not as the first action when he must take it: " + Play().Reason);
    }

    private static void TwoInfiltrators()
    {
        var s = Table(Phase.Dynasty, 0);
        var host = Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Home);
        host.Modifiers.Add(new("test", "test", "Chi", 1 - CardCatalog.Get(host.DefinitionId).Chi, Permanent: true));
        foreach (var _ in new[] { 1, 2 }) Batch336Support.Add(s, Infiltrator, 0, Zone.Attached, parent: host.Id);
        var e = MatchEngine.FromTestState(s);
        Accept(e, new("endDynasty", 0, e.Version));
        Eq(e.State.TurnNumber, s.TurnNumber + 1, "the next turn began");
        Eq(e.State.Cards[host.Id].Zone, Zone.Dead, "he died of the first token");
        Batch336Support.Check(e.State.Cards.Values.Where(c => c.DefinitionId == Infiltrator).All(c => c.Zone == Zone.FateDiscard), "both Infiltrators left play with him");
    }

    private static void EarlierGames()
    {
        var s = Table(Phase.Battle, 0); s.RulesRevision = 32; var mover = Batch336Support.Add(s, Holder("michi-move"), 0, Zone.Home);
        Batch336Support.Check(Options(MatchEngine.FromTestState(s), 0, "michi-move", mover.Id).Single().Enabled, "still listed as it was");
    }
}
