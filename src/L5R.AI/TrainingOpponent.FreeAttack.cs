using L5R.Core;

namespace L5R.AI;

// Issue #1837 (Mendon): "given the opportunity, she will clear the field of all opposing cards that can be ... then pass". An attack that costs nothing and may be used any number of times (Isawa Kaname's Ranged 1
// Attack) is taken before the bot passes in a battle, on each card it ends up destroying: at once, with her own Reaction, or step by step out of Koshin Keep. A card it cannot destroy, a Shieldman's unit for one,
// is never shot at. Each shot is played out on a redealt copy of the match with the other player passing, so it shows the bot nothing hidden. Every level; without a sampler (a playout's own bots) nothing is asked.
public static partial class TrainingOpponent
{
    private const int FreeAttackSteps = 60;

    private static (ActionOption Action, GameCommand Command, double Score)? FreeAttack(Ctx x, GameCommand chosen)
    {
        if (x.View.Phase != Phase.Battle || x.Memory.Sampler is not { } sampler || !MayGiveWayToFreeAttack(chosen)) return null;
        var me = x.View.ViewerId;
        if (x.View.PendingChoice is not null)
        {
            // Her own Reaction to her own attack: used when the target survives without it and not with it.
            var boost = x.Actions.FirstOrDefault(a => a is { Enabled: true, Command.Type: "useAbility", Command.CardId: { } id } && HasFreeAttack(x.Card(id)));
            if (boost is null) return null;
            var deal = sampler((ulong)x.View.Version * 2 + 1);
            return Remaining(deal, new("pass", me, x.View.Version), me) is { } without && Remaining(deal, boost.Command!, me) is { } with && with < without ? (boost, boost.Command!, 0) : null;
        }
        var shots = x.Actions.Where(a => a.Enabled && a.Command is not null && MatchEngine.IsFreeRepeatableAttack(a.Command.AbilityId))
            .SelectMany(a => (a.TargetIds ?? []).Select(id => (Action: a, Command: a.Command! with { TargetId = id })))
            .Where(s => x.Card(s.Command.TargetId) is { } target && target.OwnerId != me && !x.Memory.IsRejected(x.View.Version, s.Command)).ToArray();
        if (shots.Length == 0) return null;
        var table = sampler((ulong)x.View.Version * 2 + 1);
        // The strongest first: her Reaction is once a turn, and the largest card it can finish is worth it most.
        foreach (var shot in shots.OrderByDescending(s => x.Card(s.Command.TargetId)!.Force).ThenBy(s => s.Command.TargetId, StringComparer.Ordinal))
            if (Destroys(table, shot.Command, me, react: false) || Destroys(table, shot.Command, me, react: true)) return (shot.Action, shot.Command, 0);
        return null;
    }

    private static bool MayGiveWayToFreeAttack(GameCommand command) =>
        command.Type is "pass" or "passAllBattles" or "declineReaction" or "declineAdditionalAction" || MatchEngine.IsFreeRepeatableAttack(command.AbilityId);

    private static bool HasFreeAttack(CardView? card) => card?.Definition?.Abilities?.Any(MatchEngine.IsFreeRepeatableAttack) == true;

    /// <summary>Whether the attack, repeated on the same card for as long as the bot keeps the action, destroys it while the other player only passes.</summary>
    private static bool Destroys(MatchEngine table, GameCommand shot, int me, bool react)
    {
        var game = table.Clone();
        for (var step = 0; step < FreeAttackSteps; step++)
        {
            if (!game.Execute(shot with { ExpectedVersion = game.Version }).Accepted) return false;
            for (var open = 0; game.State.PendingChoice is not null && open < 12; open++)
            {
                var mine = react && game.State.PriorityPlayerId == me ? game.QueryActions(me).FirstOrDefault(a => a is { Enabled: true, Command.Type: "useAbility" } && a.Command.CardId == shot.CardId) : null;
                if (!game.Execute(mine?.Command ?? new("pass", game.State.PriorityPlayerId, game.Version)).Accepted) return false;
            }
            if (!OnTheTable(game, shot.TargetId!)) return true;
            if (game.State.PriorityPlayerId != me || game.State.Phase != Phase.Battle) return false;
        }
        return false;
    }

    /// <summary>How many of the other player's cards are at a battlefield once the command is taken and every window it opens is passed; null when it is refused.</summary>
    private static int? Remaining(MatchEngine table, GameCommand command, int me)
    {
        var game = table.Clone();
        if (!game.Execute(command with { ExpectedVersion = game.Version }).Accepted) return null;
        for (var open = 0; game.State.PendingChoice is not null && open < 12; open++)
            if (!game.Execute(new("pass", game.State.PriorityPlayerId, game.Version)).Accepted) return null;
        return game.State.Cards.Values.Count(c => c.OwnerId != me && c.Zone is (Zone.Battlefield or Zone.Attached));
    }

    private static bool OnTheTable(MatchEngine game, string id) => game.State.Cards.TryGetValue(id, out var card) && card.Zone is Zone.Battlefield or Zone.Attached;
}
