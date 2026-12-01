using System.Collections.Concurrent;
using Godot;
using L5R.Core;

namespace L5R.Client;

/// <summary>
/// Issue #905: writes a local crash report (see <see cref="CrashBundle"/>) when the .NET runtime reports an unhandled or unobserved exception, keeping the last engine errors Godot
/// logged in memory to put in it. Files go to user://crash-reports/. Installing it changes nothing about how errors behave.
/// </summary>
public static partial class CrashReports
{
    private static readonly ConcurrentQueue<string> Recent = new();
    private static Func<(string Position, string[] Events, string[] Secrets)?>? _context;
    private static int _installed;

    public static string Folder => ProjectSettings.GlobalizePath("user://crash-reports");

    private sealed partial class ErrorLog : Logger
    {
        public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
        {
            Remember($"{(errorType == 1 ? "WARNING" : "ERROR")} {file}:{line} {function}: {(string.IsNullOrEmpty(rationale) ? code : rationale)}");
            // Issue #1394 (S4): Godot catches a C# exception thrown from _Process, a signal or _Draw and only logs it here (ExceptionUtils.LogException); the runtime's own events never see it.
            if (function.Contains("ExceptionUtils.LogException", StringComparison.Ordinal)) CaughtByGodot(code);
        }

        public override void _LogMessage(string message, bool error)
        {
            if (error) Remember("STDERR " + message.TrimEnd());
        }
    }

    private static void Remember(string line)
    {
        Recent.Enqueue(line.Length > 600 ? line[..600] : line);
        while (Recent.Count > CrashBundle.MaxErrorLines * 2 && Recent.TryDequeue(out _)) { }
    }

    /// <summary>Hooks the runtime's last-chance exception events and Godot's error log. <paramref name="context"/> reads the viewer's own game position when a report is written; it must not throw.</summary>
    public static void Install(Func<(string Position, string[] Events, string[] Secrets)?> context)
    {
        if (Interlocked.Exchange(ref _installed, 1) == 1) { _context = context; return; }
        _context = context;
        OS.AddLogger(new ErrorLog());
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write(e.ExceptionObject as Exception ?? new InvalidOperationException(e.ExceptionObject?.ToString()));
        TaskScheduler.UnobservedTaskException += (_, e) => Write(e.Exception);
    }

    /// <summary>Issue #1394 (S4): raised on the main thread after Godot caught an exception in a callback (a report has been written), so the host can tell the player and redraw.</summary>
    public static event Action? UncaughtInCallback;
    private static long _lastCallbackReport;
    [ThreadStatic] private static bool _writing;

    private static void CaughtByGodot(string text)
    {
        if (_writing) return;
        // A fault that repeats every frame gets one report every ten seconds, not sixty a second.
        var now = System.Environment.TickCount64;
        if (now - Interlocked.Read(ref _lastCallbackReport) < 10_000) return;
        Interlocked.Exchange(ref _lastCallbackReport, now);
        Write(new CallbackException(text));
        Callable.From(() => UncaughtInCallback?.Invoke()).CallDeferred();
    }

    /// <summary>An exception Godot caught and logged; only its text is known.</summary>
    public sealed class CallbackException(string logged) : Exception("Godot caught an exception in a callback:" + System.Environment.NewLine + logged);

    public static string? Write(Exception? exception)
    {
        if (_writing) return null;
        _writing = true;
        try
        {
            (string Position, string[] Events, string[] Secrets)? context = null;
            try { context = _context?.Invoke(); } catch { /* a report without a position beats none */ }
            var environment = $"{OS.GetName()} {OS.GetVersion()}, Godot {Engine.GetVersionInfo()["string"]}, renderer {RenderingServer.GetCurrentRenderingMethod()}, adapter {RenderingServer.GetVideoAdapterName()}";
            var text = CrashBundle.Compose(MatchEngine.ContentVersion, environment, exception, Recent.ToArray(), context?.Position, context?.Events, context?.Secrets,
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile));
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, CrashBundle.FileName(DateTimeOffset.UtcNow));
            File.WriteAllText(path, text);
            foreach (var old in CrashBundle.Expired(Directory.GetFiles(Folder).Select(Path.GetFileName)!)) { try { File.Delete(Path.Combine(Folder, old!)); } catch (IOException) { } }
            return path;
        }
        catch { return null; }
        finally { _writing = false; }
    }
}
