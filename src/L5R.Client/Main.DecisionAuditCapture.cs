using Godot;
using L5R.Core;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace L5R.Client;

public partial class Main
{
    // Issue #1438 (Mendon): his game hung at Celestial Sword of the Dragon's Ring destination -- the engine waited on a decision the client drew no control for (#1434). This check walks the
    // replay corpus and, at every distinct decision (a pending choice: its type and the kinds of answer the engine offers), loads the position from the DECIDING player's seat -- the bot's,
    // too: the corpus's four Ring destinations were all the bot's, which is how the hang went unseen -- and requires that the on-screen controls reach an answer the engine accepts. Each
    // candidate control (a sidebar or tray button, a pick list's first entry, a highlighted card on the table) is tried on a fresh copy of the position, followed by the Confirm / Proceed
    // it leads to, until the match version moves. A decision no control answers is a finding.
    private bool _decisionAuditStarted;

    private void ProcessDecisionAuditCapture(double delta)
    {
        _captureClock += delta; if (_decisionAuditStarted || _captureClock < 1.5) return;
        _decisionAuditStarted = true; _ = RunDecisionAudit();
    }

    // General chrome, never the answer to a decision (and some would leave the match).
    private static readonly Regex AuditChrome = new(@"^(Concede.*|Return to main menu|Show available actions.*|Return to sidebar|Main menu|Start another practice|Shown cards.*|Inspect.*|Open gallery|Dead.*|Pass device.*|Menu|Settings|Rules|Help|Clear selection|Cancel.*|← Back.*|Back.*)$");
    private static readonly Regex AuditConfirm = new(@"^(Confirm.*|Yes|Proceed|Done.*|OK|Okay|Play.*|Commit.*)");

    private static string DecisionKey(PendingChoice p, IEnumerable<ActionOption> offered) =>
        p.Type + " <- " + string.Join(",", offered.Select(a => a.Type).Distinct().OrderBy(t => t, StringComparer.Ordinal));

    // Buttons a decision may be answered with: any labelled one that is not general chrome, and an unlabelled one (an Either/Or option, a card face) inside a decision surface.
    private IEnumerable<Button> AuditButtons()
    {
        var surfaces = new Control?[] { _sidebarHeader, _inspector, _decisionActions, _candidateTray, _searchPanel, _lookPanel, _copyPanel, _provinceOrderTray }.OfType<Control>().Where(IsInstanceValid).ToArray();
        bool InSurface(Node n) { for (var p = n.GetParent(); p is not null; p = p.GetParent()) if (surfaces.Contains(p) || p is Window w && w != GetTree().Root) return true; return false; }
        return GetTree().Root.FindChildren("*", "Button", true, false).OfType<Button>()
            .Where(b => b is not CardTile && IsInstanceValid(b) && b.IsVisibleInTree() && !b.Disabled)
            .Where(b => b.Text.Trim().Length > 0 ? !AuditChrome.IsMatch(b.Text.Trim().TrimStart('✓', '○', ' ')) : InSurface(b));
    }

    private static string AuditLabel(Button b) => b.Text.Trim().Length > 0 ? "button '" + b.Text.Trim() + "'" : b.GetType().Name + (b is EitherOrOptionButton e ? " '" + e.Option.Label + "'" : "");

    // The likeliest answers first: a control in a decision surface (an Either/Or option, a tray card, the sidebar's rows), a pick list, any other labelled button, a highlighted card on
    // the table, a card in the hand.
    private List<(string Name, Action Act)> AuditRoutes()
    {
        var surfaces = new Control?[] { _inspector, _decisionActions, _candidateTray, _searchPanel, _lookPanel, _copyPanel, _provinceOrderTray }.OfType<Control>().Where(IsInstanceValid).ToArray();
        bool InSurface(Node n) { for (var p = n.GetParent(); p is not null; p = p.GetParent()) if (surfaces.Contains(p) || p is Window w && w != GetTree().Root) return true; return false; }
        var routes = new List<(int Rank, string Name, Action Act)>();
        foreach (var b in AuditButtons().OrderBy(b => b.GetPath().ToString(), StringComparer.Ordinal))
        { var button = b; routes.Add((InSurface(button) ? 0 : 2, AuditLabel(button), () => button.EmitSignal(BaseButton.SignalName.Pressed))); }
        foreach (var list in GetTree().Root.FindChildren("*", "", true, false).OfType<CardChoiceList>().Where(l => l.IsVisibleInTree() && l.Enabled && l.GetChildCount() > 0))
        { var picker = list; routes.Add((1, "pick list", () => picker.Choose(0))); }
        foreach (var tile in _tiles.Where(t => IsInstanceValid(t) && t.IsVisibleInTree() && (t.Highlighted || t.Card.Zone == Zone.Hand && t.Card.OwnerId == View.ViewerId)).OrderBy(t => t.Card.Id, StringComparer.Ordinal))
        { var card = tile.Card; routes.Add((tile.Highlighted ? 3 : 4, (card.Zone == Zone.Hand ? "hand card " : "table card ") + (card.Definition?.Name ?? card.Id), () => SelectCard(card))); }
        return routes.OrderBy(r => r.Rank).Select(r => (r.Name, r.Act)).ToList();
    }

    private async Task RunDecisionAudit()
    {
        var findings = new List<string>(); var audited = new SortedDictionary<string, string>(StringComparer.Ordinal); var seen = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            var root = OS.GetEnvironment("L5R_PROJECT_ROOT") is { Length: > 0 } r ? r : Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var only = OS.GetEnvironment("L5R_DECISION_AUDIT_ONLY");
            foreach (var file in Directory.GetFiles(Path.Combine(root, "replays", "games"), "*.json").Where(f => OS.GetEnvironment("L5R_DECISION_AUDIT_FIXTURE").Length == 0 && (only.Length == 0 || Path.GetFileName(f) == only)).OrderBy(f => f, StringComparer.Ordinal))
            {
                var replay = JsonSerializer.Deserialize<ReplayRecord>(File.ReadAllBytes(file), options)!;
                var engine = MatchEngine.Setup(replay);
                foreach (var next in replay.Commands)
                {
                    if (engine.State.PendingChoice is { } pending)
                    {
                        var decider = next.PlayerId; // the seat that answered it in the game: the one the engine was waiting for
                        var offered = engine.QueryActions(decider).Where(a => a.Enabled && a.Command is not null && a.Type is not ("concede" or "wait")).ToArray();
                        if (offered.Length > 0 && seen.Add(DecisionKey(pending, offered)))
                        {
                            var where = $"{Path.GetFileName(file)} v{engine.Version} seat {decider}";
                            var how = await AnswerOnScreen(engine, decider);
                            if (how is null && ExpectsDuelScreen) how = IsolateDuel; // a duel position that failed here: its own process decides
                            if (how == IsolateDuel) how = null; // a corpus position cannot be loaded alone; its duel must open here
                            audited[DecisionKey(pending, offered)] = how ?? "NOT ANSWERABLE";
                            GD.Print($"DECISION_AUDIT_PROGRESS {DecisionKey(pending, offered)} :: {how ?? "NOT ANSWERABLE"}");
                            if (how is null)
                            {
                                findings.Add($"{DecisionKey(pending, offered)} at {where}: no on-screen control reached an answer ({pending.Prompt})");
                                await LoadSupportFixture(engine.Clone(), decider); await SettleAudit();
                                await SupportCapture("-finding-" + findings.Count);
                            }
                        }
                    }
                    var result = engine.Execute(next);
                    if (!result.Accepted) { findings.Add($"{Path.GetFileName(file)}: replay refused: {result.Error}"); break; }
                }
            }
            static string PendingType(MatchState state) => state.PendingChoice?.Type ?? "";
            // The decisions the core tests reach (tests/L5R.Core.Tests/DecisionFixtures.cs): the rarer types the corpus has not played.
            var fixtures = OS.GetEnvironment("L5R_DECISION_FIXTURES");
            if ((only.Length == 0 || OS.GetEnvironment("L5R_DECISION_AUDIT_FIXTURE").Length > 0) && fixtures.Length > 0 && Directory.Exists(fixtures))
                foreach (var file in Directory.GetFiles(fixtures, "*.json").Where(f => OS.GetEnvironment("L5R_DECISION_AUDIT_FIXTURE") is not { Length: > 0 } one || one.Split(",").Contains(Path.GetFileName(f))).OrderBy(f => f, StringComparer.Ordinal))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
                    var key = doc.RootElement.GetProperty("key").GetString()!;
                    if (!seen.Add(key)) continue;
                    var decider = doc.RootElement.GetProperty("decider").GetInt32();
                    var state = doc.RootElement.GetProperty("state").Deserialize<MatchState>()!;
                    var engine = (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [state])!;
                    // A fixture the engine cannot answer here (a decision or search a test registered) is no position a player can reach.
                    bool EngineAccepts(MatchEngine e)
                    {
                        try { return e.QueryActions(decider).Where(a => a.Enabled && a.Command is not null && a.Type is not ("concede" or "wait")).Any(a => { try { return e.Clone().Execute(a.Command!).Accepted; } catch (Exception) { return false; } }); }
                        catch (Exception) { return false; }
                    }
                    if (!EngineAccepts(engine)) { audited[key] = "skipped: the engine accepts none of its own answers outside the test run (test-registered content)"; GD.Print($"DECISION_AUDIT_PROGRESS {key} :: skipped (test-registered content)"); continue; }
                    string? how;
                    try { how = await AnswerOnScreen(engine, decider); }
                    catch (Exception e) { how = null; GD.Print($"DECISION_AUDIT_PROGRESS {key} raised {e.GetType().Name}: {e.Message}"); }
                    if (how is null && ExpectsDuelScreen) how = IsolateDuel; // a duel position that failed here: its own process decides
                    if (how == IsolateDuel)
                    {
                        if (OS.GetEnvironment("L5R_DECISION_AUDIT_FIXTURE").Length > 0) how = null; // already in its own process: the arena should have opened
                        else { audited[key] = "audited in its own process"; GD.Print($"DECISION_AUDIT_ISOLATE {Path.GetFileName(file)}"); continue; }
                    }
                    audited[key] = how ?? "NOT ANSWERABLE";
                    GD.Print($"DECISION_AUDIT_PROGRESS {key} :: {how ?? "NOT ANSWERABLE"} (test fixture {Path.GetFileName(file)})");
                    if (how is null && PendingType(state).StartsWith("training-", StringComparison.Ordinal)) { audited[key] = "skipped: a synthetic decision only the test assembly registers"; continue; }
                    if (how is null)
                    {
                        findings.Add($"{key} at test fixture {Path.GetFileName(file)} seat {decider}: no on-screen control reached an answer");
                        try { await LoadSupportFixture(engine.Clone(), decider); await SettleAudit(); await SupportCapture("-finding-" + findings.Count); } catch (Exception e) { GD.Print($"DECISION_AUDIT_PROGRESS screenshot failed: {e.Message}"); }
                    }
                }
            foreach (var (key, how) in audited) GD.Print($"DECISION_AUDIT {key} :: {how}");
            foreach (var f in findings) GD.Print("DECISION_AUDIT_FINDING " + f);
            GD.Print($"DECISION_AUDIT audited {audited.Count} distinct decisions; findings {findings.Count}");
            if (findings.Count == 0) GD.Print("DECISION_AUDIT_PASS: every distinct decision in the corpus was answered through on-screen controls from the deciding seat.");
            GetTree().Quit(findings.Count == 0 ? 0 : 1);
        }
        catch (Exception e) { GD.PushError(e.ToString()); GetTree().Quit(1); }
    }

    // The client's own rule for the duel arena (RouteMatchDuel): a duel past acceptance and its pre-duel Reactions, or one whose record is still open.
    private bool ExpectsDuelScreen => (View.PendingDuel is not null || View.LastDuel is { Complete: false }) && View.PendingDuel?.Stage is not ("AwaitingAccept" or "Reaction");

    private const string IsolateDuel = "ISOLATE";

    private static bool Verbose => OS.GetEnvironment("L5R_DECISION_AUDIT_VERBOSE").Length > 0;

    private async Task SettleAudit()
    {
        for (var wait = 0; wait < 600 && (PresentationBusy || _session.Busy); wait++) await EventFrames(1);
        Render(); await EventFrames(6);
    }

    /// <summary>Tries the on-screen controls on fresh copies of the position, one control or two in turn, each followed by the Confirm / Proceed it leads to, until the engine accepts an
    /// answer (the match version moves). Returns how, or null.</summary>
    private async Task<string?> AnswerOnScreen(MatchEngine position, int seat)
    {
        // A window whose only answer is the pass is passed for the player in practice (MatchSession.StepPracticeReaction, issue #644): there is no opponent to bluff.
        if (position.QueryActions(seat).Where(a => a.Enabled && a.Type is not ("concede" or "wait")).ToArray() is [{ Type: "declineReaction" }]) return "passed automatically in practice (StepPracticeReaction): passing is the only answer";
        async Task<long> Fresh()
        {
            foreach (var open in GetTree().Root.FindChildren("*", "AcceptDialog", true, false).OfType<AcceptDialog>().Where(IsInstanceValid).ToArray()) open.QueueFree(); // a dialog an earlier attempt opened
            _ringDialog = null; _ringCancel = null;
            _eventDiscardId = null; _eventSelectionVersion = -1; _decisionSelection = null; _decisionVersion = -1; // selections kept for a match version: a reload keeps the version
            await EventFrames(2); await LoadSupportFixture(position.Clone(), seat); await SettleAudit();
            // A duel an earlier position opened stays only while this position is that duel (Main.Frontend.cs closes it the same way when leaving a match).
            if (MatchDuelOpen && (!ExpectsDuelScreen || View.LastDuel?.Id != _matchDuelId)) { RestoreMatchTable(); DisposeMatchDuel(); await EventFrames(6); await SettleAudit(); }
            // A screen that arrives by transition (the duel's), past its cinematic and the brief input cooldown after it.
            for (var wait = 0; wait < 600; wait += 10)
            {
                if (AuditButtons().FirstOrDefault(b => b.Text.Trim() == "Skip") is { } skip) skip.EmitSignal(BaseButton.SignalName.Pressed);
                else if (AuditRoutes().Count > 0 && (!ExpectsDuelScreen || MatchDuelOpen && !_matchDuelPreparing && _matchDuel is not null)) break;
                await EventFrames(10); await SettleAudit();
            }
            return View.Version;
        }
        async Task Do(Action act)
        {
            // An inspection dialog an earlier press opened (a card face) would stack under the next: closed first. A Ring dialog is part of the answer and stays.
            foreach (var open in GetTree().Root.FindChildren("*", "AcceptDialog", true, false).OfType<AcceptDialog>().Where(d => IsInstanceValid(d) && d.Visible && !ReferenceEquals(d, _ringDialog)).ToArray()) open.QueueFree();
            await EventFrames(2);
            try { act(); } catch (ObjectDisposedException) { } // a control an earlier step freed (a closed dialog's button): this route goes nowhere
            await EventFrames(6); await SettleAudit();
        }
        async Task<bool> ConfirmChain(long version)
        {
            for (var step = 0; step < 4 && View.Version == version; step++)
            {
                if (_ringDialog is { } dialog && RingDialogOpen) { await Do(() => dialog.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed)); continue; }
                var confirm = AuditButtons().FirstOrDefault(b => b.Name == "CommitAction" || AuditConfirm.IsMatch(b.Text.Trim()));
                if (confirm is null) break;
                await Do(() => confirm.EmitSignal(BaseButton.SignalName.Pressed));
            }
            return View.Version != version;
        }
        await Fresh();
        // The duel arena is entered by the client's duel flow (MatchDuelFlow), which follows one match: after other positions' duels in this process it may not open. Such a position is
        // audited again in a process of its own (tools/check-decision-audit-ui.sh), where it opens as in play.
        if (ExpectsDuelScreen && !(MatchDuelOpen && _matchDuel is not null)) return IsolateDuel;
        // Each control is named from the first look and found again by name on every fresh copy: a reload may draw them in a different order.
        var names = AuditRoutes().Select(r => r.Name).Distinct().Take(12).ToArray();
        if (Verbose) GD.Print($"DECISION_AUDIT_ROUTES busy={PresentationBusy}/{_session.Busy} pending={View.PendingChoice?.Type} priority={View.PriorityPlayerId} viewer={View.ViewerId}: {string.Join(" | ", names)}");
        (string Name, Action Act)? Find(string name) => AuditRoutes().FirstOrDefault(r => r.Name == name) is { Name: not null } r ? r : null;
        foreach (var name in names)
        {
            var version = await Fresh();
            if (Find(name) is not { } route) continue;
            await Do(route.Act);
            if (Verbose) GD.Print($"DECISION_AUDIT_TRY {name} -> version {View.Version} (was {version}); pending {View.PendingChoice?.Type}; now: {string.Join(" | ", AuditRoutes().Select(r => r.Name).Take(10))}; disabled: {string.Join(" | ", GetTree().Root.FindChildren("*", "Button", true, false).OfType<Button>().Where(b => b.IsVisibleInTree() && b.Disabled && b.Text.Length > 0).Select(b => b.Text).Take(6))}");
            if (View.Version != version || await ConfirmChain(version)) return name;
            var seconds = AuditRoutes().Select(r => r.Name).Distinct().Where(n => n != name).Take(6).ToArray();
            foreach (var second in seconds)
            {
                version = await Fresh();
                if (Find(name) is not { } again) break;
                await Do(again.Act); if (View.Version != version) return name;
                if (Find(second) is not { } next) continue;
                await Do(next.Act);
                if (View.Version != version || await ConfirmChain(version)) return name + " then " + second;
            }
        }
        return null;
    }
}
