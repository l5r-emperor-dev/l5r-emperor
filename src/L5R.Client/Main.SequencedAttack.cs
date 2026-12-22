using Godot;
using L5R.Core;

namespace L5R.Client;

public partial class Main
{
    // Issue #1666 (Mendon: "Attack target screen"): the Attack an action makes after its first effect (Engulfing Flames' Ranged 4 Attack) is aimed on the same screen as every other Attack:
    // the target is selected (a face below or the card on the table), the Attack tab on the performer widens with the destruction symbol when the engine says the Attack would destroy it,
    // and nothing happens until "Confirm attack". The engine's options (chooseSequencedTarget) are the only targets offered; the client adds no legality of its own.
    private string? _sequencedPick;
    private bool _sequencedNone;
    private long _sequencedVersion = -1;

    private bool SequencedAttackActive => View.WinnerId is null && View.PendingChoice is { Type: "sequencedTarget" } pending && pending.PlayerId == View.ViewerId
        && View.PriorityPlayerId == View.ViewerId;

    private ActionOption[] SequencedOptions() => Actions.Where(a => a.Enabled && a.Type == "chooseSequencedTarget" && a.Command is not null).ToArray();

    private void SyncSequencedPick()
    {
        if (_sequencedVersion == View.Version) return;
        _sequencedPick = null; _sequencedNone = false; _sequencedVersion = View.Version;
    }

    private bool IsSequencedTarget(string cardId) => SequencedAttackActive && SequencedOptions().Any(a => a.Command!.TargetId == cardId);

    private void PickSequencedTarget(string? cardId)
    {
        if (!SequencedAttackActive || !DecisionCanSubmit) return;
        SyncSequencedPick();
        if (cardId is not null && !IsSequencedTarget(cardId)) return;
        _sequencedPick = cardId; _sequencedNone = cardId is null;
        RenderInspector(); Highlight();
    }

    /// <summary>A card clicked on the table while the Attack's target is chosen: an offered target is selected; the performer stands for "no target", as for every Attack.</summary>
    private bool SelectSequencedTargetCard(CardView card)
    {
        if (!SequencedAttackActive) return false;
        if (IsSequencedTarget(card.Id)) { PickSequencedTarget(card.Id); return true; }
        if (View.PendingAttack?.SourceId == card.Id) { PickSequencedTarget(null); return true; }
        return false;
    }

    /// <summary>The Attack tab's cue while the target is chosen: the engine's cue, naming the selected card so the tab shows whether the Attack would destroy it.</summary>
    private AttackCueView? SequencedAttackCue()
    {
        if (!SequencedAttackActive || View.PendingAttack is not { } cue) return null;
        SyncSequencedPick();
        return cue with { TargetId = _sequencedPick };
    }

    private bool RenderSequencedAttackTarget()
    {
        if (!SequencedAttackActive || PresentationBusy) return false;
        SyncSequencedPick();
        _guide.Visible = false;
        var heading = Palette.Text("CHOOSE AN ATTACK TARGET", 19, title: true);
        heading.AutowrapMode = TextServer.AutowrapMode.WordSmart; heading.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; _sidebarHeader.AddChild(heading);
        var pending = View.PendingChoice!;
        _inspector.AddChild(Palette.Wrapped(BattleActionText.WithoutIds(pending.Prompt), 18, Palette.Gold));
        if (pending.CardId is { } sourceId && FindCard(sourceId) is { Definition: not null } source)
        {
            var sourceButton = SidebarSkin.Button("From: " + source.Definition.Name + " · inspect", () => InspectAttackCard(source));
            sourceButton.CustomMinimumSize = new(0, 44); sourceButton.AddThemeFontSizeOverride("font_size", 16); _inspector.AddChild(sourceButton);
        }
        if (View.PendingAttack?.SourceId is { } performerId && FindCard(performerId) is { } performer)
            _inspector.AddChild(Palette.Wrapped("Performer: " + ShortName(performer), 16, Palette.PaperDim));
        var options = SequencedOptions();
        var none = options.FirstOrDefault(a => a.Command!.TargetId is null);
        if (none is not null)
        {
            var button = SidebarSkin.Button((_sequencedNone ? "✓  " : "○  ") + "No target\nNothing will be hit. (Click the attacking card on the table for the same.)", () => PickSequencedTarget(null));
            button.Name = "AttackNoTarget"; button.Disabled = !DecisionCanSubmit; button.CustomMinimumSize = new(0, 82);
            if (_sequencedNone) button.AddThemeStyleboxOverride("normal", SidebarSkin.Surface(true, tint: new Color(1.4f, 1.25f, .85f)));
            _inspector.AddChild(button);
        }
        var targets = options.Select(a => a.Command!.TargetId).OfType<string>().Select(FindCard).OfType<CardView>().Where(c => c.Definition is not null).ToArray();
        if (targets.Length > 0)
        {
            _inspector.AddChild(Palette.Text("OR CHOOSE A CARD", 17, Palette.Gold));
            var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", 10); grid.AddThemeConstantOverride("v_separation", 10); _inspector.AddChild(grid);
            foreach (var target in targets)
            {
                var face = new AttackTargetFace(target, _sequencedPick == target.Id, null) { Disabled = !DecisionCanSubmit };
                face.Pressed += () => PickSequencedTarget(target.Id); grid.AddChild(face);
            }
        }
        else _inspector.AddChild(Palette.Wrapped("No card targets are available.", 16, Palette.PaperDim));
        var chosen = _sequencedNone ? none : _sequencedPick is { } pick ? options.FirstOrDefault(a => a.Command!.TargetId == pick) : null;
        var description = _sequencedNone ? "No target — nothing will be hit." : _sequencedPick is { } picked && FindCard(picked) is { } card ? ShortName(card) : "Choose an option before confirming.";
        _decisionActions.AddChild(Palette.Wrapped(description, 17, chosen is null ? Palette.PaperDim : Palette.Gold));
        var confirm = SidebarSkin.Button(_sequencedNone ? "Confirm attack · No target" : "Confirm attack", () => { if (chosen?.Command is { } command) _ = Submit(command); }, true);
        confirm.Name = "CommitAction"; confirm.Disabled = chosen is null || !DecisionCanSubmit;
        _decisionActions.AddChild(confirm);
        return true;
    }
}
