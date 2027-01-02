using Godot;
using L5R.Core;
namespace L5R.Client;

// Issue #1759: an online match in the real window, from choosing a deck to leaving the room, by pressing the buttons a player presses. The opponent is a second session in this process and the
// server is the one tools/check-rematch.sh starts (L5R_ROOM_SERVER). A picture is saved at each stage.
public partial class Main
{
    private bool _rematchCaptureStarted;
    private void ProcessRematchCapture()
    {
        if (_rematchCaptureStarted) return;
        _rematchCaptureStarted = true; _ = RunRematchCapture();
    }

    private async Task RunRematchCapture()
    {
        var code = 1;
        using var bo = new MatchSession { LocalDisplayName = "Bo" };
        try
        {
            void Require(bool condition, string what) { if (!condition) throw new InvalidOperationException(what); GD.Print("REMATCH_CHECK: " + what); }
            async Task Until(Func<bool> condition, string what)
            {
                for (var waited = System.Diagnostics.Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 20; await EventFrames(1)) if (condition()) { await EventFrames(3); Require(true, what); return; }
                throw new TimeoutException($"Did not happen: {what} (connected {_session.Connected}/{bo.Connected}, busy {_session.Busy}/{bo.Busy}, winner {_session.Snapshot?.View.WinnerId}/{bo.Snapshot?.View.WinnerId}, notice {_notice.Text})");
            }
            static IEnumerable<Node> Below(Node node) => node.GetChildren().SelectMany(child => Below(child).Prepend(child));
            Button? Find(string text) => Below(this).OfType<Button>().LastOrDefault(b => b.Text == text && b.IsVisibleInTree() && !b.IsQueuedForDeletion());
            void Press(string text) { var button = Find(text) ?? throw new InvalidOperationException($"There is no {text} button."); if (button.Disabled) throw new InvalidOperationException($"{text} is disabled."); Click(button); }
            bool Shows(string text) => Below(this).OfType<Label>().Any(l => l.Text == text && l.IsVisibleInTree() && !l.IsQueuedForDeletion());
            async Task Picture(string name)
            {
                await ToSignal(GetTree().CreateTimer(1.2), SceneTreeTimer.SignalName.Timeout); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_capturePath!, name + ".png"));
            }
            PracticeSetupScreen Screen() => Below(_deckPickLayer!).OfType<PracticeSetupScreen>().Single();
            async Task Concede(MatchSession loser) { await Until(() => !loser.Busy, "the loser is free to act"); await loser.Submit(new GameCommand("concede", loser.Seat!.PlayerId, loser.Snapshot!.View.Version)); }

            Directory.CreateDirectory(_capturePath!);
            var url = System.Environment.GetEnvironmentVariable("L5R_ROOM_SERVER")!; var files = PreloadedDecks.OpenStore().Files();
            PracticeChoice mine = PracticeSetupScreen.Saved(files[0])!, other = PracticeSetupScreen.Saved(files[1])!;
            _session.LocalDisplayName = "Ann"; ShowMainMenu(); _enteringPrivate = true; ShowOnline(); await EventFrames(5);
            Press("Choose deck"); await EventFrames(5);
            Require(DeckPickVisible && Find("Presets") is null && Find("Saved decks") is not null, "the deck screen offers the player's saved decks and no presets");
            Screen().Select(mine); await Picture("1-choose-deck"); Press("PLAY THIS DECK"); await EventFrames(5);
            Require(Shows(mine.Name) && !DeckPickVisible, "the chosen deck is named in the private match window"); await Picture("2-private-match");
            Below(this).OfType<LineEdit>().First(l => l.Text == MatchSession.HostedServer).Text = url;
            Press("Enter private match"); await Until(() => _session.Seat is not null && !_session.Busy, "a room was created");
            // Issue #1857: who is missing, and what the other player is doing when it takes time.
            await Until(() => Below(this).OfType<Label>().Any(l => l.Text.StartsWith(NoOtherPlayer + "\n") && l.IsVisibleInTree()), "the window says that there is no other player"); await Picture("2a-no-other-player"); _onlineDialog!.Hide(); await EventFrames(3); Require(Shows(NoOtherPlayer), "and so does the menu while the window is away"); await Picture("2a-menu"); PresentDialog(_onlineDialog, 650, OnlineHeight);
            await bo.CreateOrJoin(url, _session.Seat!.RoomCode);
            await Until(() => Shows("Bo is choosing a deck…") && Below(this).OfType<TurningCircle>().Any(c => c.IsVisibleInTree()), "the window names what the other player is doing, beside a turning circle"); await Picture("2b-choosing");
            await bo.ChooseDeck(other.Deck!); var dealing = System.Diagnostics.Stopwatch.StartNew(); var mentioned = false;
            while (_session.Snapshot is null && dealing.Elapsed.TotalSeconds < 20) { mentioned |= WaitingText == "The game is starting…"; await EventFrames(1); }
            GD.Print($"REMATCH_TIME: the deal took {dealing.ElapsedMilliseconds} ms, mentioned {mentioned}");
            await Until(() => _session.Snapshot is not null && bo.Snapshot is not null && !MenuVisible, "the match opened when both decks were in");
            Require(_session.Snapshot!.View.Players[0].Clan == mine.Review.Clan && _session.Snapshot.View.Players[1].Clan == other.Review.Clan, "each plays their own deck");

            // Issue #1857: the pass button glows while it can be pressed, and not with reduced motion.
            PassGlow? Glow() => Below(this).OfType<PassGlow>().FirstOrDefault(g => g.Glowing && !g.IsQueuedForDeletion());
            for (var moves = 0; Glow() is null && moves < 20; moves++)
            {
                // Whoever is asked answers: by passing, or with the first choice where passing is not offered (an Event's search).
                foreach (var seat in new[] { bo, _session })
                    if (!seat.Busy && seat.Snapshot!.Actions.Where(a => a.Enabled && a.Command is not null && a.Type != "concede").ToArray() is { Length: > 0 } open)
                    { await seat.Submit((open.FirstOrDefault(PassGlow.Marks) ?? open[0]).Command!); break; }
                await ToSignal(GetTree().CreateTimer(.5), SceneTreeTimer.SignalName.Timeout);
            }
            Require(Glow() is { } lit && lit.GetChild<Button>(0) is { Disabled: false }, "the pass button glows on this player's opportunity"); await Picture("2c-pass-glow");
            await ToSignal(GetTree().CreateTimer(.4), SceneTreeTimer.SignalName.Timeout); await Picture("2d-pass-glow-later");
            _preferences.ReducedMotion = true; ApplyPreferences(false); await EventFrames(3); Require(Glow() is null, "and does not with reduced motion"); await Picture("2e-reduced-motion");
            _preferences.ReducedMotion = false; ApplyPreferences(false); await EventFrames(3); Require(Glow() is not null, "and again with motion");
            Require(_otherPlayerLayer is not { Visible: true }, "nobody is missing while both play");
            var away = bo.Seat!; bo.Disconnect(); await Until(() => Shows(NoOtherPlayer) && Glow() is null, "the table says when the other player is gone"); await Picture("2f-gone");
            await bo.Resume(url, away); await Until(() => !Shows(NoOtherPlayer) && !bo.Busy && bo.Snapshot is not null, "and stops when they are back");

            await Concede(bo); await Until(() => Find("Offer Rematch") is not null && Find("Rematch With New Deck") is not null && Find("Exit to Main Menu") is not null, "the end of the game offers the three choices");
            await Picture("3-end-of-game");
            await bo.OfferRematch(false); await Until(() => Shows("Bo has offered a rematch."), "the offer appears"); await Picture("4-offer");
            ShowTableMenu(); await EventFrames(5); Require(Find("Return to game") is { Disabled: false } && _offerLayer is not null, "the table menu opens while the offer waits"); await Picture("5-menu-with-offer");
            Press("Return to game"); await EventFrames(5); Require(Shows("Bo has offered a rematch."), "the offer is still there afterwards");
            await MouseClick(Find("Decline")!); await Until(() => _offerLayer is null && bo.Room is { Offers: [null, null] }, "declining closes the offer on both sides"); Require(_session.Connected && Find("Offer Rematch") is { Disabled: false }, "nobody left the table");
            Press("Offer Rematch"); await Until(() => Find("Offer Rematch") is { Disabled: true }, "an offer can be made in turn");
            await bo.DeclineRematch("same"); await Until(() => Shows("Bo declined the rematch."), "this player is told that it was declined"); await Picture("6-declined");
            Press("Offer Rematch"); _ = bo.OfferRematch(false);
            await Until(() => _session.Seat!.Game == 2 && _session.Snapshot!.View.WinnerId is null && Find("Offer Rematch") is null, "both clicking starts the next game at once"); Require(_offerLayer is null && !MenuVisible, "the new game is on the table"); await Picture("7-second-game");

            await Concede(bo); await Until(() => Find("Offer Rematch") is not null, "the second game ends the same way");
            await bo.OfferRematch(true); await Until(() => Shows("Bo wishes to play again with a new deck."), "the new-deck offer appears"); await Picture("8-new-deck-offer");
            await MouseClick(Find("Accept")!); await Until(() => DeckPickVisible, "accepting goes to the deck screen"); Require(Screen().Choices[0].Name == mine.Name, "with the last deck already chosen"); await Picture("9-choose-again");
            Screen().Select(other); Press("PLAY THIS DECK"); await Until(() => !DeckPickVisible && Shows("Waiting for Bo. The game begins as soon as both decks are chosen."), "this player waits for the other's deck"); await Picture("10-waiting");
            await bo.ChooseDeck(other.Deck!); await Until(() => _session.Seat!.Game == 3 && _session.Snapshot!.View.WinnerId is null && !_session.NextGameComing, "the third game begins with both decks");
            Require(_session.Snapshot!.View.Players.All(p => p.Clan == other.Review.Clan), "both play the deck they chose");

            await Concede(_session); await Until(() => Find("Exit to Main Menu") is not null, "conceding ends the game for the one who concedes too");
            Press("Exit to Main Menu"); await Until(() => MenuVisible && !_session.Online && _savedSeat is null, "leaving goes to the main menu and forgets the seat");
            await Until(() => bo.Room is { Left: [true, false] }, "the opponent is told");
            GD.Print("REMATCH_PASS"); code = 0;
        }
        catch (Exception e) { GD.PrintErr("REMATCH_FAIL: " + e); }
        GetTree().Quit(code);
    }
}
