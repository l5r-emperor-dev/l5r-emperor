using L5R.Core;

namespace L5R.Client;

/// <summary>Issue #1394 (S1): what a saved practice holds. <see cref="Replay"/> is the match exactly as "Export practice replay" writes it (seed, decks, commands, final digest), so a save can be
/// handed on as a replay; the seat and the opponent's level are what the table needs to carry on.</summary>
public sealed record PracticeAutosave(int Format, int Seat, string? OpponentLevel, DateTimeOffset SavedAt, ReplayRecord Replay);

// Issue #1394 (S1): an ordinary practice match (Practice setup or a quick start; never a tutorial, demo, showcase, review or online match) is saved while it is played: after every move, and when
// the session is disposed (the game quits). The file is written through a temporary file and a rename, so an interrupted write leaves the previous save. A finished match
// removes its save. Resuming replays the save and checks its digest; a save this build cannot continue is renamed aside (never deleted) and the player is told why.
public sealed partial class MatchSession
{
    /// <summary>Where the practice is saved; null (tests, capture runs) saves nothing.</summary>
    public string? AutosavePath { get; set; }
    /// <summary>The opponent's level, kept with the save so a resumed match plays the same opponent. The host sets it when it starts a match.</summary>
    public string? OpponentLevel { get; set; }
    /// <summary>The opponent's level of the match last resumed.</summary>
    public string? SavedOpponentLevel { get; private set; }

    // The compact form of the online messages and the replays (issue #1718), with its own first bytes.
    private static ReadOnlySpan<byte> SaveMark => "L5R\u0003"u8;
    internal static PracticeAutosave ReadSave(byte[] bytes) => bytes.AsSpan().StartsWith(SaveMark) ? OnlineCodec.Unpack<PracticeAutosave>(bytes[SaveMark.Length..]) : throw new InvalidDataException("the save is in a format this version does not know");
    internal static byte[] WriteSave(PracticeAutosave save) => [.. SaveMark, .. OnlineCodec.Pack(save)];

    private const int MaxSaveBytes = 32 * 1024 * 1024;
    private bool _autosaving;
    private long _savedVersion = -1;

    public bool HasSavedPractice => AutosavePath is not null && File.Exists(AutosavePath);

    internal string? Digest() => _engine?.Digest();

    /// <summary>Called when an ordinary practice match starts: it is saved from now on, and the previous save (another match) is gone.</summary>
    private void BeginAutosave()
    {
        _autosaving = AutosavePath is not null; _savedVersion = -1;
        if (_autosaving) Queue(null);
    }

    private void StopAutosave() => _autosaving = false;

    /// <summary>After each change at the table: save after every move (the file is written on another thread); remove the save when the match is over.</summary>
    private void AutosaveIfDue()
    {
        if (!_autosaving || _engine is null || _engine.Version == _savedVersion) return;
        if (_engine.WinnerId is not null) { Queue(null); _autosaving = false; return; }
        Queue(new PracticeAutosave(2, _localSeat, OpponentLevel, DateTimeOffset.UtcNow, _engine.ExportReplay() with { Practice = _practiceLabels, FinalDigest = _engine.Digest() }));
        _savedVersion = _engine.Version;
    }

    /// <summary>Saves anything due and waits (up to a few seconds) until it is on disk: the game is quitting, or something failed.</summary>
    public void FlushAutosave()
    {
        AutosaveIfDue();
        WaitForWriter();
    }

    private void WaitForWriter() { Task writer; lock (_saveLock) writer = _writer; writer.Wait(TimeSpan.FromSeconds(5)); }

    // One writer at a time, newest save wins: building a save takes a fraction of a millisecond on the table's thread, writing it (about 5 ms, most of it the disk sync) happens here.
    // A removal is queued like a save, so it can never be overtaken by an older write.
    private readonly object _saveLock = new();
    private (PracticeAutosave? Save, string Path)? _queuedSave;
    private bool _draining;
    private Task _writer = Task.CompletedTask;
    private bool _saveFailedReported;

    private void Queue(PracticeAutosave? save)
    {
        lock (_saveLock)
        {
            _queuedSave = (save, AutosavePath!);
            if (_draining) return;
            _draining = true;
            _writer = Task.Run(DrainSaves);
        }
    }

    private void DrainSaves()
    {
        while (true)
        {
            (PracticeAutosave? Save, string Path) next;
            lock (_saveLock)
            {
                if (_queuedSave is not { } queued) { _draining = false; return; }
                next = queued; _queuedSave = null;
            }
            try
            {
                if (next.Save is null) { if (File.Exists(next.Path)) File.Delete(next.Path); continue; }
                var temporary = next.Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(WriteSave(next.Save));
                        stream.Flush(flushToDisk: true);
                    }
                    File.Move(temporary, next.Path, overwrite: true);
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The match goes on unsaved; say so once rather than at every move.
                if (!_saveFailedReported) Notice?.Invoke("Practice could not be saved: " + e.Message);
                _saveFailedReported = true;
            }
        }
    }

    /// <summary>Continues the saved practice. Returns null when it resumed, or why it could not (the save is then renamed aside and no longer offered).</summary>
    public string? ResumeSavedPractice()
    {
        if (!HasSavedPractice) return "There is no saved Practice.";
        MatchEngine engine; PracticeAutosave save;
        try
        {
            if (new FileInfo(AutosavePath!).Length > MaxSaveBytes) throw new InvalidDataException("the save is larger than any match can be");
            save = ReadSave(File.ReadAllBytes(AutosavePath!));
            if (save.Format != 2 || save.Seat is < 0 or > 1) throw new InvalidDataException("the save is in a format this version does not know");
            if (save.Replay.ContentVersion != MatchEngine.ContentVersion) throw new InvalidDataException("it was saved by a different version of the game");
            engine = MatchEngine.Replay(save.Replay);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            WaitForWriter();
            var reason = e is ArgumentException or InvalidDataException ? e.Message : "it could not be read";
            var aside = SetSaveAside();
            return $"Your saved Practice could not be continued: {reason}." + (aside is null ? "" : $" It was kept as {Path.GetFileName(aside)}.");
        }
        _practiceLabels = save.Replay.Practice; _tutorial = null;
        Generation++; Disconnect(); _engine = engine; _preparedReview = false; MatchKey = Guid.NewGuid().ToString("N");
        _localSeat = _practiceNameSeat = save.Seat; SavedOpponentLevel = save.OpponentLevel; OpponentLevel = save.OpponentLevel;
        _autosaving = true; _savedVersion = engine.Version;
        RefreshLocal();
        return null;
    }

    private string? SetSaveAside()
    {
        try
        {
            var aside = Path.Combine(Path.GetDirectoryName(AutosavePath!)!, Path.GetFileNameWithoutExtension(AutosavePath) + ".unreadable" + ReplayFile.Extension);
            File.Move(AutosavePath!, aside, overwrite: true);
            return aside;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
