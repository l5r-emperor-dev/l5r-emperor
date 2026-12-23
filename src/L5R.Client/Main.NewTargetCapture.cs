using Godot;
using L5R.Core;
using System.Reflection;

namespace L5R.Client;

// Issue #1509: mouse-only native check that a choice of NEW target reads "Confirm New Target" (tools/check-attack-targets-ui.sh "<res> newtarget").
//   1. No Hiding Place: Horse Archers' Ranged Attack is announced at a Personality at the battle, No Hiding Place is played in the announce window, and the target step lights the cards
//      the Attack may now target. A Personality in the Defender's home is clicked in the tray; the button reads "Confirm New Target" and commits it.
//   2. Blade of Champions: the opponent's Battle action targets the Blade's wielder; the Blade's redirect is chosen for another Personality and its button reads "Confirm New Target".
public partial class Main
{
    private MatchEngine _newTargetFixture = null!;

    private static MatchEngine NewTargetEngine(MatchState state) =>
        (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [state])!;

    // The other seat answers its windows by declining, as a player passing would, until `done` holds.
    private async Task OtherSeatDeclinesUntil(Func<bool> done)
    {
        for (var guard = 0; guard < 8 && !done(); guard++)
        {
            if (View.PriorityPlayerId == View.ViewerId) break;
            _session.SwitchPracticeSeat(); await EventFrames(10);
            var decline = Actions.FirstOrDefault(a => a.Enabled && a.Type is "declineReaction" or "pass") ?? throw new Exception("The other seat has no way to pass: " + string.Join(" | ", Actions.Select(a => a.Type)));
            await _session.Submit(decline.Command!); await WaitDecisionPresentation();
            _session.SwitchPracticeSeat(); await EventFrames(20);
        }
    }

    private async Task CaptureNewTarget()
    {
        // ---- 1. No Hiding Place ----
        var state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var p in state.Players) { foreach (var id in p.Hand) state.Cards.Remove(id); p.Hand.Clear(); }
        state.Phase = Phase.Battle; state.ActivePlayerId = state.PriorityPlayerId = 0; state.PendingChoice = null;
        state.CurrentBattleProvince = 0; state.UnresolvedBattlefields = [0];
        var shika = SupportFixtureCard(state, 3636, 0, Zone.Battlefield, 0);
        var archers = SupportFixtureCard(state, 3456, 0, Zone.Attached, 0); archers.AttachedTo = shika.Id;
        var atBattle = SupportFixtureCard(state, 2060, 1, Zone.Battlefield, 0);
        var atHome = SupportFixtureCard(state, 2060, 1, Zone.Home);
        var hiding = SupportFixtureCard(state, 5599, 0, Zone.Hand);
        _newTargetFixture = NewTargetEngine(state);
        await LoadSupportFixture(_newTargetFixture, 0);
        Choose(Actions.First(a => a.CardId == archers.Id && a.Enabled && a.NoTarget)); await EventFrames(30);
        await SupportClick(AttackCardFace(atBattle.Id)); await EventFrames(20); // first aimed at the Personality at the battle, as a player would
        await ConfirmAttackTarget();
        SupportRequire(View.PendingChoice?.Type == "announceReaction", "Announcing the Ranged Attack did not open its announce window: " + View.PendingChoice?.Type);
        await SupportClick(_tiles.Single(t => t.Card.Id == hiding.Id)); await EventFrames(20); // the Reaction's card, clicked in the hand
        await OpenSelectedReaction(); await SupportClick(StabilizationButton("Resolve Reaction")); await WaitDecisionPresentation(); await EventFrames(20); // issue #1670
        await OtherSeatDeclinesUntil(() => View.PendingChoice?.Type == "attackTargetSelect");
        if (View.PendingChoice?.Type != "attackTargetSelect" && Actions.FirstOrDefault(a => a.Enabled && a.Type == "declineReaction") is { Command: { } close })
        { await _session.Submit(close); await WaitDecisionPresentation(); await EventFrames(20); await OtherSeatDeclinesUntil(() => View.PendingChoice?.Type == "attackTargetSelect"); }
        SupportRequire(View.PendingChoice?.Type == "attackTargetSelect" && View.PriorityPlayerId == View.ViewerId, "No Hiding Place did not lead to the Attack's target step: " + View.PendingChoice?.Type);
        var lit = _tiles.Where(t => t.LegalTarget).Select(t => t.Card.Id).ToHashSet();
        SupportRequire(lit.Contains(atHome.Id) && lit.Contains(atBattle.Id), $"The target step does not light the Attack's targets on the table (home {lit.Contains(atHome.Id)}, battle {lit.Contains(atBattle.Id)})");
        await SupportCapture("-nohiding-step");
        // The tray covers that part of the table here: its button for the Personality in the Defender's home is clicked.
        await SupportClick(StabilizationButtons(_candidateTray!).Single(b => b.HasMeta("candidate_key") && b.GetMeta("candidate_key").AsString() == atHome.Id)); await EventFrames(20);
        var confirm = DecisionButton("Confirm New Target");
        SupportRequire(!confirm.Disabled && _decisionSelection?.Command?.TargetId == atHome.Id, "Clicking the Personality in the Defender's home did not ready Confirm New Target");
        await SupportCapture("-nohiding-confirm");
        await SupportClick(confirm); await WaitDecisionPresentation(); await EventFrames(30);
        SupportRequire(View.PendingAttack?.TargetId == atHome.Id || _newTargetFixture.State.Cards[atHome.Id].Zone != Zone.Home, "Confirm New Target did not aim the Attack at the Personality at home: " + View.PendingAttack);
        await SupportCapture("-nohiding-confirmed");
        GD.Print("NEW_TARGET: No Hiding Place's step lit the Attack's targets; the home Personality was clicked and committed with Confirm New Target");

        // ---- 2. Blade of Champions ----
        state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var p in state.Players) { foreach (var id in p.Hand) state.Cards.Remove(id); p.Hand.Clear(); }
        state.Phase = Phase.Battle; state.ActivePlayerId = state.PriorityPlayerId = 1; state.PendingChoice = null;
        state.CurrentBattleProvince = 0; state.UnresolvedBattlefields = [0];
        var wielder = SupportFixtureCard(state, "training-lion-samurai", 0, Zone.Battlefield, 0);
        var blade = SupportFixtureCard(state, 1004, 0, Zone.Attached, 0); blade.AttachedTo = wielder.Id;
        var other = SupportFixtureCard(state, "training-crane-samurai", 0, Zone.Battlefield, 0);
        var bower = SupportFixtureCard(state, "training-battle-bower", 1, Zone.Battlefield, 0);
        SupportFixtureCard(state, "training-lion-samurai", 1, Zone.Battlefield, 0);
        _newTargetFixture = NewTargetEngine(state);
        var bow = _newTargetFixture.QueryActions(1).First(a => a.Enabled && a.CardId == bower.Id && a.Command?.AbilityId == "training-bow-at-battle" && a.TargetIds?.Contains(wielder.Id) == true);
        SupportRequire(_newTargetFixture.Execute(bow.Command! with { TargetId = wielder.Id }).Accepted, "The opponent's bow was refused");
        await LoadSupportFixture(_newTargetFixture, 0); await EventFrames(20);
        SupportRequire(View.PendingChoice?.Type == "beforeActionReaction" && View.PriorityPlayerId == 0, "The bow did not open the Blade's window: " + View.PendingChoice?.Type);
        var redirect = Actions.First(a => a.Enabled && a.Command?.AbilityId == "blade-of-champions-redirect" && a.Command.TargetId == other.Id);
        var button = StabilizationButtons(_inspector).First(b => b.IsVisibleInTree() && !b.Disabled && b.Name == "ReactionOption" && b.GetMeta("reaction_ability", "").AsString() == "blade-of-champions-redirect" && b.Text.Contains(FindCard(other.Id)!.Definition!.Name));
        await SupportClick(button); await EventFrames(20); await OpenSelectedReaction(); // issue #1670: the click selects; Play Reaction opens it
        SupportRequire(_chosen?.Command?.TargetId == other.Id && _chosen.NewTarget, "Choosing the Blade's redirect did not draft it: " + _chosen?.Label);
        var commit = DecisionButton("Confirm New Target");
        await SupportCapture("-blade-confirm");
        await SupportClick(commit); await WaitDecisionPresentation(); await EventFrames(20);
        SupportRequire(_newTargetFixture.State.Cards[blade.Id].Bowed, "Confirm New Target did not play the Blade's redirect");
        GD.Print("NEW_TARGET: Blade of Champions' redirect committed with Confirm New Target (" + redirect.Label + ")");
    }
}
