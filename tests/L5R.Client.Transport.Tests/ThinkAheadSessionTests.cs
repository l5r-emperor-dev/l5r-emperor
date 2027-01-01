using L5R.Client;
using L5R.Core;

// Issue #1847 (Mendon): the practice opponent thinks about its next move as soon as it has moved. A pass leaves that thinking alone; anything that changes the board starts it again; a finished answer
// is played the moment the player passes.
internal static class ThinkAheadSessionTests
{
    // One decision: it waits for the gate, then chooses a pass or, without one, any legal move.
    private sealed class Bot
    {
        public readonly ManualResetEventSlim Gate = new();
        public readonly List<string> Kept = [], Dropped = [], Positions = [];
        public int Started => Volatile.Read(ref _started);
        private int _started;
        public PracticeThinker Begin()
        {
            var position = "";
            return new((view, actions, copy) =>
            {
                position = copy.PositionKey(); lock (Positions) Positions.Add(position); Interlocked.Increment(ref _started); Gate.Wait();
                return Legal(actions);
            }, () => { lock (Dropped) Dropped.Add(position); }, _ => { lock (Kept) Kept.Add(position); });
        }
    }

    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static GameCommand Legal(ActionOption[] actions) => (actions.FirstOrDefault(a => a.Enabled && a.Type == "pass") ?? actions.First(a => a.Enabled && a.Command is not null && a.Type != "concede")).Command!;
    private static void Until(Func<bool> done, string message) { for (var i = 0; i < 1000 && !done(); i++) Thread.Sleep(5); Check(done(), message); }
    private static void Refused(GameCommand c, string? error, long v) => throw new Exception($"refused: {c.Type}: {error}");
    private static ActionOption? Option(MatchSession s, string type) => s.Snapshot!.Actions.FirstOrDefault(a => a.Enabled && a.Command is not null && a.Type == type);

    // Plays on, the opponent at once, to an Action Phase priority of the player's with a pass to make that hands priority over, and (when `action`) something else to do.
    private static async Task<MatchSession> AtPlayersPriority(bool action)
    {
        for (var tries = 0; tries < 30; tries++)
        {
            var s = new MatchSession(); s.StartCustomPractice(CustomPractice.Preset("Lion"), CustomPractice.Preset("Crane")); s.AllowIdleBattlePasses();
            for (var i = 0; i < 400 && s.Snapshot!.View.WinnerId is null; i++)
            {
                var view = s.Snapshot.View;
                if (view.PriorityPlayerId == 1) { s.StepPracticeOpponent((_, a) => Legal(a)); continue; }
                if (view.PendingChoice is null && view.Phase == Phase.Action && Option(s, "pass") is not null && (!action || Another(s) is not null)) return s;
                await s.Submit((s.Snapshot.Actions.FirstOrDefault(a => a.Enabled && a.Type == "purchase" && a.Command is not null) ?? s.Snapshot.Actions.First(a => a.Enabled && a.Command is not null && a.Type != "concede")).Command!);
            }
            s.Dispose();
        }
        throw new Exception("no position to test from");
    }
    private static ActionOption? Another(MatchSession s) => s.Snapshot!.Actions.FirstOrDefault(a => a.Enabled && a.Command is not null && a.Type is not ("pass" or "concede" or "wait"));

    public static async Task Run()
    {
        // A finished answer is played on the first step after the pass, and only one decision was made.
        using (var s = await AtPlayersPriority(action: false))
        {
            var bot = new Bot(); bot.Gate.Set();
            s.ThinkAhead(bot.Begin); Until(() => bot.Started == 1, "the opponent does not think while the player decides");
            Check(!s.OpponentThinking && !s.StepPracticeOpponentAsync(bot.Begin, Refused), "the opponent moved, or is shown as thinking, while the player decides");
            await s.Submit(Option(s, "pass")!.Command!); Check(s.Snapshot!.View.PriorityPlayerId == 1, "the pass did not hand over priority");
            var before = s.Snapshot.View.Version;
            s.ThinkAhead(bot.Begin); Until(() => !s.OpponentThinking, "the finished answer was not taken over");
            Check(s.StepPracticeOpponentAsync(bot.Begin, Refused) && s.Snapshot.View.Version > before, "the finished answer was not played when the player passed");
            Check(bot.Kept.Count == 1 && bot.Kept[0] == bot.Positions[0], "the answer played is not the one made for this position");
        }

        // A pass does not interrupt thinking still under way: the same decision goes on to its end and is played.
        using (var s = await AtPlayersPriority(action: false))
        {
            var bot = new Bot();
            s.ThinkAhead(bot.Begin); Until(() => bot.Started == 1, "the opponent does not think while the player decides");
            await s.Submit(Option(s, "pass")!.Command!); s.ThinkAhead(bot.Begin); Thread.Sleep(150);
            Check(s.OpponentThinking && bot.Started == 1 && bot.Dropped.Count == 0, "the pass interrupted or restarted the thinking");
            Check(!s.StepPracticeOpponentAsync(bot.Begin, Refused), "a move was played before the thinking ended");
            bot.Gate.Set(); Until(() => !s.OpponentThinking, "the thinking never ended");
            Check(s.StepPracticeOpponentAsync(bot.Begin, Refused) && bot.Kept.Count == 1, "the answer was not played");
        }

        // An action changes the board: the old thinking is stopped, its answer is never played, and the opponent thinks about the new position.
        using (var s = await AtPlayersPriority(action: true))
        {
            var bot = new Bot();
            s.ThinkAhead(bot.Begin); Until(() => bot.Started == 1, "the opponent does not think while the player decides");
            var was = s.Snapshot!.View.Version;
            await s.Submit(Another(s)!.Command!); Check(s.Snapshot!.View.Version > was, "the player's action was refused");
            s.ThinkAhead(bot.Begin); Until(() => { lock (bot.Dropped) return bot.Dropped.Count >= 1; }, "the old thinking was not stopped");
            bot.Gate.Set();
            for (var i = 0; i < 400 && bot.Kept.Count == 0; i++) { if (s.Snapshot.View.PriorityPlayerId == 0) await s.Submit(Legal(s.Snapshot.Actions)); else s.StepPracticeOpponentAsync(bot.Begin, Refused); Thread.Sleep(5); }
            Check(bot.Kept.Count == 1 && bot.Positions.Distinct().Count() >= 2 && !bot.Dropped.Contains(bot.Kept[0]), "the opponent played an answer made for the old board");
        }

        // Leaving the match stops the thinking.
        using (var s = await AtPlayersPriority(action: false))
        {
            var bot = new Bot();
            s.ThinkAhead(bot.Begin); Until(() => bot.Started == 1, "the opponent does not think while the player decides");
            s.StartCustomPractice(CustomPractice.Preset("Lion"), CustomPractice.Preset("Crane"));
            Check(bot.Dropped.Count == 1, "a new match leaves the old match's thinking running"); bot.Gate.Set();
        }

        // A decision that fails while the player decides is made again on the opponent's turn.
        using (var s = await AtPlayersPriority(action: false))
        {
            var calls = 0;
            PracticeThinker Begin() => new((_, actions, _) => Interlocked.Increment(ref calls) == 1 ? throw new InvalidOperationException("bot fault") : Legal(actions), () => { }, _ => { });
            s.ThinkAhead(Begin); Until(() => Volatile.Read(ref calls) == 1, "the opponent does not think while the player decides");
            await s.Submit(Option(s, "pass")!.Command!); s.ThinkAhead(Begin); Until(() => !s.OpponentThinking, "the second decision never ended");
            Check(s.StepPracticeOpponentAsync(Begin, Refused) && calls == 2, "the opponent did not decide again after a failed decision");
        }
    }
}
