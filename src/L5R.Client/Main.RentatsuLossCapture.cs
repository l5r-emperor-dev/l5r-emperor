using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1390: Bayushi Rentatsu still bowed as his player's turn begins ("choose a player; he loses 2 Honor"). The sidebar shows Rentatsu, lists "Your opponent loses 2 Honor"
// first, already selected (Core's default for a loss, issue #1388), and Rentatsu is marked on the table; confirming costs the opponent 2 Honor.
public partial class Main
{
    private async Task CaptureRentatsuLoss()
    {
        await PrepareDecisionReview("rentatsu-loss");
        var rentatsu = Self.Home.Single(c => c.Definition?.Name == "Bayushi Rentatsu");
        DecisionRequire(View.PendingChoice?.Type == "rentatsuLoss", "the turn-begins choice did not open: " + View.PendingChoice?.Type);
        var rows = StabilizationButtons(_root).Where(b => b.IsVisibleInTree() && b.Text.Contains("loses 2 Honor") || b.IsVisibleInTree() && b.Text.Contains("lose 2 Honor")).ToArray();
        GD.Print("RENTATSU_ROWS: " + string.Join(" | ", rows.Select(b => b.Text)));
        DecisionRequire(rows.Length == 2, $"expected the two answers, found {rows.Length}");
        DecisionRequire(rows[0].Text.Contains("opponent", StringComparison.Ordinal), "the opponent's loss should be listed first: " + rows[0].Text);
        DecisionRequire(rows[0].Text.StartsWith("✓", StringComparison.Ordinal) && _decisionSelection?.Command?.TargetPlayerId == 1 - View.ViewerId, "the opponent's loss should start selected");
        DecisionRequire(!DecisionButton("Confirm choice").Disabled, "Confirm choice should be ready at once");
        DecisionRequire(TilesFor(rentatsu.Id).Any(t => t.IsVisibleInTree() && t.Highlighted), "Rentatsu should be marked on the table");
        await SupportCapture("-default");
        var before = View.Players.Single(p => p.Id != View.ViewerId).Honor;
        await SupportClick(DecisionButton("Confirm choice")); await WaitDecisionPresentation();
        DecisionRequire(View.Players.Single(p => p.Id != View.ViewerId).Honor == before - 2, "the opponent should lose 2 Honor");
        await SupportCapture("-done");
        GD.Print("RENTATSU_LOSS_PASS");
    }
}
