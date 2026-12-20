using Godot;
using L5R.Core;
using System.Reflection;

namespace L5R.Client;

public partial class Main
{
    // Issue #1600 (Mendon): Final Confrontation asked for the Duelist twice and Confirm sometimes did nothing. Replayed by clicks, the cause was a pair of targets whose total Chi passed the
    // Duelist's: the client let it be chosen, the engine refused it on Confirm, and the draft fell back to choosing the performer. Core now offers each target's Chi and the Duelist's (the slot's
    // Weights and MaxTotal), and the chooser offers a further target only while the total fits. Every step here is a click on the real client: the card in hand, the Duelist on the table, targets
    // on the table, Confirm.
    private void FcLog(string step) => GD.Print($"FC_STEP {step}: performerStep={PerformerStepActive} multi={MultiTargetActive} chosen={_chosen?.Command?.AbilityId}/{_chosen?.Command?.PerformerId} "
        + $"selected=[{string.Join(",", MultiTargetActive ? MultiSelectedIds : [])}] confirm={_paymentConfirm?.Text}:{_paymentConfirm?.Disabled} notice={_notice.Text}");

    private async Task<(CardInstance Duelist, CardInstance[] Enemies, CardInstance Card)> LoadFinalConfrontation(bool secondDuelist)
    {
        var state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var p in state.Players) { foreach (var id in p.Hand) state.Cards.Remove(id); p.Hand.Clear(); p.TurnsTaken = 2; }
        state.Phase = Phase.Battle; state.ActivePlayerId = state.PriorityPlayerId = 0; state.PendingChoice = null; state.CurrentBattleProvince = 0; state.UnresolvedBattlefields = [0]; state.BattleNumber = 1;
        var duelist = SupportFixtureCard(state, "training-crane-veteran", 0, Zone.Battlefield, 0); // Chi 4
        duelist.GrantedKeywords.Add(new("Duelist", "capture-fixture", GrantDuration.Permanent));
        if (secondDuelist) SupportFixtureCard(state, "training-crane-samurai", 0, Zone.Battlefield, 0).GrantedKeywords.Add(new("Duelist", "capture-fixture", GrantDuration.Permanent));
        var enemies = new[] { SupportFixtureCard(state, "training-scout-samurai", 1, Zone.Battlefield, 0), SupportFixtureCard(state, "training-scout-samurai", 1, Zone.Battlefield, 0), SupportFixtureCard(state, "training-lion-samurai", 1, Zone.Battlefield, 0) }; // Chi 2, 2, 3
        var card = SupportFixtureCard(state, 2547, 0, Zone.Hand);
        _multiFixture = (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [state])!;
        await LoadSupportFixture(_multiFixture, 0);
        return (duelist, enemies, card);
    }

    private GameCommand? FcPlayed() => _multiFixture.ExportReplay().Commands.LastOrDefault(c => c.AbilityId == "final-confrontation-bow");

    private async Task CaptureFinalConfrontation()
    {
        // One Duelist: no performer step; one target, Confirm plays the card.
        var (duelist, enemies, _) = await LoadFinalConfrontation(secondDuelist: false);
        SelectCard(View.Players[0].Hand.Single()); await EventFrames(6); FcLog("A1 card selected");
        SupportRequire(MultiTargetActive && !PerformerStepActive && _chosen?.Command?.PerformerId == duelist.Id, "One Duelist: the targets should be asked straight away");
        await ClickMultiBoard(enemies[0].Id); FcLog("A2 target clicked");
        SupportRequire(MultiReady && _paymentConfirm is { Disabled: false }, "One target chosen, but Confirm is disabled");
        await ConfirmMulti(); FcLog("A3 Confirm clicked");
        SupportRequire(FcPlayed() is { } a && a.PerformerId == duelist.Id && _multiFixture.State.Cards[enemies[0].Id].Bowed, "Confirm did not play Final Confrontation with one Duelist and one target");

        // Two Duelists: the performer is asked once, on the table; a Chi 3 target beside a Chi 2 one (5 > 4) is not offered, two Chi 2 targets (4) are, and Confirm plays the card.
        (duelist, enemies, _) = await LoadFinalConfrontation(secondDuelist: true);
        SelectCard(View.Players[0].Hand.Single()); await EventFrames(6); FcLog("B1 card selected");
        SupportRequire(PerformerStepActive, "Two Duelists: the performer should be asked first");
        await ClickMultiBoard(duelist.Id); FcLog("B2 Duelist clicked");
        SupportRequire(MultiTargetActive && !PerformerStepActive && _chosen?.Command?.PerformerId == duelist.Id, "Clicking the Duelist once did not make him the performer");
        var slot = MultiUpFront.Single();
        SupportRequire(slot.MaxTotal == 4 && slot.Weights?.GetValueOrDefault(enemies[2].Id) == 3, $"Core did not offer the Chi budget: max={slot.MaxTotal} weights={string.Join(",", slot.Weights?.Select(w => w.Key + "=" + w.Value) ?? [])}");
        await ClickMultiBoard(enemies[0].Id); FcLog("B3 Chi 2 target clicked");
        SupportRequire(!MultiOffered(slot).Contains(enemies[2].Id) && _tiles.Where(t => t.Card.Id == enemies[2].Id).All(t => !t.LegalTarget), "The Chi 3 target is still offered beside a Chi 2 one (5 > 4)");
        await ClickMultiBoard(enemies[2].Id); FcLog("B4 Chi 3 target clicked");
        SupportRequire(MultiSelectedIds.SequenceEqual([enemies[0].Id]) && _notice.Text.Contains("total", StringComparison.Ordinal), "Clicking the Chi 3 target should explain the total, not choose it: " + _notice.Text);
        await ClickMultiBoard(enemies[1].Id); FcLog("B5 second Chi 2 target clicked");
        SupportRequire(MultiSelectedIds.SequenceEqual([enemies[0].Id, enemies[1].Id]) && MultiReady && _paymentConfirm is { Disabled: false }, "Two Chi 2 targets (4 of 4) should be ready to confirm");
        SupportRequire(StabilizationButtons(_inspector).Any(b => b.Name == "MultiGroup_targets" && b.Text.Contains("Total 4 of 4", StringComparison.Ordinal)), "The running total is not shown on the group");
        await SupportCapture("-final-confrontation");
        await ConfirmMulti(); FcLog("B6 Confirm clicked");
        SupportRequire(FcPlayed() is { } b && b.PerformerId == duelist.Id && enemies.Take(2).All(e => _multiFixture.State.Cards[e.Id].Bowed) && !_multiFixture.State.Cards[enemies[2].Id].Bowed,
            "Confirm did not play Final Confrontation with the chosen Duelist and both targets: notice=" + _notice.Text);
        GD.Print("FINAL_CONFRONTATION_PASS");
    }
}
