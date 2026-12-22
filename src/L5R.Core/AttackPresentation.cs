namespace L5R.Core;

public sealed partial class MatchEngine
{
    // Use the same attack-kind registry as resolution. Never classify from labels or printed artwork.
    private AttackCueView? AttackCue(GameCommand? command, bool publicOnly = false, string? fallback = null, string? kind = null)
    {
        kind ??= command?.AbilityId is { } id ? AttackKind(SecondEffectAttack(id) ?? id) : "";
        if (kind is not ("Ranged" or "Melee")) return null;
        foreach (var source in new[] { command?.PerformerId, command?.CardId, fallback })
            if (source is not null && _state.Cards.TryGetValue(source, out var card) && (!publicOnly || InPlay(card)))
                return new(kind, source);
        // Issue #1666 (Mendon: "on the target"): a Strategy's Attack with no performer (Deliberations, Siege Volley, ...) has no card in play to carry its tab. Once announced its played card
        // is public (spent to the discard pile), so the cue still names it, and the client mounts the tab on the Attack's target instead. A card still in a hand is never named to the table.
        if (publicOnly && command?.CardId is { } played && _state.Cards.TryGetValue(played, out var spent) && spent.Zone != Zone.Hand && Definition(spent).Type == CardType.Strategy)
            return new(kind, played);
        return null;
    }

    // Issue #1666: an action that is not itself an Attack but whose effect ends in one its targets already fix (Power of Strength: bow one of two Personalities, then a Ranged Attack on the
    // other): its Attack tab shows while the action is chosen. Engulfing Flames' Attack is aimed after its first effect (SequencedTarget.cs), so it has its own cue below.
    private static string? SecondEffectAttack(string abilityId) => abilityId == EmperorP4MoreAbilities.PowerOfStrength ? EmperorP4MoreAbilities.PowerOfStrengthAttack : null;

    private AttackCueView? BuildPendingAttackCue()
    {
        if (_state.WinnerId is not null) return null;
        if (_state.PendingAttack is { } attack)
            return AttackCue(attack.Command, publicOnly: true, fallback: attack.SourceId, kind: attack.Kind) is { } cue
                ? cue with
                {
                    TargetId = attack.TargetId,
                    DestroysTargets = attack.TargetId is { } target && _state.Cards.TryGetValue(target, out var card)
                    && PredictingAttack(attack.Command, _ => AttackWouldDestroy(attack.AbilityId, attack.PlayerId, card, attack.Strength, attack.SourceId)) ? [target] : []
                } // issue #1507: its strength is already set
                : null;
        // Issue #1666: Engulfing Flames' Attack waits for its target after the first effect; its performer makes it, and each offered target it would destroy is listed.
        if (_state.PendingSequencedTarget is { } sequenced && AttackKind(sequenced.AttackAbilityId) is "Ranged" or "Melee" && _state.Cards.TryGetValue(sequenced.PerformerId, out var performer) && InPlay(performer))
            return new(AttackKind(sequenced.AttackAbilityId), sequenced.PerformerId, DestroysTargets: SequencedAttackDestroys(sequenced));
        // Issue #1666: Power of Strength, its two Personalities chosen, asks which to bow; its Attack's target and strength are already fixed.
        if (_state.PendingEffectChoice is { Command: { AbilityId: EmperorP4MoreAbilities.PowerOfStrength } power } && PowerOfStrengthCue(power) is { } strengthCue) return strengthCue;
        // Announced attacks can wait before their costs/effects execute, including a nested reaction.
        var commands = new[] { _state.PendingAnnouncedAction, _state.PendingAdditionalAction,
            _state.PendingNegatableAbility, _state.PendingOutOfPlayActionReaction, _state.ForcedDiscardContinuation }
            .Concat(_state.SuspendedWindows.AsEnumerable().Reverse().SelectMany(w =>
                new[] { w.NegatableAbility, w.OutOfPlayActionReaction, w.ForcedDiscardContinuation }));
        return commands.Where(c => c is not null).Select(c => AttackCue(c, publicOnly: true) is { } cue ? WithPredictedDestruction(cue, c!, c!.TargetId is { } t ? [t] : []) with { TargetId = c.TargetId } : null)
            .FirstOrDefault(c => c is not null);
    }

    // ---- issue #1507: would the Attack destroy its target? ----
    // The Attacks whose strength is decided as they resolve, from something chosen then (Tsuruchi's Arrow tokens): no prediction while the action is chosen. Power of Strength's is the first
    // target's Force: predicted once both targets are chosen (PowerOfStrengthCue).
    private static readonly HashSet<string> AttackStrengthChosenLater = new(StringComparer.Ordinal) { EmperorP4MoreAbilities.PowerOfStrengthAttack, ExperiencedVariantAbilities.TsuruchiAttack };

    // The strength the Attack would have if it resolved now with this target, or null when it is only known later. A Gold-priced Attack (Deliberations, the Celestial Sword of the Mantis,
    // Hiromi) is priced from the command's GoldAmount: the prediction for each amount (DestroysByGold).
    private int? PredictedAttackStrength(GameCommand command, CardInstance target)
    {
        if (command.AbilityId is not { } id || !AbilityCatalog.All.TryGetValue(id, out var ability) || AttackStrengthChosenLater.Contains(id)) return null;
        var player = Player(command.PlayerId);
        var source = command.PerformerId ?? command.CardId;
        var pendingModifiers = _state.AnnouncedAttackModifiers.Where(m => !m.Applied && m.PlayerId == command.PlayerId && m.ActionCardId == command.CardId).Sum(m => m.StrengthDelta); // No Hiding Place's -1
        if (ability.Cost is { Basis: GoldCostBasis.Variable })
            return source is not null && GoldPricedAttackStrength(id, command, player, target, source) is int priced ? OverriddenAttackStrength(id, priced, source, player.Id) + pendingModifiers : null;
        return EffectiveAttackStrength(id, player, target, source) + pendingModifiers;
    }

    /// <summary>Issue #1666: the strength of an Attack priced from the Gold paid for it, before the player-scoped bonuses (OverriddenAttackStrength adds them): what its execution case
    /// resolves with and what the Attack tab predicts for each amount. Null for every other Attack.</summary>
    private static readonly HashSet<string> GoldPricedAttacks = new(StringComparer.Ordinal) { WlStratACAbilities.Deliberations, "celestial-sword-mantis-attack", WlPersGates2Abilities.HiromiAttack };
    private int? GoldPricedAttackStrength(string id, GameCommand command, PlayerState player, CardInstance? target, string performerId) => id switch
    {
        // Deliberations: "Ranged Attack with strength equal to the amount you paid minus two."
        WlStratACAbilities.Deliberations => Math.Max(0, PaidGoldAmount(command) - 2) + (target is null ? 0 : AttackDefenseModifier(target, "Ranged")),
        // Celestial Sword of the Mantis: "Melee Attack with strength equal to twice the amount paid".
        "celestial-sword-mantis-attack" => AttackStrength(id, player, target, performerId) + (target is null ? 0 : AttackDefenseModifier(target, AttackKind(id))) + 2 * PaidGoldAmount(command),
        // Hiromi: "Ranged Attack with strength equal to the Gold paid".
        WlPersGates2Abilities.HiromiAttack => AttackStrength(id, player, target, performerId) + (target is null ? 0 : AttackDefenseModifier(target, AttackKind(id))) + PaidGoldAmount(command),
        _ => null
    };

    private AttackCueView WithPredictedDestruction(AttackCueView cue, GameCommand command, IEnumerable<string> targetIds)
    {
        if (command.AbilityId is not { } id || AttackStrengthChosenLater.Contains(id) || SecondEffectAttack(id) is not null) return cue;
        var targets = targetIds.Distinct(StringComparer.Ordinal).ToArray();
        string[] Destroyed(GameCommand predicted) => targets.Where(t => _state.Cards.TryGetValue(t, out var card) && PredictingAttack(predicted with { TargetId = t }, p => PredictedAttackStrength(p!, card) is int strength
            && AttackWouldDestroy(id, command.PlayerId, card, strength, command.PerformerId ?? command.CardId))).ToArray();
        if (AbilityCatalog.All.TryGetValue(id, out var ability) && ability.Cost is { Basis: GoldCostBasis.Variable })
        {
            // Issue #1666 (Mendon: "the katana follows the Gold"): one prediction per amount the player may choose; none for a variable Attack that is not Gold-priced.
            if (!GoldPricedAttacks.Contains(id) || QuoteAbilityGold(command) is not { Kind: GoldCostKind.Variable } quote) return cue;
            var low = quote.MinAmount ?? 0; var high = quote.MaxAmount ?? low;
            return cue with { DestroysByGold = Enumerable.Range(low, Math.Max(0, high - low + 1)).ToDictionary(amount => amount, amount => Destroyed(command with { GoldAmount = amount })) };
        }
        return cue with { DestroysTargets = Destroyed(command) };
    }

    // Issue #1666: the command whose hit the tab predicts. Its "may compare" choice (Unseen Assailant's Chi, Tsuruchi House Guard's Gold Cost, Nobunori's base Force) decides what is
    // compared (AttackCompareChoiceOf), as it will when the Attack resolves; without it every prediction compared Force.
    private GameCommand? _attackCuePrediction;
    private T PredictingAttack<T>(GameCommand? command, Func<GameCommand?, T> predict)
    {
        var outer = _attackCuePrediction;
        _attackCuePrediction = command;
        try { return predict(command); }
        finally { _attackCuePrediction = outer; }
    }

    // The offered second targets the sequenced Attack would destroy at its strength now.
    private string[] SequencedAttackDestroys(PendingSequencedTarget sequenced)
    {
        var player = Player(sequenced.PlayerId);
        return sequenced.Candidates.Where(t => _state.Cards.TryGetValue(t, out var card)
            && AttackWouldDestroy(sequenced.AttackAbilityId, player.Id, card, EffectiveAttackStrength(sequenced.AttackAbilityId, player, card, sequenced.PerformerId), sequenced.PerformerId)).ToArray();
    }

    // Power of Strength's Attack as ContinueEmperorP4Choice will make it: the first target's Force against the other, when he is still a legal target.
    private AttackCueView? PowerOfStrengthCue(GameCommand command)
    {
        if (command.PerformerId is not { } performerId || !_state.Cards.TryGetValue(performerId, out var performer) || !InPlay(performer)) return null;
        var first = SlotCards(command, "first").SingleOrDefault(); var other = SlotCards(command, "other").SingleOrDefault();
        var cue = new AttackCueView("Ranged", performerId);
        if (first is null || other is null) return cue;
        var attacker = Player(command.PlayerId);
        var ability = AbilityCatalog.All[EmperorP4MoreAbilities.PowerOfStrengthAttack];
        var probe = new GameCommand("useAbility", attacker.Id, _state.Version, command.CardId, AbilityId: EmperorP4MoreAbilities.PowerOfStrengthAttack, PerformerId: performerId);
        if (!InPlay(other) || !LegalAttackTarget(EmperorP4MoreAbilities.PowerOfStrengthAttack, ability, probe, attacker, performer, other)) return cue;
        var announced = _state.AnnouncedAttackModifiers.Where(m => !m.Applied && m.PlayerId == command.PlayerId && m.ActionCardId == command.CardId).Sum(m => m.StrengthDelta); // No Hiding Place's -1
        var strength = OverriddenAttackStrength(EmperorP4MoreAbilities.PowerOfStrengthAttack, InPlay(first) ? CardForce(first) : Definition(first).Force, performerId, attacker.Id) + announced;
        return cue with { TargetId = other.Id, DestroysTargets = AttackWouldDestroy(EmperorP4MoreAbilities.PowerOfStrengthAttack, attacker.Id, other, strength, performerId) ? [other.Id] : [] };
    }

    // The cue of an Attack the player is choosing a target for: each legal target it would destroy.
    private AttackCueView? ChoosingAttackCue(GameCommand first, IEnumerable<GameCommand> legal) =>
        AttackCue(first) is { } cue ? WithPredictedDestruction(cue, first, legal.Where(c => c.TargetId is not null).Select(c => c.TargetId!)) : null;
}
