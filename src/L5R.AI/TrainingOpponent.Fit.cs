using L5R.Core;

namespace L5R.AI;

// Issue #1577: entry points for the instruments that use Mendon's recorded games (tests/L5R.AI.Tests/HighlanderFit.cs): the weight fit asks for the moves the bot compares at
// a position and for the end of each one's playout, the same playout a battle search runs. Nothing in play calls these.
public static partial class TrainingOpponent
{
    /// <summary>The moves the bot compares at this position: every offered action prepared as it would play it, distinct, in its own order (its first choice first, before any search).</summary>
    public static GameCommand[] Moves(MatchView view, ActionOption[] actions, BotContext memory)
    {
        var x = NewCtx(view, actions, memory);
        return actions.Where(a => a.Enabled && a.Type is not ("concede" or "wait"))
            .Select(a => (Action: a, Command: Prepare(x, a))).Where(p => p.Command is not null)
            .Select(p => (p.Command!, Score: Score(x, p.Action, p.Command!))).OrderByDescending(p => p.Score)
            .Select(p => p.Item1).DistinctBy(c => System.Text.Json.JsonSerializer.Serialize(c with { SourceIds = null, ExpectedVersion = 0 })).ToArray();
    }

    /// <summary>The deciding seat's view at the end of this turn's attack after <paramref name="command"/> is played on <paramref name="game"/> (a copy of the match, usually redealt),
    /// with the Contender under <paramref name="memory"/>'s rules playing both seats, exactly as a battle search's playout. Null when the command is refused.</summary>
    public static MatchView? PlayOutAttack(MatchView view, MatchEngine game, GameCommand command, BotContext memory) =>
        PlayOn(NewCtx(view, [], memory), game, new Option(null!, command, Label(command)), throughNextAttack: false, DateTime.MaxValue);
}
