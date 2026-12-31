using L5R.Core;

namespace L5R.AI;

// Issue #1816 (Mendon: "stop bots from playing actions that have no effect"): every bot. An ability (a Reaction included) or Strategy that would change nothing but what it spends is never chosen while there is anything else
// to do. The engine answers it (MatchEngine.ChangesNothing) on redealt copies of the match, so it holds for every card and shows the bot nothing hidden. It is asked before the look-ahead, which searches
// moves the scoring rules had ruled out: The Power of One with nothing bowed was chosen there on the noise between its playouts and a pass's. Without a sampler (a playout's own bots) nothing is asked.
public static partial class TrainingOpponent
{
    /// <summary>The highest-ranked moves that are checked: past what the look-ahead searches (lkK), so a dropped move is replaced by a checked one.</summary>
    private const int UselessCheckDepth = 6;

    private static (ActionOption Action, GameCommand Command, double Score)[] WithoutUselessActions(Ctx x, (ActionOption Action, GameCommand Command, double Score)[] candidates)
    {
        if (x.Memory.Sampler is not { } sampler || candidates.Length < 2) return candidates;
        var kept = new List<(ActionOption, GameCommand, double)>(); MatchEngine[]? deals = null;
        foreach (var candidate in candidates)
        {
            if (kept.Count < UselessCheckDepth && candidate.Command.Type is ("useAbility" or "playStrategy"))
            {
                // Two deals, so an effect that hangs on a hidden card is not missed for one unlucky deal.
                deals ??= [sampler((ulong)x.View.Version * 2 + 1), sampler((ulong)x.View.Version * 2 + 2)];
                if (deals.All(deal => deal.ChangesNothing(candidate.Command))) continue;
            }
            kept.Add(candidate);
        }
        return kept.Count == 0 ? candidates : [.. kept];
    }
}
