using System.Diagnostics;
using System.Text;

namespace L5R.Update;

/// <summary>Issue #1858: where the game is installed and how a finished update takes its place. The running game cannot replace itself, so a short script does it: it waits until the game has closed,
/// swaps the two folders, starts the new version, and puts the old one back if the new one closes before its menu was reached.</summary>
public sealed class UpdateInstall : IDisposable
{
    /// <summary>Told to the old version when the script started it again: this one try is over, so it does not hand over a second time.</summary>
    public const string PutBack = "--update-put-back", NotNow = "--update-not-now";

    public string Platform { get; }
    /// <summary>The folder that is replaced: "game" on Windows, the app on a Mac.</summary>
    public string Game { get; }
    private readonly string _program;
    public string Parent => Path.GetDirectoryName(Game)!;
    /// <summary>Everything the updater writes is in here, beside the game, so that the swap is a rename on one disk.</summary>
    public string Work => Path.Combine(Parent, ".l5r-update");
    private string Old => Path.Combine(Work, "old");
    private string Bad => Path.Combine(Work, "bad");
    private string Trying => Path.Combine(Work, "trying");
    private string Running => Path.Combine(Work, "running");
    private string Failed => Path.Combine(Work, "failed");
    private string Ready => Path.Combine(Work, "ready.update");

    private FileStream? _only;
    public void Dispose() => _only?.Dispose();

    private UpdateInstall(string platform, string game, string program) => (Platform, Game, _program) = (platform, game, program);

    /// <summary>The installed game this program belongs to, or null where it must not update itself: a developer's checkout, a loose copy, or a Mac app that macOS runs from a hidden read-only copy. Also null for a second
    /// copy of the game that is started while the first is open: one of them at a time works on the update.</summary>
    public static UpdateInstall? Of(string program)
    {
        program = Path.GetFullPath(program); var folder = Path.GetDirectoryName(program)!; UpdateInstall install;
        if (program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            if (!Path.GetFileName(folder).Equals("game", StringComparison.OrdinalIgnoreCase) || !File.Exists(Path.Combine(Path.GetDirectoryName(folder)!, "Play L5R Emperor.cmd"))) return null;
            install = new("windows", folder, Path.GetFileName(program));
        }
        else
        {
            var app = Path.GetDirectoryName(Path.GetDirectoryName(folder)); // X.app/Contents/MacOS/program
            if (app is null || !app.EndsWith(".app", StringComparison.Ordinal) || !folder.EndsWith("/Contents/MacOS", StringComparison.Ordinal) || app.Contains("/AppTranslocation/", StringComparison.Ordinal)) return null;
            if (!UpdateTrust.IsTrial) return null; // not until it has been tried on a real Mac (issue #1858): macOS may forbid one app to replace another
            install = new("macos", app, Path.GetFileName(program));
        }
        try { Directory.CreateDirectory(install.Work); install._only = new FileStream(Path.Combine(install.Work, "in-use"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); if (OperatingSystem.IsWindows()) new DirectoryInfo(install.Work).Attributes |= FileAttributes.Hidden; return install; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } // the folder belongs to somebody else
    }

    /// <summary>Downloads and puts together the offered version. It is installed at the next start.</summary>
    public async Task Prepare(UpdateFeed feed, UpdateOffer offer, Action<long, long>? progress, CancellationToken stop)
    {
        Forget(); var assembly = new UpdateAssembly(offer.Manifest, Game, Work); var missing = assembly.Missing(stop); var size = missing.Sum(c => (long)c.Stored);
        var needed = offer.Manifest.Files.Sum(f => f.Length) + missing.Sum(c => (long)c.Length) + 200_000_000;
        if (new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(Work)! : Work).AvailableFreeSpace < needed) throw new IOException($"An update needs {needed / 1_000_000:N0} MB of free space.");
        await feed.Fetch(offer.Pieces, missing, assembly, done => progress?.Invoke(done, size), stop).ConfigureAwait(false);
        assembly.Build(stop);
        File.WriteAllBytes(Ready + ".sig", offer.Signature); File.WriteAllBytes(Ready + ".part", offer.Signed); File.Move(Ready + ".part", Ready, overwrite: true); // last: this file says that all of it is there
    }

    /// <summary>The commit of an update that did not start here. It is not offered again.</summary>
    public string? FailedCommit => File.Exists(Failed) ? File.ReadAllText(Failed).Trim() : null;

    /// <summary>Whether a finished update waits. Cheap; <see cref="Waiting"/> is the real check.</summary>
    public bool HasReady => File.Exists(Ready);

    /// <summary>The finished update, checked from its signature to the last byte of its files, or null; whatever fails a check is thrown away.</summary>
    public UpdateManifest? Waiting(string commit, long commitTime, IReadOnlyCollection<string> trusted)
    {
        try
        {
            if (!File.Exists(Ready)) return null;
            if (UpdateFeed.Accept(File.ReadAllBytes(Ready), File.ReadAllBytes(Ready + ".sig"), Platform, commit, commitTime, trusted) is { } manifest && manifest.Commit != FailedCommit && UpdateAssembly.Holds(manifest, Path.Combine(Work, "new"))) return manifest;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { }
        Forget(); return null;
    }

    private void Forget() { File.Delete(Ready); File.Delete(Ready + ".sig"); }

    /// <summary>Starts the script and waits until it says that it runs: a game that closed for a script which never started would not come back. The caller must close the game at once.</summary>
    public void HandOver(UpdateManifest manifest)
    {
        Remove(Old); Remove(Bad); File.Delete(Running); File.WriteAllText(Trying + ".next", manifest.Commit);
        var windows = Platform == "windows"; var script = Path.Combine(Work, windows ? "install.cmd" : "install.sh");
        File.WriteAllText(script, windows ? WindowsScript.ReplaceLineEndings("\r\n") : MacScript.ReplaceLineEndings("\n"), new UTF8Encoding(false));
        // The folders reach the script as environment variables, so no character in a name is read as code.
        var start = new ProcessStartInfo { FileName = windows ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : "/bin/sh", UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Work };
        if (windows) start.Arguments = @"/d /q /c .\install.cmd"; else start.ArgumentList.Add(script);
        start.Environment["L5R_PARENT"] = Parent; start.Environment["L5R_GAME"] = Game; start.Environment["L5R_PROGRAM"] = _program; start.Environment["L5R_WORK"] = Work; start.Environment["L5R_PID"] = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        using var process = Process.Start(start)!;
        for (var waited = Stopwatch.StartNew(); !File.Exists(Running); Thread.Sleep(50))
            if (waited.Elapsed.TotalSeconds > 10 || process.HasExited) { try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } throw new InvalidOperationException("The script that installs the update did not start."); }
    }

    /// <summary>The new version has reached its menu: it stays. True the first time, when the player is told.</summary>
    public bool Started(string commit)
    {
        if (!File.Exists(Trying) || File.ReadAllText(Trying).Trim() != commit) return false;
        File.Delete(Trying); File.Delete(Failed); return true;
    }

    /// <summary>The script put this version back because the new one did not start.</summary>
    public void WasPutBack() { if (File.Exists(Trying + ".next")) File.Move(Trying + ".next", Failed, overwrite: true); File.Delete(Trying); Forget(); }

    /// <summary>Removes what an update leaves behind. Not the script: after an update it is still running until the game closes.</summary>
    public void CleanUp()
    {
        if (File.Exists(Trying)) return;
        Remove(Old); Remove(Bad); if (!File.Exists(Ready)) Remove(Path.Combine(Work, "new"));
    }

    private static void Remove(string folder) { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }

    // A folder cannot be renamed on Windows while the game in it runs, which is also how the script knows that the game has closed. "start /wait" returns when the new version closes: by then it has
    // reached its menu and removed "trying", or it never did, and the old version comes back. That covers a version that hangs and is closed by the player.
    private const string WindowsScript = """
        @echo off
        setlocal DisableDelayedExpansion
        echo 1 > "%L5R_WORK%\running"
        set /a tries=0
        :wait
        move "%L5R_GAME%" "%L5R_WORK%\old" >nul 2>&1 && goto moved
        set /a tries+=1
        if %tries% geq 20 goto busy
        "%SystemRoot%\System32\ping.exe" -n 2 127.0.0.1 >nul
        goto wait
        :moved
        set /a tries=0
        :place
        if exist "%L5R_GAME%" exit /b 1
        move "%L5R_WORK%\new" "%L5R_GAME%" >nul 2>&1 && goto placed
        set /a tries+=1
        if %tries% geq 20 goto back
        "%SystemRoot%\System32\ping.exe" -n 2 127.0.0.1 >nul
        goto place
        :placed
        copy /y "%L5R_WORK%\trying.next" "%L5R_WORK%\trying" >nul
        del "%L5R_WORK%\ready.update" "%L5R_WORK%\ready.update.sig" >nul 2>&1
        start "L5R Emperor" /wait /D "%L5R_GAME%" "%L5R_GAME%\%L5R_PROGRAM%" --log-file "%L5R_PARENT%\game.log"
        if not exist "%L5R_WORK%\trying" exit /b 0
        set /a tries=0
        :remove
        move "%L5R_GAME%" "%L5R_WORK%\bad" >nul 2>&1 && goto back
        set /a tries+=1
        if %tries% geq 60 exit /b 1
        "%SystemRoot%\System32\ping.exe" -n 2 127.0.0.1 >nul
        goto remove
        :back
        move "%L5R_WORK%\old" "%L5R_GAME%" >nul 2>&1
        start "L5R Emperor" /D "%L5R_GAME%" "%L5R_GAME%\%L5R_PROGRAM%" --log-file "%L5R_PARENT%\game.log" -- --update-put-back
        exit /b 1
        :busy
        start "L5R Emperor" /D "%L5R_GAME%" "%L5R_GAME%\%L5R_PROGRAM%" --log-file "%L5R_PARENT%\game.log" -- --update-not-now
        exit /b 1

        """;

    private const string MacScript = """
        #!/bin/sh
        echo 1 > "$L5R_WORK/running"
        tries=0
        while kill -0 "$L5R_PID" 2>/dev/null; do
          tries=$((tries + 1)); [ "$tries" -ge 300 ] && exit 1
          sleep 0.2
        done
        mv "$L5R_GAME" "$L5R_WORK/old" || { open -n "$L5R_GAME" --args -- --update-not-now; exit 1; }
        if mv "$L5R_WORK/new" "$L5R_GAME"; then
          cp "$L5R_WORK/trying.next" "$L5R_WORK/trying"
          rm -f "$L5R_WORK/ready.update" "$L5R_WORK/ready.update.sig"
          open -W -n "$L5R_GAME"
          [ -e "$L5R_WORK/trying" ] || exit 0
          mv "$L5R_GAME" "$L5R_WORK/bad"
        fi
        mv "$L5R_WORK/old" "$L5R_GAME" && open -n "$L5R_GAME" --args -- --update-put-back

        """;
}
