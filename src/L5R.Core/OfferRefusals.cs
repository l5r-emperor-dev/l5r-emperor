namespace L5R.Core;

// Issue #1790: a choice the engine offers is one it accepts. Each rule here is asked by the command itself; this file asks the same question when the choices are listed. A game recorded before
// revision 33 is offered what it was offered then, since the engine passes for a player with nothing to do.
public sealed partial class MatchEngine
{
    private const int OfferedChoicesRevision = 33;
    /// <summary>From here the announce window of a Ranged Attack is not opened for a card that has used its Reaction this turn (Tsuruchi Yakusho).</summary>
    private const int SpentAnnounceRevision = 34;

    /// <summary>"Pass all battles" is refused while a decision is still open or owed.</summary>
    private bool MayPassAllBattlesNow() => _state.RulesRevision < OfferedChoicesRevision || !HasOpenDecisionState();

    /// <summary>A Personality who may not be assigned to any battlefield this turn (Assign's own test), in either player's assignment.</summary>
    private bool AssignmentLockedNow(CardInstance card) => _state.RulesRevision >= OfferedChoicesRevision && MovementLocked(card, MovementKinds.Assign);

    /// <summary>The listed choices the command would refuse for the moment it is taken at, disabled with the command's own reason.</summary>
    private List<ActionOption> ApplyOfferRefusals(int playerId, List<ActionOption> options)
    {
        if (_state.RulesRevision < OfferedChoicesRevision) return options;
        for (var i = 0; i < options.Count; i++)
            if (options[i] is { Enabled: true, Command: { } command } && OfferRefusal(playerId, command) is { } reason)
                options[i] = options[i] with { Enabled = false, Reason = reason };
        return options;
    }

    private string? OfferRefusal(int playerId, GameCommand command)
    {
        if (command.Type == "useAbility")
        {
            if (ConditionalMoveRefusal(command) is { } unopposed) return unopposed;
            return command.AbilityId is { } id && AbilityCatalog.All.TryGetValue(id, out var ability) && ability.Timing == "Reaction" && ability.UsesPerTurn == 1
                && ReactionTriggerKey(command.CardId, id) is { } key && _state.ReactionsTakenThisTrigger.Contains(key) ? "This card has already taken this Reaction to this trigger." : null;
        }
        // "You may not declare an attack this turn" also refuses the assignment (AssignAttackers); an empty one is still taken.
        if (command.Type == "attack" && command.Assignments?.Count > 0 && (Player(playerId).MayNotAttackThisTurn || AttackLockedByEvent(playerId))) return "You may not declare an attack this turn.";
        if (command.Type == "equip" && command.CardId is { } worn && Card(worn) is var copy && (Keyword(copy, "Unique") || Keyword(copy, "Singular"))
            && ControlsCopyOf(playerId, Definition(copy).Name, ExperienceLevel(copy))) return $"You already control this {(Keyword(copy, "Unique") ? "Unique" : "Singular")} card.";
        if (_state.Phase != Phase.Battle || _state.PendingChoice is not null || command.Type is not ("playStrategy" or "recruitReserve" or "equip")) return null;
        // The first action of the battle that a named Personality must perform, or that must carry a keyword (ApplyCore).
        if (_state.FirstActionRestriction is { } limit && limit.PlayerId == playerId
            && !(limit.ActionKeyword is { } keyword && command.Type == "playStrategy" && command.CardId is { } played && Keyword(Card(played), keyword))) return FirstActionLimitMessage(limit);
        // An additional action that only some actions may use.
        var held = _state.AdditionalActions.Where(g => g.PlayerId == playerId && Forfeitable(g)).ToArray();
        return held.Length > 0 && held.All(RestrictedGrant) ? RestrictedGrantMessage(held) : null;
    }
}
