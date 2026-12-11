namespace L5R.Core;

public sealed partial class MatchEngine
{
    // Use the same attack-kind registry as resolution. Never classify from labels or printed artwork.
    private AttackCueView? AttackCue(GameCommand? command, bool publicOnly = false, string? fallback = null, string? kind = null)
    {
        kind ??= command?.AbilityId is { } id ? AttackKind(id) : "";
        if (kind is not ("Ranged" or "Melee")) return null;
        foreach (var source in new[] { command?.PerformerId, command?.CardId, fallback })
            if (source is not null && _state.Cards.TryGetValue(source, out var card) && (!publicOnly || InPlay(card)))
                return new(kind, source);
        return null;
    }

    private AttackCueView? BuildPendingAttackCue()
    {
        if (_state.WinnerId is not null) return null;
        if (_state.PendingAttack is { } attack)
            return AttackCue(attack.Command, publicOnly: true, fallback: attack.SourceId, kind: attack.Kind) is { } cue
                ? cue with
                {
                    TargetId = attack.TargetId,
                    DestroysTargets = attack.TargetId is { } target && _state.Cards.TryGetValue(target, out var card)
                    && AttackWouldDestroy(attack.AbilityId, attack.PlayerId, card, attack.Strength, attack.SourceId) ? [target] : []
                } // issue #1507: its strength is already set
                : null;
        // Announced attacks can wait before their costs/effects execute, including a nested reaction.
        var commands = new[] { _state.PendingAnnouncedAction, _state.PendingAdditionalAction,
            _state.PendingNegatableAbility, _state.PendingOutOfPlayActionReaction, _state.ForcedDiscardContinuation }
            .Concat(_state.SuspendedWindows.AsEnumerable().Reverse().SelectMany(w =>
                new[] { w.NegatableAbility, w.OutOfPlayActionReaction, w.ForcedDiscardContinuation }));
        return commands.Where(c => c is not null).Select(c => AttackCue(c, publicOnly: true) is { } cue ? WithPredictedDestruction(cue, c!, c!.TargetId is { } t ? [t] : []) with { TargetId = c.TargetId } : null)
            .FirstOrDefault(c => c is not null);
    }

    // ---- issue #1507: would the Attack destroy its target? ----
    // The Attacks whose strength is decided as they resolve, from something chosen then (Power of Strength's chosen Personality, Tsuruchi's Arrow tokens): no prediction.
    private static readonly HashSet<string> AttackStrengthChosenLater = new(StringComparer.Ordinal) { EmperorP4MoreAbilities.PowerOfStrengthAttack, ExperiencedVariantAbilities.TsuruchiAttack };

    // The strength the Attack would have if it resolved now with this target, or null when it is only known later (a variable Gold cost sets it: the Celestial Sword of the Mantis, Hiromi, Deliberations).
    private int? PredictedAttackStrength(GameCommand command, CardInstance target)
    {
        if (command.AbilityId is not { } id || !AbilityCatalog.All.TryGetValue(id, out var ability) || AttackStrengthChosenLater.Contains(id) || ability.Cost is { Basis: GoldCostBasis.Variable }) return null;
        var player = Player(command.PlayerId);
        var source = command.PerformerId ?? command.CardId;
        var pendingModifiers = _state.AnnouncedAttackModifiers.Where(m => !m.Applied && m.PlayerId == command.PlayerId && m.ActionCardId == command.CardId).Sum(m => m.StrengthDelta); // No Hiding Place's -1
        return EffectiveAttackStrength(id, player, target, source) + pendingModifiers;
    }

    private AttackCueView WithPredictedDestruction(AttackCueView cue, GameCommand command, IEnumerable<string> targetIds)
    {
        if (command.AbilityId is not { } id || AttackStrengthChosenLater.Contains(id) || AbilityCatalog.All.TryGetValue(id, out var ability) && ability.Cost is { Basis: GoldCostBasis.Variable }) return cue;
        var destroyed = targetIds.Where(t => _state.Cards.TryGetValue(t, out var card) && PredictedAttackStrength(command with { TargetId = t }, card) is int strength
            && AttackWouldDestroy(id, command.PlayerId, card, strength, command.PerformerId ?? command.CardId)).Distinct(StringComparer.Ordinal).ToArray();
        return cue with { DestroysTargets = destroyed };
    }

    // The cue of an Attack the player is choosing a target for: each legal target it would destroy.
    private AttackCueView? ChoosingAttackCue(GameCommand first, IEnumerable<GameCommand> legal) =>
        AttackCue(first) is { } cue ? WithPredictedDestruction(cue, first, legal.Where(c => c.TargetId is not null).Select(c => c.TargetId!)) : null;
}
