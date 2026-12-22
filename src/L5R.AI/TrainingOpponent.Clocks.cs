using L5R.Core;

namespace L5R.AI;

// Highlander stage 4 (issue #1649, docs/bots/HIGHLANDER_ARCHITECTURE.md): the clocks. Each rule is off unless named.
//   hlFinal  the final turn (interview Q4): when the opponent wins at the start of their next turn, every remaining Province is attacked, the units split so the margins over
//            Province Strength are as even as possible (defenders not counted), when that army can take them all; and in the Action phase no move bows one of the bot's own
//            Personalities. Mendon: "attacking all remaining provinces with sufficient force to destroy them ... split force as equally as possible ... avoid bowing personalities
//            on final turns during the action phase."
//   hlRace   the Honor race (interview Q6): when the opponent's Honor reaches 40 sooner than the bot's at the rates both have climbed lately, and within hlRaceR (3) rounds,
//            "no attack" is not one of the attacks searched. Mendon: "If it is behind and cannot achieve a lead, it plays as a military deck until it is ahead."
public static partial class TrainingOpponent
{
    /// <summary>hlFinal: the opponent wins when their next turn begins, and this is the bot's turn.</summary>
    private static bool FinalTurn(Ctx x) => x.Opponent.WinsWhenTurnBegins && x.View.ActivePlayerId == x.Self.Id;

    /// <summary>hlFinal, before any search: the all-in attack and its armies, and the Action phase without bowing a Personality. Null: the usual decision.</summary>
    private static (GameCommand Command, ActionOption Action)? FinalTurnMove(Ctx x, (ActionOption Action, GameCommand Command, double Score)[] candidates)
    {
        if (!Rule(x, "hlFinal") || !FinalTurn(x)) return null;
        switch (x.View.Phase)
        {
            case Phase.Action:
                var keep = candidates.Where(c => !BowsOwnUnit(x, c.Command)).ToArray();
                if (keep.Length == candidates.Length || keep.Length == 0) return null;
                x.Memory.PlanLog.Add($"T{x.View.TurnNumber} final turn: {candidates.Length - keep.Length} move(s) that bow a Personality set aside");
                return LookAhead(x, keep) ?? (keep[0].Command, keep[0].Action);
            case Phase.AttackDeclaration:
                if (candidates.FirstOrDefault(c => c.Command.Type == "declareAttack") is not { Action: not null } declare || AllInPlan(x) is not { } plan) return null;
                x.Memory.PlannedAttack = (x.View.TurnNumber, plan, "final turn");
                x.Memory.PlanLog.Add($"T{x.View.TurnNumber} final turn: every Province attacked ({plan.Count} units)");
                return (declare.Command, declare.Action);
            case Phase.InfantryDeclaration or Phase.CavalryDeclaration:
                if (x.Memory.PlannedAttack is not { Label: "final turn" } final || final.Turn != x.View.TurnNumber
                    || candidates.FirstOrDefault(c => c.Command.Type == "attack") is not { Action: not null } attack) return null;
                var sent = x.Self.Army.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
                var now = Legal(attack.Action, final.Assignment).Where(p => !sent.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
                return now.Count == 0 ? null : (attack.Command with { Assignments = now }, attack.Action);
            default:
                return null;
        }
    }

    /// <summary>hlFinal: every unbowed unit that may attack, strongest first, each to the Province whose army leads its Strength by least; null unless every army then beats it.</summary>
    private static Dictionary<string, int>? AllInPlan(Ctx x)
    {
        var targets = x.Opponent.Provinces.Where(p => !p.Destroyed).ToArray();
        var units = x.Self.Home.Where(c => c.Definition?.Type == CardType.Personality && !c.Bowed && !c.MayNotAttack && UnitForce(x, c) > 0)
            .OrderByDescending(c => UnitForce(x, c)).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
        if (targets.Length == 0 || units.Count < targets.Length) return null;
        var margin = targets.ToDictionary(p => p.Index, p => -p.Strength);
        var plan = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var unit in units)
        {
            var to = margin.OrderBy(m => m.Value).ThenBy(m => m.Key).First().Key;
            plan[unit.Id] = to; margin[to] += UnitForce(x, unit);
        }
        return margin.Values.All(m => m > 0) ? plan : null;
    }

    /// <summary>hlFinal: the move's cost bows one of the bot's own unbowed Personalities (as its source, performer, bearer or target).</summary>
    private static bool BowsOwnUnit(Ctx x, GameCommand command)
    {
        if (command.Type != "useAbility" || command.AbilityId is not { } id || !AbilityCatalog.All.TryGetValue(id, out var ability)) return false;
        var costs = (ability.Costs ?? []).Where(c => c.Verb == CostVerb.Bow).ToArray();
        if (costs.Length == 0 && command.CostOption != "bow") return false;
        IEnumerable<string?> payers = costs.Length == 0 ? [command.PerformerId ?? command.CardId]
            : costs.Select(c => c.Subject == CostSubject.Target ? command.TargetId : command.PerformerId ?? command.CardId);
        return payers.Select(p => x.Card(p)).Any(c => c is { Bowed: false } && c.OwnerId == x.Self.Id
            && (c.Definition?.Type == CardType.Personality ? c : x.Card(c.AttachedTo)) is { Definition.Type: CardType.Personality, Bowed: false });
    }

    /// <summary>hlRace: the opponent's Honor reaches 40 within hlRaceR rounds and before the bot's, at the rates both have climbed since two turns ago or earlier.</summary>
    private static bool BehindInHonorRace(Ctx x)
    {
        double Rounds(int honor, Dictionary<int, int> seen)
        {
            if (honor >= 40) return 0;
            var turn = x.View.TurnNumber;
            if (seen.Keys.Where(k => k <= turn - 2).Select(k => (int?)k).Max() is not { } from) return double.PositiveInfinity;
            var perRound = 2.0 * (honor - seen[from]) / (turn - from); // a turn number counts both players' turns
            return perRound <= 0 ? double.PositiveInfinity : (40 - honor) / perRound;
        }
        var theirs = Rounds(x.Opponent.Honor, x.Memory.SeenHonor);
        return theirs <= Knob(x, "hlRaceR", 3) && theirs < Rounds(x.Self.Honor, x.Memory.SeenOwnHonor);
    }
}
