using System.Globalization;
using System.Reflection;

namespace L5R.Core;

/// <summary>Issue #1764: which build this is, as stamped into this assembly by the StampBuild target (L5R.Core.csproj). It identifies a build and decides nothing. What the build could not
/// find out is null and reads as unknown.</summary>
/// <param name="Commit">The full commit.</param>
/// <param name="LocalChanges">Whether the source differed from that commit; null when the build could not tell.</param>
/// <param name="Date">The day it was built, in UTC.</param>
/// <param name="CommitTime">When the commit was made, in Unix seconds: tells an update from an older version (issue #1858).</param>
public sealed record BuildInfo(string? Commit, bool? LocalChanges, DateOnly? Date, long? CommitTime = null)
{
    public static BuildInfo Current { get; } = Read(typeof(BuildInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToLookup(a => a.Key, a => a.Value));

    internal static BuildInfo Read(ILookup<string, string?> stamped)
    {
        var commit = stamped["L5RBuildCommit"].FirstOrDefault()?.Trim().ToLowerInvariant();
        if (commit is not { Length: 40 } || !commit.All(char.IsAsciiHexDigit)) commit = null;
        bool? changed = commit is null ? null : stamped["L5RBuildChanges"].FirstOrDefault() switch { "yes" => true, "no" => false, _ => null };
        return new(commit, changed, DateOnly.TryParseExact(stamped["L5RBuildDate"].FirstOrDefault(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null,
            commit is not null && long.TryParse(stamped["L5RBuildCommitTime"].FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var time) ? time : null);
    }

    /// <summary>For the game's menus.</summary>
    public string Label => (Commit is null ? "Version unknown" : "Version " + Commit[..8] + (LocalChanges == true ? " with local changes" : ""))
        + (Date is { } day ? " · built " + day.ToString("d MMMM yyyy", CultureInfo.InvariantCulture) : " · build date unknown");
}
