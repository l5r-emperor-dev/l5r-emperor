using L5R.Client;
using L5R.Core;

// Issue #1394 (S1): a practice match is saved as it is played, so a crash, a freeze or quitting the game no longer loses it. The save is the match's replay (seed, decks, commands) with its
// final digest; resuming replays it and must reach exactly the same position. A finished match removes its save; a save this build cannot continue is set aside, never deleted.
internal static class PracticeAutosaveTests
{
    public static async Task Run()
    {
        var failed = new List<string>();
        void Check(bool condition, string message) { if (!condition) failed.Add(message); }
        static GameCommand Legal(ActionOption[] actions) => actions.First(a => a.Enabled && a.Command is not null && a.Type != "concede").Command!;
        var folder = Path.Combine(Path.GetTempPath(), "l5r-autosave-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "practice-autosave.json");
        try
        {
            // Play part of a match with both seats driven through the session, then lose the session without any clean shutdown.
            string digest; long version; int seat;
            {
                var s = new MatchSession { AutosavePath = path, OpponentLevel = "Hard" };
                s.StartCustomPractice(CustomPractice.Preset("Lion"), CustomPractice.Preset("Crane"), new("My Lion", "Their Crane", "Hard")); s.AllowIdleBattlePasses();
                for (var i = 0; i < 60; i++) { s.FollowPracticePriority(); await s.Submit(Legal(s.Snapshot!.Actions)); }
                s.FlushAutosave();
                digest = s.Digest()!; version = s.Snapshot!.View.Version; seat = s.Snapshot.View.ViewerId;
                // no Dispose: a crash does not dispose
            }
            Check(File.Exists(path), "the match was saved while it was played");
            Check(!Directory.GetFiles(folder, "*.tmp").Any(), "the save leaves no temporary file behind");

            using (var resumed = new MatchSession { AutosavePath = path })
            {
                Check(resumed.HasSavedPractice, "a new session sees the saved match");
                Check(resumed.ResumeSavedPractice() is null, "the saved match resumes");
                Check(resumed.Digest() == digest && resumed.Snapshot!.View.Version == version && resumed.Snapshot.View.ViewerId == seat, "it resumes at exactly the same position, from the same seat");
                Check(resumed.SavedOpponentLevel == "Hard", "the opponent's level comes back with it");
                // It keeps saving after a resume, and a finished match removes its save.
                await resumed.Submit(new GameCommand("concede", resumed.Snapshot!.View.ViewerId, resumed.Snapshot.View.Version));
                resumed.FlushAutosave();
                Check(!File.Exists(path), "a finished match removes its save");
            }

            // A save this build cannot continue (here: a command the rules refuse) is set aside with a plain reason, and the player can start afresh.
            {
                var s = new MatchSession { AutosavePath = path };
                s.StartCustomPractice(CustomPractice.Preset("Lion"), CustomPractice.Preset("Crane")); s.AllowIdleBattlePasses();
                for (var i = 0; i < 10; i++) { s.FollowPracticePriority(); await s.Submit(Legal(s.Snapshot!.Actions)); }
                s.FlushAutosave();
            }
            var saved = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
            saved["replay"]!["finalDigest"] = "not the position this match reaches";
            File.WriteAllText(path, saved.ToJsonString());
            using (var s = new MatchSession { AutosavePath = path })
            {
                var problem = s.ResumeSavedPractice();
                Check(problem is not null && s.Snapshot is null, "a save that does not replay to the same position is not resumed");
                Check(!File.Exists(path) && Directory.GetFiles(folder, "practice-autosave.unreadable*.json").Length == 1, "it is set aside, not deleted");
                Check(!s.HasSavedPractice, "and no longer offered");
            }

            // Matches that are not ordinary practice are never saved.
            using (var s = new MatchSession { AutosavePath = path })
            {
                s.StartTutorial(); s.FlushAutosave();
                Check(!File.Exists(path), "a tutorial is not saved as a practice");
            }
        }
        finally { Directory.Delete(folder, true); }
        if (failed.Count > 0) throw new Exception(string.Join("; ", failed));
    }
}
