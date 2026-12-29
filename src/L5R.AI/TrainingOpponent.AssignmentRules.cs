using L5R.Core;

namespace L5R.AI;

// Issue #1739 (Mendon): every bot keeps to the assignment rules the engine sends with the option (AssignmentRules): Hunger's Personality goes, Star-Crossed Lovers and others who may not share a
// battlefield are kept apart. Whatever plan, rule or search made the assignment, it passes through here last, so no level and no future plan can send one the engine refuses for these reasons.
public static partial class TrainingOpponent
{
    /// <summary>The command with its assignment made legal: a barred unit goes to another battlefield the plan attacks or defends, else stays home; a unit who must go is added where the plan is
    /// strongest (no plan: the weakest Province). The plan is otherwise untouched, and a command that already keeps to the rules is returned as it is.</summary>
    private static GameCommand WithinAssignmentRules(Ctx x, ActionOption action, GameCommand command)
    {
        if (action.Assignment is not { } rules || command.Type is not ("attack" or "assignDefense")) return command;
        var plan = command.Assignments ?? [];
        var battlefields = action.Provinces ?? plan.Values.Distinct().Order().ToArray();
        var bars = rules.Bars.ToDictionary(b => b.CardId, StringComparer.Ordinal);
        var kept = new Dictionary<string, int>(StringComparer.Ordinal);
        bool Open(string id, int battlefield) => !bars.TryGetValue(id, out var bar) || !bar.Battlefields.Contains(battlefield) && !bar.NotWith.Any(o => kept.TryGetValue(o, out var at) && at == battlefield);
        int Force(string id) => x.Card(id) is { } card ? UnitForceOf(x, card) : 0;
        int Sent(int battlefield) => plan.Where(a => a.Value == battlefield).Sum(a => Force(a.Key));
        int Strength(int battlefield) => x.Opponent.Provinces.FirstOrDefault(p => p.Index == battlefield)?.Strength ?? int.MaxValue;
        // Those who must go are placed first, then the strongest units, so of two who may not meet the one the plan needs more keeps his place.
        foreach (var id in rules.Required.Concat(plan.Keys).Distinct(StringComparer.Ordinal).OrderBy(i => rules.Required.Contains(i) ? 0 : 1).ThenByDescending(Force).ThenBy(i => i, StringComparer.Ordinal))
        {
            var must = rules.Required.Contains(id);
            if (plan.TryGetValue(id, out var wanted) && Open(id, wanted)) { kept[id] = wanted; continue; }
            var others = battlefields.Where(b => Open(id, b) && (must || plan.ContainsValue(b))).OrderByDescending(Sent).ThenBy(Strength).ThenBy(b => b).ToArray();
            if (others.Length > 0) kept[id] = others[0];
        }
        return SameAssignment(kept, plan) ? command : command with { Assignments = kept };
    }

    /// <summary>No attack worth making was found, but someone must go: he goes, and nobody with him. Null when nobody must.</summary>
    private static GameCommand? MustAssign(Ctx x, ActionOption action) =>
        action is { Type: "attack", Assignment.Required.Length: > 0, Command: { } offered } ? WithinAssignmentRules(x, action, offered with { Assignments = [] }) : null;
}
