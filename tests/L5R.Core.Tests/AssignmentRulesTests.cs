using L5R.Core;

// Issue #1739 (AssignmentRules.cs): the engine says in advance what it will demand of and refuse in an assignment, never offers a command it would refuse, and never demands the impossible.
internal static class AssignmentRulesTests
{
    private const string Samurai = "training-crane-samurai", Hunger = "oracle-l5r-3514", Shieldman = "oracle-l5r-9873";
    private static void Check(bool ok, string why) => Batch336Support.Check(ok, why);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, string? parent = null) => Batch336Support.Add(s, def, owner, zone, parent: parent);

    public static void Run(TestRunner runner) => runner.Run("assignment-rules", [
        ("Star-Crossed Lovers and a barred pair are named on the option, both stay selectable, and every offered command is one the engine accepts", PairsAreOffered),
        ("Hunger is named on the option and is in every offered command; a Shieldman in the unit lifts it, so the player is never left without a legal choice", HungerIfPossible),
        ("two Hunger Personalities who may not share a battlefield: with one battlefield either one going is enough, with two both must go", TwoHungers),
    ]);

    private static MatchEngine Maneuvers(Action<MatchState, CardInstance[]> edit, out CardInstance[] units)
    {
        var s = Batch336Support.Table(Phase.InfantryDeclaration, 0); s.PriorityPlayerId = 0; s.CurrentBattleProvince = null;
        s.UnresolvedBattlefields = s.Players[1].Provinces.Where(p => !p.Destroyed).Select(p => p.Index).ToList();
        units = [Add(s, Samurai, 0, Zone.Home), Add(s, Samurai, 0, Zone.Home), Add(s, Samurai, 0, Zone.Home)];
        edit(s, units);
        return MatchEngine.FromTestState(s);
    }
    private static ActionOption[] Attacks(MatchEngine e) => e.QueryActions(0).Where(o => o.Type == "attack" && o.Enabled).ToArray();
    private static bool Takes(MatchEngine e, params (CardInstance Unit, int To)[] units) =>
        MatchEngine.FromTestState(e.State).Execute(new GameCommand("attack", 0, e.Version, Assignments: units.ToDictionary(u => u.Unit.Id, u => u.To))).Accepted;
    private static void AllOffersAccepted(MatchEngine e)
    {
        Check(Attacks(e).Length > 0, "an attack is offered");
        foreach (var o in Attacks(e)) Check(MatchEngine.FromTestState(e.State).Execute(o.Command!) is { Accepted: true }, "offered but refused: " + o.Label);
    }

    private static void PairsAreOffered()
    {
        foreach (var lovers in new[] { true, false })
        {
            var e = Maneuvers((s, u) =>
            {
                if (lovers) s.StarCrossedPairs.Add([u[0].Id, u[1].Id]);
                else s.Restrictions.Items.Add(new("fx", RestrictionKind.NoPair, u[0].Id, OtherCardId: u[1].Id, Until: RestrictionUntil.Permanent));
            }, out var u);
            AllOffersAccepted(e);
            foreach (var o in Attacks(e))
            {
                Check(o.Assignment is { Required.Length: 0, Bars.Length: 2 } rules && rules.Bars.Single(b => b.CardId == u[0].Id).NotWith.SequenceEqual([u[1].Id]), "the pair is named");
                Check(u.All(c => o.TargetIds!.Contains(c.Id)), "each may still be chosen");
                Check(o.Command!.Assignments!.Count == 2 && o.Command.Assignments.ContainsKey(u[2].Id), "one of the pair and the third go together");
            }
            Check(!Takes(e, (u[0], 0), (u[1], 0)) && Takes(e, (u[0], 0), (u[1], 1)), "together refused, apart accepted");
            // One of them already there: that battlefield is closed to the other.
            var later = Maneuvers((s, v) => { s.StarCrossedPairs.Add([v[0].Id, v[1].Id]); v[0].Zone = Zone.Battlefield; v[0].ProvinceIndex = 1; }, out var v);
            Check(Attacks(later)[0].Assignment!.Bars.Single(b => b.CardId == v[1].Id).Battlefields.SequenceEqual([1]), "the closed battlefield is named");
            AllOffersAccepted(later);
        }
        Check(Attacks(Maneuvers((_, _) => { }, out _)).All(o => o.Assignment is null), "no rule, nothing sent");
    }

    private static void HungerIfPossible()
    {
        var e = Maneuvers((s, u) => Add(s, Hunger, 0, Zone.Attached, parent: u[0].Id), out var u);
        Check(Attacks(e).All(o => o.Assignment!.Required.SequenceEqual([u[0].Id])), "he is named");
        AllOffersAccepted(e);
        Check(!Takes(e, (u[1], 0)) && Takes(e, (u[0], 0)), "an attack without him is refused");
        Check(!e.QueryActions(0).Single(o => o.Type == "pass").Enabled, "nor may nobody go");
        var barred = Maneuvers((s, v) => { Add(s, Hunger, 0, Zone.Attached, parent: v[0].Id); Add(s, Shieldman, 0, Zone.Attached, parent: v[0].Id); }, out var v);
        Check(Takes(barred, (v[1], 0)) && barred.QueryActions(0).Single(o => o.Type == "pass").Enabled, "he may not attack, so he is not demanded");
        AllOffersAccepted(barred);
    }

    private static void TwoHungers()
    {
        foreach (var fronts in new[] { 1, 2 })
        {
            var e = Maneuvers((s, u) =>
            {
                Add(s, Hunger, 0, Zone.Attached, parent: u[0].Id); Add(s, Hunger, 0, Zone.Attached, parent: u[1].Id);
                s.StarCrossedPairs.Add([u[0].Id, u[1].Id]);
                foreach (var p in s.Players[1].Provinces.Where(p => p.Index >= fronts)) p.Destroyed = true;
                s.UnresolvedBattlefields = Enumerable.Range(0, fronts).ToList();
            }, out var u);
            Check(!Takes(e, (u[2], 0)), "somebody must go");
            Check(Takes(e, (u[0], 0)) == (fronts == 1) && Takes(e, (u[1], 0)) == (fronts == 1), $"{fronts} battlefield(s): one of them going is {(fronts == 1 ? "" : "not ")}enough");
            if (fronts == 2) Check(Takes(e, (u[0], 0), (u[1], 1)), "both go, apart");
            else AllOffersAccepted(e);
        }
    }
}
