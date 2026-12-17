using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1572 (Mendon, The Tachikaze): the cards under a host (its Followers) have no tile of their own. With the host selected, each further click on it shows the next one's face on its tile,
// and the click after the last shows the host again; selecting another card or deselecting the host shows the host. The sidebar lists them, each to show or inspect. A Personality clicked while
// a Follower is shown starts the host's attach with both chosen, so the next step is the payment. Only presentation: what may be attached, to whom and for how much is the engine's.
// Issue #1578 (Mendon): every card that keeps cards under it works the same way. Hidden Weapons (its face-down Weapons, equipped like The Tachikaze's Followers) and The New Foundries (the Spells
// under its owner's Stronghold, which carry no host id). A Foundries Spell pays for an action instead of being attached: with one shown, a click on a card that action may take (a Shugenja for
// an Air or Water Spell, an Attack's target for an Earth or Fire one) starts it with the Spell and that card chosen; a Void Spell's draw is started from its sidebar row.
public partial class Main
{
    private string? _underBrowseHost;
    private int _underBrowseIndex = -1;
    private Window? _underInspection;

    /// <summary>The cards under a host: those that name it, and for a Stronghold the cards under it that name no host (The New Foundries' Spells).</summary>
    private CardView[] UnderCards(string hostId) => View.Players.SelectMany(p => (p.Underneath ?? [])
        .Where(u => u.UnderHostId == hostId || u.UnderHostId is null && p.Stronghold.Id == hostId)).ToArray();

    /// <summary>The card under the selected host whose face its tile shows now, or null when the host shows its own.</summary>
    private CardView? UnderBrowsed => _underBrowseHost is { } host && _selected?.Id == host && _underBrowseIndex >= 0 && UnderCards(host) is var cards && _underBrowseIndex < cards.Length ? cards[_underBrowseIndex] : null;

    private void ResetUnderBrowse() { _underBrowseHost = null; _underBrowseIndex = -1; }

    /// <summary>A click on the selected host while nothing is being chosen: the next face, the host's own after the last. False when the click is not that.</summary>
    private bool BrowseUnder(CardView card)
    {
        if (_chosen is not null || View.PendingChoice is not null || _selected?.Id != card.Id || UnderCards(card.Id) is not { Length: > 0 } cards) return false;
        var index = _underBrowseHost == card.Id ? _underBrowseIndex : -1;
        ShowUnder(card.Id, index + 1 >= cards.Length ? -1 : index + 1);
        return true;
    }

    /// <summary>Issue #1581 (Mendon): with a host selected and nothing being chosen, the wheel and the left/right arrows step through its cards both ways, the host's own face between the last
    /// and the first.</summary>
    private bool UnderStepReady => _chosen is null && _selected is { } host && View.PendingChoice is null && UnderCards(host.Id).Length > 0;

    /// <summary>One step forward (+1) or back (-1) through the selected host's cards. False when no host with cards under it is selected.</summary>
    private bool StepUnder(int step)
    {
        if (!UnderStepReady) return false;
        var host = _selected!.Id; var states = UnderCards(host).Length + 1; // the host's own face, then each card
        var index = _underBrowseHost == host ? _underBrowseIndex : -1;
        ShowUnder(host, ((index + 1 + step) % states + states) % states - 1);
        return true;
    }

    private void ShowUnder(string hostId, int index)
    {
        _underBrowseHost = hostId; _underBrowseIndex = index;
        ApplyUnderFaces(); RenderInspector(); Highlight();
    }

    /// <summary>Puts the browsed face on the host's tile and every other tile back to its own (called from Highlight, so a new selection or a redraw resets it).</summary>
    private void ApplyUnderFaces()
    {
        var shown = UnderBrowsed;
        foreach (var tile in _tiles)
        {
            if (!IsInstanceValid(tile)) continue;
            var face = shown is not null && tile.Card.Id == _underBrowseHost ? shown : null;
            if (tile.ShownFace?.Id == face?.Id) continue;
            tile.ShownFace = face; tile.QueueRedraw();
        }
    }

    /// <summary>The host's enabled actions that may use this card under it: a group that takes it (The Tachikaze, Hidden Weapons, The New Foundries' straightening), or the card paid as the
    /// action's cost (The New Foundries' Attack and draw: one offered action per Spell).</summary>
    private ActionOption[] UnderUseOptions(string hostId, string underId) => Actions.Where(a => a.Enabled && a.CardId == hostId && a.Command is not null
        && (a.Slots is { } slots && slots.Any(s => s.Kind == TargetSlotKinds.Card && s.CardIds.Contains(underId)) || a.Command.CardIds is [var paid] && paid == underId)).ToArray();

    /// <summary>The cards a click on the table would use this option on with the card under the host: another group's candidates, or the targets of an action it pays for.</summary>
    private static IEnumerable<string> UnderUseTargets(ActionOption option, string underId) => option.Slots is { } slots
        ? slots.Where(s => s.Kind == TargetSlotKinds.Card && !s.CardIds.Contains(underId)).SelectMany(s => s.CardIds)
        : option.TargetIds ?? [];

    /// <summary>A card clicked while a card under the selected host is shown: the host's action that may use both opens with both chosen (then the payment, or more choices). False when not.</summary>
    private bool AttachBrowsed(CardView card)
    {
        if (_chosen is not null || View.PendingChoice is not null || UnderBrowsed is not { } under || _underBrowseHost is not { } hostId) return false;
        var option = UnderUseOptions(hostId, under.Id).FirstOrDefault(a => UnderUseTargets(a, under.Id).Contains(card.Id));
        if (option is null) return false;
        ResetUnderBrowse();
        StartUseUnder(under, option);
        if (option.Slots is null) { if (_chosen is not null) ChooseTarget(card.Id); return true; } // the Attack it pays for: the clicked card is its target
        if (!MultiTargetActive) return true; // a performer is asked first: the groups wait for it
        var otherSlot = MultiUpFront.First(s => s.Kind == TargetSlotKinds.Card && !s.CardIds.Contains(under.Id) && s.CardIds.Contains(card.Id)).Slot;
        ToggleMultiCard(otherSlot, card.Id);
        return true;
    }

    /// <summary>The cards a click would use the shown card on: highlighted on the table while it is shown.</summary>
    private HashSet<string> BrowsedAttachTargets() => _chosen is null && UnderBrowsed is { } under && _underBrowseHost is { } hostId
        ? UnderUseOptions(hostId, under.Id).SelectMany(a => UnderUseTargets(a, under.Id)).ToHashSet() : [];

    /// <summary>Starts the action with this card under the host chosen (in its group, or already on the command as the cost it pays), so the next click is the other card, then the payment.</summary>
    private void StartUseUnder(CardView under, ActionOption option)
    {
        ResetUnderBrowse();
        Choose(option);
        if (option.Slots is null || !MultiTargetActive) return;
        ToggleMultiCard(MultiUpFront.First(s => s.Kind == TargetSlotKinds.Card && s.CardIds.Contains(under.Id)).Slot, under.Id);
    }

    // A sidebar button's words: an attach names its timing and the Personality to choose; an action the card pays for names the effect.
    private static string UnderUseLabel(string name, ActionOption option)
    {
        if (option.Command?.AbilityId is not { } id || !AbilityCatalog.All.TryGetValue(id, out var ability)) return $"{name}: {option.Label}";
        if (ability.Attach is { } attach)
            return $"{(attach.Types?.Contains(CardType.Item) == true ? "Equip" : "Attach")} {name} · {(ability.Timing.Contains("Battle", StringComparison.Ordinal) ? "Battle" : "Limited")}: choose the Personality";
        var effect = ability.Label[(ability.Label.IndexOf(": ", StringComparison.Ordinal) + 1)..].Trim();
        var choose = option.Slots is not null ? " (choose them)" : option.TargetIds is { Length: > 0 } ? " (choose the target)" : "";
        return $"Discard {name}: {effect}{choose}";
    }

    /// <summary>The sidebar's list of the cards under the selected card: a click shows one on the table, Inspect opens it at reading size, and each action that may use it has a button.</summary>
    private void AddUnderList(VBoxContainer details, CardView host)
    {
        var cards = UnderCards(host.Id);
        if (cards.Length == 0) return;
        details.AddChild(Palette.Text($"UNDER THIS CARD ({cards.Length})", 11, Palette.Gold));
        var attaches = cards.Any(c => UnderUseOptions(host.Id, c.Id).Any(o => o.Command?.AbilityId is { } id && AbilityCatalog.All.TryGetValue(id, out var a) && a.Attach is not null));
        details.AddChild(Palette.Wrapped("Click this card on the table to show each one in turn, or scroll over it or press ← → to go either way. " + (attaches ? "With one shown, click your Personality to attach it." : "With one shown, click a gold-outlined card to use it on that card."), 14, Palette.PaperDim));
        var shown = UnderBrowsed?.Id;
        for (var i = 0; i < cards.Length; i++)
        {
            var card = cards[i]; var index = i;
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 8);
            var name = card.Definition?.Name ?? "Face-down card";
            var show = SidebarSkin.Button((card.Id == shown ? "▸ " : "") + name, () => ShowUnder(host.Id, card.Id == UnderBrowsed?.Id ? -1 : index));
            show.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; show.CustomMinimumSize = new Vector2(0, 44); show.AddThemeFontSizeOverride("font_size", 16);
            show.TooltipText = "Show this card on the table in place of " + (host.Definition?.Name ?? "its host") + "."; show.SetMeta("under_card", card.Id); row.AddChild(show);
            if (card.Definition is not null)
            {
                var inspect = SidebarSkin.Button("Inspect", () => InspectUnder(card)); inspect.AutowrapMode = TextServer.AutowrapMode.Off;
                inspect.CustomMinimumSize = new Vector2(110, 44); inspect.AddThemeFontSizeOverride("font_size", 15); inspect.SetMeta("under_inspect", card.Id); row.AddChild(inspect);
            }
            details.AddChild(row);
            foreach (var option in UnderUseOptions(host.Id, card.Id))
            {
                var use = SidebarSkin.Button(UnderUseLabel(name, option), () => StartUseUnder(card, option), true);
                use.CustomMinimumSize = new Vector2(0, 48); use.AddThemeFontSizeOverride("font_size", 16); use.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                use.SetMeta("under_attach", card.Id); use.SetMeta("under_ability", option.Command!.AbilityId ?? ""); use.Disabled = !DecisionCanSubmit; details.AddChild(use);
            }
        }
    }

    private void InspectUnder(CardView card)
    {
        if (_underInspection is not null && IsInstanceValid(_underInspection)) { _underInspection.Hide(); _underInspection.QueueFree(); }
        var (window, body) = Dialog(card.Definition?.Name ?? "Card", 650, 780); _underInspection = window; body.AddChild(CardPreview.Face(card, 610));
    }
}
