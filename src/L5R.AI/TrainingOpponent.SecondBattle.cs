using L5R.Core;

namespace L5R.AI;

// Issue #1796 (Mendon): every bot knows the Second-Battle Rule. A unit that attacked in a battle that resolved this Attack Phase goes to no other battle, so the bot spends no card or action on moving one, picks
// another mover where it has one, and counts no such unit, its own or the opponent's, as one that may still arrive. The engine names the units on each option (SecondBattle.RefusedMovers); nothing is worked out here.
public static partial class TrainingOpponent
{
    /// <summary>The options without the movers the rule would keep home, and without the options left with nobody to move. Never empty when an option was offered: a decision that must be answered still is.</summary>
    private static ActionOption[] WithoutSpentMovers(ActionOption[] options)
    {
        if (!options.Any(o => SecondBattle.RefusedMovers(o).Length > 0)) return options;
        var kept = options.Select(o => SecondBattle.RefusedMovers(o) is { Length: > 0 } spent ? Without(o, spent) : o).OfType<ActionOption>().ToArray();
        return kept.Any(o => o.Enabled && o.Type is not ("concede" or "wait")) ? kept : options;
    }

    private static ActionOption? Without(ActionOption option, string[] spent)
    {
        var command = option.Command!;
        if (spent.Contains(command.CardId) || spent.Contains(command.PerformerId)) return null;
        if (option.TargetIds is { Length: > 0 } offered && offered.Intersect(spent).Any() || spent.Contains(command.TargetId))
        {
            var targets = (option.TargetIds ?? []).Except(spent).ToArray();
            if (targets.Length == 0) return null;
            if (spent.Contains(command.TargetId))
                command = command with { TargetId = targets[0], SourceIds = option.TargetGold is { } gold && gold.TryGetValue(targets[0], out var quote) ? quote.Payments.FirstOrDefault()?.SourceIds : command.SourceIds };
            option = option with { TargetIds = targets, Command = command };
        }
        if (option.Slots is { } slots && slots.Any(s => s.CardIds.Intersect(spent).Any()))
        {
            var left = slots.Select(s => s with { CardIds = s.CardIds.Except(spent).ToArray() }).ToArray();
            if (left.Any(s => s.CardIds.Length < s.Min && slots.Single(o => o.Slot == s.Slot).CardIds.Length >= s.Min)) return null;
            if ((command.Selections ?? []).Any(s => s.CardIds?.Intersect(spent).Any() == true)) // the prepared choice takes the first others that are free
            {
                var taken = command.Selections!.SelectMany(s => s.CardIds ?? []).Except(spent).ToHashSet(StringComparer.Ordinal);
                command = command with
                {
                    Selections = command.Selections!.Select(s => s.CardIds?.Intersect(spent).Any() != true ? s : s with
                    {
                        CardIds = s.CardIds.Except(spent).Concat(left.Single(l => l.Slot == s.Slot).CardIds.Where(taken.Add).Take(s.CardIds.Intersect(spent).Count())).ToArray()
                    }).ToArray()
                };
            }
            option = option with { Slots = left, Command = command };
        }
        return option;
    }

    /// <summary>The unit this card is in may go to no other battle this Attack Phase.</summary>
    private static bool Spent(Ctx x, CardView card) =>
        (card.AttachedTo is { } host ? x.Card(host) : card)?.Restrictions?.Any(r => r.Kind == SecondBattle.StatusKind) == true;
}
