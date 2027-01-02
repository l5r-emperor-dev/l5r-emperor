using Godot;
using System.Text.Json;
using L5R.Core;

namespace L5R.Client;

public partial class Main
{
    private (AcceptDialog Dialog, VBoxContainer Body) Dialog(string title, int width = 550, int height = 420)
    {
        var dialog = new AcceptDialog { Title = title, Theme = SidebarSkin.Theme(), Exclusive = true, Transient = true, WrapControls = false, MinSize = new Vector2I(width, height) };
        AddChild(dialog);
        var body = new VBoxContainer(); body.AddThemeConstantOverride("separation", 14); dialog.AddChild(body);
        dialog.GetOkButton().Text = "Close";
        dialog.GetOkButton().CustomMinimumSize = new Vector2(140, 48);
        dialog.CloseRequested += dialog.QueueFree; dialog.Confirmed += dialog.QueueFree; dialog.Canceled += dialog.QueueFree; // issue #1394 (C1, C2): Escape cancels; it must free the dialog too
        PresentDialog(dialog, width, height); return (dialog, body);
    }

    /// <summary>
    /// A dialog that supplies its own way out instead of the built-in Close button. Hiding only the button leaves its (invisible) button row over the bottom of the body, where it took every click:
    /// the table menu's "Return to game" sat under it and did nothing. Hiding the row too gives the body the whole dialog.
    /// </summary>
    private static void HideDialogButtons(AcceptDialog dialog)
    {
        dialog.GetOkButton().Hide();
        if (dialog.GetOkButton().GetParent() is Control row) row.Hide();
    }

    private void PresentDialog(Window dialog, int width, int height)
    {
        var scale = GetViewport().GetVisibleRect().Size.Y / 1080f;
        dialog.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        // AcceptDialog computes its child layout using ContentScaleFactor.
        // A virtual ContentScaleSize alone expands the frame but leaves controls small.
        dialog.ContentScaleSize = Vector2I.Zero;
        dialog.ContentScaleFactor = scale;
        dialog.MinSize = Vector2I.Zero;
        dialog.PopupCentered(new Vector2I(Mathf.RoundToInt(width * scale), Mathf.RoundToInt(height * scale)));
    }

    private void Confirm(string title, string message, Action yes, string? yesText = null, string? noText = null)
    {
        var dialog = new ConfirmationDialog { Title = title, DialogText = message, Theme = SidebarSkin.Theme(), Exclusive = true, Transient = true };
        if (yesText is not null) dialog.OkButtonText = yesText;
        if (noText is not null) dialog.CancelButtonText = noText;
        AddChild(dialog); dialog.Confirmed += () => { yes(); dialog.QueueFree(); }; dialog.Canceled += dialog.QueueFree;
        dialog.CloseRequested += dialog.QueueFree; PresentDialog(dialog, 540, 170);
    }

    private void ShowPractice() => ShowPracticeSetup();

    private void ShowSettings() => ShowFrontendOptions();

    private const int OnlineHeight = 900; // with every row shown: a two-line message, Download and Reconnect
    private void ShowOnline()
    {
        var (dialog, body) = Dialog("Private match", 650, OnlineHeight);
        body.AddChild(Palette.Text("Meet across the table", 28, title: true));
        body.AddChild(Palette.Wrapped("Create a room, then give its code to your opponent.", 16, Palette.PaperDim));
        body.AddChild(Palette.Text("Server address", 13, Palette.Gold));
        var address = new LineEdit { Text = _newMatchServer, PlaceholderText = MatchSession.HostedServer }; body.AddChild(address);
        body.AddChild(Palette.Text("Room code · leave empty to create", 13, Palette.Gold));
        var room = new LineEdit { PlaceholderText = "Room code", MaxLength = 12, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var codeRow = new HBoxContainer(); codeRow.AddChild(room); body.AddChild(codeRow);
        string Code() => MatchSession.CleanRoomCode(room.Text) is { Length: > 0 } typed ? typed : _session.Online ? _session.Seat?.RoomCode ?? "" : "";
        Button copy = null!;
        copy = SidebarSkin.Button("Copy code", () => { DisplayServer.ClipboardSet(Code()); copy.Text = "Copied"; });
        copy.CustomMinimumSize = new Vector2(150, 0); codeRow.AddChild(copy);
        void ShowCopy() { copy.Text = "Copy code"; copy.Disabled = Code().Length == 0; }
        ShowCopy();
        room.TextChanged += text => { var caret = room.CaretColumn; room.Text = text.ToUpperInvariant(); room.CaretColumn = caret; ShowCopy(); };
        body.AddChild(Palette.Text("Your deck", 13, Palette.Gold));
        var deck = OnlineDeck(); Button connect = null!;
        var deckRow = new HBoxContainer(); body.AddChild(deckRow);
        var deckName = Palette.Text("", 18); deckName.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; deckName.ClipText = true; deckName.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; deckRow.AddChild(deckName);
        var choose = SidebarSkin.Button("Choose deck", () =>
        {
            dialog.Hide(); // the deck screen is behind every window
            void Return() { if (!IsInstanceValid(dialog)) return; PresentDialog(dialog, 650, OnlineHeight); ShowDeck(); }
            PickOnlineDeck(choice => { deck = choice; Return(); }, () => { deck = OnlineDeck(); Return(); });
        });
        choose.CustomMinimumSize = new Vector2(190, 0); deckRow.AddChild(choose);
        var status = Palette.Wrapped(_session.Online ? $"Current room: {_session.Seat?.RoomCode}" : "Both players need the same server and an up-to-date game.", 14, Palette.Muted); var waiting = new TurningCircle(() => _reducedMotion) { Visible = false }; // issue #1857
        var statusRow = new HBoxContainer(); statusRow.AddThemeConstantOverride("separation", 10); status.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; statusRow.AddChild(waiting); statusRow.AddChild(status); body.AddChild(statusRow);
        void ShowDeck()
        {
            var ready = deck is { Deck: not null, Review.Ready: true };
            deckName.Text = deck is null ? "No deck chosen" : ready ? deck.Name : deck.Name + " · needs attention"; deckName.TooltipText = deck is null ? "" : string.Join("\n", deck.Review.Issues);
            connect.Disabled = !ready;
        }
        // Issue #1764: beside a message that the versions do not fit.
        var download = DownloadButton(); download.Hide(); body.AddChild(download);
        Button? resume = null;
        void ShowVersionHelp()
        {
            var problem = _session.VersionProblem;
            status.AddThemeFontSizeOverride("font_size", problem is null ? 14 : 20); status.AddThemeColorOverride("font_color", problem is null ? Palette.Muted : Palette.Gold);
            download.Visible = problem is VersionFit.GameTooOld or VersionFit.Different;
            if (resume is not null) resume.Disabled = problem == VersionFit.GameTooOld;
        }
        connect = SidebarSkin.Button("Enter private match", async () =>
        {
            connect.Disabled = true; status.Text = "Connecting…";
            try
            {
                var creating = MatchSession.CleanRoomCode(room.Text).Length == 0;
                await _session.CreateOrJoin(address.Text, room.Text, deck: deck!.Deck);
                var code = _session.Seat!.RoomCode; room.Text = code; room.Editable = false; _newMatchServer = address.Text; ShowCopy();
                SetNotice(creating ? $"Room {code} · share this code with your opponent." : $"Joined room {code}.");
                if (!await WaitForTable(dialog, status, waiting)) { if (IsInstanceValid(dialog)) { room.Editable = true; connect.Disabled = false; ShowVersionHelp(); } return; }
                if (IsInstanceValid(dialog)) dialog.QueueFree();
                _selected = null; _chosen = null;
            }
            // Closed while connecting (issue #1103): the player has moved on, so there is nothing left to tell.
            catch (Exception e) when (!IsInstanceValid(dialog)) { if (e is OperationCanceledException) SetNotice(e.Message); }
            catch (Exception e) { status.Text = e.Message; connect.Disabled = false; ShowVersionHelp(); }
        }, true); body.AddChild(connect);
        _onlineDialog = dialog; ShowDeck();
        if (_savedSeat is not null) body.AddChild(resume = SidebarSkin.Button($"Reconnect to {_savedSeat.RoomCode}", async () =>
        {
            var joined = await Reconnect();
            if (!IsInstanceValid(dialog)) return;
            if (!joined) { status.Text = _notice.Text; ShowVersionHelp(); return; }
            ShowCopy();
            var dealt = await WaitForTable(dialog, status, waiting);
            if (!IsInstanceValid(dialog)) return;
            if (dealt) dialog.QueueFree(); else ShowVersionHelp();
        }));
        body.AddChild(Palette.Wrapped("Your seat is saved on this computer, so you can reconnect. To test on one computer, run tools/run-server.sh and enter http://localhost:5210.", 13, Palette.Muted));
    }

    /// <summary>Issue #1717: the cards are dealt from both players' secrets, so there is no table until the opponent has joined. The window stays open meanwhile and shows the code to share.
    /// False when the connection ended or the window was closed first; closing it does not leave the room.</summary>
    private async Task<bool> WaitForTable(Window dialog, Label status, Control waiting)
    {
        if (_session.Snapshot is null && IsInstanceValid(status)) { status.AddThemeFontSizeOverride("font_size", 20); status.AddThemeColorOverride("font_color", Palette.Gold); }
        while (_session.Snapshot is null)
        {
            if (!IsInstanceValid(dialog)) return false;
            if (!_session.Connected) { waiting.Hide(); status.Text = _session.VersionProblem is { } problem ? OnlineVersion.Message(problem) : "The connection ended before the cards were dealt. Your seat is saved; use Reconnect."; return false; }
            // Issue #1759: a deck is asked for here when the server refused the one sent, or when this player comes back to a room that is between games.
            if (_session.DeckNeeded && !DeckPickVisible)
            {
                dialog.Hide();
                PickOnlineDeck(choice => { _ = Online(() => _session.ChooseDeck(choice.Deck!)); if (IsInstanceValid(dialog)) PresentDialog(dialog, 650, OnlineHeight); },
                    () => { if (IsInstanceValid(dialog)) dialog.QueueFree(); });
            }
            var gone = _session is { Room: { } left, Seat: { } own } && left.Left[1 - own.PlayerId];
            status.Text = gone ? $"{_session.OpponentName} has left the room. Create a new one to play." : WaitingText is { } words ? words
                : $"{NoOtherPlayer}\nRoom {_session.Seat?.RoomCode} · give this code to your opponent. The cards are dealt when you are both here.";
            waiting.Visible = !gone && WaitingText is not null;
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        }
        return true;
    }

    private async Task<bool> Reconnect()
    {
        if (_savedSeat is null) { SetNotice("No saved private seat on this device."); return false; }
        try { await _session.Resume(_savedServer, _savedSeat); _selected = null; _chosen = null; return true; }
        catch (Exception e)
        {
            // Issue #1394 (D8): a room the server no longer has cannot be rejoined; forget the seat so the menu stops offering it.
            if (e.Message.Contains("404", StringComparison.Ordinal)) { var code = _savedSeat.RoomCode; ForgetSeat(); SetNotice($"Room {code} no longer exists on that server, so its saved seat was removed."); return false; }
            SetNotice(e.Message); return false;
        }
    }

    private void SaveSeat(RoomSeat seat, string server)
    {
        _savedSeat = seat; _savedServer = server;
        try
        {
            var path = SeatPath;
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp"; // the one temporary-file pattern, swept at start-up if a write was cut short (issue #1394, D9)
            var bytes = OnlineCodec.Pack(new SavedConnection(server, seat));
            // Create with owner-only access from the first write on Unix; tokens never enter a replay or log.
            var options = new FileStreamOptions { Mode = FileMode.Create, Access = System.IO.FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var stream = new FileStream(temporary, options)) { stream.Write(bytes); stream.Flush(true); }
            File.Move(temporary, path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SetNotice("This seat could not be saved to disk. Reconnect is available while the app stays open.");
        }
    }

    private void LoadSeat()
    {
        try
        {
            var path = SeatPath;
            if (!File.Exists(path)) return;
            var saved = OnlineCodec.Unpack<SavedConnection>(File.ReadAllBytes(path));
            _savedSeat = saved.Seat; _savedServer = saved.Server;
            // Issue #1764: a seat taken with another version of the game is kept, because an update need not end its match. Reconnect finds out: it says when the versions do not fit, and
            // forgets the seat when its room is gone.
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { GD.PushWarning("The previous room seat could not be loaded."); }
    }
    private sealed record SavedConnection(string Server, RoomSeat Seat);

    /// <summary>Issue #1394 (D8): removes the saved seat (its file holds the seat token), so a finished or vanished room is not offered for reconnecting.</summary>
    private void ForgetSeat()
    {
        _savedSeat = null;
        try { if (File.Exists(SeatPath)) File.Delete(SeatPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GD.PushWarning("The saved room seat could not be removed: " + e.Message); }
    }

    private AcceptDialog? _seatHandoff;
    private void SwitchSeat()
    {
        if (_session.Online || _session.Busy || _session.Snapshot is null
            || _seatHandoff is not null && IsInstanceValid(_seatHandoff)) return;
        var generation = _session.Generation;
        var originalSeat = _session.Snapshot.View.ViewerId;
        _cameraDragging = false; HideTableTooltip(); ReleaseTableFocus();
        _root.Visible = false;
        var (dialog, body) = Dialog("Pass the device", 530, 310);
        _seatHandoff = dialog;
        var switched = false;
        HideDialogButtons(dialog);
        dialog.Canceled += dialog.QueueFree;
        dialog.TreeExiting += () =>
        {
            _seatHandoff = null;
            // Closing/cancelling is never permission to reveal a different private view.
            // A stale dialog also cannot change or uncover a replacement session.
            if (!IsInsideTree() || IsQueuedForDeletion() || !IsInstanceValid(_root)
                || _session.Generation != generation || _session.Online
                || _session.Snapshot?.View.ViewerId != (switched ? 1 - originalSeat : originalSeat)) return;
            if (switched) Render();
            if (!MenuVisible && !PracticeVisible && !MatchDuelOpen) _root.Visible = true;
        };
        body.AddChild(Palette.Wrapped("Hand the device to the other player before revealing their private hand.", 21));
        body.AddChild(SidebarSkin.Button("I'm ready · reveal my hand", () =>
        {
            if (switched || dialog.IsQueuedForDeletion()) return;
            if (_session.Generation != generation || _session.Online || _session.Busy
                || _session.Snapshot?.View.ViewerId != originalSeat) { dialog.QueueFree(); return; }
            switched = true;
            _selected = null; _selectedHomeReminder = null; _chosen = null;
            _sources.Clear(); _assignments.Clear(); _assignmentUnit = null; _expandedUnits.Clear();
            _presentationSnapshot = null; _motionView = null; _battlePresentationStage = 0;
            _session.SwitchPracticeSeat(); dialog.QueueFree();
        }, true));
        body.AddChild(SidebarSkin.Button("Cancel handoff", dialog.QueueFree));
    }


    private void ExportReplay()
    {
        var replay = _session.ExportPracticeReplay();
        if (replay is null) { SetNotice("Practice replays can be exported from a local match."); return; }
        // Issue #1394 (D5): exports go to their own folder, are written whole or not at all, and a full disk or a permission problem is told to the player instead of failing silently.
        var folder = ProjectSettings.GlobalizePath("user://replays");
        var path = Path.Combine(folder, "practice-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + L5R.Core.ReplayFile.Extension);
        try { L5R.Core.AtomicFile.WriteAllBytes(path, replay, overwrite: false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetNotice("The replay could not be saved: " + e.Message); return; }
        SetNotice("Replay saved: " + path);
        OS.ShellOpen(folder);
    }

    private void ShowHistory()
    {
        if (_session.Snapshot is null) { SetNotice("Connect to a match to see its history."); return; }
        var (_, body) = Dialog("Match history", 760, 620);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 400), SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; body.AddChild(scroll);
        var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; scroll.AddChild(rows);
        var events = (_session.Snapshot?.View.Events ?? View.Events).ToArray();
        for (var i = events.Length - 1; i >= 0;)
        {
            var end = i;
            var battle = Array.FindLastIndex(events, i, i + 1, e => e.Type == "battleResolved");
            if (battle >= 0 && !events.Skip(battle + 1).Take(i - battle).Any(e => e.Type == "battleResolved" || e.Type == "phaseChanged"))
            {
                var details = new VBoxContainer { Visible = false }; var excerpt = events[battle..(end + 1)];
                var caption = excerpt.FirstOrDefault(e => e.Type == "provinceDestroyed")?.Message ?? events[battle].Message;
                rows.AddChild(SidebarSkin.Button(caption + " · Details", () => details.Visible = !details.Visible));
                foreach (var e in excerpt) details.AddChild(Palette.Wrapped(e.Message, 15, Palette.PaperDim));
                rows.AddChild(details); i = battle - 1;
            }
            else { rows.AddChild(Palette.Wrapped($"{events[i].Sequence:000}   {events[i].Message}", 15, Palette.PaperDim)); i--; }
        }
    }

    private void ShowCoverage()
    {
        if (_session.Snapshot is null) { SetNotice("Open a practice or connect to a match to inspect its rules coverage."); return; }
        var (_, body) = Dialog("Prototype rules coverage", 700, 540);
        body.AddChild(Palette.Text("A rules-first foundation", 27, title: true));
        body.AddChild(Palette.Wrapped("Implemented: turn sequence, one-payment Gold, Clan costs, Proclaim, infantry assignment, published Lion/Crane abilities, Imperial Favor, Border Keep refresh, attachments, province destruction, Honor and Dishonor timing, hidden information and deterministic replay.", 16));
        foreach (var limitation in View.Limitations) body.AddChild(Palette.Wrapped("• " + limitation, 14, Palette.PaperDim));
        body.AddChild(Palette.Wrapped("The selected 40-card pool is playable. Other imported decks and catalogue records remain reference material.", 15, Palette.Gold));
    }
}
