namespace L5R.Core;

// "Pass all battles" (issue #628, Mendon's request): a button for either player while battles are being fought. It passes the player's next action
// and keeps passing it for every remaining battle of the Attack Phase, so a player with nothing to play does not click through each battle.
//
//   * Taking it is a pass (the ordinary Pass, with its forced-pass, first-action and Killing Grounds handling) and sets a per-player flag.
//   * While a flagged player holds the priority and nothing is waiting for an answer, the engine passes for them (RunPassAllBattles, after each command).
//     As Attacker the same applies to choosing the next battle: the lowest remaining battlefield is selected, then the next lowest.
//   * The Engage window is the one exception (issue #803): a flagged player has chosen to take no action in the battles, so the engine declines their Engage
//     Reactions for them. A window the other player can still use stays open for the other player.
//   * Every other decision or window that needs the flagged player is never answered for them: a Reaction before, during or after the battle's resolution
//     (Akodo Dairuko's, issue #1489), an Either/Or, a duel ... The engine waits, the flag stays raised whatever they answer, and it carries on afterwards.
//   * An action (an ability, a Strategy, a Reserve recruit, an equip; a Reaction is one, in the Engage window or at the resolution) taken by the OTHER player in a battle ends the pass: the flag is cleared and the
//     player must choose Pass all battles again.
//   * If both players take it, every remaining battle is resolved without further actions and the Attack Phase ends.
//   * The flags last only while battles are being fought: they are cleared the moment the Phase leaves Battle / BattleSelection.
//
// The passes the engine makes are not recorded as commands of their own: they follow deterministically from the command that raised the flag and the
// ones after it, so a replay of the recorded commands reaches the same state.

public sealed partial class MatchState
{
    /// <summary>Per player: has taken "Pass all battles" and not been interrupted. Public information.</summary>
    [System.Text.Json.Serialization.JsonPropertyOrder(1140)]
    public bool[] PassAllBattles { get; set; } = [false, false];

    /// <summary>Which automatic decisions the engine makes, for replays recorded before one changed: a replay holds only the players' own commands, so the engine must
    /// make the same unrecorded ones it made when the game was played. A new match has the current revision; a replay carries the one it was recorded under (none: 0).
    /// 0: Pass all battles also declines "before this battle resolves" Reactions, and a Reaction never ends the other player's pass (issue #803).
    /// 1: Pass all battles declines only Engage Reactions, and a Reaction at the Engage or the resolution ends the other player's pass (issue #1489).
    /// 2: a card in a dead pile, a discard pile or removed from the game is never bowed (issue #1491; the bowed flag is part of the recorded final digest).
    /// 3: copying one ability copies the whole printed action, every id sharing its usage limit, as one choice (issue #1497).
    /// 4: an after-action window opened in the Engage window sets it aside and gives it back (issue #1511).
    /// 5: a recycled Strategy or Event grants its ability again, even to the same Personality, as a further copy (issue #1524).
    /// 6: a trait without "may" is applied by the engine, never offered as a Reaction (issue #1533, MandatoryTraits.cs).
    /// 7: a trait without "may" that needs a choice may not be passed while it can be used (issue #1538, MandatoryTraits.cs).
    /// 8: Two Hands' additional actions admit a Strategy its Kensai performs (issue #1540, TwoHandsStrategies.cs).
    /// 9: Ring of Earth and False Ring of Air count enemy units that were ever at the battlefield, not only those left at the resolution (issue #1546, BattleOpposition.cs).
    /// 10: the Jade Championship straightens its Shugenja at every end of a Spell's action, a look or a search included (issue #1616, Wave738.cs).
    /// 11: Cast Aside Appearances counts a Shugenja without Nonhuman as Human (issue #1620, WlSpellsRings.cs).
    /// 12: a duel's action that bowed a Personality opens the "after your action bowed a Personality" window (Tamori Ruya; issue #1622, EmperorP3Windows.cs).
    /// 13: a duel-won Reaction (Kitsuki Horume) is used once per turn, not once per duel (issue #1625, Dueling.cs).
    /// 14: Tamori Ruya targets a Personality at the location of a Personality her action bowed, not at her own (issue #1627, ruling R-113).
    /// 15: a Focus Effect's "you" is the player who focused the card, not its owner (issue #1642, Dueling.cs FocuserOf).
    /// 16: A Game of Dice costs its printing's 0 Gold, not 3 (issue #1653, ruling R-115, ForgottenLegacyBatch3.cs GameOfDiceLegacyCost).
    /// 17: Ninube Shiho costs his printing's 6 Gold, not 4 (issue #1659, ruling R-116, PrintingCorrections.cs).
    /// 18: Shosuro Aroru - exp2 offers only cards the held action can legally target (issue #1662, EmperorP3Priority.cs AroruCanRedirectTo).
    /// 19: Kitsu Miro, Yasuki Tono and Togashi Korimi cost their Emperor-era printings' 7, 4 and 7; Bounty Hunter and Oriole Imperial Vanguard have Honor Requirements 1 and 2 (issue #1664, ruling R-118, PrintingCorrections.cs).
    /// 20: "your performing Yojimbo" and Boiling Point's "your Yojimbo" include a Follower with the keyword (issue #1692, ruling R-119, CardAbilities.cs IsUnitCardForKeyword).
    /// 21: Duty Over All Things brings in a discarded Yojimbo Follower, attached to a Personality (issue #1696, ruling R-120, Wave835.cs).
    /// 22: Practicing Kata's Battle/Open Equip covers Spells, so a player who can use it so is not passed for (issue #1706, TimingGrants.cs).
    /// 23: Stockpiled Resources and Surrounded! need a performer at the current battlefield (issue #1712, CardAbilities.cs).
    /// 24: a card given to another player stays his while it is being played or its effect lasts, and goes to its owner's deck, not his (issue #1761, AttachAction.cs).
    /// 25: every way of attaching a card charges the Equip price, all discounts included, and Cultist Infiltrator is offered on an opponent's Personality (issue #1766, GoldQuotes.cs, TimingGrants.cs).
    /// 26: the Second-Battle Rule: a unit that attacked in a battle that resolved does not move or assign to another in the same Attack Phase (issue #1796, SecondBattle.cs).
    /// 27: "your performing Scout" (Ninja, Monk, Spirit, Nonhuman, Battle Maiden) includes a Follower with the keyword (issue #1797, KeywordPerformers.cs).
    /// 28: a Terrain that destroys the Terrain in play first (Ancient Feud) is offered while one is in play, and Ancient Feud destroys every other one there (issue #1802, TerrainStatics.cs).
    /// 29: a Terrain protected from another Terrain (Map of the Northern Colonies) is not destroyed by one played as a Strategy; both are in play (R-130, TerrainStatics.cs).
    /// 30: with several Terrains that can be destroyed, the player of "Destroy a Terrain (if able)" chooses which (TerrainStatics.cs).
    /// 31: Shinjo Tselu's discard is one card, after the action that targeted him resolves (R-131, DaigotsuBofana.cs).
    /// 32: Aberrations and Fires of Turmoil name whose Fate deck is discarded from (R-132, CardAbilities.cs); a command without it is the acting player's own only in an earlier game.
    /// 33: a choice the rules would refuse is not offered (issue #1790, OfferRefusals.cs), and Ietsuno, Susaiken, Distant Expansion and Goju Bunoro see the second card of Plains of Otosan Uchi (issue #1794).
    /// 34: Tsuruchi Yakusho's window is not opened once he has used his Reaction this turn (issue #1786).
    /// 35: an ability usable any number of times is refused when nothing has changed since the same use of it (issue #1837, R-133, RepeatedUse.cs).</summary>
    [System.Text.Json.Serialization.JsonPropertyOrder(1143)]
    public int RulesRevision { get; set; } = MatchEngine.CurrentRulesRevision;
}

public sealed partial class MatchEngine
{
    private const int PassAllBattlesStepLimit = 256;
    public const int CurrentRulesRevision = 35;

    /// <summary>Issue #1489: Reactions at a battle's resolution are the flagged player's own to answer. False only while replaying a game recorded before the change.</summary>
    private bool PassAllOffersResolutionReactions => _state.RulesRevision >= 1;

    private bool PassAllBattlesOn(int playerId) => _state.PassAllBattles[playerId];

    private bool InBattles() => _state.Phase is Phase.Battle or Phase.BattleSelection;

    /// <summary>ApplyCore's handling of the command: raises the flag, and in a battle returns the Pass it stands for (in the battle selection there is nothing to pass:
    /// the next battle is chosen by <see cref="RunPassAllBattles"/>).</summary>
    private GameCommand BeginPassAllBattles(GameCommand command)
    {
        Require(InBattles(), "Pass all battles is available while battles are being fought.");
        Require(!HasOpenDecisionState(), "Finish the pending decision first.");
        _state.PassAllBattles[command.PlayerId] = true;
        Emit("passAllBattles", $"{Player(command.PlayerId).Name} will pass in every remaining battle.", command.PlayerId);
        return _state.Phase == Phase.Battle ? command with { Type = "pass" } : command;
    }

    /// <summary>ApplyCore's check before a command runs: an action taken by a player in a battle ends the other player's pass.</summary>
    private void InterruptPassAllBattles(GameCommand command)
    {
        if (_state.Phase != Phase.Battle || command.PlayerId is not (0 or 1) || command.Type is not ("playStrategy" or "recruitReserve" or "equip" or "useAbility")) return;
        var other = 1 - command.PlayerId;
        if (!_state.PassAllBattles[other]) return;
        _state.PassAllBattles[other] = false;
        Emit("passAllBattlesInterrupted", $"{Player(command.PlayerId).Name} took an action: {Player(other).Name}'s pass of all battles ends.", other);
    }

    /// <summary>Apply's tail: the flags last only while battles are being fought.</summary>
    private void PassAllBattlesTail()
    {
        if (!InBattles() && (_state.PassAllBattles[0] || _state.PassAllBattles[1])) _state.PassAllBattles = [false, false];
    }

    /// <summary>What the engine does next for the player holding the priority, or null when nothing is owed (no flag, a decision open, or no battle to choose).</summary>
    private GameCommand? NextPassAllBattlesCommand()
    {
        if (_state.WinnerId is not null || !InBattles()) return null;
        var player = _state.PriorityPlayerId;
        if (HasOpenDecisionState()) return NextPassAllReactionDecline();
        if (NextIdleBattleCommand() is { } idle) return idle; // issue #894 (IdleBattles.cs): an empty battle with nothing to play, or the one battlefield left
        if (player is not (0 or 1) || !PassAllBattlesOn(player)) return null;
        if (_state.Phase == Phase.Battle) return new("pass", player, _state.Version);
        return player == _state.ActivePlayerId && _state.UnresolvedBattlefields.Count > 0
            ? new("selectBattle", player, _state.Version, Province: _state.UnresolvedBattlefields.Min())
            : null;
    }

    /// <summary>The Reaction the engine declines for a player who has taken Pass all battles: the Engage window, and nothing else open.
    /// Null when the window is something else (a Reaction at the battle's resolution is the player's own to answer, issue #1489), or the player holding it is not flagged.</summary>
    private GameCommand? NextPassAllReactionDecline()
    {
        if (_state.PendingChoice is not { Type: "engageReaction" or "beforeBattleReaction" } pending || pending.Type == "beforeBattleReaction" && PassAllOffersResolutionReactions) return null;
        foreach (var decision in DecisionStates)
            if (decision.Name is not (nameof(MatchState.PendingChoice) or nameof(MatchState.PendingEngage) or nameof(MatchState.PendingBeforeBattleResolve)) && decision.Open(_state)) return null;
        foreach (var decision in EngineHooks.DecisionState.Items) if (decision(_state)) return null;
        var holder = pending.Type == "engageReaction" ? _state.PriorityPlayerId : pending.PlayerId;
        if (holder is not (0 or 1) || !PassAllBattlesOn(holder)) return null;
        return new("declineReaction", holder, _state.Version);
    }

    /// <summary>Execute's tail: carries out the passes and battle selections the raised flags owe, each as an ordinary command of its own.</summary>
    private CommandResult RunPassAllBattles(CommandResult result)
    {
        if (NextPassAllBattlesCommand() is null) return result;
        var events = new List<GameEvent>(result.Events);
        for (var step = 0; step < PassAllBattlesStepLimit && NextPassAllBattlesCommand() is { } next; step++)
        {
            var recorded = _commands.Count;
            var done = ExecuteOne(next);
            _commands.RemoveRange(recorded, _commands.Count - recorded);
            events.AddRange(done.Events);
            if (done.Accepted) continue;
            if (!PassAllBattlesOn(next.PlayerId)) break; // an idle-battle command (IdleBattles.cs) the rules refused: the player decides for themselves, no flag is involved
            // The engine could not pass for the player (a rule stands in the way): the pass ends, and the player decides for themselves.
            var first = _state.Events.Count;
            _state.PassAllBattles[next.PlayerId] = false;
            Emit("passAllBattlesInterrupted", $"{Player(next.PlayerId).Name}'s pass of all battles ends: {done.Error}", next.PlayerId);
            _state.Version++;
            events.AddRange(_state.Events.Skip(first));
            break;
        }
        return result with { Version = _state.Version, Events = events.ToArray() };
    }
}
