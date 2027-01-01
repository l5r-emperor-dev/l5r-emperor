using L5R.Core;

namespace L5R.Client;

/// <summary>One decision of a practice opponent that thinks in the background. Choose makes it (it gets a copy of the match, that copy's view and its actions, and runs on another thread); Abandon
/// stops it when it is no longer wanted; Keep is called on the table's thread when its move is played or refused, and is told whether the match's version is another than the one it was made at.</summary>
public sealed record PracticeThinker(Func<MatchView, ActionOption[], MatchEngine, GameCommand?> Choose, Action Abandon, Action<bool> Keep);

// Issue #1214: a practice opponent that thinks for seconds (Hard plays its battles out ahead) decides on a private copy of the match in the background, so the table stays responsive.
// Issue #1847 (Mendon): it does not wait for its turn. As soon as it has moved it thinks about its next move, for the position that follows if the player passes. Whenever the match moves on, the
// position is looked at again: the same one (the player passed) leaves the thinking running, or its finished answer ready to play; another one stops it and the opponent thinks again. An answer is
// played only in the very position it was made for, so nothing the opponent saw in a position that was never reached can count.
public sealed partial class MatchSession
{
    private sealed record Decision(GameCommand? Command, PracticeThinker By, long Version);

    private sealed class Thought(MatchEngine engine, int seat, PracticeThinker thinker)
    {
        private readonly TaskCompletionSource<string?> _position = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object _gate = new();
        private Thought? _continued;
        private bool _abandoned;
        public MatchEngine Engine { get; } = engine;
        public long Version { get; } = engine.Version;
        public int Seat { get; } = seat;
        public Task<Decision?> Answer { get; private set; } = Task.FromResult<Decision?>(null);

        public void Start(Thought? earlier)
        {
            var copy = Engine.Clone(); // only the copy is taken on the table's thread (issue #1394, C10)
            Answer = Task.Run(() => Think(copy, earlier, Seat));
            Answer.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously); // an abandoned decision's fault is not a crash
        }

        private async Task<Decision?> Think(MatchEngine copy, Thought? earlier, int seat)
        {
            string? position = null;
            try { if (copy.PriorityPlayerId == seat || copy.PassUntilOther(1 - seat)) position = copy.PositionKey(); }
            finally
            {
                _position.SetResult(position);
                if (position is null) earlier?.Abandon();
            }
            if (position is null) return null; // the player has a decision that is not a pass: there is nothing to think about until it is made
            if (earlier is not null)
            {
                if (await earlier._position.Task != position) earlier.Abandon();
                else if (await Continue(earlier) is { Command: not null } ready) return ready;
            }
            lock (_gate) if (_abandoned) return null;
            return new(thinker.Choose(copy.GetView(seat), copy.QueryActions(seat), copy), thinker, copy.Version);
        }

        private async Task<Decision?> Continue(Thought earlier)
        {
            bool abandoned;
            lock (_gate) { _continued = earlier; abandoned = _abandoned; }
            if (abandoned) earlier.Abandon();
            try { return await earlier.Answer; }
            catch (Exception e) when (e is not OutOfMemoryException) { return null; } // it failed while the player was deciding: the opponent decides again now
            finally { lock (_gate) _continued = null; }
        }

        public void Abandon()
        {
            Thought? continued;
            lock (_gate) { _abandoned = true; continued = _continued; }
            thinker.Abandon(); continued?.Abandon();
        }
    }

    private Thought? _thought;
    private long _refusedVersion = -1;
    private int _refusals;

    private void DropThought() { _thought?.Abandon(); _thought = null; }

    /// <summary>True while a background decision of the practice opponent is running for the current match and the opponent holds priority.</summary>
    public bool OpponentThinking => _thought is { Answer.IsCompleted: false } && _engine?.PriorityPlayerId != _localSeat;

    /// <summary>Keeps the practice opponent thinking, whoever holds priority. Call it every frame: it does nothing until the match has moved on since the last call.</summary>
    public void ThinkAhead(Func<PracticeThinker> begin)
    {
        if (_engine is null || _tutorial is { FreePlay: false } || Online || _engine.WinnerId is not null) { DropThought(); return; }
        var opponent = 1 - _localSeat; // it changes hands when one person plays both seats
        if (_thought is { } current && ReferenceEquals(current.Engine, _engine) && current.Version == _engine.Version && current.Seat == opponent) return;
        if (_engine.Version == _stuckVersion || _refusals >= 12 && _engine.Version == _refusedVersion) return;
        var earlier = _thought is { } last && ReferenceEquals(last.Engine, _engine) && last.Seat == opponent ? last : null;
        if (earlier is null) DropThought();
        _thought = new(_engine, opponent, begin());
        _thought.Start(earlier);
    }

    /// <summary>One move of a slow practice opponent. Call it every frame: it plays the opponent's move once the decision for the present position is ready. Refusals go to <paramref name="refused"/>
    /// and the opponent chooses again, up to a dozen times at one position, as in <see cref="StepPracticeOpponent"/>; a decision that throws or finds no move is retried a few times (issue #1394).
    /// After either limit the opponent plays its simplest legal move. A decision still running for an earlier match is stopped; the new match does not wait for it. Returns true when a move was played.</summary>
    public bool StepPracticeOpponentAsync(Func<PracticeThinker> begin, Action<GameCommand, string?, long> refused)
    {
        ThinkAhead(begin);
        if (_engine is null || _tutorial is { FreePlay: false } || Online || _engine.WinnerId is not null || _engine.PriorityPlayerId == _localSeat || _engine.Version == _stuckVersion) return false;
        var opponent = 1 - _localSeat;
        if (_engine.Version != _refusedVersion) { _refusedVersion = -1; _refusals = 0; }
        if (_refusals >= 12) { DropThought(); return PlayFallback(opponent, "could not find a move the rules accepted"); }
        if (_thought is not { Answer.IsCompleted: true } thought) return false;
        _thought = null;
        if (thought.Answer.IsFaulted) return Stalled(opponent, thought.Answer.Exception!.GetBaseException());
        if (thought.Answer.IsCanceled || thought.Answer.Result is not { Command: { } chosen } decision) return Stalled(opponent, null);
        var version = _engine.Version; var command = chosen with { ExpectedVersion = version };
        CommandResult result;
        try { result = ExecuteLocal(command); }
        catch (Exception e) when (e is not OutOfMemoryException) { return Stalled(opponent, e); }
        decision.By.Keep(decision.Version != version);
        if (result.Accepted) { _refusals = 0; RefreshLocal(); return true; }
        _refusedVersion = version; _refusals++;
        refused(command, result.Error, version);
        return false;
    }

    /// <summary>The same for an opponent that keeps no memory of its own.</summary>
    public bool StepPracticeOpponentAsync(Func<MatchView, ActionOption[], MatchEngine, GameCommand?> choose, Action<GameCommand, string?, long> refused) =>
        StepPracticeOpponentAsync(() => new(choose, () => { }, _ => { }), refused);
}
