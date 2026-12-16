using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1572 (Mendon, The Tachikaze): the cards under a host (its Followers) have no tile of their own. With the host selected, each further click on it shows the next one's face on its tile,
// and the click after the last shows the host again; selecting another card or deselecting the host shows the host. The sidebar lists them, each to show or inspect. A Personality clicked while
// a Follower is shown starts the host's attach with both chosen, so the next step is the payment. Only presentation: what may be attached, to whom and for how much is the engine's.
public partial class Main
{
    private string? _underBrowseHost;
    private int _underBrowseIndex = -1;
    private Window? _underInspection;

    private CardView[] UnderCards(string hostId) => View.Players.SelectMany(p => p.Underneath ?? []).Where(u => u.UnderHostId == hostId).ToArray();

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

    /// <summary>A Personality clicked while a Follower under the selected host is shown: the host's attach whose groups take both opens with both chosen, then the payment. False when not.</summary>
    private bool AttachBrowsed(CardView personality)
    {
        if (_chosen is not null || View.PendingChoice is not null || UnderBrowsed is not { } under || _underBrowseHost is not { } hostId) return false;
        var option = Actions.FirstOrDefault(a => a.Enabled && a.CardId == hostId && a.Command is not null && a.Slots is { } slots
            && slots.Any(s => s.Kind == TargetSlotKinds.Card && s.CardIds.Contains(under.Id))
            && slots.Any(s => s.Kind == TargetSlotKinds.Card && !s.CardIds.Contains(under.Id) && s.CardIds.Contains(personality.Id)));
        if (option is null) return false;
        ResetUnderBrowse();
        Choose(option);
        if (!MultiTargetActive) return true; // a performer is asked first: the groups wait for it
        var followerSlot = MultiUpFront.First(s => s.Kind == TargetSlotKinds.Card && s.CardIds.Contains(under.Id)).Slot;
        var personalitySlot = MultiUpFront.First(s => s.Kind == TargetSlotKinds.Card && s.Slot != followerSlot && s.CardIds.Contains(personality.Id)).Slot;
        ToggleMultiCard(followerSlot, under.Id);
        ToggleMultiCard(personalitySlot, personality.Id);
        return true;
    }

    /// <summary>The host's enabled attach actions that may take this card under it (The Tachikaze: its Limited one, or its Battle one in a battle).</summary>
    private ActionOption[] UnderAttachOptions(string hostId, string underId) => Actions.Where(a => a.Enabled && a.CardId == hostId && a.Command is not null && a.Slots is { } slots
        && slots.Any(s => s.Kind == TargetSlotKinds.Card && s.CardIds.Contains(underId))).ToArray();

    /// <summary>The Personalities a click would attach the shown card to: highlighted on the table while it is shown.</summary>
    private HashSet<string> BrowsedAttachTargets() => _chosen is null && UnderBrowsed is { } under && _underBrowseHost is { } hostId
        ? UnderAttachOptions(hostId, under.Id).SelectMany(a => a.Slots!.Where(s => s.Kind == TargetSlotKinds.Card && !s.CardIds.Contains(under.Id)).SelectMany(s => s.CardIds)).ToHashSet() : [];

    /// <summary>The sidebar's attach button: the action opens with this card chosen, so the next click (table or sidebar) is the Personality, then the payment.</summary>
    private void StartAttachUnder(string hostId, CardView under, ActionOption option)
    {
        ResetUnderBrowse();
        Choose(option);
        if (!MultiTargetActive) return;
        ToggleMultiCard(MultiUpFront.First(s => s.Kind == TargetSlotKinds.Card && s.CardIds.Contains(under.Id)).Slot, under.Id);
    }

    /// <summary>The sidebar's list of the cards under the selected card: a click shows one on the table, Inspect opens it at reading size.</summary>
    private void AddUnderList(VBoxContainer details, CardView host)
    {
        var cards = UnderCards(host.Id);
        if (cards.Length == 0) return;
        details.AddChild(Palette.Text($"UNDER THIS CARD ({cards.Length})", 11, Palette.Gold));
        details.AddChild(Palette.Wrapped("Click this card on the table to show each one in turn. With one shown, click your Personality to attach it.", 14, Palette.PaperDim));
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
            foreach (var option in UnderAttachOptions(host.Id, card.Id))
            {
                var attach = SidebarSkin.Button($"Attach {name} · {option.Command!.AbilityId switch { "w739-tachikaze-battle" => "Battle", "w739-tachikaze-limited" => "Limited", _ => option.Label }}: choose the Personality",
                    () => StartAttachUnder(host.Id, card, option), true);
                attach.CustomMinimumSize = new Vector2(0, 48); attach.AddThemeFontSizeOverride("font_size", 16); attach.SetMeta("under_attach", card.Id); attach.Disabled = !DecisionCanSubmit; details.AddChild(attach);
            }
        }
    }

    private void InspectUnder(CardView card)
    {
        if (_underInspection is not null && IsInstanceValid(_underInspection)) { _underInspection.Hide(); _underInspection.QueueFree(); }
        var (window, body) = Dialog(card.Definition?.Name ?? "Card", 650, 780); _underInspection = window; body.AddChild(CardPreview.Face(card, 610));
    }
}
