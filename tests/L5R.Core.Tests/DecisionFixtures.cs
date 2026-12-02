using System.Text.Json;
using L5R.Core;

// Issue #1438: the native decision audit (tools/check-decision-audit-ui.sh) answers every decision the replay corpus reaches on screen; most decision types are rarer than that. With
// L5R_DECISION_FIXTURES=<folder>, this run saves the first position of each distinct decision any test reaches (its type and the kinds of answer the engine offers), with the seat that
// decides it, for the audit to load. Nothing is installed in an ordinary run.
internal static class DecisionFixtures
{
    private static readonly HashSet<string> Seen = new(StringComparer.Ordinal);
    private static readonly object Gate = new();

    public static void Install()
    {
        var folder = Environment.GetEnvironmentVariable("L5R_DECISION_FIXTURES");
        if (string.IsNullOrWhiteSpace(folder)) return;
        Directory.CreateDirectory(folder);
        MatchEngine.AfterCommandForTests = engine =>
        {
            var state = engine.State;
            if (state.PendingChoice is not { } pending || state.WinnerId is not null) return;
            foreach (var seat in new[] { pending.PlayerId, state.PriorityPlayerId }.Distinct())
            {
                var answers = engine.QueryActions(seat).Where(a => a.Enabled && a.Command is not null && a.Type is not ("concede" or "wait")).Select(a => a.Type).Distinct().OrderBy(t => t, StringComparer.Ordinal).ToArray();
                if (answers.Length == 0) continue;
                var key = pending.Type + " <- " + string.Join(",", answers);
                lock (Gate)
                {
                    if (!Seen.Add(key)) return;
                    var name = $"{Seen.Count:D3}-{pending.Type}.json";
                    File.WriteAllText(Path.Combine(folder, name), JsonSerializer.Serialize(new { decider = seat, key, state }));
                }
                return;
            }
        };
    }
}
