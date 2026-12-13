using L5R.Core;
using static Batch336Support;

// Issue #1536 (card validation sweep, #1530): a slot whose legal cards depend on the card chosen for an earlier slot ("another Personality of the same player's, at a different location";
// Suiteiru no Oni's hosts, never the Personality destroyed) offered every card legal beside SOME earlier choice, so a client let a pair be confirmed that the engine refused. The offer now
// carries, for each candidate of the earlier slot, the cards legal beside it; these tests hold the engine to that list in both directions.
internal static class NarrowedSlotTests
{
    private const string SuddenMovement = "oracle-l5r-9933", Suiteiru = "oracle-l5r-7618";

    public static void Run(TestRunner runner) => runner.Run("narrowed-slots", [
        ("Sudden Movement: for each first Personality, the second ones listed beside it are exactly the ones the engine accepts", SuddenMovementPairs),
        ("Suiteiru no Oni: the hosts listed beside each Personality to destroy never include him, and include the default one when another is destroyed", SuiteiruHosts),
    ]);

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);

    // Player 1 has two Personalities at home and one at the battlefield; player 0 one of each. A pair must share a controller and stand apart.
    private static (MatchEngine E, CardInstance Card) SuddenRig()
    {
        var s = Table(Phase.Battle, 0);
        var card = Batch336Support.Add(s, SuddenMovement, 0, Zone.Hand);
        Batch336Support.Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0);
        Batch336Support.Add(s, "training-crane-veteran", 0, Zone.Home);
        Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Home);
        Batch336Support.Add(s, "training-lion-veteran", 1, Zone.Home);
        Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        return (MatchEngine.FromTestState(s), card);
    }

    private static void SuddenMovementPairs()
    {
        var (e, card) = SuddenRig();
        var offer = Enabled(e, 0, "sudden-movement-switch", card.Id);
        var first = offer.Slots!.Single(x => x.Slot == "first"); var second = offer.Slots!.Single(x => x.Slot == "second");
        Check(second.NarrowedBy == "first" && second.NarrowedCandidates is not null, "the second slot says it depends on the first");
        Check(first.CardIds.All(second.NarrowedCandidates!.ContainsKey), "every first Personality has its list");
        var narrowedSomewhere = false;
        foreach (var pick in first.CardIds)
        {
            var listed = second.NarrowedCandidates![pick];
            narrowedSomewhere |= listed.Length < second.CardIds.Length;
            foreach (var other in second.CardIds.Union(first.CardIds))
            {
                var (fresh, freshCard) = SuddenRig();
                var command = Enabled(fresh, 0, "sudden-movement-switch", freshCard.Id).Command! with { Selections = [Pick("first", pick), Pick("second", other)], TargetId = null };
                var accepted = fresh.Execute(command).Accepted;
                Check(accepted == listed.Contains(other), $"{pick} then {other}: listed {listed.Contains(other)}, accepted {accepted}");
            }
        }
        Check(narrowedSomewhere, "some first choice narrows the second (the union alone let an illegal pair through)");
    }

    private static (MatchEngine E, CardInstance Suiteiru, CardInstance Victim) SuiteiruRig()
    {
        var s = Table(Phase.Action, 0); s.PriorityPlayerId = 0; s.Players[0].TurnsTaken = 3; s.Players[1].TurnsTaken = 3;
        var suiteiru = Batch336Support.Add(s, Suiteiru, 0, Zone.Home);
        var victim = Batch336Support.Add(s, "training-crane-samurai", 0, Zone.Home);
        Batch336Support.Add(s, "training-crane-veteran", 0, Zone.Home);
        Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Home);
        s.Players[0].Honor = 20;
        return (MatchEngine.FromTestState(s), suiteiru, victim);
    }

    private static void SuiteiruHosts()
    {
        var (e, suiteiru, _) = SuiteiruRig();
        var offer = Enabled(e, 0, "suiteiru-create", suiteiru.Id);
        var targets = offer.Slots!.Single(x => x.Slot == "target"); var hosts = offer.Slots!.Single(x => x.Slot == "hosts");
        Check(hosts.NarrowedBy == "target" && hosts.NarrowedCandidates is not null, "the hosts depend on the Personality destroyed");
        var defaultTarget = offer.Command!.Selections!.Single(x => x.Slot == "target").CardIds![0];
        Check(!hosts.CardIds.Contains(defaultTarget), "the plain list still leaves out the default Personality to destroy");
        foreach (var pick in targets.CardIds)
        {
            var listed = hosts.NarrowedCandidates![pick];
            Check(!listed.Contains(pick), $"{pick}: never a host of his own Followers");
            if (pick != defaultTarget) Check(listed.Contains(defaultTarget), $"{pick}: the default Personality may host when another is destroyed");
            foreach (var host in listed)
            {
                var (fresh, freshSuiteiru, _) = SuiteiruRig();
                var command = Enabled(fresh, 0, "suiteiru-create", freshSuiteiru.Id).Command! with { TargetId = null, Selections = [Pick("target", pick), Pick("hosts", host)] };
                var result = fresh.Execute(command);
                Check(result.Accepted, $"destroy {pick}, host {host}: {result.Error}");
            }
        }
    }
}
