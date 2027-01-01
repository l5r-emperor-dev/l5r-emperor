using Godot;
using L5R.Core;
using L5R.Update;
namespace L5R.Client;

// Issue #1858: the game updates itself. It looks for a signed friends pack when it starts, fetches what changed while the player plays, and installs it at the next start. L5R.Update does the work and
// decides what is acceptable; this decides when, and what the player sees.
public partial class Main
{
    private enum UpdateStage { None, Working, Ready }
    private UpdateInstall? _install;
    private volatile UpdateStage _updateStage;
    private volatile int _updatePercent;
    private readonly CancellationTokenSource _updateStop = new();

    private static long InstalledTime => BuildInfo.Current.CommitTime ?? long.MaxValue;

    /// <summary>At the start of a normal launch: a finished update takes over at once. True when the game is about to close for it; <paramref name="go"/> goes on with the launch if it cannot.</summary>
    private bool InstallWaitingUpdate(Action go)
    {
        var build = BuildInfo.Current; var said = OS.GetCmdlineUserArgs();
        // A developer's build does not replace itself, whatever folder it is in.
        if (UpdateTrust.Keys.Count == 0 || build.Commit is null || build.CommitTime is null || (build.LocalChanges != false && !UpdateTrust.IsTrial) || OS.HasFeature("editor")) return false;
        try { _install = UpdateInstall.Of(OS.GetExecutablePath()); if (said.Contains(UpdateInstall.PutBack)) _install?.WasPutBack(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _install = null; }
        if (_install is not { HasReady: true } || said.Contains(UpdateInstall.PutBack) || said.Contains(UpdateInstall.NotNow)) return false;
        SetProcess(false); SetProcessInput(false); SetProcessUnhandledInput(false); SetProcessUnhandledKeyInput(false);
        var layer = new CanvasLayer { Layer = 120 }; AddChild(layer);
        var back = new ColorRect { Color = new Color("0b0d12") }; layer.AddChild(back); back.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var text = Palette.Text("Installing the update. The game will start again in a moment.", 26); text.HorizontalAlignment = HorizontalAlignment.Center; text.VerticalAlignment = VerticalAlignment.Center;
        layer.AddChild(text); text.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _ = Install();
        return true;

        async Task Install()
        {
            await EventFrames(3); // so that the words are on the screen
            if (await HandOverToUpdate()) return;
            layer.QueueFree(); SetProcess(true); SetProcessInput(true); SetProcessUnhandledInput(true); SetProcessUnhandledKeyInput(true);
            go();
        }
    }

    /// <summary>Checks the finished update once more, starts the script that swaps the folders, and closes the game.</summary>
    private async Task<bool> HandOverToUpdate()
    {
        try
        {
            if (_install is not { } install || await Task.Run(() => install.Waiting(BuildInfo.Current.Commit!, InstalledTime, UpdateTrust.Keys)) is not { } manifest) { _updateStage = UpdateStage.None; return false; }
            await Task.Run(() => install.HandOver(manifest)); GetTree().Quit(); return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException) { GD.Print("UPDATE: could not install: " + e.Message); return false; }
    }

    /// <summary>Once the main menu is there: this version works, so it stays, and the game looks for the next one.</summary>
    private async Task FollowUpdates()
    {
        if (_install is not { } install) return;
        await EventFrames(10);
        try
        {
            if (install.Started(BuildInfo.Current.Commit!)) SetNotice($"Updated to the {BuildInfo.Current.Date?.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)} version.");
            else if (OS.GetCmdlineUserArgs().Contains(UpdateInstall.PutBack)) SetNotice("The update did not start on this computer, so the version you had is back.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GD.Print("UPDATE: " + e.Message); }
        await LookForUpdate();
    }

    private async Task LookForUpdate()
    {
        if (_install is not { } install || _updateStage != UpdateStage.None) return;
        _updatePercent = 0; _updateStage = UpdateStage.Working; var stop = _updateStop.Token;
        _updateStage = await Task.Run(async () =>
        {
            try
            {
                try { install.CleanUp(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // a virus scanner may still hold a file; the next start tries again
                using var http = UpdateFeed.Client(); var feed = UpdateTrust.Feed(http);
                var offer = await feed.Newest(install.Platform, BuildInfo.Current.Commit!, InstalledTime, UpdateTrust.Keys, stop);
                if (offer is null || offer.Manifest.Commit == install.FailedCommit) return UpdateStage.None;
                await install.Prepare(feed, offer, (done, all) => _updatePercent = (int)(100 * done / Math.Max(1, all)), stop);
                GD.Print($"UPDATE: {offer.Manifest.Commit[..8]} is ready for the next start"); return UpdateStage.Ready;
            }
            // Without a connection, without space or with a damaged download the game goes on as it is. The next start tries again.
            catch (Exception e) when (e is not OutOfMemoryException) { if (!stop.IsCancellationRequested) GD.Print("UPDATE: not this time: " + e.Message); return UpdateStage.None; }
        });
    }

    /// <summary>What a player needs when an online match asks for a newer version: a restart when the update is here, how far it is while it comes, and the releases page when the game cannot update
    /// itself.</summary>
    private Button UpdateButton()
    {
        _ = LookForUpdate(); // the last look was when the game started, which may be hours ago
        Button button = null!; var restarting = false;
        button = SidebarSkin.Button("", async () =>
        {
            if (_updateStage != UpdateStage.Ready) { OpenDownloads(); return; }
            restarting = true; button.Disabled = true; button.Text = "Restarting…"; if (!await HandOverToUpdate() && IsInstanceValid(button)) { restarting = false; Show(); }
        }, true);
        void Show()
        {
            if (restarting) return;
            var stage = _updateStage; button.Disabled = stage == UpdateStage.Working;
            button.Text = stage switch { UpdateStage.Ready => "Restart and update", UpdateStage.Working => _updatePercent > 0 ? $"Getting the update… {_updatePercent}%" : "Getting the update…", _ => "Download the latest version" };
        }
        var timer = new Godot.Timer { WaitTime = .5, Autostart = true }; timer.Timeout += Show; button.AddChild(timer); Show();
        return button;
    }
}
