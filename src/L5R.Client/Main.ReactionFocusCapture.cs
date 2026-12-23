using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1380: the game Mendon reported. The other player plays the published Moving and Unmoving to move Mirumoto Yumaru to the battle while a field of other Personalities is in play;
// this player holds the published Request Authorization. The window lists it once; preparing it pre-selects Yumaru under "Select a moving Personality"; a decoy click on the table does not
// change the choice, a click on Yumaru keeps it; playing it negates Yumaru's movement. Prepared position is a fixture; every step after loading is native input.
public partial class Main
{
    private sealed record ReactionFocusFixture(MatchEngine Engine, string Source, string Mover, string[] Decoys);

    private static ReactionFocusFixture ReactionFocusCaptureFixture(int seat)
    {
        var state = ReactionCaptureTable(seat);
        var foe = 1 - seat;
        state.ActivePlayerId = state.PriorityPlayerId = foe;
        var request = SupportFixtureCard(state, 6265, seat, Zone.Hand);
        var decoys = new List<string>
        {
            SupportFixtureCard(state, 2060, seat, Zone.Battlefield, 0).Id,
            SupportFixtureCard(state, 3636, seat, Zone.Home).Id,
            SupportFixtureCard(state, 2060, seat, Zone.Home, bowed: true).Id,
            SupportFixtureCard(state, 3636, foe, Zone.Battlefield, 0).Id,
            SupportFixtureCard(state, 2060, foe, Zone.Home).Id,
        };
        var yumaru = SupportFixtureCard(state, 5181, foe, Zone.Home);
        var moving = SupportFixtureCard(state, 5423, foe, Zone.Hand);
        var engine = ReactionCaptureEngine(state);
        var play = engine.QueryActions(foe).FirstOrDefault(a => a.Enabled && a.CardId == moving.Id && a.Command?.AbilityId == "moving-unmoving-approach"
            && (a.Command.PerformerId == yumaru.Id || a.Command.PerformerId is null));
        SupportRequire(play is not null, "Moving and Unmoving was not offered with Yumaru performing: " + string.Join(" | ", engine.QueryActions(foe).Where(a => a.CardId == moving.Id).Select(a => $"{a.Label} {a.Reason}")));
        ReactionCaptureAccept(engine, play!.Command! with { PerformerId = yumaru.Id });
        SupportRequire(engine.State.PendingChoice?.Type == "beforeActionReaction", "Moving and Unmoving did not open the before-action window");
        for (var i = 0; i < 4 && engine.State.PriorityPlayerId != seat; i++)
        {
            var pass = engine.QueryActions(foe).FirstOrDefault(a => a.Enabled && a.Type is "declineReaction" or "pass" && a.Command is not null);
            SupportRequire(pass is not null, "The mover's player has no pass in the window"); ReactionCaptureAccept(engine, pass!.Command!);
        }
        SupportRequire(engine.State.PriorityPlayerId == seat, "The window did not reach the Request Authorization player");
        return new(engine, request.Id, yumaru.Id, [.. decoys]);
    }

    private async Task CaptureReactionFocusFlow(int seat)
    {
        var fixture = ReactionFocusCaptureFixture(seat);
        await LoadSupportFixture(fixture.Engine, seat); await WaitReactionCapture();
        FocusBattle(); await EventFrames(8); await ReactionCaptureFocus();
        // The list: Request Authorization is one entry, not one per Personality in play.
        var entries = StabilizationButtons(_inspector).Where(b => b.IsVisibleInTree() && b.HasMeta("reaction_card") && b.GetMeta("reaction_card").AsString() == fixture.Source).ToArray();
        SupportRequire(entries.Length == 1, $"Request Authorization is listed {entries.Length} times; expected one entry");
        SupportRequire(entries[0].Text.Contains("moving Personality", StringComparison.Ordinal), "The entry does not say it answers a moving Personality: " + entries[0].Text);
        SupportRequire(_tiles.Where(t => t.Card.Id == fixture.Mover).All(t => t.LegalTarget) && _tiles.Where(t => fixture.Decoys.Contains(t.Card.Id)).All(t => !t.LegalTarget),
            "Before preparing, the table must mark the moving Personality and no decoy");
        await SupportCapture("-focus-offer");
        await ReactionNativeClick(entries[0]); await EventFrames(6);
        await OpenSelectedReaction(); await EventFrames(6); // issue #1670: the click selects; Play Reaction opens the pane
        SupportRequire(ReactionControl<Label>("ReactionFocusPrompt").Text == "Select a moving Personality", "Pane title: " + ReactionControl<Label>("ReactionFocusPrompt").Text);
        SupportRequire(_chosen?.Command?.TargetId == fixture.Mover, "The moving Personality is not pre-selected: " + _chosen?.Command?.TargetId);
        SupportRequire(_tiles.Where(t => t.Card.Id == fixture.Mover).All(t => t.ChosenTarget), "The pre-selected mover is not marked chosen on the table");
        SupportRequire(_tiles.Where(t => fixture.Decoys.Contains(t.Card.Id)).All(t => !t.LegalTarget && !t.ChosenTarget), "A decoy Personality is marked on the table");
        SupportRequire(ReactionControl<CardChoiceList>("ReactionFocusPicker").Selected == 0, "The pane's first row (the mover) is not the selected one");
        await SupportCapture("-focus-pane");
        // A decoy on the table is not a focus choice: the moving Personality stays chosen. The mover itself, clicked, stays chosen.
        await ReactionNativeClick(_tiles.First(t => t.Card.Id == fixture.Decoys[0])); await EventFrames(6);
        SupportRequire(_chosen?.Command?.TargetId == fixture.Mover, "A decoy click changed the Request Authorization target to " + _chosen?.Command?.TargetId);
        await ReactionNativeClick(_tiles.First(t => t.Card.Id == fixture.Mover)); await EventFrames(6);
        SupportRequire(_chosen?.Command?.TargetId == fixture.Mover, "Clicking the mover lost the choice");
        var before = View.Version;
        await ReactionNativeClick(ReactionControl<Button>("CommitAction")); await WaitReactionCapture();
        SupportRequire(View.Version > before && fixture.Engine.State.NegatedEffects.Any(n => n.CardId == fixture.Mover)
            || View.Events.Any(e => e.Type == "moveNegated" && e.CardId == fixture.Mover) || fixture.Engine.State.Cards[fixture.Mover].Zone == Zone.Home && View.Events.Any(e => e.Type == "abilityUsed" && e.CardId == fixture.Source),
            "Request Authorization did not negate the moving Personality's movement");
        await SupportCapture("-focus-played");
        GD.Print($"REACTION_FLOW_PASS: Request Authorization listed once, Yumaru pre-selected under 'Select a moving Personality' among {fixture.Decoys.Length} decoys, decoy click ignored, played on the mover; seat={seat}; reduced={_preferences.ReducedMotion}");
        GetTree().Quit();
    }
}
