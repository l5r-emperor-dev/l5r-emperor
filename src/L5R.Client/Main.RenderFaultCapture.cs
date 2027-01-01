using Godot;

namespace L5R.Client;

// Issue #1394 (S4): native proof that a failure while the table is redrawn is survived. A state update arrives and the board's redraw throws once, after it has cleared the table; a second fault is
// thrown from a deferred call, as a signal handler's would be. The check reports what the player is left with: whether the table was drawn again, whether a crash report was written, and the notice.
// tools/check-render-fault.sh runs it; it prints RENDER_FAULT_PASS or RENDER_FAULT_FAIL with the findings.
public partial class Main
{
    /// <summary>Tests only: the board's redraw throws this many more times, after it has cleared the table.</summary>
    internal static int RenderFaultsPending;
    private bool _renderFaultStarted;

    private static void InjectedRenderFault()
    {
        if (RenderFaultsPending <= 0) return;
        RenderFaultsPending--;
        throw new InvalidOperationException("injected render fault (issue #1394 check)");
    }

    private void ProcessRenderFaultCapture(double delta)
    {
        if (_renderFaultStarted) return;
        _renderFaultStarted = true;
        _ = RunRenderFaultCapture();
    }

    private static int CrashReportCount() => Directory.Exists(CrashReports.Folder) ? Directory.GetFiles(CrashReports.Folder, "crash-*.txt").Length : 0;

    private async Task RunRenderFaultCapture()
    {
        var failures = new List<string>();
        var written = new List<string>();
        try
        {
            await EventFrames(30);
            var drawn = _tiles.Count;
            if (drawn == 0) { GD.Print("RENDER_FAULT_FAIL: the table never drew"); GetTree().Quit(1); return; }
            var before = Directory.Exists(CrashReports.Folder) ? Directory.GetFiles(CrashReports.Folder, "crash-*.txt").ToHashSet() : [];

            // 1. A state update whose redraw throws.
            _notice.Text = "";
            RenderFaultsPending = 1;
            _uiQueue.Enqueue(Render);
            await EventFrames(12);
            var reports = Directory.Exists(CrashReports.Folder) ? Directory.GetFiles(CrashReports.Folder, "crash-*.txt").Where(f => !before.Contains(f)).ToArray() : [];
            written.AddRange(reports);
            GD.Print($"RENDER_FAULT update: tiles {drawn} -> {_tiles.Count}, new crash reports {reports.Length}, notice \"{_notice.Text}\"");
            if (_tiles.Count == 0) failures.Add("after a redraw failed inside a state update, the table was left empty");
            if (reports.Length == 0) failures.Add("no crash report was written for the failed redraw");
            if (_notice.Text.Length == 0) failures.Add("the player was not told");

            // 2. The same failure from a deferred call (a signal handler, a button press).
            before = Directory.Exists(CrashReports.Folder) ? Directory.GetFiles(CrashReports.Folder, "crash-*.txt").ToHashSet() : [];
            _notice.Text = "";
            RenderFaultsPending = 1;
            Callable.From(Render).CallDeferred();
            await EventFrames(12);
            reports = Directory.Exists(CrashReports.Folder) ? Directory.GetFiles(CrashReports.Folder, "crash-*.txt").Where(x => !before.Contains(x)).ToArray() : [];
            written.AddRange(reports);
            GD.Print($"RENDER_FAULT callback: tiles now {_tiles.Count}, new crash reports {reports.Length}, notice \"{_notice.Text}\"");
            if (_tiles.Count == 0) failures.Add("after a redraw failed inside a callback, the table was left empty");
            if (reports.Length == 0) failures.Add("no crash report was written for the failed callback");

            // 3. Issue #1854: an engine error on another thread. The engine raises it there while holding a lock this thread can be waiting for, so reporting it must never wait for this thread:
            // here this thread waits for the reporter, as it did when the game froze.
            _notice.Text = "";
            before = Directory.GetFiles(CrashReports.Folder, "crash-*.txt").ToHashSet();
            CrashReports.ForgetLastCallbackReport();
            var log = typeof(GodotObject).Assembly.GetType("Godot.NativeInterop.ExceptionUtils")!.GetMethod("LogException")!;
            var logged = System.Threading.Tasks.Task.Run(() => log.Invoke(null, [new InvalidOperationException("error on another thread (issue #1854 check)")])).Wait(5000);
            await EventFrames(12);
            reports = Directory.GetFiles(CrashReports.Folder, "crash-*.txt").Where(x => !before.Contains(x)).ToArray();
            written.AddRange(reports);
            string? path = null;
            var direct = System.Threading.Tasks.Task.Run(() => path = CrashReports.Write(new InvalidOperationException("report from another thread (issue #1854 check)"))).Wait(5000);
            await EventFrames(12);
            if (path is not null) written.Add(path);
            GD.Print($"RENDER_FAULT other thread: logging returned {logged}, writing returned {direct}, notice \"{_notice.Text}\"");
            if (!logged) failures.Add("an engine error on another thread waits for the main thread: the game can freeze");
            if (reports.Length == 0) failures.Add("no crash report was written for the error on another thread");
            if (!direct || path is null) failures.Add("writing a report on another thread waits for the main thread");
            if (_notice.Text.Length != 0) failures.Add("an engine error on another thread is shown as a failed redraw");
        }
        catch (Exception e) { failures.Add("the check itself failed: " + e.Message); }
        finally
        {
            RenderFaultsPending = 0;
            foreach (var path in written) { try { File.Delete(path); } catch (IOException) { } } // the check's own reports do not stay in the player's folder
        }
        GD.Print(failures.Count == 0 ? "RENDER_FAULT_PASS" : "RENDER_FAULT_FAIL: " + string.Join("; ", failures));
        GetTree().Quit(failures.Count == 0 ? 0 : 1);
    }
}
