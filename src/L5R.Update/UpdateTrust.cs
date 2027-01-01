using System.Reflection;

namespace L5R.Update;

/// <summary>Whose updates this game installs, and where it looks for them.</summary>
public static class UpdateTrust
{
    /// <summary>The public halves of Mendon's two keys: the one in use and the spare. Anyone may read them; only the private halves, which Mendon alone has, can sign. Without a key here the game never
    /// looks for an update.</summary>
    private static readonly string[] Mendon = [];

    // A trial build (issue #1858) is made with its own key and a feed on this computer, so a trial never touches a real key or GitHub. tools/package-share-build.py refuses to pack one.
    private static readonly ILookup<string, string?> Stamped = typeof(UpdateTrust).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToLookup(a => a.Key, a => a.Value);
    private static string? Trial(string name) => Stamped[name].FirstOrDefault() is { Length: > 0 } value ? value : null;

    public static bool IsTrial => Trial("L5RTrialUpdateKey") is not null;
    public static IReadOnlyCollection<string> Keys => Trial("L5RTrialUpdateKey") is { } key ? [key] : Mendon;
    public static UpdateFeed Feed(HttpClient http) => Trial("L5RTrialUpdateFeed") is { } feed && IsTrial ? new(http, feed + "releases", feed + "download/") : new(http);
}
