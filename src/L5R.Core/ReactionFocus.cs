namespace L5R.Core;

// Issue #1380: a Reaction that answers what an action did to particular cards asks the player to pick one of those cards. Some print a wide target ("target a Personality":
// Request Authorization, the Pearl-Encrusted Staff, Improper Papers), so the window listed every Personality in play and the moving one was easy to miss. Core now names the
// affected cards on each such option (ActionOption.Focus): the pane's words ("Select a moving Personality"), and every legal answer with its complete command, the affected cards
// first, the first being the pre-selected answer. Nothing here changes what is legal: a card the printed text allows but the action did not affect stays a choice, listed after.
//
// The eleven scenarios (the audit on issue #1380), keyed by ability:
//   moving Personality        before an action resolves: negate his movement            Request Authorization, Pearl-Encrusted Staff, Improper Papers, The Earth's Strength,
//                                                                                        The Height of Courage (the performer is the choice), Tamori Tamoko
//   straightening Personality before an action resolves                                Tamori Tamoko (moving or straightening, by the action)
//   moved Personality         after an action resolves                                  Erosion, Asako Chukage, I Cast Two Shadows
//   destroyed Personality     after an action or a battle resolves                      Feign Death, The Empress' Address (each in both windows)
//   destroyed Follower        after an action resolves                                  The Tachikaze
//   bowed Personality         after an action resolves                                  Togashi Hizumi, Quagmire
//   bowed Ring                after an action resolves                                  Centering the Soul (both), Itoku, Deception Revealed
//   targeted Follower         after an action targets                                   Hida Mochitoko
//   targeted card             after an action targets a card in this unit               Champion of Thunder, O-Yoroi Troops
//   dueling Personality       before a duel begins                                      He's Mine!
//   performing Personality    after an action resolves                                  An Insult Answered
public sealed partial class MatchEngine
{
    private enum FocusAffected { Legal, Movers, Tamoko, LastAction, BattleDestroyed, BowedCandidates, WindowTarget }

    private sealed record FocusScenario(string Role, string CardType, FocusAffected Affected, string? Kind = null, bool ByPerformer = false, bool ToBattleOnly = false);

    private static readonly Dictionary<string, FocusScenario> FocusScenarios = new(StringComparer.Ordinal)
    {
        [EmperorP3Abilities.RequestNegate] = new("moving", "Personality", FocusAffected.Movers, ToBattleOnly: true), // "his movement to the current battlefield"
        ["pe-pearl-negate-movement"] = new("moving", "Personality", FocusAffected.Movers),
        ["wl-improper-papers"] = new("moving", "Personality", FocusAffected.Movers),
        ["earths-strength-negate-move"] = new("moving", "Personality", FocusAffected.Movers),
        ["height-courage-negate"] = new("moving", "Personality", FocusAffected.Movers, ByPerformer: true),
        ["tamoko-negate"] = new("moving", "Personality", FocusAffected.Tamoko),
        [EmperorP3Abilities.ErosionWeaken] = new("moved", "Personality", FocusAffected.LastAction, MovedKind),
        ["chukage-follow"] = new("moved", "Personality", FocusAffected.LastAction, MovedKind),
        ["cast-two-shadows-move"] = new("moved", "Personality", FocusAffected.LastAction, MovedKind),
        [TfStrategiesAAbilities.FeignAction] = new("destroyed", "Personality", FocusAffected.LastAction, DestroyedKind),
        ["empress-address-action"] = new("destroyed", "Personality", FocusAffected.LastAction, DestroyedKind),
        [TfStrategiesAAbilities.FeignBattle] = new("destroyed", "Personality", FocusAffected.BattleDestroyed),
        ["empress-address-battle"] = new("destroyed", "Personality", FocusAffected.BattleDestroyed),
        ["w739-tachikaze-collect"] = new("destroyed", "Follower", FocusAffected.LastAction, DestroyedKind),
        ["hizumi-negate-straighten"] = new("bowed", "Personality", FocusAffected.BowedCandidates),
        ["quagmire-negate-straighten"] = new("bowed", "Personality", FocusAffected.BowedCandidates),
        [EmperorP3Abilities.CenteringStraighten] = new("bowed", "Ring", FocusAffected.Legal),
        [EmperorP3Abilities.CenteringStraightenVoid] = new("bowed", "Ring", FocusAffected.Legal),
        [EmperorP1Abilities.ItokuRing] = new("bowed", "Ring", FocusAffected.Legal),
        ["deception-revealed-straighten"] = new("bowed", "Ring", FocusAffected.Legal),
        ["mochitoko-negate"] = new("targeted", "Follower", FocusAffected.Legal),
        ["champion-of-thunder-negate"] = new("targeted", "card", FocusAffected.WindowTarget),
        ["hes-mine-substitute"] = new("dueling", "Personality", FocusAffected.Legal),
        ["insult-answered-duel"] = new("performing", "Personality", FocusAffected.Legal),
    };

    /// <summary>The ability ids that carry a Focus (for the audit test: each must be a wired Reaction).</summary>
    public static IReadOnlyCollection<string> ReactionFocusAbilityIds => FocusScenarios.Keys;

    private ActionOption[] WithReactionFocus(ActionOption[] options, int playerId)
    {
        if (_focusProbe || _state.PendingChoice is null || !options.Any(o => o.Enabled && o.Command?.AbilityId is { } id && FocusScenarios.ContainsKey(id))) return options;
        var focus = new Dictionary<(string?, string), ReactionFocusView?>();
        return options.Select(o =>
        {
            if (!o.Enabled || o.Command is not { AbilityId: { } id } || !FocusScenarios.TryGetValue(id, out var scenario)) return o;
            var key = (o.CardId, id);
            if (!focus.TryGetValue(key, out var view)) focus[key] = view = BuildReactionFocus(options.Where(x => x.Enabled && x.CardId == o.CardId && x.Command?.AbilityId == id).ToArray(), scenario, playerId);
            return view is null ? o : o with { Focus = view };
        }).ToArray();
    }

    private ReactionFocusView? BuildReactionFocus(ActionOption[] group, FocusScenario scenario, int playerId)
    {
        // Every legal answer of the play, with the command that gives it; the first command offered for a card wins (a card listed twice is one answer).
        var choices = new List<(string Card, GameCommand Command)>();
        void Offer(string card, GameCommand command) { if (!choices.Any(c => c.Card == card)) choices.Add((card, command)); }
        foreach (var option in group)
        {
            var command = option.Command!;
            if (scenario.ByPerformer) { if (command.PerformerId is { } performer) Offer(performer, command); }
            else if (option.TargetIds is { Length: > 0 } targets) foreach (var target in targets) Offer(target, command with { TargetId = target });
            else if (command.TargetId is { } target) Offer(target, command);
        }
        var role = scenario.Role;
        string[] affected;
        switch (scenario.Affected)
        {
            case FocusAffected.Movers:
                affected = HeldActionMovers(scenario.ToBattleOnly);
                break;
            case FocusAffected.Tamoko:
                // Tamoko names no card of her own: the window's subject is the one she answers for, moving or straightening by what the action does to him.
                if (_state.PendingNegatableAbility is not { AbilityId: { } acting } pending || ReactionAffectedId(pending) is not { } subject) return null;
                role = MoveOrStraightenKind(acting) == "move" ? "moving" : "straightening";
                affected = [subject];
                if (choices.Count == 0) Offer(subject, group[0].Command!);
                break;
            case FocusAffected.LastAction:
                affected = _state.LastResolvedAction?.Affected.Where(a => a.Kind == scenario.Kind).Select(a => a.CardId).Distinct(StringComparer.Ordinal).ToArray() ?? [];
                break;
            case FocusAffected.BattleDestroyed:
                affected = _state.PendingAfterResolution?.DestroyedCardIds.ToArray() ?? [];
                break;
            case FocusAffected.BowedCandidates:
                affected = [.. _state.BowReactionCandidateIds];
                break;
            case FocusAffected.WindowTarget:
                affected = _state.PendingNegatableAbility is { } targeted ? ReactionWindowTargets(targeted).OfType<string>().ToArray() : [];
                break;
            default:
                affected = choices.Select(c => c.Card).ToArray();
                break;
        }
        var ordered = affected.Where(a => choices.Any(c => c.Card == a)).Distinct(StringComparer.Ordinal).ToArray();
        if (ordered.Length == 0) return null;
        var list = ordered.Select(a => new ReactionFocusChoice(a, true, choices.First(c => c.Card == a).Command))
            .Concat(choices.Where(c => !ordered.Contains(c.Card)).Select(c => new ReactionFocusChoice(c.Card, false, c.Command))).ToArray();
        var whose = ordered.All(a => _state.Cards.TryGetValue(a, out var card) && card.OwnerId == playerId) ? "your" : "a";
        return new($"Select {whose} {role} {scenario.CardType}", role, scenario.CardType, list);
    }

    // ---- who the held action moves ------------------------------------------------------------------------------------------------------------------------------------------------------
    // Many move-to-battle abilities name their movers only in their effect code (Mirumoto Michi moves himself, The Earth Flows its target, Charge into Danger its performer), so no spec says
    // who moves. The engine answers instead: a copy of the match declines every Reaction until the held action has resolved, and the cards it recorded as moved are the movers. Movement is
    // public once the action resolves, and the copy is discarded. One probe per match version; the copy never builds a Focus of its own.
    private bool _focusProbe;
    private (long Version, bool ToBattle, string[] Ids)? _focusMovers;

    private string[] HeldActionMovers(bool toBattleOnly)
    {
        if (_state.PendingNegatableAbility is not { } held) return [];
        if (_focusMovers is { } memo && memo.Version == _state.Version && memo.ToBattle == toBattleOnly) return memo.Ids;
        string[] ids;
        try { ids = ProbeMovers(held, toBattleOnly); }
        catch (Exception) { ids = DeferredActionMovers(held).Distinct(StringComparer.Ordinal).ToArray(); } // a resolution the probe cannot run: the movers the action's spec names
        _focusMovers = (_state.Version, toBattleOnly, ids);
        return ids;
    }

    private string[] ProbeMovers(GameCommand held, bool toBattleOnly)
    {
        var probe = Clone(); probe._focusProbe = true;
        var battle = _state.CurrentBattleProvince;
        var earlierSequence = _state.Events.LastOrDefault()?.Sequence ?? -1;
        static bool Same(GameCommand? a, GameCommand b) => a is not null && a.AbilityId == b.AbilityId && a.CardId == b.CardId && a.TargetId == b.TargetId && a.PerformerId == b.PerformerId && a.PlayerId == b.PlayerId;
        for (var step = 0; step < 24 && Same(probe._state.PendingNegatableAbility, held) && probe._state.PendingChoice is not null; step++)
        {
            var priority = probe._state.PriorityPlayerId;
            var decline = probe.QueryActions(priority).FirstOrDefault(a => a.Enabled && a.Command is not null && a.Type is "declineReaction" or "pass")
                ?? probe.QueryActions(1 - priority).FirstOrDefault(a => a.Enabled && a.Command is not null && a.Type is "declineReaction" or "pass");
            if (decline is null || !probe.Execute(decline.Command! with { ExpectedVersion = probe.Version }).Accepted) break;
        }
        // The held action's own record: what it has done so far, and its finished record (never an earlier action's, if it stopped on a choice).
        // The copy's record is the held action's only if the action resolved in the copy (its abilityUsed comes after the window's events).
        var resolved = probe._state.Events.Any(e => e.Sequence > earlierSequence && e.CardId == held.CardId && e.Type is "abilityUsed" or "strategyPlayed" or "abilityResolved");
        var finished = resolved && probe._state.LastResolvedAction is { } last && last.AbilityId == held.AbilityId && last.SourceId == held.CardId ? last.Affected : [];
        var facts = probe._state.CurrentActionAffected.Concat(finished);
        return facts.Where(a => a.Kind == MovedKind && (!toBattleOnly || a.ToBattlefield is not null && a.ToBattlefield == battle))
            .Select(a => a.CardId).Where(id => _state.Cards.TryGetValue(id, out var card) && Definition(card).Type == CardType.Personality
                // a "move" to where he already stands is no movement (a target already at the battle)
                && probe._state.Cards.TryGetValue(id, out var after) && (after.Zone, after.ProvinceIndex) != (card.Zone, card.ProvinceIndex)).Distinct(StringComparer.Ordinal).ToArray();
    }
}
