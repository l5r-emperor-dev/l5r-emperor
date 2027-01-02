using L5R.Core;

namespace L5R.AI;

// Highlander stage 6 (issue #1695): attacks, from Mendon's thirty decisions (docs/bots/interviews/2026-12-26-thirty-decisions.md) and his recorded attack declarations. Each rule is off unless named.
//   hlWhy  an attack needs a reason: the army sent has at least hlWhyN (80) percent of the Force of every unbowed defender together (or, with no defender, hlWhyU (60) percent of a Province it is sent to: with 60% to 100% of it he attacked 12 times in 16 and razed one in 10, below that 4 in 17), and one unit of several is never sent
//          alone. In the diagnosis games he attacked 93% of the time when his army beat the weakest Province plus all its possible defenders, 62% when it beat only the defenders and
//          27% otherwise, most of those near even odds: 1 of 41 below half the defenders' Force, 9 of 52 from there to 80%, 19 of 39 from 80% up; he sent one unit of several in 14 of 338 attacks. Which of the remaining attacks to make, or none, is still searched.
//   hlCav  the Cavalry waits: the Infantry step sends only the plan's other units (none: it passes), and the Cavalry step searches where the Cavalry goes against the defence as
//          placed. Mendon: "Declare an attack, assign no infantry, see how they defend, then build your attack strategy."
//   hlRide (issue #1856; Mendon, 2027-01-02: "help the bot understand when it has an advantage that it can press") Cavalry has a reason of its own: what it must beat is a Province and the
//          opponent's Cavalry, not their Infantry, which is placed before it chooses where to ride. If every Province is then held it stays home, unbowed: declaring cost nothing.
public static partial class TrainingOpponent
{
    /// <summary>hlRide: the Cavalry of this assignment together beats a standing Province plus everything that could still ride to defend it.</summary>
    private static bool CanRide(Ctx x, IEnumerable<string> units)
    {
        var riders = units.Select(id => x.Card(id)).OfType<CardView>().Where(u => !u.Bowed && IsCavalryUnit(x.Self, u)).Sum(u => UnitForce(x, u));
        return riders > 0 && StandingStrengths(x) is { Length: > 0 } strengths && riders > strengths.Min() + PossibleCavalryForce(x.Opponent);
    }

    /// <summary>hlWhy: the attack has a fair chance against everything that can defend, or takes an undefended Province.</summary>
    private static bool HasReason(Ctx x, string label, Dictionary<string, int> assignment)
    {
        if (label == "probe") return false;
        if (Rule(x, "hlRide") && Rule(x, "hlCav") && x.View.Phase is (Phase.AttackDeclaration or Phase.InfantryDeclaration) && CanRide(x, assignment.Keys)) return true;
        int Sent(IEnumerable<string> units) => units.Select(id => x.Card(id)).Sum(c => c is null ? 0 : UnitForce(x, c));
        var defence = OpenDefence(x);
        return defence > 0 ? 100 * Sent(assignment.Keys) >= Knob(x, "hlWhyN", 80) * defence
            : assignment.GroupBy(a => a.Value).Any(g => x.Opponent.Provinces.FirstOrDefault(p => p.Index == g.Key) is { } p && 100 * Sent(g.Select(a => a.Key)) >= Knob(x, "hlWhyU", 60) * HeldStrength(x, p));
    }

    /// <summary>hlCav, the Infantry step: the chosen assignment without its Cavalry; with nobody left, a pass, so the Cavalry step follows.</summary>
    private static (GameCommand, ActionOption)? KeepCavalryBack(Ctx x, (ActionOption Action, GameCommand Command, double Score)[] candidates, (GameCommand Command, ActionOption Action)? chosen)
    {
        if (!Rule(x, "hlCav") || (chosen?.Command ?? candidates[0].Command) is not { Type: "attack", Assignments: { Count: > 0 } all } command) return chosen;
        var infantry = all.Where(a => x.Card(a.Key) is not { } unit || !IsCavalryUnit(x.Self, unit)).ToDictionary(a => a.Key, a => a.Value, StringComparer.Ordinal);
        if (infantry.Count == all.Count) return chosen;
        x.Memory.PlanLog.Add($"T{x.View.TurnNumber} infantry: {all.Count - infantry.Count} Cavalry unit(s) wait for the defence");
        if (infantry.Count > 0) return (command with { Assignments = infantry }, chosen?.Action ?? candidates[0].Action);
        return candidates.FirstOrDefault(c => IsPass(c.Command)) is { Action: not null } pass ? (pass.Command, pass.Action) : chosen;
    }

    /// <summary>hlCav, the Cavalry step: the Contender's own assignment, all the Cavalry at each standing Province in turn, one unit to each Province it beats as held, and holding back, searched.</summary>
    private static (GameCommand, ActionOption)? PlaceCavalry(Ctx x, Func<ulong, MatchEngine> sampler, (ActionOption Action, GameCommand Command, double Score)[] candidates)
    {
        if (candidates.FirstOrDefault(c => c.Command.Type == "attack") is not { Action: not null } attack) return null;
        var riders = x.Self.Home.Where(c => c.Definition?.Type == CardType.Personality && !c.Bowed && !c.MayNotAttack && UnitForce(x, c) > 0 && attack.Action.TargetIds?.Contains(c.Id) != false)
            .OrderByDescending(c => UnitForce(x, c)).ThenBy(c => c.Id, StringComparer.Ordinal).ToArray();
        var targets = ByAim(x, x.Opponent.Provinces.Where(p => !p.Destroyed && attack.Action.Provinces?.Contains(p.Index) != false), p => HeldStrength(x, p));
        if (riders.Length == 0 || targets.Length == 0) return null;
        var options = new List<Option> { new(candidates[0].Action, candidates[0].Command, "contender") };
        void Add(string label, Dictionary<string, int> shape)
        {
            if (shape.Count > 0 && !options.Any(o => SameAssignment(o.Command.Assignments, shape))) options.Add(new(attack.Action, attack.Command with { Assignments = shape }, label));
        }
        foreach (var province in targets) Add($"cavalry at {province.Index}", riders.ToDictionary(u => u.Id, _ => province.Index, StringComparer.Ordinal));
        var split = new Dictionary<string, int>(StringComparer.Ordinal); var open = targets.ToList();
        foreach (var rider in riders)
            if (open.Where(p => UnitForce(x, rider) + ArmyForce(x.Self.Army.Where(c => c.ProvinceIndex == p.Index)) > HeldStrength(x, p)).ToArray() is { Length: > 0 } able
                && (Rule(x, "hlAim") ? able.MaxBy(p => Prize(x, p))! : able[^1]) is var beaten) { split[rider.Id] = beaten.Index; open.Remove(beaten); }
        Add("cavalry split", split);
        if (!IsPass(candidates[0].Command) && candidates.FirstOrDefault(c => IsPass(c.Command)) is { Action: not null } hold) options.Add(new(hold.Action, hold.Command, "no cavalry"));
        if (options.Count < 2 || Search(x, sampler, options, (int)Knob(x, "lkN", 4), Rule(x, "lkFar")) is not { } values) return null;
        var best = BestAttack(x, options, values);
        x.Memory.PlanLog.Add($"T{x.View.TurnNumber} cavalry by search: {best.Label}");
        return (best.Command, best.Action);
    }
}
