using L5R.Core;

/// <summary>Issue #1764: which build this is, and the rule for two versions.</summary>
internal static class BuildInfoTests
{
    public static void Run(TestRunner runner) => runner.Run("build-info",
    [
        ("A build names its commit, its local changes and its day; whatever is missing or malformed reads as unknown", Labels),
        ("Two versions fit when the game is between the server's oldest and its own, with the same content", Fits),
    ]);

    private static void Labels()
    {
        const string commit = "0123456789abcdef0123456789abcdef01234567";
        static string Label(params (string, string?)[] stamped) => BuildInfo.Read(stamped.ToLookup(s => s.Item1, s => s.Item2)).Label;
        (string, string?) day = ("L5RBuildDate", "2026-12-30");
        Batch336Support.Eq(Label(("L5RBuildCommit", commit), ("L5RBuildChanges", "no"), day), "Version 01234567 · built 30 December 2026");
        Batch336Support.Eq(Label(("L5RBuildCommit", commit), ("L5RBuildChanges", "yes"), day), "Version 01234567 with local changes · built 30 December 2026");
        Batch336Support.Eq(Label(), "Version unknown · build date unknown");
        Batch336Support.Eq(Label(("L5RBuildCommit", "fatal: not a git repository"), ("L5RBuildChanges", "no"), ("L5RBuildDate", "soon")), "Version unknown · build date unknown");
        Batch336Support.Check(BuildInfo.Read(new[] { ("L5RBuildCommit", (string?)commit) }.ToLookup(s => s.Item1, s => s.Item2)).LocalChanges is null, "changes that were not looked for are unknown");
        static long? Time(params (string, string?)[] stamped) => BuildInfo.Read(stamped.ToLookup(s => s.Item1, s => s.Item2)).CommitTime;
        Batch336Support.Check(Time(("L5RBuildCommit", commit), ("L5RBuildCommitTime", "1798846551")) == 1798846551 && Time(("L5RBuildCommitTime", "1798846551")) is null && Time(("L5RBuildCommit", commit), ("L5RBuildCommitTime", "soon")) is null, "the commit's time is known only with the commit (issue #1858)");
    }

    private static void Fits()
    {
        static void Is(VersionFit expected, int game, string content, int server, string? serverContent, int? oldest) => Batch336Support.Eq(OnlineVersion.Judge(game, content, server, serverContent, oldest), expected, $"game {game} {content}, server {server} {serverContent} from {oldest}");
        Is(VersionFit.Same, 6, "a", 6, "a", 5); Is(VersionFit.OlderButAccepted, 5, "a", 6, "a", 5); Is(VersionFit.GameTooOld, 4, "a", 6, "a", 5); Is(VersionFit.ServerTooOld, 7, "a", 6, "a", 5);
        Is(VersionFit.GameTooOld, 5, "a", 6, "a", null); Is(VersionFit.Same, 6, "a", 6, null, null); Is(VersionFit.Different, 6, "a", 6, "b", 6); Is(VersionFit.GameTooOld, 5, "a", 6, "b", 5);
        foreach (var fit in new[] { VersionFit.GameTooOld, VersionFit.ServerTooOld, VersionFit.Different }) Batch336Support.Eq(OnlineVersion.FromCode(OnlineVersion.Code(fit)), fit, "each refusal has its own code");
    }
}
