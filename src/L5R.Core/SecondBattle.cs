namespace L5R.Core;

// Issue #1796, the Second-Battle Rule (Comprehensive Rules): "If a unit was in an attacking army at any point during the resolution of a battle at that army's battlefield, then before the unit moves or
// assigns to a battlefield during the same Attack Phase, the unit's movement or assignment does not happen." It "does not restrict the taking of actions": the action is legal and its other effects happen.
//   * Attackers only, and only of a battle that reached its resolution. Straightening (Conqueror included) changes nothing.
//   * It is a rule and not a negation, so nothing that protects a movement from being negated (Yoritomo Hiromi, Winter Sled) lets the unit move, and no one-shot negation is spent on it.
//   * It lasts for one Attack Phase, an additional one (Aramasu's Legacy, Retribution, ...) being its own. A battle a card fights inside the Action Phase (Ambush) belongs to none and marks nobody.
public static class SecondBattle
{
    /// <summary>The <see cref="CardRestrictionView.Kind"/> of the public status.</summary>
    public const string StatusKind = "secondBattle";
    public const string RuleName = "Second-Battle Rule";

    /// <summary>Which cards an ability tries to move to a battlefield, beyond what its <see cref="AbilityDefinition.Move"/> says: the ones that move cards in their own code. SecondBattleTests fails when an
    /// ability that moves a card to a battlefield is missing here.</summary>
    [Flags]
    internal enum Movers { None = 0, Source = 1, Wielder = 2, Performer = 4, Target = 8, Slots = 16 }

    internal static readonly IReadOnlyDictionary<string, Movers> Inline = new Dictionary<string, Movers>(StringComparer.Ordinal)
    {
        ["hawado-move-battlefield"] = Movers.Source,
        ["houken-exp-straighten"] = Movers.Source,
        ["michi-move"] = Movers.Source,
        ["natsumi-move"] = Movers.Source,
        ["rikyou-move"] = Movers.Source,
        ["takasho-move"] = Movers.Source,
        ["tetsuo-move-attack"] = Movers.Source,
        ["mai-move-force-penalty"] = Movers.Source,
        ["irezu-move"] = Movers.Source,
        ["chukage-move"] = Movers.Source,
        ["chukage-follow"] = Movers.Source,
        ["rokku-move"] = Movers.Source,
        ["tsukimi-battlefield"] = Movers.Source,
        [TfPersonalitiesAbilities.LaosheMove] = Movers.Source,
        ["moto-house-guard-attack"] = Movers.Wielder,
        ["wave-persists-move"] = Movers.Wielder,
        ["blighted-region-move"] = Movers.Performer,
        ["charge-into-danger-move"] = Movers.Performer,
        ["hidden-defenses-move"] = Movers.Performer,
        ["keep-of-dead-move"] = Movers.Performer,
        ["light-of-justice-move"] = Movers.Performer,
        ["skipping-the-puddle-move"] = Movers.Performer,
        ["sound-of-thunder-move"] = Movers.Performer,
        ["trusting-instinct-move"] = Movers.Performer,
        ["earth-flows-move"] = Movers.Target,
        ["intervening-spirit-move"] = Movers.Target,
        ["natures-wrath-move"] = Movers.Target,
        ["return-to-action-move"] = Movers.Target,
        ["sanctuary-of-the-waves-move"] = Movers.Target,
        ["training-move-to-battle"] = Movers.Target,
        ["w737-natsu-move"] = Movers.Target,
        ["wlsac-moments-of-destiny"] = Movers.Target,
        ["wlsac-way-of-the-world"] = Movers.Target,
        ["wl-sg-recovering-lost"] = Movers.Target,
        [Wave735Abilities.ShakashMove] = Movers.Target,
        ["hayan-assign"] = Movers.Target,
        ["heijin-move"] = Movers.Slots,
        ["surprise-attack-create"] = Movers.Slots,
        ["wl-sg-false-route"] = Movers.Slots,
        // Switches: a unit that may not move is at home, so it would change places with one at a battlefield.
        ["sudden-movement-switch"] = Movers.Slots,
        ["p2-shadows-switch"] = Movers.Slots,
        ["w734-karasu-switch"] = Movers.Slots,
        ["w741-kinto-switch"] = Movers.Slots,
        ["training-p24-switch"] = Movers.Slots
    };

    /// <summary>True when a refusal of <see cref="ControlWarnings.For"/> is this rule's (the client's heading, the bots' choice).</summary>
    public static bool IsRefusal(string? refusal) => refusal?.Contains(RuleName, StringComparison.Ordinal) == true;

    /// <summary>The cards this option would try to move and this rule would keep where they are.</summary>
    public static string[] RefusedMovers(ActionOption option) => option.ControlRefusals?.Where(r => IsRefusal(r.Value)).Select(r => r.Key).ToArray() ?? [];
}

public sealed partial class MatchEngine
{
    /// <summary>A game recorded before the rule was enforced (rules revision 26) replays without it.</summary>
    private bool SecondBattleRule => _state.RulesRevision >= 26;

    // The resolution of a battle: its attacking army as it begins, and whoever has joined it by its end.
    private void NoteSecondBattleAttackers(int attacker, int battlefield)
    {
        if (!SecondBattleRule || R1.Aside is not null) return;
        foreach (var card in Army(attacker, battlefield).Where(c => Definition(c).Type == CardType.Personality))
            card.FoughtThisAttackPhase = true;
        foreach (var card in _state.Cards.Values.Where(c => c.FoughtThisAttackPhase && !InPlay(c))) card.FoughtThisAttackPhase = false; // one it destroyed is a new unit if he returns
    }

    // The Attack Phase is over: an additional one begins with nobody barred.
    private void EndSecondBattleRule() { foreach (var card in _state.Cards.Values) card.FoughtThisAttackPhase = false; }

    /// <summary>Asked before anything else about a movement to a battlefield: true when it does not happen.</summary>
    private bool SecondBattleStopsMove(CardInstance card, int battlefield)
    {
        if (!card.FoughtThisAttackPhase || card.Zone == Zone.Battlefield && card.ProvinceIndex == battlefield) return false;
        Emit("secondBattle", $"{Definition(card).Name} does not move: that unit already attacked in a battle that resolved this Attack Phase ({SecondBattle.RuleName}).", card.OwnerId, card.Id);
        return true;
    }

    /// <summary>"Straighten him if he moved": not when his movement did not happen. A game recorded before revision 26 straightened him even so.</summary>
    private bool HasMoved(CardInstance card, bool wasAtBattle) => !wasAtBattle && (AtBattle(card) || !SecondBattleRule);

    private Dictionary<string, string>? SecondBattleRefusalsOf(ActionOption option)
    {
        if (option.Command is not { AbilityId: { } id } command || !AbilityCatalog.All.TryGetValue(id, out var ability)) return null;
        Dictionary<string, string>? refusals = null;
        // `key`: the card of the command that brings the mover along (an attachment for its wielder).
        void Mover(string? moverId, string? key = null)
        {
            if (moverId is null || !_state.Cards.TryGetValue(moverId, out var card) || !card.FoughtThisAttackPhase) return;
            if (card.Zone == Zone.Battlefield && card.ProvinceIndex == _state.CurrentBattleProvince) return;
            var name = Definition(card).Name;
            (refusals ??= [])[key ?? card.Id] = $"{name} already attacked in a battle that resolved this Attack Phase.\nBecause of the {SecondBattle.RuleName}, {name} cannot move to another battle until the Attack Phase ends."
                + "\nAny costs are still paid, and the action's other effects still happen.";
        }
        void Wielder() { if (command.CardId is { } worn && _state.Cards.TryGetValue(worn, out var item) && item.AttachedTo is { } host) Mover(host, worn); }
        void Slots() { foreach (var cardId in (option.Slots ?? []).SelectMany(s => s.CardIds)) Mover(cardId); }
        void Targets() { Mover(command.TargetId); foreach (var target in option.TargetIds ?? []) Mover(target); }
        if (ability.Move is { } move)
        {
            if (move.Destination == MoveSpec.Home) return null;
            if (move.Movers is MoveSpec.Source or MoveSpec.SourceAndTarget) Mover(command.CardId);
            if (move.Movers is MoveSpec.Performer or MoveSpec.PerformerAndTarget) Mover(command.PerformerId);
            if (move.Movers == MoveSpec.Wielder) Wielder();
            if (move.Movers is MoveSpec.Target or MoveSpec.SourceAndTarget or MoveSpec.PerformerAndTarget) { Targets(); Slots(); }
            if (move.MovesPerformingSlot) Slots();
        }
        else if (SecondBattle.Inline.TryGetValue(id, out var movers))
        {
            if (movers.HasFlag(SecondBattle.Movers.Source)) Mover(command.CardId);
            if (movers.HasFlag(SecondBattle.Movers.Wielder)) Wielder();
            if (movers.HasFlag(SecondBattle.Movers.Performer)) Mover(command.PerformerId);
            if (movers.HasFlag(SecondBattle.Movers.Target)) Targets();
            if (movers.HasFlag(SecondBattle.Movers.Slots)) Slots();
        }
        return refusals;
    }
}
