using Godot;
using L5R.Core;

namespace L5R.Client;

// Native check of the remain-bowed choices one card at a time (Main.StraightenChoice.cs; tools/check-decision-chooser.sh straighten-order): the sidebar opens at the
// alphabetically first card, a click on the other card answers it first, and the sidebar then returns to the first unanswered card until both are answered.
public partial class Main
{
    private async Task CaptureStraightenOrder()
    {
        await PrepareDecisionReview("straighten-order");
        CardView Named(string name) => Self.Home.Single(c => c.Definition?.Name == name);
        var rentatsu = Named("Bayushi Rentatsu"); var training = Named("Training choose-straighten samurai");
        bool Shown(string text) => StabilizationButtons(_root).Any(b => b.IsVisibleInTree() && b.Text.EndsWith(text, StringComparison.Ordinal));
        void Showing(CardView card, CardView other, string when)
        {
            DecisionRequire(View.PendingChoice?.Type == "declineStraighten" && StraightenFocusId == card.Id, $"{when}: the sidebar should show {card.Definition!.Name} (focus {StraightenFocusId})");
            DecisionRequire(Shown($"Straighten {card.Definition!.Name}") && Shown($"Leave {card.Definition!.Name} bowed"), $"{when}: {card.Definition!.Name}'s two options should be shown");
            DecisionRequire(other.Id == card.Id || !Shown($"Straighten {other.Definition!.Name}"), $"{when}: only the focused card's options should be shown");
        }
        Showing(rentatsu, training, "the phase opens"); await SupportCapture("-first");
        // A table click on the other card. Without OS focus the table ignores the pointer (CameraBlocked), so the check then calls the handler a table click reaches.
        GetWindow().GrabFocus(); await EventFrames(5);
        if (GetWindow().HasFocus()) await SupportClick(TilesFor(training.Id).First(t => t.IsVisibleInTree()));
        else { GD.Print("STRAIGHTEN_ORDER: window unfocused; selecting the card through SelectCard"); SelectCard(training); await EventFrames(8); }
        Showing(training, rentatsu, "the other card clicked"); await SupportCapture("-out-of-order");
        var before = View.Version;
        await SupportClick(DecisionButton($"Leave {training.Definition!.Name} bowed")); await SupportClick(DecisionButton("Confirm choice")); await WaitDecisionPresentation();
        DecisionRequire(View.Version == before + 1, "the out-of-order answer should execute once");
        Showing(rentatsu, rentatsu, "after the out-of-order answer"); await SupportCapture("-returned");
        await SupportClick(DecisionButton($"Straighten {rentatsu.Definition!.Name}")); await SupportClick(DecisionButton("Confirm choice")); await WaitDecisionPresentation();
        DecisionRequire(View.PendingChoice?.Type != "declineStraighten", "both answered: the choice should close");
        DecisionRequire(FindCard(training.Id)?.Bowed == true && FindCard(rentatsu.Id)?.Bowed == false, "the left-bowed card stays bowed and the other straightens");
        await SupportCapture("-done");
        GD.Print("STRAIGHTEN_ORDER_PASS");
    }
}
