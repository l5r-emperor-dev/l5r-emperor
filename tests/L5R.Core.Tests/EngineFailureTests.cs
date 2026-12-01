using L5R.Core;

// Issue #1394 (E2): a command is all or nothing. Work the engine does after a command is accepted (the after-accepted sweeps, "pass all battles") used to run on the committed
// state with no rollback: a failure there left the command recorded and the state half-updated, and a server retrying the same command met the same failure for ever.
internal static class EngineFailureTests
{
    public static void Run(TestRunner runner) => runner.Run("engine-failure", [
        ("A failure after a command was accepted rolls the whole command back: same version, same digest, nothing recorded; the same command is accepted afterwards", FailureAfterAcceptRollsBack),
        ("The created-card cache finds a spec it has seen however it is built, so an ability that sets the count on a fresh copy does not grow it at every use (E5)", CreatedCardCacheByValue),
        ("A cloned engine is the same engine: the three longest committed games, replayed with a fresh Clone() after every command (as the server does), end where one long-lived engine does (E7)", CloneEveryCommandMatches),
        ("Every exported replay carries its final digest, so a replay that reaches another position on this build is refused, and any failure to replay is one documented ArgumentException (E3)", ReplaysAreChecked),
    ]);

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    private static void FailureAfterAcceptRollsBack()
    {
        var engine = MatchEngine.CreateStarterMatch(11);
        var player = engine.PriorityPlayerId;
        var command = engine.QueryActions(player).First(a => a.Enabled && a.Command is not null && a.Type != "concede").Command!;
        var (version, digest, recorded) = (engine.Version, engine.Digest(), engine.ExportReplay().Commands.Length);
        MatchEngine.AfterAcceptedFaultForTests = _ => throw new InvalidOperationException("after-accepted fault");
        var threw = false;
        try { engine.Execute(command); }
        catch (InvalidOperationException e) when (e.Message == "after-accepted fault") { threw = true; }
        finally { MatchEngine.AfterAcceptedFaultForTests = null; }
        var failures = new List<string>();
        if (!threw) failures.Add("the failure was not reported to the caller");
        if (engine.Version != version) failures.Add($"the version moved from {version} to {engine.Version}");
        if (engine.Digest() != digest) failures.Add("the state changed");
        if (engine.ExportReplay().Commands.Length != recorded) failures.Add("the failed command was recorded in the match");
        Check(failures.Count == 0, "E2: " + string.Join("; ", failures));
        Check(engine.Execute(command).Accepted, "the same command is accepted once the failure is gone");
    }

    private static void ReplaysAreChecked()
    {
        var engine = MatchEngine.CreateStarterMatch(12);
        for (var i = 0; i < 30; i++) engine.Execute(engine.QueryActions(engine.PriorityPlayerId).First(a => a.Enabled && a.Command is not null && a.Type != "concede").Command!);
        var record = engine.ExportReplay();
        var failures = new List<string>();
        if (record.FinalDigest != engine.Digest()) failures.Add("ExportReplay carries no final digest, so a saved room that replays to a different position on a newer build resumes without any error");
        // A failure inside replaying (here a fault after a command is accepted) must surface as the one documented failure type, which callers such as the server catch.
        MatchEngine.AfterAcceptedFaultForTests = _ => throw new InvalidOperationException("engine fault while replaying");
        try { MatchEngine.Replay(record); failures.Add("a replay that fails part-way was accepted"); }
        catch (ArgumentException) { }
        catch (Exception e) { failures.Add($"a failure while replaying escaped as {e.GetType().Name}, not ArgumentException"); }
        finally { MatchEngine.AfterAcceptedFaultForTests = null; }
        Check(failures.Count == 0, "E3: " + string.Join("; ", failures));
        Check(MatchEngine.Replay(record).Digest() == engine.Digest(), "an untouched replay still loads to the same position");
    }

    private static void CreatedCardCacheByValue()
    {
        var spec = CreatedProxies677Abilities.Conscripts;
        CreatedCards.Resolve(spec);
        var before = CreatedCards.CachedSpecs;
        for (var count = 1; count <= 5; count++) CreatedCards.Resolve(spec with { Count = count }); // what CreatedProxies677, RequestedCreatedCards and WlStratGates do at each use
        Check(CreatedCards.CachedSpecs == before, $"E5: five uses with a fresh copy of one spec added {CreatedCards.CachedSpecs - before} cache entries (each one also paid a scan of the whole catalogue)");
    }

    private static void CloneEveryCommandMatches()
    {
        var json = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var games = Directory.GetFiles(Path.Combine(Batch336Support.RepoRoot(), "replays", "games"), "*.json")
            .Select(f => (File: f, Replay: System.Text.Json.JsonSerializer.Deserialize<ReplayRecord>(File.ReadAllText(f), json)!))
            .Where(g => g.Replay.ContentVersion == MatchEngine.ContentVersion)
            .OrderByDescending(g => g.Replay.Commands.Length).Take(3).ToArray();
        Check(games.Length > 0, "no committed games to replay");
        foreach (var (file, replay) in games)
        {
            MatchEngine longLived, cloned;
            try { longLived = MatchEngine.Setup(replay); cloned = MatchEngine.Setup(replay); }
            catch (ArgumentException) { continue; } // a game the corpus has retired
            var step = 0;
            foreach (var command in replay.Commands)
            {
                var a = longLived.Execute(command); cloned = cloned.Clone(); var b = cloned.Execute(command);
                Check(a.Accepted == b.Accepted, $"E7: {Path.GetFileName(file)} command {step}: accepted {a.Accepted} by one engine and {b.Accepted} by the cloned one");
                if (!a.Accepted) break;
                Check(longLived.Digest() == cloned.Digest(), $"E7: {Path.GetFileName(file)} diverges at command {step} ({command.Type}) when the engine is cloned between commands");
                step++;
            }
        }
    }
}
