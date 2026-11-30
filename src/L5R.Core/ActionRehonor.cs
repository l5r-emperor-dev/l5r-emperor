namespace L5R.Core;

// Issue #1384: Comprehensive Rules, Honor (rehonoring): "Before a player gains one or more points of Honor from an action or trait that targeted, came from, or was performed by one or more
// of his or her dishonorable Personalities, if rehonoring the Personalities is not one of that action or trait's effects, the dishonorable Personalities' rehonoring is substituted for the
// Honor gain; that is, the Honor gain does not occur and the Personality or Personalities are rehonored. (Dishonorable status is checked when the Personality is targeted, etc.)" and "If,
// during one of these effects, the rehonoring is negated or otherwise fails, the Honor is still not gained."
//
// Before, only the cards whose code called GainHonorFromPerformer applied it; The Aerie's "the winner's controller gains 1 Honor" gave the Crane player Honor while Doji Yoshitada, the
// dishonorable Samurai who won, stayed dishonorable. GainHonor now applies it to every Honor gain made by an action that "came from, or was performed by" the player's Personality: the
// action's named performer, its source Personality (or the wielder of an attachment, who performs its actions), and a duel's challenger. Only the gaining player's own dishonorable
// Personalities count, and only those already dishonorable when the action was announced: one the action itself dishonored (as a cost or an effect) was honorable when he chose to perform.
// The rule's "targeted" half (issue #1386, Mendon): the gaining player's own dishonorable targets count too, so a performer and a target in common are either or both rehonored, and a
// gain for the other player (Doji Yoshitada's choice) rehonors that player's dishonorable target instead.
public sealed partial class MatchEngine
{
    /// <summary>Called by GainHonorCore before anything else. True when the gain was replaced by rehonoring (the Honor is not gained).</summary>
    private bool RehonorReplacesGain(int playerId, int amount, string reason)
    {
        if (amount <= 0 || _rulebookHonorChange || !CurrentActionFacts(out var key, out _)) return false;
        var command = _runningCommand ?? _attackCommandInResolution ?? _state.PendingAttack?.Command;
        // Issue #1386 (Mendon): the action's targets count too ("targeted ... his or her dishonorable Personalities"). When a player's performer and target are in common, either or both,
        // if dishonorable, are rehonored instead; a gain for another player is replaced by rehonoring that player's own dishonorable target (Doji Yoshitada's choice of the other player,
        // The Aerie's winning target).
        // "If rehonoring the Personalities is not one of that action's effects": an action that rehonors its target (Kitsune Den, A Gentle Word) keeps its gain for the target; a
        // dishonorable performer of such an action still replaces it.
        var rehonorsTarget = command?.AbilityId is { } abilityId && AbilityCatalog.All.TryGetValue(abilityId, out var ability) && ability.Label.Contains("ehonor", StringComparison.OrdinalIgnoreCase);
        var dishonorable = ActionHonorSubjects(command, includeTargets: !rehonorsTarget).Distinct(StringComparer.Ordinal)
            .Select(id => _state.Cards.TryGetValue(id, out var card) ? card : null).OfType<CardInstance>()
            .Where(c => c.OwnerId == playerId && c.Dishonorable && InPlay(c) && Definition(c).Type == CardType.Personality && _state.DishonoredDuringAction?.Contains(key + "|" + c.Id) != true)
            .ToArray();
        if (dishonorable.Length == 0) return false;
        foreach (var card in dishonorable) Rehonor(card);
        Emit("honorGainRehonored", $"{string.Join(" and ", dishonorable.Select(c => Definition(c).Name))} {(dishonorable.Length == 1 ? "is" : "are")} rehonored instead of {Player(playerId).Name} gaining {amount} Honor from {reason}.",
            playerId, dishonorable[0].Id);
        return true;
    }

    // The Personalities an action came from or was performed by: the command's performer and source (an attachment's wielder), and the challenger of the duel it started; with
    // includeTargets, also the Personalities it targeted (a duel's challenged Personality among them).
    private IEnumerable<string> ActionHonorSubjects(GameCommand? command, bool includeTargets)
    {
        if (command is not null)
        {
            if (command.PerformerId is { } performer) yield return performer;
            if (command.CardId is { } source && _state.Cards.TryGetValue(source, out var sourceCard))
            {
                yield return source;
                if (sourceCard.Zone == Zone.Attached && sourceCard.AttachedTo is { } wielder) yield return wielder;
            }
            if (includeTargets && command.TargetId is { } target) yield return target;
            if (includeTargets) foreach (var selected in command.Selections?.SelectMany(s => s.CardIds ?? []) ?? []) yield return selected;
        }
        if (_state.PendingDuel is { ChallengerId.Length: > 0 } duel) yield return duel.ChallengerId;
        if (includeTargets && _state.PendingDuel is { ChallengedId.Length: > 0 } challenged) yield return challenged.ChallengedId;
    }

    /// <summary>Dishonor(...)'s note: a Personality the action being resolved dishonors was not dishonorable when it was targeted or chose to perform.</summary>
    private void NoteDishonoredDuringAction(CardInstance card)
    {
        if (CurrentActionFacts(out var key, out _)) (_state.DishonoredDuringAction ??= []).Add(key + "|" + card.Id);
    }
}
