using Godot;
using L5R.Core;
namespace L5R.Client;

// Issue #1764: what the player sees when the game and the server are different versions, in the real window and by pressing the buttons a player presses. The game says it has another version, or
// is told that the server does; the server is the one tools/check-rematch.sh starts. A picture is saved at each stage.
public partial class Main
{
    private bool _versionCaptureStarted;
    private void ProcessVersionCapture() { if (!_versionCaptureStarted) { _versionCaptureStarted = true; _ = RunVersionCapture(); } }

    private async Task RunVersionCapture()
    {
        var code = 1;
        using var bo = new MatchSession { LocalDisplayName = "Bo" };
        try
        {
            void Require(bool condition, string what) { if (!condition) throw new InvalidOperationException(what); GD.Print("VERSION_CHECK: " + what); }
            async Task Until(Func<bool> condition, string what)
            {
                for (var waited = System.Diagnostics.Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 20; await EventFrames(1)) if (condition()) { await EventFrames(3); Require(true, what); return; }
                throw new TimeoutException($"Did not happen: {what} (connected {_session.Connected}, problem {_session.VersionProblem}, notice {_notice.Text})");
            }
            static IEnumerable<Node> Below(Node node) => node.GetChildren().SelectMany(child => Below(child).Prepend(child));
            Button? Find(string text) => Below(this).OfType<Button>().LastOrDefault(b => b.Text == text && b.IsVisibleInTree() && !b.IsQueuedForDeletion());
            void Press(string text) { var button = Find(text) ?? throw new InvalidOperationException($"There is no {text} button."); if (button.Disabled) throw new InvalidOperationException($"{text} is disabled."); Click(button); }
            bool Shows(string text) => Below(this).OfType<Label>().Any(l => l.Text == text && l.IsVisibleInTree() && !l.IsQueuedForDeletion());
            async Task Picture(string name)
            {
                await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_capturePath!, name + ".png"));
            }
            const string download = "Download the latest version", enter = "Enter private match";
            var (tooOld, behind, update) = (OnlineVersion.Message(VersionFit.GameTooOld), OnlineVersion.Message(VersionFit.ServerTooOld), OnlineVersion.Message(VersionFit.OlderButAccepted));

            Directory.CreateDirectory(_capturePath!);
            var url = System.Environment.GetEnvironmentVariable("L5R_ROOM_SERVER")!; var mine = _session.Version;
            _onlineDeck = PracticeSetupScreen.Saved(PreloadedDecks.OpenStore().Files()[0]); _session.LocalDisplayName = "Ann";
            ShowMainMenu(); await EventFrames(5); Require(Shows(BuildInfo.Current.Label), "the main menu names the build"); await Picture("1-main-menu");
            _enteringPrivate = true; ShowOnline(); await EventFrames(5);
            Below(this).OfType<LineEdit>().First(l => l.Text == MatchSession.HostedServer).Text = url;
            Require(Find(download) is null, "nobody is asked to download before there is a reason");

            _session.Version = mine with { Protocol = mine.Protocol - 1 }; Press(enter);
            await Until(() => Shows(tooOld) && Find(download) is { Disabled: false }, "an outdated game is told so, with a download button"); Require(_session.Seat is null, "and has no seat"); await Picture("2-game-too-old");
            _session.Version = mine with { Protocol = mine.Protocol + 1 }; Press(enter);
            await Until(() => Shows(behind) && Find(download) is null, "a newer game is told that the server is behind, and not to update"); Require(_session.Seat is null && !Shows(tooOld), "and has no seat either"); await Picture("3-server-too-old");

            _session.Version = mine;
            MatchSession.HealthForTests = said => said.Replace($"\"protocolVersion\":{mine.Protocol}", $"\"protocolVersion\":{mine.Protocol + 1}", StringComparison.Ordinal);
            Press(enter); await Until(() => _session.Seat is not null && !_session.Busy, "an older game that is accepted opens a room");
            await bo.CreateOrJoin(url, _session.Seat!.RoomCode, deck: _onlineDeck!.Deck);
            await Until(() => _session.Snapshot is not null && !MenuVisible && Shows(update), "the match begins, and the notice says that there is an update");
            Require(_updateLayer!.GetChild(0).GetChild<Control>(0).Size is { X: > 400 and < 900, Y: < 90 } && Find("Download") is { Size.X: >= 130 }, $"it is a strip with two readable buttons ({_updateLayer.GetChild(0).GetChild<Control>(0).Size})"); await ToSignal(GetTree().CreateTimer(3), SceneTreeTimer.SignalName.Timeout); await Picture("4-update-notice");
            Press("Dismiss"); await Until(() => !Shows(update), "the notice can be dismissed");
            ShowTableMenu(); await EventFrames(5); Require(Shows(BuildInfo.Current.Label) && Find("Return to game") is { Disabled: false }, "the table menu names the build too"); await Picture("5-table-menu"); Press("Return to game");

            _session.DropForTests(); await Until(() => Find("Reconnect") is not null, "a lost connection offers Reconnect");
            Press("Reconnect"); await Until(() => _session.Connected && !_session.Busy && Find("Reconnect") is null, "which works, and the dismissed notice stays away"); Require(!Shows(update), "it is not shown twice");

            MatchSession.HealthForTests = null; _session.Version = mine with { Protocol = mine.Protocol - 1 };
            _session.DropForTests(); await Until(() => Find("Reconnect") is not null, "the connection is lost again"); Press("Reconnect");
            await Until(() => Shows(tooOld) && Find("Reconnect") is null && Find("Try again") is null, "with an outdated game, Reconnect is replaced by the reason"); await Picture("6-reconnect-too-old");
            Click(_versionDialog!.GetOkButton()); // the dialog keeps it to itself, so Find does not see it
            await EventFrames(5); Require(Shows(tooOld) && Find(download) is not null, "which stays beside the table"); await Picture("7-reconnect-side-panel");
            GD.Print("VERSION_PASS"); code = 0;
        }
        catch (Exception e) { GD.PrintErr("VERSION_FAIL: " + e); }
        MatchSession.HealthForTests = null;
        GetTree().Quit(code);
    }
}
