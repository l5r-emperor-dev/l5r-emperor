using Godot;
using L5R.Core;
namespace L5R.Client;

// Issue #1759: online matches between the players' own decks, and what happens after a game: a rematch, a rematch with new decks, or leaving the room. The server decides when a game starts;
// this only shows the offers and sends the answers.
public partial class Main
{
    private const string SameDecks = "same", NewDecks = "newDeck";
    private CanvasLayer? _deckPickLayer, _offerLayer;
    private string? _offerShown, _shownOnlineMatch, _rematchNote;
    private string? _deckAskedFor;
    private bool DeckPickVisible => _deckPickLayer is not null && IsInstanceValid(_deckPickLayer);

    // The deck last played online, kept like the practice choices: by its file in the player's deck folder.
    private string OnlineDeckFile => $"user://online-deck-{_preferencesProfile}.cfg";
    private PracticeChoice? _onlineDeck;
    private PracticeChoice? OnlineDeck()
    {
        if (_onlineDeck?.Path is { } known) return _onlineDeck = PracticeSetupScreen.Saved(known); // it may have been edited or removed since
        var config = new ConfigFile();
        if (config.Load(OnlineDeckFile) != Error.Ok || DeckFolders.ResolveRemembered(config.GetValue("online", "deck", "").AsString(), PreloadedDecks.OpenStore().DirectoryPath) is not { } file) return null;
        return _onlineDeck = PracticeSetupScreen.Saved(file);
    }

    /// <summary>The deck screen of Practice, for one deck: the player's own saved decks and nothing else.</summary>
    private void PickOnlineDeck(Action<PracticeChoice> picked, Action? closed = null)
    {
        if (DeckPickVisible) return;
        HideTableTooltip(); ReleaseTableFocus(); _cameraDragging = false;
        _deckPickLayer = new CanvasLayer { Layer = 90 }; AddChild(_deckPickLayer);
        var screen = new PracticeSetupScreen
        {
            Profile = _preferencesProfile,
            Picked = OnlineDeck(),
            PickDeck = choice =>
            {
                _onlineDeck = choice;
                var config = new ConfigFile(); config.SetValue("online", "deck", choice.Path ?? ""); MenuPreferences.SaveAtomically(config, OnlineDeckFile);
                CloseDeckPick(); picked(choice);
            }
        };
        _deckPickLayer.AddChild(screen); screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        screen.Closed += () => { CloseDeckPick(); closed?.Invoke(); };
    }
    private void CloseDeckPick() { if (DeckPickVisible) _deckPickLayer!.QueueFree(); _deckPickLayer = null; }

    private void ChooseNextDeck() => PickOnlineDeck(choice => _ = Online(() => _session.ChooseDeck(choice.Deck!)), () => { if (!MenuVisible) Render(); });

    /// <summary>Sends something to the room. A connection that is gone is said, not thrown.</summary>
    private async Task Online(Func<Task> send)
    {
        try { await send(); }
        catch (Exception e) when (e is InvalidOperationException or System.Net.WebSockets.WebSocketException or IOException or OperationCanceledException or ObjectDisposedException)
        { SetNotice("That did not reach the server. Reconnect and try again."); }
    }

    /// <summary>After every change of the session, before the table is drawn: goes to a new game when its cards are dealt, asks for a deck when one is needed, and shows the opponent's offer.</summary>
    private void FollowOnlineRoom()
    {
        var match = _session.Online && _session.Snapshot is not null ? _session.MatchKey : null;
        if (match is not null && _shownOnlineMatch is not null && match != _shownOnlineMatch)
        {
            _shownOnlineMatch = match; _rematchNote = null;
            CloseDeckPick(); ResetMatchPresentation(); EnterTable();
            SetNotice("A new game begins.");
        }
        if (match is not null || !_session.Online) _shownOnlineMatch = match;
        if (_session is { DeckNeeded: true, NextGameComing: true, Seat: { } seat } && FairDeal.MatchName(seat.RoomCode, seat.Game) is var next && next != _deckAskedFor) { _deckAskedFor = next; ChooseNextDeck(); }
        ShowOffer();
    }

    private void HearRoom(RoomStatus room)
    {
        if (_session.Seat is not { } seat) return;
        if (room.Left[1 - seat.PlayerId] && _session.NextGameComing) { CloseDeckPick(); SetNotice($"{_session.OpponentName} has left the room."); }
        if (room.DeclinedBy == 1 - seat.PlayerId) { _rematchNote = $"{_session.OpponentName} declined the rematch."; SetNotice(_rematchNote); }
        else if (room.Offers.Any(o => o is not null)) _rematchNote = null;
    }

    /// <summary>The opponent's offer that waits for an answer; null when there is none, or when both have already offered and the opponent has the next word.</summary>
    private string? OfferToAnswer()
    {
        if (!_session.Connected || _session.Snapshot?.View.WinnerId is null || _session.NextGameComing || _session is not { Room: { } room, Seat: { } seat } || room.Left[1 - seat.PlayerId]) return null;
        var (mine, theirs) = (room.Offers[seat.PlayerId], room.Offers[1 - seat.PlayerId]);
        return theirs is null || mine == NewDecks ? null : theirs;
    }

    /// <summary>The offer is a panel over the table, not a window of its own, so the table menu and everything else stay usable while it waits.</summary>
    private void ShowOffer()
    {
        var offer = OfferToAnswer(); var shown = offer is null ? null : offer + "|" + _session.OpponentName;
        if (shown == _offerShown) return;
        _offerShown = shown; _offerLayer?.QueueFree(); _offerLayer = null;
        if (offer is null) return;
        _offerLayer = new CanvasLayer { Layer = 60 }; AddChild(_offerLayer);
        var place = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; _offerLayer.AddChild(place); place.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer { Name = "RematchOffer", Theme = SidebarSkin.Theme(), CustomMinimumSize = new Vector2(560, 0), MouseFilter = Control.MouseFilterEnum.Stop }; panel.AddToGroup(OverTable); place.AddChild(panel);
        var skin = SidebarSkin.Surface(true); skin.ContentMarginLeft = skin.ContentMarginRight = 28; skin.ContentMarginTop = skin.ContentMarginBottom = 24; panel.AddThemeStyleboxOverride("panel", skin);
        var body = new VBoxContainer(); body.AddThemeConstantOverride("separation", 18); panel.AddChild(body);
        var text = Palette.Wrapped(offer == NewDecks ? $"{_session.OpponentName} wishes to play again with a new deck." : $"{_session.OpponentName} has offered a rematch.", 24);
        text.HorizontalAlignment = HorizontalAlignment.Center; body.AddChild(text);
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 14); body.AddChild(row);
        Button accept = null!, decline = null!;
        void Answer(Func<Task> send) { accept.Disabled = decline.Disabled = true; _ = Online(send); }
        accept = SidebarSkin.Button("Accept", () => Answer(() => _session.OfferRematch(offer == NewDecks)), true);
        decline = SidebarSkin.Button("Decline", () => Answer(() => _session.DeclineRematch(offer)));
        foreach (var button in new[] { accept, decline }) { button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; row.AddChild(button); }
    }

    /// <summary>The end of an online game, in the side panel.</summary>
    private void AddRematchPanel()
    {
        void Say(string text) => _inspector.AddChild(Palette.Wrapped(text, 18, Palette.PaperDim));
        var name = _session.OpponentName;
        if (!_session.Connected)
        {
            if (_session.VersionProblem is null) Say("The connection to the room was lost.");
            AddReconnect(_inspector);
        }
        else if (_session is { NextGameComing: true, Room: { } known, Seat: { } own } && known.Left[1 - own.PlayerId]) Say($"{name} has left the room.");
        else if (_session.NextGameComing)
        {
            if (_session.DeckNeeded) _inspector.AddChild(SidebarSkin.Button("Choose your deck", ChooseNextDeck, true));
            else Say($"Waiting for {name}. The game begins as soon as both decks are chosen.");
        }
        else if (_session is { Room: { } room, Seat: { } seat })
        {
            var (mine, theirs, left) = (room.Offers[seat.PlayerId], room.Offers[1 - seat.PlayerId], room.Left[1 - seat.PlayerId]);
            if (left) Say($"{name} has left the room.");
            else if (!room.Connected[1 - seat.PlayerId]) Say($"{name} is not connected at the moment.");
            if (mine == NewDecks && theirs == SameDecks) Say($"{name} has offered a rematch with the same decks. Offer Rematch accepts it.");
            else if (mine is not null && !left) Say(mine == SameDecks ? $"Rematch offered. Waiting for {name}." : $"New decks offered. Waiting for {name}.");
            else if (_rematchNote is not null) Say(_rematchNote);
            var same = SidebarSkin.Button("Offer Rematch", () => _ = Online(() => _session.OfferRematch(false)), true); same.Disabled = left || mine == SameDecks;
            var other = SidebarSkin.Button("Rematch With New Deck", () => _ = Online(() => _session.OfferRematch(true))); other.Disabled = left || mine == NewDecks;
            _inspector.AddChild(same); _inspector.AddChild(other);
        }
        _inspector.AddChild(SidebarSkin.Button("Exit to Main Menu", () => _ = ExitRoom()));
    }

    /// <summary>Leaves the room for good: the opponent is told, and the seat is no longer offered for reconnecting.</summary>
    private async Task ExitRoom()
    {
        await _session.LeaveRoom();
        ForgetSeat(); CloseDeckPick(); ShowMainMenu();
    }
}
