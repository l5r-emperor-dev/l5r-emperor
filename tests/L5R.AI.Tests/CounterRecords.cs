using System.Collections.Concurrent;
using System.Text.Json;
using L5R.AI;
using L5R.Core;

// Issue #1770: the counter-attack estimate (TrainingOpponent.CounterAttack) against what happened in the diagnosis games (never the held-out fifth), both seats. One JSON line per turn: the estimate
// where the active seat's attack is over, from that seat's own view, and the Provinces it then lost on the opponent's next turn. Opt-in; asks no bot.
//   L5R_COUNTER_RECORDS=<file.jsonl>  dotnet run -c Release --project tests/L5R.AI.Tests -- --filter counter-records
internal static class CounterRecords
{
    public static readonly (string, Action)[] Tests =
    [
        ("counter-records: the counter-attack estimate against the recorded games (opt-in, set L5R_COUNTER_RECORDS; see CounterRecords.cs)", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_COUNTER_RECORDS") is not { Length: > 0 } output) { Console.WriteLine("  SKIP: set L5R_COUNTER_RECORDS"); return; }
            var lines = new ConcurrentBag<string>();
            Parallel.ForEach(HighlanderDecisions.GamesFrom(), new ParallelOptions { MaxDegreeOfParallelism = 4 }, name => { foreach (var line in Of(name)) lines.Add(line); });
            File.WriteAllLines(output, lines.Order(StringComparer.Ordinal));
            Console.WriteLine($"  {lines.Count} turns");
        })
    ];

    private static IEnumerable<string> Of(string name)
    {
        var game = HighlanderDecisions.Load(name, out var replay); var seen = -1;
        var open = new List<(int Turn, int Seat, TrainingOpponent.CounterEstimate E, bool Attacked)>(); var attacked = -1;
        int Standing(int seat) => game.GetView(seat).Players.Single(p => p.Id == seat).Provinces.Count(p => !p.Destroyed);
        string Line((int Turn, int Seat, TrainingOpponent.CounterEstimate E, bool Attacked) o, bool struck) =>
            JsonSerializer.Serialize(new { game = name, turn = o.Turn, seat = o.Seat, attack = o.E.Attack, home = o.E.Home, recruits = o.E.Recruits, standing = o.E.Standing, estimate = o.E.Lost, sent = o.Attacked, struck, lost = o.E.Standing - Standing(o.Seat) });
        foreach (var c in replay.Commands)
        {
            if (c.Type == "declareAttack") attacked = game.TurnNumber;
            if (game.Phase >= Phase.Dynasty && game.TurnNumber != seen)
            {
                seen = game.TurnNumber; var active = game.GetView(0).ActivePlayerId;
                // the turn before this one was the other seat's: its estimate is settled now
                foreach (var o in open.Where(o => o.Turn == seen - 1 && o.Seat != active)) yield return Line(o, attacked == seen);
                open.Clear(); open.Add((seen, active, TrainingOpponent.CounterAttack(game.GetView(active)), attacked == seen));
            }
            if (!game.Execute(c).Accepted) yield break;
        }
        // a game that ended during the opponent's next turn still settles the estimate before it
        foreach (var o in open.Where(o => o.Turn == game.TurnNumber - 1)) yield return Line(o, attacked == game.TurnNumber);
    }
}
