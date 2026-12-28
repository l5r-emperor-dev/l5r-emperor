using System.Text.Json;

namespace L5R.Server;

public sealed class RoomStore : IRoomStore
{
    private readonly string directory;

    public RoomStore(string directory)
    {
        this.directory = Path.GetFullPath(directory);
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(this.directory);
        else Directory.CreateDirectory(this.directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>Every room journal that can be read. Issue #1394 (V1): a file that cannot be read (truncated, malformed, from another schema) no longer stops the server: it is renamed
    /// to <c>.bad</c>, kept for inspection and reported to <paramref name="unreadable"/>; the other rooms load. Temporary files left by a cut-short save are swept once stale (V7).</summary>
    public async Task<PersistedRoom[]> LoadAllAsync(CancellationToken cancellationToken = default, Action<string, Exception>? unreadable = null)
    {
        SweepStaleTemporaries();
        var result = new List<PersistedRoom>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.room.json").ToArray())
        {
            try { result.Add(await ReadAsync(path, cancellationToken)); }
            catch (Exception e) when (e is JsonException or InvalidDataException or NotSupportedException)
            {
                SetAside(path);
                unreadable?.Invoke(Path.GetFileName(path), e);
            }
        }
        return result.ToArray();
    }

    private static async Task<PersistedRoom> ReadAsync(string path, CancellationToken cancellationToken)
    {
        PersistedRoom? room;
        await using (var stream = File.OpenRead(path))
            room = await JsonSerializer.DeserializeAsync<PersistedRoom>(stream, Protocol.Json, cancellationToken);
        if (room is null) throw new InvalidDataException($"Empty room journal: {Path.GetFileName(path)}");
        if (room.StorageVersion != 1 || !RoomManager.IsValidCode(room.RoomCode)
            || Path.GetFileName(path) != room.RoomCode + ".room.json")
            throw new InvalidDataException($"Unsupported or invalid room journal: {Path.GetFileName(path)}");
        return room;
    }

    public bool Shared => false;
    public async Task<PersistedRoom?> LoadAsync(string code, CancellationToken cancellationToken = default)
    {
        if (!RoomManager.IsValidCode(code)) throw new InvalidDataException("Invalid room code.");
        var path = Path.Combine(directory, code + ".room.json");
        return File.Exists(path) ? await ReadAsync(path, cancellationToken) : null;
    }
    public Task DeleteAsync(string code) { Delete(code); return Task.CompletedTask; }
    public Task SetAsideAsync(string code) { SetAside(code); return Task.CompletedTask; }

    /// <summary>Renames a room's journal to <c>.bad</c> so it is kept for inspection but never read again.</summary>
    public void SetAside(string codeOrPath)
    {
        var path = codeOrPath.EndsWith(".room.json", StringComparison.Ordinal) ? codeOrPath : Path.Combine(directory, codeOrPath + ".room.json");
        if (File.Exists(path)) File.Move(path, path + ".bad", overwrite: true);
    }

    /// <summary>Issue #1394 (V2): removes a room's journal.</summary>
    public void Delete(string code)
    {
        if (!RoomManager.IsValidCode(code)) throw new InvalidDataException("Invalid room code.");
        var path = Path.Combine(directory, code + ".room.json");
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>When the room's journal was last written: its creation, a join, or an accepted command.</summary>
    public DateTimeOffset? LastWritten(string code)
    {
        var path = Path.Combine(directory, code + ".room.json");
        return File.Exists(path) ? new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero) : null;
    }

    private void SweepStaleTemporaries()
    {
        foreach (var file in Directory.EnumerateFiles(directory, "*.room.json.*.tmp").ToArray())
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromHours(1)) { try { File.Delete(file); } catch (IOException) { } }
    }

    public async Task SaveAsync(PersistedRoom room, CancellationToken cancellationToken = default)
    {
        if (!RoomManager.IsValidCode(room.RoomCode)) throw new InvalidDataException("Invalid room code.");
        var destination = Path.Combine(directory, room.RoomCode + ".room.json");
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous | FileOptions.WriteThrough
            };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using (var stream = new FileStream(temporary, options))
            {
                await JsonSerializer.SerializeAsync(stream, room, Protocol.Json, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
