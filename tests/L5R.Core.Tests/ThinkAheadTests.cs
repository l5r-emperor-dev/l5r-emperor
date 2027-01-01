using L5R.Core;

// Issue #1847: the position a bot thinks about while the other player decides is exactly the one the match reaches when that player passes, and no other.
internal static class ThinkAheadTests
{
    public static void Run(TestRunner runner) => runner.Run("think-ahead", [
        ("Passing on a copy leads to the very position the match then reaches; any other move leads to a different one", PassesAreForeseen),
        ("\"Pass all battles\" counts as a pass: the position the other player faces has the same key", PassAllIsAPass),
    ]);

    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static void PassesAreForeseen()
    {
        int passes = 0, others = 0;
        foreach (var seed in new ulong[] { 5, 23 })
        {
            var game = MatchEngine.CreatePublishedTestMatch(seed); var random = new Random((int)seed);
            for (var step = 0; step < 120 && game.WinnerId is null; step++)
            {
                var seat = game.PriorityPlayerId;
                var options = game.QueryActions(seat).Where(a => a.Enabled && a.Command is not null && a.Type is not ("concede" or "wait")).ToArray();
                if (options.Length == 0) break;
                var before = step % 10 == 0 ? game.PositionKey() : null; var ahead = game.Clone(); var foreseen = ahead.PassUntilOther(seat) ? ahead.PositionKey() : null;
                Check(before is null || game.PositionKey() == before, $"seed {seed}, step {step}: looking ahead on a copy changed the match");
                var moves = options.Where(o => o.Type is not ("pass" or "passAllBattles" or "endDynasty") && !o.Type.StartsWith("decline", StringComparison.Ordinal)).ToArray();
                var passing = moves.Length == 0 || random.Next(3) == 0;
                if (passing && foreseen is not null)
                {
                    var match = game.Clone(); Check(match.PassUntilOther(seat) && match.PositionKey() == foreseen && match.Version == ahead.Version, $"seed {seed}, step {step}: the same passes led somewhere else");
                    passes++;
                }
                var choice = passing ? options.FirstOrDefault(o => !moves.Contains(o) && o.Type != "passAllBattles") ?? options[0] : moves[random.Next(moves.Length)];
                if (!game.Execute(choice.Command!).Accepted) break;
                if (passing || foreseen is null) continue;
                var after = game.Clone(); Check(!after.PassUntilOther(seat) || after.PositionKey() != foreseen, $"seed {seed}, step {step}: {choice.Type} was taken for a pass");
                others++;
            }
        }
        Check(passes >= 30 && others >= 30, $"too few positions looked at: {passes} passes, {others} other moves");
    }

    private static void PassAllIsAPass()
    {
        foreach (var seed in Enumerable.Range(1, 40).Select(i => (ulong)i))
        {
            var game = MatchEngine.CreatePublishedTestMatch(seed); var random = new Random((int)seed);
            for (var step = 0; step < 400 && game.WinnerId is null; step++)
            {
                var seat = game.PriorityPlayerId;
                var options = game.QueryActions(seat).Where(a => a.Enabled && a.Command is not null && a.Type is not ("concede" or "wait")).ToArray();
                if (options.Length == 0) break;
                if (options.FirstOrDefault(o => o.Type == "passAllBattles") is { } all && options.Any(o => o.Type == "pass"))
                {
                    var ahead = game.Clone(); var match = game.Clone();
                    if (ahead.PassUntilOther(seat) && match.Execute(all.Command!).Accepted && match.PriorityPlayerId == 1 - seat && match.Phase == Phase.Battle && ahead.Phase == Phase.Battle)
                    {
                        Check(match.PositionKey() == ahead.PositionKey(), $"seed {seed}, step {step}: passing all battles gave another position than passing");
                        return;
                    }
                }
                var active = options.Where(o => o.Type is not ("pass" or "passAllBattles" or "endDynasty")).ToArray();
                if (!game.Execute((active.Length > 0 && random.Next(3) > 0 ? active : options)[random.Next(active.Length > 0 ? active.Length : options.Length)].Command!).Accepted) break;
            }
        }
        throw new Exception("no battle offered \"Pass all battles\"");
    }
}
