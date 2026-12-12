using Godot;
using L5R.Core;
using System.Reflection;

namespace L5R.Client;

// Issue #1519: mouse-only native check (tools/check-reaction-flow-ui.sh "<res> battleplay-seat0") that selecting a card in a battle offers its play at once.
//   1. Clicking a Spell in the hand begins Equip (Battle) with it, at the top of the sidebar: the two Shugenja who could take it are highlighted, one is clicked, the Gold is clicked, and
//      Confirm attaches it. Cancel action sits below the confirm button throughout.
//   2. A Strategy clicked while the opponent holds the battle action is only selected; when the action comes back, its play is offered without another click. Cancel ends it, and it is
//      not offered again until the action next becomes the player's.
public partial class Main
{
    private async Task CaptureBattleSelectPlay(int seat)
    {
        var state = ReactionCaptureTable(seat, Phase.Battle);
        var first = SupportFixtureCard(state, "training-lion-samurai", seat, Zone.Battlefield, 0);
        var second = SupportFixtureCard(state, "training-crane-samurai", seat, Zone.Battlefield, 0);
        foreach (var shugenja in new[] { first, second }) shugenja.GrantedKeywords.Add(new("Shugenja", "test-fixture", GrantDuration.Permanent));
        SupportFixtureCard(state, "training-lion-samurai", 1 - seat, Zone.Battlefield, 0); // they are opposed
        var spell = SupportFixtureCard(state, "training-spell", seat, Zone.Hand);
        var rally = SupportFixtureCard(state, "training-rally", seat, Zone.Hand);
        for (var i = 0; i < 4; i++) SupportFixtureCard(state, "training-farm", seat, Zone.Home);
        var engine = ReactionCaptureEngine(state);
        await LoadSupportFixture(engine, seat); await WaitReactionCapture();

        // ---- 1. the Spell ----
        await SupportClick(_tiles.Single(t => t.Card.Id == spell.Id)); await EventFrames(20);
        SupportRequire(_chosen?.Command is { AbilityId: "equip-battle" } drafted && drafted.TargetId == spell.Id, "Clicking the Spell did not begin its Equip (Battle): " + _chosen?.Command);
        SupportRequire(PerformerClicks().Keys.ToHashSet().SetEquals([first.Id, second.Id]), "Both Shugenja are not offered to take the Spell: " + string.Join(",", PerformerClicks().Keys));
        RequireDraftOnTop("the performer step");
        RequireCancelBelowConfirm(confirmExpected: false);
        await SupportCapture("-battleplay-spell");
        await SupportClick(_tiles.Single(t => t.Card.Id == second.Id)); await EventFrames(20);
        SupportRequire(_chosen?.Command is { PerformerId: { } performer } && performer == second.Id && _chosen.Command.TargetId == spell.Id, "Clicking the second Shugenja did not make him the performer: " + _chosen?.Command);
        RequireDraftOnTop("the Equip (Battle) draft");
        RequireCancelBelowConfirm(confirmExpected: false); // the confirm button appears once the Gold is chosen (checked below)
        await SupportCapture("-battleplay-draft");
        for (var next = 0; next < 6 && !StabilizationButtons(_decisionActions).Any(b => b.IsVisibleInTree() && !b.Disabled && b.Text.StartsWith("Use ", StringComparison.Ordinal)); next++)
        {
            var sources = StabilizationButtons(_root).Where(b => b.IsVisibleInTree() && b.Text.StartsWith("Bow this card:", StringComparison.Ordinal)).ToArray();
            if (next >= sources.Length) break;
            await SupportClick(sources[next]); await EventFrames(15);
        }
        var use = StabilizationButtons(_decisionActions).First(b => b.IsVisibleInTree() && !b.Disabled && b.Text.StartsWith("Use ", StringComparison.Ordinal));
        var cancelButton = StabilizationButtons(_decisionActions).Last(b => b.IsVisibleInTree() && b.Text.StartsWith("Cancel", StringComparison.Ordinal));
        SupportRequire(use.GetGlobalRect().Position.Y < cancelButton.GetGlobalRect().Position.Y, "Cancel action is not below the confirm button");
        await SupportCapture("-battleplay-paid");
        await SupportClick(use); await WaitReactionCapture(); await EventFrames(30);
        SupportRequire(engine.State.Cards[spell.Id] is { Zone: Zone.Attached } attached && attached.AttachedTo == second.Id, "The Spell was not attached to the chosen Shugenja: " + engine.State.Cards[spell.Id].Zone);
        GD.Print("BATTLE_PLAY: the Spell's click began Equip (Battle) at the top of the sidebar; the second Shugenja was clicked and it was attached");

        // ---- 2. the Strategy, already selected ----
        if (View.PriorityPlayerId == seat && Actions.FirstOrDefault(a => a.Enabled && a.Type is "pass" or "declineAdditionalAction") is { Command: { } pass })
        { await _session.Submit(pass); await WaitReactionCapture(); await EventFrames(20); }
        SupportRequire(View.PriorityPlayerId != seat && View.PendingChoice is null, $"The battle action did not pass to the opponent: priority {View.PriorityPlayerId}, {View.PendingChoice?.Type}");
        await SupportClick(_tiles.Single(t => t.Card.Id == rally.Id)); await EventFrames(20);
        SupportRequire(_selected?.Id == rally.Id && _chosen is null, "While the opponent acts, clicking the Strategy should only select it");
        SupportRequire(engine.Execute(new GameCommand("pass", 1 - seat, engine.Version)).Accepted, "The opponent's pass was refused");
        typeof(MatchSession).GetMethod("RefreshLocal", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_session, null);
        await WaitReactionCapture(); await EventFrames(30);
        SupportRequire(View.PriorityPlayerId == seat, "The battle action did not come back");
        SupportRequire(_chosen is { Type: "playStrategy" } offered && offered.CardId == rally.Id || _playPrompt?.CardId == rally.Id, "The selected Strategy's play was not offered when the action came back: " + _chosen?.Label);
        RequireCancelBelowConfirm(confirmExpected: true);
        await SupportCapture("-battleplay-preselected");
        await SupportClick(StabilizationButtons(_decisionActions).Last(b => b.IsVisibleInTree() && b.Text.StartsWith("Cancel", StringComparison.Ordinal))); await EventFrames(30);
        SupportRequire(_chosen is null && _playPrompt is null, "Cancel did not end the offered play");
        await EventFrames(30);
        SupportRequire(_chosen is null && _playPrompt is null, "The play was offered again after Cancel");
        GD.Print($"REACTION_FLOW_PASS: a selected Spell began Equip (Battle) at the top of the sidebar and an already selected Strategy was offered when the battle action returned; seat={seat}");
        GetTree().Quit();
    }

    // The draft's first control is the first thing in the sidebar, above the card's details.
    private void RequireDraftOnTop(string what)
    {
        var top = _inspector.GetChildren().OfType<Control>().FirstOrDefault(c => c.Visible);
        SupportRequire(top is not null && !(top is PanelContainer panel && panel.GetChildren().Any()), $"{what} is not at the top of the sidebar: {top?.GetType().Name} {(top as Label)?.Text}");
        SupportRequire(_inspector.GetParent<Control>().GetGlobalRect().Intersects(top!.GetGlobalRect()), $"{what} is not in view");
    }

    // Cancel action is offered, below the confirm button when there is one.
    private void RequireCancelBelowConfirm(bool confirmExpected)
    {
        var buttons = StabilizationButtons(_decisionActions).Where(b => b.IsVisibleInTree()).ToList();
        var cancel = buttons.FindLastIndex(b => b.Text.StartsWith("Cancel", StringComparison.Ordinal));
        SupportRequire(cancel >= 0, "No Cancel button: " + string.Join(" | ", buttons.Select(b => b.Text)));
        if (confirmExpected) SupportRequire(cancel > 0 && !buttons[cancel - 1].Text.Contains("Back", StringComparison.Ordinal) && buttons[cancel - 1].GetGlobalRect().Position.Y < buttons[cancel].GetGlobalRect().Position.Y,
            "Cancel is not below the confirm button: " + string.Join(" | ", buttons.Select(b => b.Text)));
    }
}
