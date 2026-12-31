namespace L5R.Server;

/// <summary>Issue #1723: what the server allows itself, because the hosting budget only warns and never stops spending. At a limit it refuses new matches; matches in progress finish.
/// <para>The defaults keep storage and traffic under the free or near-free amounts for a month of full days: 600,000 saves a day is about $0.66 a month, and 3 GB a day stays inside the
/// first 100 GB a month, which are free. The day's counts start again when the server restarts.</para></summary>
public sealed class ServerLimits(IConfiguration configuration, ILogger<ServerLimits> logger, TimeProvider? clock = null)
{
    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly Lock gate = new();
    private DateOnly day;
    private long saves, sentBytes;

    /// <summary>Matches with a player connected, or created in the last few minutes.</summary>
    public int MatchesInPlay { get; } = configuration.GetValue("L5R:MaxMatchesInPlay", 100);
    public int MatchesKept { get; } = configuration.GetValue("L5R:MaxMatchesKept", 2000);
    public long SavesPerDay { get; } = configuration.GetValue("L5R:MaxSavesPerDay", 600_000L);
    public long BytesPerDay { get; } = configuration.GetValue("L5R:MaxBytesPerDay", 3_000_000_000L);
    /// <summary>Messages one connection may send in ten seconds. A player acting as fast as the table allows sends far fewer.</summary>
    public int MessagesPerTenSeconds { get; } = configuration.GetValue("L5R:MaxMessagesPerTenSeconds", 100);
    /// <summary>Connections one address may open in a minute.</summary>
    public int ConnectionsPerMinute { get; } = configuration.GetValue("L5R:MaxConnectionsPerMinute", 60);

    public void CountSave() { lock (gate) { Today(); saves++; } }
    public void CountSent(int bytes) { lock (gate) { Today(); sentBytes += bytes; } }

    public void CheckNewMatch(int inPlay, int kept)
    {
        lock (gate)
        {
            Today();
            if (saves >= SavesPerDay || sentBytes >= BytesPerDay) throw new RoomException("daily_limit", "The server has reached its limit for today. New matches open again tomorrow; matches in progress can finish.", 503);
        }
        if (inPlay >= MatchesInPlay || kept >= MatchesKept) throw new RoomException("server_full", "The server is full. Try again when a match has finished.", 503);
    }

    private void Today()
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (today == day) return;
        if (day != default) logger.LogInformation("On {Day} the server saved {Saves} times and sent {Megabytes} MB to players", day, saves, sentBytes / 1_000_000);
        (day, saves, sentBytes) = (today, 0, 0);
    }
}

/// <summary>Counts one connection's messages in ten-second windows.</summary>
internal sealed class MessageRate(int limit)
{
    private long window;
    private int count;
    public bool Exceeded()
    {
        var now = Environment.TickCount64 / 10_000;
        if (now != window) (window, count) = (now, 0);
        return ++count > limit;
    }
}
