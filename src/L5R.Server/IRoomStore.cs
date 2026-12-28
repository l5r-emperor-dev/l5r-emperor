namespace L5R.Server;

/// <summary>Where matches are kept (issue #1731): files on this computer (<see cref="RoomStore"/>) or Azure Table Storage (<see cref="TableRoomStore"/>).
/// <para>A save that throws <see cref="IOException"/> may or may not have reached storage. The caller must read the match again (<see cref="LoadAsync"/>) before it changes it.</para></summary>
public interface IRoomStore
{
    /// <summary>Other copies of the server may use the same storage, so a match missing from memory can still exist there.</summary>
    bool Shared { get; }
    Task<PersistedRoom[]> LoadAllAsync(CancellationToken cancellationToken = default, Action<string, Exception>? unreadable = null);
    /// <summary>One match as it is saved now, or null when there is none.</summary>
    Task<PersistedRoom?> LoadAsync(string code, CancellationToken cancellationToken = default);
    /// <summary>Returns only once the match is safely stored. Throws <see cref="RoomLostException"/> when another copy of the server has taken the match over.</summary>
    Task SaveAsync(PersistedRoom room, CancellationToken cancellationToken = default);
    Task DeleteAsync(string code);
    /// <summary>Keeps a match for inspection, never to be loaded again.</summary>
    Task SetAsideAsync(string code);
    /// <summary>When the match was last changed: its creation, a join, or an accepted command.</summary>
    DateTimeOffset? LastWritten(string code);
}

/// <summary>Another copy of the server now runs this match; this one must let go of it.</summary>
public sealed class RoomLostException(string code) : Exception($"Room {code} is now run by another copy of the server.");
