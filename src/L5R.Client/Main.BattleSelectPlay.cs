using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1519 (Mendon): during a battle, a card of yours that is selected -- clicked, or already selected when a battle action becomes yours -- and that allows a legal battle action has that play
// offered at once, as though it had been chosen in the sidebar:
//   * a Spell or an attachable card (an Item, a Follower) starts the Equip that attaches it -- Equip (Battle) with the card as the Spell, an Equip a card's grant allows in a battle, or an attach
//     ability that takes it from the hand, a discard pile or under a Stronghold -- and that draft sits at the top of the sidebar. When several Personalities could take it they are highlighted to click;
//   * any other card in the hand is offered as a click already offers it (BeginDirectPlay): one play starts at once, several are listed to choose from ("Choose an action").
// A card in play keeps its own click behaviour (one usable ability starts at once; a Personality shows its Equip (Battle) box). The draft's Confirm and Cancel stay where they always are.
// Every option comes from the engine's enabled actions: the client only chooses which one to begin.
public partial class Main
{
    private long _selectedGeneration = -1; // the game the selection was made in: a fixture or new game may reuse its card ids
    private bool _battleOfferReady;
    private string? _equipBegunFromSpell; // the Spell whose click began Equip (Battle): only that draft asks for the Shugenja by a click // a battle action was the viewer's at the last snapshot: a card already selected is offered only when one newly becomes theirs

    private bool BattleSelectOpen => View.Phase == Phase.Battle && View.PendingChoice is null && View.WinnerId is null && View.PriorityPlayerId == View.ViewerId
        && _chosen is null && !_session.Busy && !PresentationBusy && !_playHeld;

    // The Equip drafts that attach this card, in the engine's order.
    private ActionOption[] AttachDraftsFor(CardView card)
    {
        var drafts = new List<ActionOption>();
        foreach (var option in Actions.Where(a => a.Enabled && a.Command is not null))
        {
            var command = option.Command!;
            if (option.Type == "equip" && option.CardId == card.Id) { drafts.Add(option); continue; }
            if (option.Type != "useAbility" || command.AbilityId is not { } id || !AbilityCatalog.All.TryGetValue(id, out var ability) || !ability.Timing.Contains("Battle", StringComparison.Ordinal)) continue;
            if (id == EquipBattleId || ability.Attach?.Card == AttachSource.Target)
            { if (option.TargetIds?.Contains(card.Id) == true && !drafts.Any(d => d.Command!.AbilityId == id && d.CardId == option.CardId)) drafts.Add(option with { Command = command with { TargetId = card.Id } }); }
            else if (ability.Attach?.Card == AttachSource.Self && option.CardId == card.Id) drafts.Add(option);
        }
        return [.. drafts];
    }

    private bool IsAttachable(CardView card) => card.Definition?.Type is CardType.Spell or CardType.Item or CardType.Follower;

    /// <summary>Begins the play a selected card offers in a battle; false when it offers none (or is not this flow's to begin).</summary>
    private bool BeginBattleSelectPlay(CardView card)
    {
        if (!BattleSelectOpen || card.OwnerId != View.ViewerId || card.ActionLocked || card.Zone is not (Zone.Hand or Zone.FateDiscard or Zone.Underneath)) return false;
        if (IsAttachable(card) && AttachDraftsFor(card).FirstOrDefault() is { } attach)
        {
            _playPrompt = null;
            _equipBegunFromSpell = attach.Command!.AbilityId == EquipBattleId ? card.Id : null;
            SelectReactionSource(attach);
            // Equip (Battle) names the Spell as its target and the Shugenja as its performer: with several who could take it, they are highlighted and clicked (PerformerClicks).
            _performerPicked = attach.Command!.AbilityId == EquipBattleId && EquipBattlePerformers(attach.Command.TargetId!).Length < 2;
            Choose(attach, keepTarget: attach.Type != "equip");
            return _chosen is not null;
        }
        return false; // any other card: the direct play a click already begins (BeginDirectPlay) -- one play starts at once, several are listed to choose from
    }

    // The Shugenja Equip (Battle) may attach this Spell to, as the engine offers them.
    private string[] EquipBattlePerformers(string attachmentId) => Actions
        .Where(a => a.Enabled && a.CardId is null && a.Command is { AbilityId: EquipBattleId, PerformerId: not null } && a.TargetIds?.Contains(attachmentId) == true)
        .Select(a => a.Command!.PerformerId!).Distinct().ToArray();

    // Equip (Battle) drafted from its Spell: each Shugenja who could take it, clicked on the table or in the performer step.
    private Dictionary<string, Action>? EquipBattlePerformerClicks()
    {
        if (View.PendingChoice is not null || _chosen is not { CardId: null, Command: { AbilityId: EquipBattleId, TargetId: { } spell } } || spell != _equipBegunFromSpell || _selected?.Id != spell) return null;
        var performers = EquipBattlePerformers(spell);
        if (performers.Length < 2) return null;
        var clicks = new Dictionary<string, Action>();
        foreach (var id in performers)
        {
            var next = Actions.First(a => a.Enabled && a.CardId is null && a.Command is { AbilityId: EquipBattleId } c && c.PerformerId == id && a.TargetIds?.Contains(spell) == true);
            clicks[id] = () => Choose(next with { Command = next.Command! with { TargetId = spell } }, keepTarget: true);
        }
        return clicks;
    }

    /// <summary>True while the draft is the Equip of the selected card: its controls are moved to the top of the sidebar.</summary>
    private bool BattleAttachDraftOfSelection => View.Phase == Phase.Battle && _selected is { } selected && IsAttachable(selected) && _chosen is { Command: { } command } chosen
        && (chosen.Type == "equip" && chosen.CardId == selected.Id || command.TargetId == selected.Id && command.AbilityId is { } id
            && (id == EquipBattleId || AbilityCatalog.All.TryGetValue(id, out var ability) && ability.Attach?.Card == AttachSource.Target)
            || command.AbilityId is { } self && AbilityCatalog.All.TryGetValue(self, out var own) && own.Attach?.Card == AttachSource.Self && chosen.CardId == selected.Id);

    // The controls added to the sidebar since `start`, moved above the card's details.
    private void MoveInspectorToTop(int start)
    {
        var added = _inspector.GetChildren().Skip(start).ToArray();
        for (var i = 0; i < added.Length; i++) _inspector.MoveChild(added[i], i);
    }

    /// <summary>After each snapshot: a card already selected is offered when a battle action newly becomes the viewer's.</summary>
    private void OfferPreselectedBattlePlay()
    {
        var ready = _session.Snapshot is not null && View.Phase == Phase.Battle && View.PendingChoice is null && View.WinnerId is null && View.PriorityPlayerId == View.ViewerId;
        var arrived = ready && !_battleOfferReady;
        _battleOfferReady = ready;
        if (!arrived || _selected is not { } selected || _selectedGeneration != _session.Generation || FindCard(selected.Id) is not { } current) return;
        _selected = current;
        if (!BeginBattleSelectPlay(current)) { if (current.Zone != Zone.Hand) return; BeginDirectPlay(current); }
        RenderInspector(); RenderPhaseActions(); Highlight();
    }
}
