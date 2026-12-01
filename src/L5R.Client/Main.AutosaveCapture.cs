using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1394 (S1): native proof that a practice survives a crash. The first run plays part of a match with the autosave on, prints where it stands and kills its own process (no clean shutdown,
// no dispose). The second run resumes the save through the same handler as Play → Resume saved Practice and checks it stands exactly there. tools/check-autosave.sh runs both.
public partial class Main
{
    private bool _autosaveCaptureStarted;
    private string AutosaveCheckPath => ProjectSettings.GlobalizePath($"user://practice-autosave-{_profile}.json");

    private void ProcessAutosaveCapture(double delta)
    {
        if (_autosaveCaptureStarted) return;
        _autosaveCaptureStarted = true;
        _ = _captureMode.EndsWith("-crash", StringComparison.Ordinal) ? AutosaveCrashRun() : AutosaveResumeRun();
    }

    private async Task AutosaveCrashRun()
    {
        await EventFrames(10);
        _session.AutosavePath = AutosaveCheckPath; _session.OpponentLevel = "Moderate";
        _session.StartPractice(false, true, 0); _session.AllowIdleBattlePasses(); _autoOpponent = false; Render();
        for (var i = 0; i < 40; i++)
        {
            _session.FollowPracticePriority();
            var legal = _session.Snapshot!.Actions.First(a => a.Enabled && a.Command is not null && a.Type != "concede").Command!;
            await _session.Submit(legal);
        }
        await EventFrames(5);
        GD.Print($"AUTOSAVE_STATE: digest {_session.Digest()} version {_session.Snapshot!.View.Version} seat {_session.Snapshot.View.ViewerId}");
        OS.Kill(OS.GetProcessId()); // a crash: nothing after this runs
    }

    private async Task AutosaveResumeRun()
    {
        await EventFrames(10);
        _session.AutosavePath = AutosaveCheckPath;
        var exists = _session.HasSavedPractice;
        ResumeSavedPractice();
        await EventFrames(10);
        GD.Print($"AUTOSAVE_RESUMED: exists {exists} digest {_session.Digest()} version {_session.Snapshot?.View.Version} seat {_session.Snapshot?.View.ViewerId} level {_botLevel} tiles {_tiles.Count}");
        try { File.Delete(AutosaveCheckPath); } catch (IOException) { }
        GetTree().Quit();
    }
}
