using Godot;
using L5R.Core;

namespace L5R.Client;

public partial class Main
{
    // Issue #1424 (Mendon): a Ring enters play clearly. Core says how each action puts a Ring into play (RingEntry) and whether a Ring in play last entered by its own text
    // (CardView.RingByOwnText); the client only asks and tells.
    //  - When a Ring of the player's can be put into play by its own text, the card is shown with "Place 'Ring X' into play using its own text?" Yes / No, once a turn. No closes it; the Ring
    //    stays playable by its own text while Core still offers it (selecting the Ring asks again).
    //  - An action that would put a Ring into play by another card's text is shown first with "...will not contribute to an Enlightenment victory": Proceed / Cancel.
    //  - A Ring of the player's that entered play by another card's text without that question (nothing to back out of) is shown afterwards with the same words and Proceed alone.
    private readonly HashSet<string> _ringAsked = [];   // "ring/ability/turn": the own-text question already asked
    private readonly HashSet<string> _ringTold = [];    // Rings whose other-text entry the player was already shown
    private HashSet<string>? _ringsInPlay;              // the player's Rings in play at the last snapshot (null until the match's first one)
    private long _ringGeneration = -1;
    private GameCommand? _ringProceeded;               // the other-text entry the player chose to Proceed with
    private AcceptDialog? _ringDialog;
    private Button? _ringCancel;                       // the dialog's No / Cancel; null when it offers Proceed alone
    private bool _ringCheckQueued;

    /// <summary>Native checks drive their own decisions; only the Ring entry check sees these dialogs there.</summary>
    private bool RingDialogsOn => _session.Tutorial is null && (_capturePath is null || _captureMode.StartsWith("published-ring-entry", StringComparison.Ordinal));

    private bool RingDialogOpen => _ringDialog is not null && IsInstanceValid(_ringDialog) && _ringDialog.Visible;

    /// <summary>The player's own Ring in the hand that this option puts into play by its own text (its printed ability), or null.</summary>
    private CardView? OwnTextRing(ActionOption option) => option.Enabled && option.Command is { } command && RingEntry.ByOwnText(command) && option.CardId is { } id
        && FindCard(id) is { Zone: Zone.Hand, Definition.Type: CardType.Ring } ring && ring.OwnerId == View.ViewerId ? ring : null;

    private (AcceptDialog Dialog, VBoxContainer Body) RingDialog(CardView ring, string question, string yes, string? no)
    {
        var (dialog, body) = Dialog(ring.Definition?.Name ?? "Ring", 620, no is null ? 760 : 780);
        body.AddChild(CardPreview.Face(ring, 470));
        var text = Palette.Wrapped(question, 21, Palette.Paper); text.HorizontalAlignment = HorizontalAlignment.Center; text.SetMeta("ring_question", true); body.AddChild(text);
        dialog.GetOkButton().Text = yes;
        _ringCancel = no is null ? null : dialog.AddCancelButton(no); if (_ringCancel is not null) _ringCancel.CustomMinimumSize = new Vector2(140, 48);
        _ringDialog = dialog;
        return (dialog, body);
    }

    /// <summary>"Place 'Ring X' into play using its own text?" Yes plays it now (asking for anything still to choose); No only closes the question.</summary>
    private void AskOwnTextRing(ActionOption option, CardView ring)
    {
        _ringAsked.Add($"{ring.Id}/{option.Command!.AbilityId}/{View.TurnNumber}");
        var (dialog, _) = RingDialog(ring, $"Place '{ring.Definition?.Name}' into play using its own text?", "Yes", "No");
        var ringId = ring.Id; var abilityId = option.Command.AbilityId;
        dialog.Confirmed += () =>
        {
            if (FindCard(ringId) is not { } card || PlayChoices(card).FirstOrDefault(c => c.Option.Command?.AbilityId == abilityId) is not { } choice) return; // no longer offered
            if (NeedsFurtherInput(choice)) StartPlay(choice); else _ = Submit(choice.Option.Command!);
        };
    }

    /// <summary>Called after each render: asks about a Ring that has just become playable by its own text, once a turn, when the player is free to act.</summary>
    private void QueueRingCheck()
    {
        if (_ringCheckQueued || !RingDialogsOn) return;
        _ringCheckQueued = true;
        Callable.From(CheckRings).CallDeferred();
    }

    private void CheckRings()
    {
        _ringCheckQueued = false;
        if (_session.Snapshot is not { } snapshot || RingDialogOpen) return;
        TellRingsEnteredOtherwise(snapshot.View);
        if (RingDialogOpen || _session.Busy || PresentationBusy || _chosen is not null || _playPrompt is not null || View.WinnerId is not null || View.PriorityPlayerId != View.ViewerId) return;
        foreach (var option in Actions)
            if (OwnTextRing(option) is { } ring && !_ringAsked.Contains($"{ring.Id}/{option.Command!.AbilityId}/{View.TurnNumber}")) { AskOwnTextRing(option, ring); return; }
    }

    /// <summary>The player's Rings that have newly entered play by another card's text, which nobody asked about: shown with Proceed alone.</summary>
    private void TellRingsEnteredOtherwise(MatchView view)
    {
        var mine = view.Players.Where(p => p.Id == view.ViewerId).SelectMany(p => p.Home).Where(c => c.Definition?.Type == CardType.Ring).ToArray();
        var known = _ringsInPlay; _ringsInPlay = mine.Select(c => c.Id).ToHashSet();
        if (_ringGeneration != _session.Generation || known is null) { _ringGeneration = _session.Generation; _ringAsked.Clear(); _ringTold.Clear(); return; } // a match just loaded: its Rings were already in play, and nothing was asked in it yet
        foreach (var ring in mine.Where(c => !known.Contains(c.Id) && c.RingByOwnText == false && _ringTold.Add(c.Id)))
        { RingDialog(ring, OtherTextNotice, "Proceed", null); return; }
    }

    private const string OtherTextNotice = "This ring is entering play other than through its own text and will not contribute to an Enlightenment victory";

    /// <summary>Before an action puts a Ring into play by another card's text: Proceed submits it; Cancel backs out (a drafted action is cancelled, a decision stays open).</summary>
    private bool AskOtherTextRing(GameCommand command)
    {
        if (!RingDialogsOn || ReferenceEquals(command, _ringProceeded) || !RingEntry.NotByOwnText(command)) return false;
        var ringId = command.Type == "chooseSearchDestination" ? Actions.FirstOrDefault(a => a.Command == command)?.CardId : command.TargetId;
        if (ringId is null || FindCard(ringId) is not { } ring) return false;
        var (dialog, _) = RingDialog(ring, OtherTextNotice, "Proceed", "Cancel");
        var drafted = command.Type != "chooseSearchDestination";
        dialog.Confirmed += () => { _ringProceeded = command; _ringTold.Add(ringId); _ = Submit(command); };
        dialog.Canceled += () => { if (drafted) CancelChoice(); };
        return true;
    }
}
