using L5R.Core;

// Issue #1388 (Mendon): "choose a player who gains Honor" pre-selects the acting player; "choose a player who loses Honor" pre-selects the opponent; "gains or loses" has no default.
// The options themselves are checked where each window is built (Words Have Strength, Bayushi Rentatsu, the training choose-a-player Reactions); this pins which abilities lean which way.
internal static class PlayerChoiceDefaultsTests
{
    public static void Run(TestRunner runner) => runner.Run("player-choice-defaults", [
        ("Every 'choose a player' Honor ability leans the way its text says: gains to you, loses to the opponent, gains-or-loses to neither", Classification),
    ]);

    private static void Classification()
    {
        var gains = new[] { "horume-gain", "armor-heavens-gain", "demiyah-gain", "training-choose-player-gain" };
        var loses = new[] { "horume-lose", "armor-heavens-lose", "mugoshi-slander", "celestial-sword-scorpion-lose", "words-strength-action", "words-strength-resolution", "rokuta-action-create",
            "rokuta-battle-create", "shameful-rebuke-move", "rentatsu-hold", "crippled-sensei-focus", "demiyah-lose", "destructive-priorities-reaction", "training-choose-player-lose" };
        var either = new[] { "yoshitada-bow", "fear-me-move", "tsunefusa-bow", "captured-convict-move", "temple-purity-weaken", "remember-ancestors-choose", "shadow-court-bow", "discovering-conspiracy-expose" };
        var wrong = gains.Where(id => MatchEngine.PlayerHonorDirection(id) != 1).Select(id => $"{id} should be a gain")
            .Concat(loses.Where(id => MatchEngine.PlayerHonorDirection(id) != -1).Select(id => $"{id} should be a loss"))
            .Concat(either.Where(id => MatchEngine.PlayerHonorDirection(id) != 0).Select(id => $"{id} is gains-or-loses")).ToArray();
        Batch336Support.Check(wrong.Length == 0, string.Join("; ", wrong));
        // No other ability leans either way unnoticed: the classified set is exactly the lists above.
        var leaning = AbilityCatalog.All.Keys.Where(id => MatchEngine.PlayerHonorDirection(id) != 0).ToHashSet();
        var listed = gains.Concat(loses).ToHashSet();
        Batch336Support.Check(leaning.SetEquals(listed), "unlisted: " + string.Join(", ", leaning.Except(listed)) + "; not leaning: " + string.Join(", ", listed.Except(leaning)));
    }
}
