using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1511: mouse-only native check (tools/check-reaction-flow-ui.sh "<res> passall-seat0") that Pass all battles answers after Reactions in the Engage window.
// The Attacker engages, clicks Torch's Flame Flickers (a Recon Reaction) in the hand and plays it, then Advanced Intelligence in the after-action window it opens.
// The Engage window must come back and close, so that when the Attacker clicks Pass all battles the engine takes it: before the fix the window was lost,
// a stale Engage record stayed open for the whole battle and the click was refused ("Finish the pending decision first.").
public partial class Main
{
    private async Task CapturePassAllAfterReactions(int seat)
    {
        var state = ReactionCaptureTable(seat, Phase.BattleSelection);
        var scout = SupportFixtureCard(state, "training-scout-samurai", seat, Zone.Battlefield, 0);
        SupportFixtureCard(state, "training-lion-samurai", 1 - seat, Zone.Battlefield, 0);
        var torch = SupportFixtureCard(state, 8639, seat, Zone.Hand); // Torch's Flame Flickers
        var intelligence = SupportFixtureCard(state, 10135, seat, Zone.Hand); // Advanced Intelligence
        var engine = ReactionCaptureEngine(state);
        ReactionCaptureAccept(engine, new GameCommand("selectBattle", seat, engine.Version, Province: 0)); // the prepared position: the battle is engaged
        await LoadSupportFixture(engine, seat); await WaitReactionCapture();
        SupportRequire(View.PendingChoice?.Type == "engageReaction" && View.PriorityPlayerId == seat, "The Engage window is not open for the Attacker: " + View.PendingChoice?.Type);

        await PlayHandReaction(torch.Id, scout.Id);
        SupportRequire(View.PendingChoice?.Type == "afterActionResolvedReaction", "Torch's Flame Flickers did not open the after-action window: " + View.PendingChoice?.Type);
        await PlayHandReaction(intelligence.Id, null);
        await SupportCapture("-passall-reactions");
        GD.Print($"PASS_ALL: after the Reactions the open window is '{engine.State.PendingChoice?.Type}' (the Engage window given back: {engine.State.PendingChoice?.Type == "engageReaction"})");

        // Both players pass the Engage window: the other seat first, then the Attacker clicks its decline.
        await OtherSeatDeclinesUntil(() => View.PriorityPlayerId == seat || View.PendingChoice?.Type != "engageReaction");
        if (View.PendingChoice?.Type == "engageReaction") { await SupportClick(StabilizationButton(View.ReactionPresentation!.DeclineLabel)); await WaitReactionCapture(); }
        await OtherSeatDeclinesUntil(() => View.PriorityPlayerId == seat && View.PendingChoice is null);
        SupportRequire(View.Phase == Phase.Battle && View.PendingChoice is null && View.PriorityPlayerId == seat, $"The Attacker does not hold a Battle action: {View.Phase} {View.PendingChoice?.Type} priority {View.PriorityPlayerId}");

        var battles = engine.State.BattleNumber;
        var eventsBefore = engine.State.Events.Count;
        await SupportCapture("-passall-offer");
        await SupportClick(StabilizationButton("Pass all battles")); await WaitReactionCapture(); await EventFrames(20);
        var refusal = engine.State.Events.Skip(eventsBefore).FirstOrDefault(e => e.Type == "passAllBattles") is null ? "the click was not taken" : null;
        GD.Print($"PASS_ALL: after the click: events [{string.Join(" / ", engine.State.Events.Skip(eventsBefore).Select(e => e.Message))}]; notice: '{_notice.Text}'");
        SupportRequire(engine.State.PendingEngage is null || engine.State.PendingChoice?.Type == "engageReaction", "The Engage window was lost: its record stayed open after it was gone");
        SupportRequire(refusal is null && (engine.State.Phase != Phase.Battle || engine.State.BattleNumber != battles || engine.State.PassAllBattles[seat]),
            $"Pass all battles did not respond: {refusal}; phase {engine.State.Phase}, open: engage={engine.State.PendingEngage is not null}");
        await SupportCapture("-passall-taken");
        GD.Print($"REACTION_FLOW_PASS: Torch's Flame Flickers and Advanced Intelligence played in the Engage window; Pass all battles then answered (phase {engine.State.Phase}); seat={seat}");
        GetTree().Quit();
    }

    // Clicks a Reaction in the hand (selecting it), Play Reaction when it has choices, its performer when it asks for one, then Resolve Reaction.
    private async Task PlayHandReaction(string cardId, string? performerId)
    {
        await SupportClick(_tiles.Single(t => t.Card.Id == cardId)); await EventFrames(20);
        await OpenSelectedReaction();
        if (performerId is not null && _chosen?.Command?.PerformerId != performerId && _tiles.SingleOrDefault(t => t.Card.Id == performerId && t.LegalTarget) is { } performer)
        { await SupportClick(performer); await EventFrames(20); }
        await SupportClick(StabilizationButton("Resolve Reaction")); await WaitReactionCapture(); await EventFrames(20);
    }

    // Issue #1670: a selected Reaction with choices reads "Play Reaction", which opens them; one with none already reads "Resolve Reaction".
    private async Task OpenSelectedReaction()
    {
        if (_decisionActions.FindChild("ReactionPlay", true, false) is Button { Disabled: false } play && play.IsVisibleInTree()) { await SupportClick(play); await EventFrames(20); }
    }
}
