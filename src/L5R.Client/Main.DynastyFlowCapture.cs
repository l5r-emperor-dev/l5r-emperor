using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #659 native probe (mode published-supports-dynasty-flow): the table camera snaps back to the fitted view once per turn when the Dynasty Phase
// begins, and End Dynasty asks for confirmation only when nothing was bought, overlaid or discarded. Real engine, real button clicks.
public partial class Main
{
    private void PanTableForProbe()
    {
        _cameraFitted = false; _cameraZoom = FitZoom * 1.5f; _cameraCenter += new Vector2(220, 140); ApplyTableCamera();
    }

    private ConfirmationDialog? OpenConfirmDialog() => GetChildren().OfType<ConfirmationDialog>().FirstOrDefault(d => d.Visible && !d.IsQueuedForDeletion());

    private async Task CheckDynastyFlow()
    {
        MatchEngine Dynasty(bool actionTaken)
        {
            var state = SupportFixture().State; state.Phase = Phase.Dynasty; state.ActivePlayerId = state.PriorityPlayerId = 0;
            state.Players[0].DynastyActionTaken = actionTaken;
            return (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [state])!;
        }
        // 1. Camera: the first render of a turn's Dynasty Phase resets it; later renders leave the player's own pan/zoom alone; a busy presentation defers it.
        var engine = Dynasty(false); await LoadSupportFixture(engine, 0);
        _framedDynasty = null; PanTableForProbe(); SupportRequire(!_cameraFitted, "probe could not pan the table");
        _battlePresentationStage = 2; FrameDynasty();
        SupportRequire(!_cameraFitted && _framedDynasty is null, "camera must not reset while a battle presentation is still running");
        _battlePresentationStage = 0; Render();
        SupportRequire(_cameraFitted && _framedDynasty is not null, "camera did not reset on entering Dynasty");
        PanTableForProbe(); Render();
        SupportRequire(!_cameraFitted, "camera reset again within the same Dynasty Phase and fought the player's pan/zoom");
        GD.Print("DYNASTY_FLOW: camera resets once per turn on entering Dynasty, waits for presentation");

        // 2. Nothing bought or discarded: End Dynasty asks first; Cancel keeps the phase, Confirm ends it.
        var end = Actions.Single(a => a.Type == "endDynasty" && a.Enabled);
        var version = engine.State.Version;
        await SupportClick(StabilizationButtons(_root).First(b => b.IsVisibleInTree() && b.Text == end.Label)); await EventFrames(10);
        var dialog = OpenConfirmDialog(); SupportRequire(dialog is not null, "End Dynasty with nothing bought or discarded must ask for confirmation");
        SupportRequire(engine.State.Version == version && engine.State.Phase == Phase.Dynasty, "the command must wait for the answer");
        dialog!.GetCancelButton().EmitSignal(BaseButton.SignalName.Pressed); await EventFrames(10);
        SupportRequire(engine.State.Version == version && engine.State.Phase == Phase.Dynasty, "Cancel must keep the Dynasty Phase");
        await SupportClick(StabilizationButtons(_root).First(b => b.IsVisibleInTree() && b.Text == end.Label)); await EventFrames(10);
        dialog = OpenConfirmDialog(); SupportRequire(dialog is not null, "the confirmation must appear again after cancelling");
        dialog!.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed); await EventFrames(30);
        SupportRequire(engine.State.Version > version && engine.State.Phase != Phase.Dynasty, "Confirm must end the Dynasty Phase");
        GD.Print("DYNASTY_FLOW: empty Dynasty asks first; cancel keeps the phase; confirm ends it");

        // 3. Something bought or discarded already (flag set): no prompt.
        engine = Dynasty(true); await LoadSupportFixture(engine, 0); version = engine.State.Version;
        end = Actions.Single(a => a.Type == "endDynasty" && a.Enabled);
        await SupportClick(StabilizationButtons(_root).First(b => b.IsVisibleInTree() && b.Text == end.Label)); await EventFrames(30);
        SupportRequire(OpenConfirmDialog() is null && engine.State.Version > version && engine.State.Phase != Phase.Dynasty, "End Dynasty after a purchase or discard must not ask");
        GD.Print("DYNASTY_FLOW: no prompt once something was bought or discarded");

        // 4. Issue #1457: the Defender's camera is centred as the Battle Phase ends (the other player's Dynasty Phase begins); a seat that did not defend keeps its own view.
        MatchEngine Defending(Phase phase)
        {
            var state = SupportFixture().State; state.Phase = phase; state.ActivePlayerId = 1; if (phase == Phase.Dynasty) state.TurnNumber += 1; // a later turn, in which seat 0 did not defend state.PriorityPlayerId = phase == Phase.Battle ? 0 : 1;
            if (phase == Phase.Battle) { state.CurrentBattleProvince = 0; state.UnresolvedBattlefields = [0]; state.BattleNumber = 1; SupportFixtureCard(state, "training-crane-samurai", 1, Zone.Battlefield, 0); }
            return (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [state])!;
        }
        engine = Defending(Phase.Battle); await LoadSupportFixture(engine, 0);
        SupportRequire(_defendedTurn is not null, "seat 0 sees the battle it defends");
        for (var guard = 0; engine.State.Phase != Phase.Dynasty && guard < 30; guard++)
        {
            var seat = engine.State.PriorityPlayerId;
            var step = engine.QueryActions(seat).FirstOrDefault(a => a.Enabled && a.Command is not null && a.Type is "pass" or "passAllBattles" or "declineReaction" or "declineAdditionalAction")
                ?? engine.QueryActions(seat).First(a => a.Enabled && a.Command is not null);
            await _session.Submit(step.Command!); await EventFrames(6);
            if (guard == 0) PanTableForProbe();
        }
        SupportRequire(engine.State.Phase == Phase.Dynasty && engine.State.ActivePlayerId == 1, $"the battle ended into the attacker's Dynasty Phase: {engine.State.Phase}");
        for (var wait = 0; PresentationBusy && wait < 600; wait++) await EventFrames(2);
        SupportRequire(_framedDynasty == (_session.MatchKey, 0, View.TurnNumber, 1), $"the Defender's camera was reset as the Battle Phase ended — viewer={View.ViewerId} active={View.ActivePlayerId} phase={View.Phase} defended={_defendedTurn} framed={_framedDynasty}");
        // The capture's instant presentation can move the camera again after that reset, so the reset is shown directly, as step 1 does: a panned table snaps back to the fitted view.
        _framedDynasty = null; PanTableForProbe(); Render();
        SupportRequire(_cameraFitted, "the Defender's panned table snaps back to the centred, fitted view");
        PanTableForProbe(); Render(); SupportRequire(!_cameraFitted, "only once: the Defender's own pan/zoom is left alone afterwards");
        engine = Defending(Phase.Dynasty); await LoadSupportFixture(engine, 0); PanTableForProbe(); Render();
        SupportRequire(!_cameraFitted && _framedDynasty?.Turn != View.TurnNumber, "a seat that did not defend this turn keeps its view in the other player's Dynasty Phase");
        GD.Print("DYNASTY_FLOW: the Defender's camera is centred once as the Battle Phase ends");

        // 5. Issue #1455: a province card selected before the Dynasty Phase opens its purchase as the phase begins; with nothing selected, nothing opens.
        MatchEngine BeforeDynasty(out string cardId)
        {
            var state = SupportFixture().State; state.Phase = Phase.AttackDeclaration; state.ActivePlayerId = state.PriorityPlayerId = 0;
            cardId = state.Players[0].Provinces[0].CardId!; state.Cards[cardId].DefinitionId = "training-crane-samurai"; state.Cards[cardId].FaceUp = true;
            return (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [state])!;
        }
        async Task ToDynasty() { await Submit(Actions.Single(a => a.Type == "pass" && a.Enabled).Command!); await EventFrames(30); }
        engine = BeforeDynasty(out var waitingId); await LoadSupportFixture(engine, 0);
        SelectCard(FindCard(waitingId)!); await EventFrames(4);
        SupportRequire(_selected?.Id == waitingId && _chosen is null, "before the Dynasty Phase the card is only selected");
        await ToDynasty();
        SupportRequire(View.Phase == Phase.Dynasty && _chosen is { Type: "purchase" } bought && bought.CardId == waitingId && StabilizationText(_inspector).Contains("PURCHASE OPTIONS"),
            $"entering the Dynasty Phase opened the selected card's purchase: phase={View.Phase} chosen={_chosen?.Type}/{_chosen?.CardId}");
        await SupportCapture("-preselected-purchase");
        Render(); SupportRequire(_chosen is { Type: "purchase" }, "a later render keeps the purchase open, and does not reopen it after a cancel");
        CancelChoice(); Render(); SupportRequire(_chosen is null, "cancelling closes it for good in this phase");
        engine = BeforeDynasty(out _); await LoadSupportFixture(engine, 0); DeselectCard(); await ToDynasty();
        SupportRequire(View.Phase == Phase.Dynasty && _chosen is null, "with nothing selected, entering the Dynasty Phase opens nothing");
        GD.Print("DYNASTY_FLOW: a province card selected before the Dynasty Phase opens its purchase as the phase begins");
    }
}
