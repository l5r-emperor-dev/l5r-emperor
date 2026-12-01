using L5R.Client;
using L5R.Core;

// Issue #1394 (S2, S3, S5, S7): a practice match must survive a failure. A bot that throws or finds no move, and a command the engine throws on, are reported once
// (a notice for the player, a failure for the crash report) and the match carries on: after a few failed attempts at one position the opponent plays a safe move instead.
// A new match starts its opponent's decision at once rather than waiting for one still running for the old match.
internal static class MatchFailureTests
{
    public static async Task Run()
    {
        var failed = new List<string>();
        void Check(bool condition, string message) { if (!condition) failed.Add(message); }
        static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
        static GameCommand Legal(ActionOption[] actions) => actions.First(a => a.Enabled && a.Command is not null && a.Type != "concede").Command!;
        static async Task ToOpponent(MatchSession s)
        {
            for (var i = 0; i < 600 && s.Snapshot!.View.PriorityPlayerId != 1; i++) await s.Submit(Legal(s.Snapshot.Actions));
            Require(s.Snapshot!.View.PriorityPlayerId == 1, "the opponent never got priority");
        }
        static void Wait(MatchSession s) { for (var i = 0; i < 500 && s.OpponentThinking; i++) Thread.Sleep(10); Require(!s.OpponentThinking, "the opponent's decision never finished"); }
        static MatchSession Practice(List<string> notices, List<Exception> failures)
        {
            var s = new MatchSession();
            s.Notice += notices.Add; s.Failure += (_, e) => failures.Add(e);
            s.StartCustomPractice(CustomPractice.Preset("Lion"), CustomPractice.Preset("Crane")); s.AllowIdleBattlePasses();
            return s;
        }
        void Ignore(GameCommand c, string? e, long v) { }

        // S2: a slow (Hard) opponent whose decision throws, or which finds no move, does not stall the match.
        foreach (var (label, chooser) in new (string, Func<MatchView, ActionOption[], MatchEngine, GameCommand?>)[]
                 { ("throws", (_, _, _) => throw new InvalidOperationException("bot fault")), ("finds no move", (_, _, _) => null) })
        {
            var notices = new List<string>(); var failures = new List<Exception>();
            using var s = Practice(notices, failures); await ToOpponent(s);
            var before = s.Snapshot!.View.Version;
            for (var i = 0; i < 40 && s.Snapshot!.View.Version == before; i++) { s.StepPracticeOpponentAsync(chooser, Ignore); Wait(s); }
            Check(s.Snapshot!.View.Version > before, $"a Hard opponent that {label} still moves the match on");
            Check(notices.Count >= 1, $"the player is told when the Hard opponent {label}");
            if (label == "throws") Check(failures.Count == 1 && failures[0].Message == "bot fault", "the fault is reported once, with its exception");
        }

        // S3: the same for an opponent that decides on the UI thread (Easy, Moderate).
        foreach (var (label, chooser) in new (string, Func<MatchView, ActionOption[], GameCommand?>)[]
                 { ("throws", (_, _) => throw new InvalidOperationException("bot fault")), ("finds no move", (_, _) => null) })
        {
            var notices = new List<string>(); var failures = new List<Exception>();
            using var s = Practice(notices, failures); await ToOpponent(s);
            var before = s.Snapshot!.View.Version;
            for (var i = 0; i < 40 && s.Snapshot!.View.Version == before; i++)
            {
                try { s.StepPracticeOpponent(chooser, Ignore); }
                catch (InvalidOperationException) { Check(false, $"a UI-thread opponent that {label} throws out of the step"); break; }
            }
            Check(s.Snapshot!.View.Version > before, $"a UI-thread opponent that {label} still moves the match on");
            Check(notices.Count >= 1, $"the player is told when the UI-thread opponent {label}");
            if (label == "throws") Check(failures.Count == 1, "the fault is reported once");
        }

        // S5: a command the engine throws on is reported to the player and the crash report, and the match is left as it was.
        {
            var notices = new List<string>(); var failures = new List<Exception>();
            using var s = Practice(notices, failures);
            var before = s.Snapshot!.View.Version; var command = Legal(s.Snapshot.Actions);
            MatchSession.LocalExecuteFault = c => c == command ? new InvalidOperationException("engine fault") : null;
            try { await s.Submit(command); }
            catch (InvalidOperationException) { Check(false, "a command the engine throws on escapes Submit"); }
            finally { MatchSession.LocalExecuteFault = null; }
            Check(failures.Count == 1 && failures[0].Message == "engine fault", "the engine fault is reported with its exception");
            Check(notices.Count == 1 && s.Snapshot!.View.Version == before, "the player is told and the match is unchanged");
            await s.Submit(command);
            Check(s.Snapshot!.View.Version > before, "the match carries on afterwards");
        }

        // S7: a new match does not wait for the old match's decision.
        {
            using var s = Practice([], []); await ToOpponent(s);
            var gate = new ManualResetEventSlim(); var calls = 0;
            GameCommand? Slow(MatchView view, ActionOption[] actions, MatchEngine copy) { Interlocked.Increment(ref calls); gate.Wait(); return Legal(actions); }
            s.StepPracticeOpponentAsync(Slow, Ignore);
            for (var i = 0; i < 100 && Volatile.Read(ref calls) == 0; i++) Thread.Sleep(10);
            s.StartCustomPractice(CustomPractice.Preset("Lion"), CustomPractice.Preset("Crane")); s.AllowIdleBattlePasses();
            await ToOpponent(s);
            s.StepPracticeOpponentAsync(Slow, Ignore);
            for (var i = 0; i < 100 && Volatile.Read(ref calls) < 2; i++) Thread.Sleep(10);
            Check(Volatile.Read(ref calls) == 2, "the new match's opponent starts deciding at once, not after the old match's decision");
            gate.Set(); Wait(s);
        }
        if (failed.Count > 0) throw new Exception(string.Join("; ", failed));
    }
}
