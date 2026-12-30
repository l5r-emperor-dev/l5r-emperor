using L5R.AI;

// Issue #1770: how many Provinces an army takes on its next attack (TrainingOpponent.ProvincesLost). An attack must beat Strength plus the defenders, so meeting it exactly holds.
internal static class CounterTests
{
    private static void Expect(int wanted, int[] attackers, int[] defenders, int[] strengths)
    {
        var got = TrainingOpponent.ProvincesLost(attackers, defenders, strengths);
        if (got != wanted) throw new Exception($"wanted {wanted}, got {got}: [{string.Join(",", attackers)}] at [{string.Join(",", strengths)}] against [{string.Join(",", defenders)}]");
    }

    public static readonly (string, Action)[] Tests =
    [
        ("Counter-attack (issue #1770): the army splits over the Provinces nobody defends, a defender kept home saves one, and an attack that only equals Strength fails", () =>
        {
            Expect(2, [6, 6], [], [5, 5, 5, 5]); Expect(1, [6, 6], [3], [5, 5, 5, 5]); Expect(0, [5], [], [5]); Expect(0, [], [], [5]);
        }),
        ("Counter-attack (issue #1770): one unit takes one Province at most, and a defence too small to hold anywhere saves nothing", () =>
        {
            Expect(1, [30], [], [4, 4, 4]); Expect(1, [30], [5, 5], [4, 4, 4]); Expect(0, [9], [2, 3], [4, 8]);
        }),
    ];
}
