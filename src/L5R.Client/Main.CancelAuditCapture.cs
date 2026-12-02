using Godot;
using L5R.Core;
using System.Text.Json;

namespace L5R.Client;

public partial class Main
{
    // Issue #1422 (Mendon): every action a player begins can be backed out of before it is final. This check walks the replay corpus (replays/games), and at each position where a player
    // may act it opens every distinct action not seen before (one per action type and ability) the way the sidebar does. At each step of the draft the sidebar must offer Cancel, the
    // steps are answered with the first legal choice until the final Confirm is on screen, and Cancel must then back out with nothing done. Buttons that act at once by design (Pass,
    // End Dynasty, Decline, a phase step) are listed, not opened. Order Seppuku, which acts from a Personality's list, must ask first and cancel cleanly.
    private bool _cancelAuditStarted;

    private void ProcessCancelAuditCapture(double delta)
    {
        _captureClock += delta; if (_cancelAuditStarted || _captureClock < 1.5) return;
        _cancelAuditStarted = true; _ = RunCancelAudit();
    }

    private static readonly HashSet<string> DraftedTypes = ["purchase", "recruitReserve", "equip", "playStrategy", "attack", "assignDefense", "discardHand", "useAbility", "chooseOpponentPayment"];

    private static string AuditKey(ActionOption o) => o.Type + ":" + (o.Command?.AbilityId ?? o.AlternativeCost?.AbilityId ?? "");

    private async Task RunCancelAudit()
    {
        var findings = new List<string>(); var opened = 0; var direct = new SortedSet<string>(); var seen = new HashSet<string>();
        try
        {
            var root = OS.GetEnvironment("L5R_PROJECT_ROOT") is { Length: > 0 } r ? r : Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var only = OS.GetEnvironment("L5R_CANCEL_AUDIT_ONLY"); // one replay file, to look at a finding
            foreach (var file in Directory.GetFiles(Path.Combine(root, "replays", "games"), "*.json").Where(f => only.Length == 0 || Path.GetFileName(f) == only).OrderBy(f => f, StringComparer.Ordinal))
            {
                var replay = JsonSerializer.Deserialize<ReplayRecord>(File.ReadAllBytes(file), options)!;
                var engine = MatchEngine.Setup(replay);
                foreach (var next in replay.Commands)
                {
                    var seat = next.PlayerId;
                    var fresh = engine.QueryActions(seat).Where(a => a.Enabled && a.Command is not null && seen.Add(AuditKey(a))).ToArray();
                    if (fresh.Length > 0)
                    {
                        foreach (var option in fresh)
                        {
                            if (option.Type == "orderSeppuku")
                            {
                                await LoadSupportFixture(engine.Clone(), seat);
                                for (var wait = 0; wait < 600 && (PresentationBusy || _session.Busy); wait++) await EventFrames(1);
                                opened++;
                                if (await AuditSeppuku(option) is { } refused) findings.Add($"orderSeppuku at {Path.GetFileName(file)} v{View.Version}: {refused}");
                                continue;
                            }
                            if (!DraftedTypes.Contains(option.Type)) { direct.Add(option.Type); continue; }
                            if (option.Type == "discardHand") { direct.Add("discardHand (the hand limit: required, so nothing to cancel)"); continue; }
                            await LoadSupportFixture(engine.Clone(), seat);
                            for (var wait = 0; wait < 600 && (PresentationBusy || _session.Busy); wait++) await EventFrames(1); // a battle's presentation plays first; the player acts after it
                            var where = $"{Path.GetFileName(file)} v{View.Version} {View.Phase}{(View.PendingChoice is { } p ? " (" + p.Type + ")" : "")} seat {seat}";
                            var shown = Actions.FirstOrDefault(a => a.Enabled && AuditKey(a) == AuditKey(option) && a.CardId == option.CardId) ?? Actions.FirstOrDefault(a => a.Enabled && AuditKey(a) == AuditKey(option));
                            if (shown is null) { findings.Add($"{AuditKey(option)} at {where}: the client did not list the action Core offers"); continue; }
                            opened++;
                            if (await AuditDraft(shown) is { } problem) findings.Add($"{AuditKey(option)} [{shown.Label}] at {where}: {problem}");
                        }
                    }
                    var result = engine.Execute(next);
                    if (!result.Accepted) { findings.Add($"{Path.GetFileName(file)}: replay refused: {result.Error}"); break; }
                }
            }
            foreach (var f in findings) GD.Print("CANCEL_AUDIT_FINDING " + f);
            GD.Print($"CANCEL_AUDIT opened {opened} distinct actions; acting at once by design: {string.Join(", ", direct)}; findings {findings.Count}");
            if (findings.Count == 0) GD.Print("CANCEL_AUDIT_PASS: every opened action offers Cancel at each step and a final Confirm, and Cancel backs out with nothing done.");
            GetTree().Quit(findings.Count == 0 ? 0 : 1);
        }
        catch (Exception e) { GD.PushError(e.ToString()); GetTree().Quit(1); }
    }

    /// <summary>Opens one action as its sidebar button does, answers each step with the first legal choice until Confirm is offered, checking Cancel at every step, then cancels.
    /// Returns what was wrong, or null.</summary>
    private async Task<string?> AuditDraft(ActionOption option)
    {
        var version = View.Version;
        SelectReactionSource(option);
        if (option.Type == "useAbility" && View.PendingChoice?.Type is "bowReaction" or "beforeActionReaction" && option.TargetIds is { Length: 0 } && option.Focus is null && QuoteFor(option) is null)
            return null; // a reaction with nothing to choose is used from its window's list, beside Decline (the window is the confirmation)
        if (View.PendingChoice is null && option.Type is "equip" or "playStrategy" or "useAbility" && IsOwnHandCard(option.CardId)) BeginPlayPrompt(option); else Choose(option);
        await EventFrames(3);
        if (_chosen is null && _playPrompt is null) return View.Version != version ? "acted at once, with no Confirm" : "nothing opened";
        string Buttons() => string.Join(" | ", StabilizationButtons(_decisionActions).Where(b => b.IsVisibleInTree()).Select(b => b.Text));
        for (var step = 0; step < 12; step++)
        {
            var buttons = StabilizationButtons(_decisionActions).Where(b => b.IsVisibleInTree()).ToArray();
            if (!buttons.Any(b => b.Text.StartsWith("Cancel", StringComparison.Ordinal)))
            {
                if (OS.GetEnvironment("L5R_CANCEL_AUDIT_ONLY").Length > 0) await SupportCapture("-" + (option.Command?.AbilityId ?? option.Type));
                return $"no Cancel at step {step + 1}: [{Buttons()}] {StabilizationText(_inspector)} (presentation={PresentationBusy}, sequence={_battleSequenceOpen}, chosen={_chosen?.Command?.AbilityId}, prompt={_playPrompt is not null})";
            }
            if (_playPrompt is not null || _paymentConfirm is { } pay && IsInstanceValid(pay) && pay.IsInsideTree() || buttons.Any(b => b.Name == "CommitAction" || b.Text.StartsWith("Confirm", StringComparison.Ordinal))) break; // the final Confirm (it may wait for the Gold to be chosen)
            if (!AuditAnswer()) return $"no Confirm reached: [{Buttons()}] {StabilizationText(_inspector)}";
            await EventFrames(3);
            if (step == 11) return $"no Confirm after 12 steps: [{Buttons()}]";
        }
        var cancel = StabilizationButtons(_decisionActions).First(b => b.IsVisibleInTree() && b.Text.StartsWith("Cancel", StringComparison.Ordinal));
        cancel.EmitSignal(BaseButton.SignalName.Pressed); await EventFrames(3);
        if (_chosen is not null || _playPrompt is not null) return "Cancel did not close the action";
        if (View.Version != version) return "Cancel left the match changed";
        return null;
    }

    /// <summary>Order Seppuku from the Personality's action list asks first (Order Seppuku / Cancel); Cancel leaves the match unchanged.</summary>
    private async Task<string?> AuditSeppuku(ActionOption option)
    {
        var version = View.Version;
        if (option.CardId is not { } id || FindCard(id) is not { } card) return "no Personality to order";
        SelectCard(card); await EventFrames(3);
        if (StabilizationButtons(_inspector).FirstOrDefault(b => b.IsVisibleInTree() && !b.Disabled && b.Text.Contains("Seppuku", StringComparison.OrdinalIgnoreCase)) is not { } order) return "the Personality lists no Seppuku entry: " + string.Join(" | ", StabilizationButtons(_inspector).Select(b => b.Text));
        order.EmitSignal(BaseButton.SignalName.Pressed); await EventFrames(3);
        if (View.Version != version) return "ordered at once, with no Confirm";
        if (GetChildren().OfType<ConfirmationDialog>().FirstOrDefault(d => d.Visible && d.Title == "Order Seppuku?") is not { } dialog) return "no confirmation was asked";
        dialog.GetCancelButton().EmitSignal(BaseButton.SignalName.Pressed); await EventFrames(3);
        if (View.Version != version) return "Cancel left the match changed";
        GD.Print($"CANCEL_AUDIT_SEPPUKU {card.Definition?.Name}: asked \"Order Seppuku?\" and Cancel left the match unchanged");
        return null;
    }

    /// <summary>Answers the step on screen with its first legal choice: a list row (target), a performer, player, province or choice row. False when there is nothing to answer.</summary>
    private bool AuditAnswer()
    {
        if (_inspector.FindChildren("*", "", true, false).OfType<CardChoiceList>().FirstOrDefault(l => l.IsVisibleInTree() && l.Selected < 0) is { } list) { list.Choose(0); return true; }
        string[] metas = ["performer_row", "player_row", "choice_row", "choice_card", "province_target_row", "movement_province", "slot"];
        if (StabilizationButtons(_inspector).FirstOrDefault(b => b.IsVisibleInTree() && !b.Disabled && metas.Any(m => b.HasMeta(m))) is { } row) { row.EmitSignal(BaseButton.SignalName.Pressed); return true; }
        if (_chosen is { } chosen && chosen.Command?.TargetId is null && chosen.TargetIds is { Length: > 0 } targets) { ChooseTarget(targets[0]); return true; }
        return false;
    }
}
