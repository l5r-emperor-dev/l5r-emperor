using Godot;
using L5R.Core;
using System.Reflection;
using System.Text.Json;

namespace L5R.Client;

// Issue #1530: the card validation sweep, client layer (docs/audits/card-validation-brief.md, checks C1-C9). Run by tools/card-validation/run-client.sh, never by CI.
// For each card it builds the engine sweep's positions, asks the engine which options the card has there (the truth), then plays the card with real mouse clicks only: the card tile,
// the sidebar rows (performer, province, player, choice), legal target tiles, Gold sources and the confirm button. Internal methods are never called for the acting seat.
// What is checked against the engine's enabled options:
//   C1  every performer and target the engine allows is offered (a row or a highlighted tile); a play the engine allows can be started by a click on the card;
//   C2  every command field in which the engine's options differ was answered by a click before Confirm was enabled;
//   C3  a pending choice shows an instruction; the highlighted tiles are exactly the engine's legal targets;
//   C5  Cancel action is present at every step, and cancelling leaves the engine version unchanged and nothing drafted;
//   C6  the confirm button is in view; C8  the engine accepts what the client submits; C9  (from the native log, by run-client.sh) no error lines.
// Writes results-client.jsonl and findings-client.jsonl beside the engine layer's files; resumable (cases already recorded are skipped; a case that hangs past 60 s is recorded as HANG).
public partial class Main
{
    private string _sweepOut = "";
    private StreamWriter? _sweepResults, _sweepFindings;
    private int _sweepFindingSeq;
    private readonly HashSet<string> _sweepDone = new(StringComparer.Ordinal);
    private static readonly string[] SweepKeywords = ["Samurai", "Shugenja", "Courtier", "Scout", "Kensai", "Tactician", "Duelist", "Monk", "Magistrate", "Commander"];

    private async Task CaptureCardSweep(int seat)
    {
        _sweepOut = System.Environment.GetEnvironmentVariable("L5R_CARD_SWEEP_OUT") ?? ProjectSettings.GlobalizePath("res://../../artifacts/card-validation/client");
        System.IO.Directory.CreateDirectory(_sweepOut);
        var resultsPath = System.IO.Path.Combine(_sweepOut, "results-client.jsonl");
        var findingsPath = System.IO.Path.Combine(_sweepOut, "findings-client.jsonl");
        var progressPath = System.IO.Path.Combine(_sweepOut, "client-progress.txt");
        if (System.IO.File.Exists(resultsPath))
            foreach (var line in System.IO.File.ReadLines(resultsPath))
                try { using var doc = JsonDocument.Parse(line); _sweepDone.Add(doc.RootElement.GetProperty("case").GetString()!); } catch { }
        if (System.IO.File.Exists(findingsPath)) _sweepFindingSeq = System.IO.File.ReadLines(findingsPath).Count();
        _sweepResults = new System.IO.StreamWriter(resultsPath, append: true) { AutoFlush = true };
        _sweepFindings = new System.IO.StreamWriter(findingsPath, append: true) { AutoFlush = true };
        // A case begun by an earlier process and never finished hung or crashed that process.
        if (System.IO.File.Exists(progressPath) && System.IO.File.ReadAllText(progressPath).Trim() is { Length: > 0 } stale && !_sweepDone.Contains(stale))
        {
            var parts = stale.Split('|');
            var def = CardCatalog.Get(parts[0]);
            var f = SweepFinding("HANG", "S1", def, parts[1], parts[2], seat, "The client stopped responding during this case (no result in 60 s, or the process ended)", "A card's play finishes or can be cancelled.",
                "The previous client process ended inside this case; see the native log for its last lines.", ["Re-run this case alone with L5R_CARD_SWEEP_CARDS=" + parts[0]], "client:hang", "medium");
            SweepResult(stale, def, parts[1], parts[2], seat, new() { ["C9"] = "FAIL" }, "FAIL", [f], "The case hung or crashed the client");
        }
        var only = System.Environment.GetEnvironmentVariable("L5R_CARD_SWEEP_CARDS") is { Length: > 0 } list ? list.Split(',').ToHashSet(StringComparer.Ordinal) : null;
        var limit = int.TryParse(System.Environment.GetEnvironmentVariable("L5R_CARD_SWEEP_LIMIT"), out var n) ? n : int.MaxValue;
        var cards = SweepCards().Where(c => only is null || only.Contains(c.Id)).Take(limit).ToArray();
        GD.Print($"CARD_SWEEP_CLIENT: {cards.Length} card(s), seat {seat}, out {_sweepOut}");
        var count = 0;
        foreach (var def in cards)
        {
            foreach (var (placement, scene) in SweepPositions(def))
            {
                var position = $"{placement}/{scene}";
                var probeKey = $"{def.Id}|*|{position}|{seat}";
                if (_sweepDone.Contains(probeKey)) continue;
                System.IO.File.WriteAllText(progressPath, probeKey);
                GD.Print("CASE_BEGIN " + probeKey);
                var task = SweepCase(def, placement, scene, seat, probeKey);
                var started = Time.GetTicksMsec();
                while (!task.IsCompleted && Time.GetTicksMsec() - started < 60000) await EventFrames(5);
                if (!task.IsCompleted) { GD.Print("CASE_HANG " + probeKey); _sweepResults.Flush(); GetTree().Quit(3); return; } // the runner records it (progress file) and restarts
                if (task.Exception is { } ex)
                {
                    var inner = ex.InnerException ?? ex;
                    var f = SweepFinding("CRASH", "S1", def, "*", position, seat, "The client threw while the card was played", "Playing a card never throws.", inner.GetType().Name + ": " + inner.Message + " at " + string.Join(" < ", (inner.StackTrace ?? "").Split('\n').Take(4).Select(l => l.Trim())), [], "client:exception:" + inner.GetType().Name, "medium");
                    SweepResult(probeKey, def, "*", position, seat, new() { ["C9"] = "FAIL" }, "FAIL", [f], null);
                }
                GD.Print("CASE_END " + probeKey);
            }
            if (++count % 25 == 0) GD.Print($"CARD_SWEEP_CLIENT {count}/{cards.Length}");
        }
        System.IO.File.WriteAllText(progressPath, "");
        GD.Print("CARD_SWEEP_CLIENT_DONE");
        GD.Print("REACTION_FLOW_PASS: card sweep client layer finished");
        GetTree().Quit();
    }

    private static IEnumerable<CardDefinition> SweepCards()
    {
        var byName = CardCatalog.PlayableFromDecks.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var decked = new List<CardDefinition>();
        var path = ProjectSettings.GlobalizePath("res://Content/preloaded-decks.json");
        using (var doc = JsonDocument.Parse(System.IO.File.ReadAllText(path)))
            foreach (var deck in doc.RootElement.EnumerateArray())
                foreach (var entry in DeckFormat.Parse(deck.GetProperty("text").GetString()!).Entries)
                    if (byName.TryGetValue(entry.Name, out var d) && !decked.Contains(d)) decked.Add(d);
        if (System.Environment.GetEnvironmentVariable("L5R_CARD_SWEEP_DECKS_ONLY") == "1") return decked;
        return decked.Concat(CardCatalog.PlayableFromDecks.Except(decked).OrderBy(c => c.Type).ThenBy(c => c.Name, StringComparer.Ordinal));
    }

    private static IEnumerable<(string Placement, string Scene)> SweepPositions(CardDefinition def)
    {
        string[] placements = def.Type switch
        {
            CardType.Personality or CardType.Holding => ["in-play"],
            CardType.Strategy or CardType.Ring => ["hand"],
            CardType.Spell or CardType.Item or CardType.Follower => ["hand", "attached"],
            CardType.Region => ["region"],
            _ => []
        };
        foreach (var p in placements)
            foreach (var scene in new[] { "action-own-turn", "battle-attacker", "battle-defender", "engage-attacker", "engage-defender" })
                yield return (p, scene);
    }

    // The engine sweep's table (tests/L5R.Core.Tests/CardSweep/CardSweep.cs, Table), built on the same economy scenario.
    private static (MatchEngine Engine, string CardId)? SweepFixture(CardDefinition def, int owner, string placement, string scene)
    {
        var battle = scene.StartsWith("battle", StringComparison.Ordinal);
        var engage = scene.StartsWith("engage", StringComparison.Ordinal);
        var ownerAttacks = scene.EndsWith("attacker", StringComparison.Ordinal);
        var active = scene == "action-own-turn" ? owner : ownerAttacks ? owner : 1 - owner;
        var s = MatchEngine.CreateEconomyScenario().State;
        foreach (var p in s.Players) { foreach (var id in p.Hand.ToArray()) s.Cards.Remove(id); p.Hand.Clear(); }
        s.Phase = engage ? Phase.BattleSelection : battle ? Phase.Battle : Phase.Action;
        s.ActivePlayerId = active; s.PriorityPlayerId = battle && !ownerAttacks ? owner : active;
        s.PendingChoice = null;
        if (battle) { s.CurrentBattleProvince = 0; s.UnresolvedBattlefields = [0]; }
        if (engage) { s.CurrentBattleProvince = null; s.UnresolvedBattlefields = [0]; }
        var opp = 1 - owner;
        CardInstance? host = null;
        foreach (var side in new[] { owner, opp })
        {
            for (var i = 0; i < 2; i++)
            {
                var p = SupportFixtureCard(s, side == owner ? "training-lion-samurai" : "training-crane-samurai", side, battle || engage ? Zone.Battlefield : Zone.Home, battle || engage ? 0 : null);
                if (side == owner) { foreach (var k in SweepKeywords) p.GrantedKeywords.Add(new(k, "card-sweep", GrantDuration.Permanent)); host ??= p; }
            }
            var home = SupportFixtureCard(s, side == owner ? "training-lion-samurai" : "training-crane-samurai", side, Zone.Home);
            if (side == owner) foreach (var k in SweepKeywords) home.GrantedKeywords.Add(new(k, "card-sweep", GrantDuration.Permanent));
            for (var i = 0; i < 5; i++) SupportFixtureCard(s, "training-farm", side, Zone.Home);
            SupportFixtureCard(s, "training-costly-weapon", side, Zone.FateDiscard);
            SupportFixtureCard(s, "training-rally", side, Zone.FateDiscard);
            SupportFixtureCard(s, "training-lion-samurai", side, Zone.DynastyDiscard);
        }
        SupportFixtureCard(s, "oracle-l5r-10135", owner, Zone.Hand);
        if (battle || engage) foreach (var province in s.Players.SelectMany(p => p.Provinces).Where(p => p.Index == 0)) for (var i = 0; i < province.Reconnaissance.Length; i++) province.Reconnaissance[i] = true;
        SupportFixtureCard(s, "training-costly-weapon", owner, Zone.Hand);
        SupportFixtureCard(s, "training-rally", owner, Zone.Hand);
        SupportFixtureCard(s, "training-rally", opp, Zone.Hand);
        CardInstance card;
        switch (placement)
        {
            case "hand": card = SupportFixtureCard(s, def.Id, owner, Zone.Hand); break;
            case "attached": card = SupportFixtureCard(s, def.Id, owner, Zone.Attached, host!.ProvinceIndex); card.AttachedTo = host.Id; break;
            case "region":
                {
                    var province = s.Players[owner].Provinces.FirstOrDefault(p => !p.Destroyed);
                    if (province is null) return null;
                    card = SupportFixtureCard(s, def.Id, owner, Zone.Region, province.Index); province.RegionId = card.Id; break;
                }
            default:
                card = def.Type == CardType.Personality ? SupportFixtureCard(s, def.Id, owner, battle || engage ? Zone.Battlefield : Zone.Home, battle || engage ? 0 : null) : SupportFixtureCard(s, def.Id, owner, Zone.Home);
                break;
        }
        foreach (var c in s.Cards.Values) { if (c.Zone is Zone.Home or Zone.Battlefield or Zone.Stronghold) c.Bowed = false; if (c.Zone is Zone.FateDiscard or Zone.DynastyDiscard or Zone.Home or Zone.Battlefield or Zone.Attached) c.FaceUp = true; }
        MatchEngine e;
        try { e = (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [s])!; } catch { return null; }
        if (engage)
        {
            var attacker = ownerAttacks ? owner : opp;
            if (!e.Execute(new GameCommand("selectBattle", attacker, e.Version, Province: 0)).Accepted || e.State.PendingChoice?.Type != "engageReaction") return null;
            if (!ownerAttacks && e.State.PriorityPlayerId != owner) e.Execute(new GameCommand("declineReaction", e.State.PriorityPlayerId, e.Version));
            if (e.State.PendingChoice?.Type != "engageReaction" || e.State.PriorityPlayerId != owner) return null;
        }
        return (e, card.Id);
    }

    private static ActionOption[] SweepCardOptions(MatchEngine e, int owner, string cardId) =>
        e.QueryActions(owner).Where(o => o.Enabled && o.Command is not null && (o.CardId == cardId || o.Command.CardId == cardId || o.Command.AbilityId == "equip-battle" && o.TargetIds?.Contains(cardId) == true)).ToArray();

    // The printed action an option belongs to: its ability's UsageKey (one printed action split into catalogue entries shares one), else its ability id, else its type.
    private static string SweepActionKey(ActionOption o) => o.Command?.AbilityId is { } id && AbilityCatalog.All.TryGetValue(id, out var a) ? a.UsageKey ?? id : o.Command?.AbilityId ?? o.Type;

    private sealed class SweepWalk
    {
        public readonly HashSet<string> Steps = new(StringComparer.Ordinal); // the kinds of question answered by a click: performer, province, player, choice, target, action, reaction
        public readonly List<string> Clicks = [];
        public readonly List<string> Prompts = [];
        public bool CancelAlwaysOffered = true;
        public readonly HashSet<string> Changeable = new(StringComparer.Ordinal); // the kinds of question the sidebar showed controls for, answered or not
    }

    private async Task SweepCase(CardDefinition def, string placement, string scene, int seat, string probeKey)
    {
        var position = $"{placement}/{scene}";
        if (SweepFixture(def, seat, placement, scene) is not { } fx)
        {
            if (scene.StartsWith("engage", StringComparison.Ordinal)) { SweepResult(probeKey, def, "*", position, seat, new() { ["C1"] = "N/A" }, "PASS", [], "No Engage window reaches this seat here (no one can react to the engagement)"); return; }
            SweepResult(probeKey, def, "*", position, seat, new() { ["C1"] = "N/A" }, "BLOCKED", [], "No legal position could be built for this placement and timing"); return;
        }
        var truth = SweepCardOptions(fx.Engine, seat, fx.CardId);
        if (truth.Length == 0) { SweepResult(probeKey, def, "*", position, seat, new() { ["C1"] = "N/A" }, "PASS", [], "The engine offers this card nothing here (no click path needed)"); return; }
        var actions = truth.GroupBy(SweepActionKey).ToArray();
        // One walk to Cancel (C5), then one to Confirm (C8), for the first action the card's click starts; further actions are reached through the card's other entries.
        SweepResetPresentation();
        await LoadSupportFixture(fx.Engine, seat); await WaitReactionCapture(); await EventFrames(10);
        var cancelWalk = await SweepWalkOnce(def, fx.Engine, fx.CardId, seat, truth, position, probeKey, cancel: true);
        if (!cancelWalk.ReachedConfirm) return; // the walk stopped on a defect (recorded); a confirm walk would repeat it
        if (SweepFixture(def, seat, placement, scene) is not { } fx2) return;
        SweepResetPresentation();
        await LoadSupportFixture(fx2.Engine, seat); await WaitReactionCapture(); await EventFrames(10);
        await SweepWalkOnce(def, fx2.Engine, fx2.CardId, seat, SweepCardOptions(fx2.Engine, seat, fx2.CardId), position, probeKey, cancel: false, previous: cancelWalk.Walk);
        _ = actions;
    }

    // Between cases, as a new game would: a duel arena a previous case's play opened is closed, and nothing stays drafted or selected. Not an action for the player.
    private void SweepResetPresentation()
    {
        if (MatchDuelOpen) { RestoreMatchTable(); DisposeMatchDuel(); }
        _matchDuelFlow.Reset();
        _chosen = null; _playPrompt = null; _selected = null; _sources.Clear();
        foreach (var d in GetChildren().OfType<AcceptDialog>()) d.QueueFree(); // a question or pile view a previous case left open
        _closeFallenGallery?.Invoke(); // the fallen-cards gallery a click on a clan plaque opens
    }

    // A confirmation the play raises after its commit ("Pay 0 gold?"), answered by a click on its accept button as a player would.
    private async Task SweepAnswerDialogs(SweepWalk walk)
    {
        for (var i = 0; i < 3; i++)
        {
            var dialog = GetChildren().OfType<ConfirmationDialog>().FirstOrDefault(d => IsInstanceValid(d) && d.Visible);
            if (dialog is null) return;
            var ok = dialog.GetOkButton();
            walk.Clicks.Add($"dialog: {dialog.Title} > {ok.Text}");
            var p = (Vector2)dialog.Position + ok.GetGlobalRect().GetCenter() * dialog.ContentScaleFactor; // the dialog draws its content scaled (PresentDialog)
            void Push(InputEventMouse input) { input.SetMeta(CaptureMouseTag, true); GetViewport().PushInput(input, true); }
            Push(new InputEventMouseMotion { Position = p, GlobalPosition = p }); await EventFrames(3);
            Push(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left, Pressed = true });
            Push(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = MouseButton.Left, Pressed = false }); await EventFrames(10);
            if (IsInstanceValid(dialog) && dialog.Visible) { walk.Clicks.Add("dialog did not take the click"); return; }
        }
    }

    private Button[] SweepButtons(Node root, Func<Button, bool> pick) => StabilizationButtons(root).Where(b => IsInstanceValid(b) && b.IsVisibleInTree() && pick(b)).ToArray();
    private static bool HasMeta(Button b, string meta) => b.HasMeta(meta);

    private Button? SweepConfirm() => SweepButtons(_decisionActions, b => !b.Disabled && b.Name != "FlowBack" && !b.Text.StartsWith("Cancel", StringComparison.Ordinal) && !b.Text.Contains("Back", StringComparison.Ordinal)
        && !b.Text.StartsWith("Review", StringComparison.Ordinal) && !b.Text.StartsWith("Inspect", StringComparison.Ordinal) && b.Text.Trim().Length > 0 && b.GetMetaList().Count == 0).FirstOrDefault()
        ?? SweepButtons(_inspector, b => !b.Disabled && b.Text is "Confirm play" or "Play Reaction" or "Resolve Reaction").FirstOrDefault();
    private Button? SweepCancel() => SweepButtons(_decisionActions, b => b.Text.StartsWith("Cancel", StringComparison.Ordinal)).LastOrDefault() ?? SweepButtons(_inspector, b => b.Text.StartsWith("Cancel", StringComparison.Ordinal)).LastOrDefault();

    private async Task<(SweepWalk Walk, bool ReachedConfirm)> SweepWalkOnce(CardDefinition def, MatchEngine engine, string cardId, int seat, ActionOption[] truth, string position, string probeKey, bool cancel, SweepWalk? previous = null)
    {
        var walk = new SweepWalk();
        var checks = new Dictionary<string, string>(StringComparer.Ordinal) { ["C4"] = "NOT_RUN", ["C7"] = seat == 0 ? "NOT_RUN" : "PASS" };
        var findings = new List<string>();
        var version = engine.Version;
        var repro = new List<string> { $"Position {position}, seat {seat}", "Click the card" };
        string actionKey = "*";
        void Fail(string code, string severity, string title, string exp, string actual, string cls, string confidence = "high")
        {
            checks[code] = "FAIL";
            var shot = $"shots/{def.Id}.{position.Replace('/', '.')}.s{seat}.{code}.png";
            try { System.IO.Directory.CreateDirectory(System.IO.Path.Combine(_sweepOut, "shots")); GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_sweepOut, shot)); } catch { shot = ""; }
            actual += $" [state: busy={_session.Busy} presentation={PresentationBusy} held={_playHeld} pending={View.PendingChoice?.Type} priority={View.PriorityPlayerId} viewer={View.ViewerId} phase={View.Phase} screenshot={shot}]";
            findings.Add(SweepFinding(code, severity, def, actionKey, position, seat, title, exp, actual, [.. repro, .. walk.Clicks], cls, confidence));
        }
        void Pass(string code) => checks.TryAdd(code, "PASS");

        // Start: the card itself, as a player clicks it (its visible edge when it lies under another card).
        var tile = _tiles.FirstOrDefault(t => t.Card.Id == cardId);
        if (tile is null && FindCard(cardId) is null) { Fail("C1", "S2", "The card is not on the table or in the hand", "The card can be clicked.", "No tile for the card.", "client:card-not-shown"); return (walk, Done(false)); }
        if (tile is not null) { await SweepClickCard(tile); walk.Clicks.Add("card"); await EventFrames(10); } // a card on the table by a visible part (an attachment's edge)
        var pickedRows = new HashSet<string>(StringComparer.Ordinal);
        var paid = 0;
        Button? confirm = null;
        for (var step = 0; step < 18; step++)
        {
            if (engine.Version != version && walk.Clicks.LastOrDefault()?.StartsWith("start", StringComparison.Ordinal) != true) { Fail("C5", "S2", "The play was submitted without a confirm", "A play is confirmed by the player.", $"Engine version moved after: {string.Join(" > ", walk.Clicks)}", "client:submitted-without-confirm"); return (walk, Done(false)); }
            if (_chosen?.Command?.AbilityId is not null || _chosen?.Type is not null) actionKey = _chosen.Command?.AbilityId is { } aid && AbilityCatalog.All.TryGetValue(aid, out var ad) ? ad.UsageKey ?? aid : _chosen.Command?.AbilityId ?? _chosen.Type;
            var instruction = string.Join(" ", StabilizationLabels(_inspector).Concat(StabilizationLabels(_sidebarHeader)).Where(t => t.Contains("hoose", StringComparison.Ordinal) || t.Contains("Select", StringComparison.Ordinal) || t.Contains("CHOOSE", StringComparison.Ordinal)).Take(2));
            if (instruction.Length > 0 && !walk.Prompts.Contains(instruction)) walk.Prompts.Add(instruction);
            if (_chosen is not null && SweepCancel() is null) walk.CancelAlwaysOffered = false;

            var blocks = SweepButtons(_inspector, b => !b.Disabled && HasMeta(b, "action_text_block"));
            var playPrompt = SweepButtons(_decisionActions, b => !b.Disabled && b.Text == "Confirm play").FirstOrDefault();
            var reactions = SweepButtons(_inspector, b => !b.Disabled && HasMeta(b, "reaction_ability") && (!b.HasMeta("reaction_card") || b.GetMeta("reaction_card").AsString() == cardId));
            var performers = SweepButtons(_inspector, b => !b.Disabled && HasMeta(b, "performer_row"));
            var provinces = SweepButtons(_inspector, b => !b.Disabled && (HasMeta(b, "province_set_row") || HasMeta(b, "province_target_row") || HasMeta(b, "movement_province")));
            var players = SweepButtons(_inspector, b => !b.Disabled && HasMeta(b, "player_row"));
            var choices = SweepButtons(_inspector, b => !b.Disabled && (HasMeta(b, "choice_row") || HasMeta(b, "alternative_cost_group"))).Concat(SweepButtons(_decisionActions, b => !b.Disabled && b.Text.StartsWith("Review cost", StringComparison.Ordinal))).ToArray();
            var payments = SweepButtons(_inspector, b => !b.Disabled && HasMeta(b, "payment_source_id")).Concat(SweepButtons(_root, b => !b.Disabled && b.Text.StartsWith("Bow this card:", StringComparison.Ordinal))).Distinct().ToArray();
            var legalTiles = _tiles.Where(t => IsInstanceValid(t) && t.LegalTarget).Select(t => t.Card.Id).Distinct().ToArray();
            var reactionPerformerRows = SweepButtons(_inspector, b => HasMeta(b, "choice_card") && b.GetParent()?.Name == "ReactionPerformerPicker");
            if (performers.Length > 0 || reactionPerformerRows.Length > 1 || SweepButtons(_inspector, b => b.HasMeta("reaction_performer") && b.GetMeta("reaction_performer").AsString().Length > 0).Select(b => b.GetMeta("reaction_performer").AsString()).Distinct().Count() > 1) walk.Changeable.Add("performer");
            if (provinces.Length > 0) walk.Changeable.Add("province");
            if (players.Length > 0) walk.Changeable.Add("player");
            if (choices.Length > 0 || reactions.Length > 1) walk.Changeable.Add("choice");
            if (legalTiles.Length > 0) walk.Changeable.Add("target");
            confirm = SweepConfirm();
            if (confirm is not null && confirm.Text is "Confirm play") confirm = null; // the play prompt starts the draft; it is not the commit

            if (_chosen is null && blocks.Length > 0) { await SweepPress(blocks[0], walk, "action"); continue; }
            if (_chosen is null && playPrompt is not null)
            {
                if (cancel) { confirm = playPrompt; break; } // "Play this card?": its Confirm play is the commit when nothing else is asked; Cancel is tested here
                await SweepPress(playPrompt, walk, "start");
                if (engine.Version != version) { Pass("C8"); Pass("C2"); return (walk, Done(true)); } // submitted: it was the commit
                continue;
            }
            if (_chosen is null && reactions.Length > 0) { await SweepPress(reactions[0], walk, "reaction"); continue; }
            if (_chosen is null && confirm is null)
            {
                // The card was selected; its actions are listed in the sidebar (AddCardActions): press the entry whose label begins one of the engine's options.
                var entry = SweepButtons(_inspector, b => !b.Disabled && b.GetMetaList().Count == 0 && (b.Text.StartsWith(def.Name, StringComparison.Ordinal) && !b.Text.StartsWith("Inspect", StringComparison.Ordinal)
                    || b.Text.StartsWith("Use ", StringComparison.Ordinal) && b.Text.EndsWith(" ability…", StringComparison.Ordinal) /* issue #1536: a Region's or Celestial's ability (RenderSupportActions) */ || truth.Any(o => b.Text.Length > 6 && (o.Label.StartsWith(b.Text[..Math.Min(18, b.Text.Length)], StringComparison.Ordinal) || b.Text.Contains(o.Label[..Math.Min(18, o.Label.Length)], StringComparison.Ordinal))))).FirstOrDefault();
                if (entry is not null && !pickedRows.Contains("entry:" + entry.Text)) { pickedRows.Add("entry:" + entry.Text); await SweepPress(entry, walk, "entry"); continue; }
                Fail("C1", "S2", "No click path from the card to its play", "Every play the engine allows starts from a click on the card or its sidebar entry (brief C1).",
                    $"After clicking the card nothing was drafted or offered. Selected: {_selected?.Id ?? "nothing"} (card {cardId}). Sidebar buttons: {string.Join(" | ", SweepButtons(_inspector, b => !b.Disabled).Select(b => b.Text.Split('\n')[0]).Take(8))}. Engine offers: {string.Join(" | ", truth.Take(3).Select(o => o.Label))}", "client:no-click-path");
                return (walk, Done(false));
            }
            // C1: the performers offered are every performer the engine allows for this printed action.
            if (performers.Length > 0 && !walk.Steps.Contains("performer"))
            {
                var offered = performers.Select(b => b.GetMeta("performer_row").AsString()).ToHashSet(StringComparer.Ordinal);
                var allowed = SweepEngineValues(truth, actionKey, o => o.Command!.PerformerId);
                var missing = allowed.Except(offered).ToArray();
                if (missing.Length > 0) Fail("C1", "S2", "A performer the engine allows is not offered", "Every legal performer can be chosen by a click (brief C1; #1521).",
                    $"Not offered: {string.Join(", ", missing.Select(SweepName))}; offered: {string.Join(", ", offered.Select(SweepName))}", "client:performer-not-offered");
                else Pass("C1");
                await SweepPress(performers[^1], walk, "performer"); continue; // the last row: a first row is what a default would pick
            }
            if (provinces.Length > 0 && (confirm is null || !walk.Steps.Contains("province")))
            {
                var next = provinces.FirstOrDefault(b => !b.Text.StartsWith("✓", StringComparison.Ordinal) && pickedRows.Add("province:" + b.Text));
                if (next is not null) { await SweepPress(next, walk, "province"); continue; }
            }
            if (players.Length > 0 && !walk.Steps.Contains("player")) { await SweepPress(players[^1], walk, "player"); continue; }
            if (choices.Length > 0 && !walk.Steps.Contains("choice")) { await SweepPress(choices[0], walk, "choice"); continue; }
            if (_chosen is { TargetIds.Length: > 0 } drafted && drafted.Command?.TargetId is null && drafted.Command?.CardIds is not { Length: > 0 } && legalTiles.Length > 0 && !walk.Steps.Contains("target"))
            {
                // C1/C3: the highlighted tiles are the engine's legal targets for this draft.
                var allowed = SweepEngineValues(truth, actionKey, o => o.TargetIds ?? []).ToHashSet(StringComparer.Ordinal);
                var unlit = allowed.Where(id => _tiles.Any(t => t.Card.Id == id)).Except(legalTiles).ToArray();
                var lightable = allowed.Concat(SweepEngineValues(truth, actionKey, o => o.Command!.PerformerId)).Concat(SweepEngineValues(truth, actionKey, o => (o.Slots ?? []).SelectMany(sl => sl.CardIds))).Append(cardId).ToHashSet(StringComparer.Ordinal);
                var extra = legalTiles.Except(lightable).Except(drafted.TargetIds ?? []).ToArray();
                if (unlit.Length > 0) Fail("C3", "S3", "A legal target is not highlighted", "Every legal answer is highlighted on the table (brief C3).", $"Not lit: {string.Join(", ", unlit.Select(SweepName))}", "client:target-not-lit", "medium");
                else if (extra.Length > 0) Fail("C3", "S3", "A card that is not a legal target is highlighted", "Nothing illegal is highlighted (brief C3).", $"Lit but not legal: {string.Join(", ", extra.Select(SweepName))}", "client:illegal-target-lit", "medium");
                else Pass("C3");
                var pick = _tiles.First(t => t.Card.Id == legalTiles[^1]);
                await SweepClickCard(pick); walk.Steps.Add("target"); walk.Clicks.Add("target " + SweepName(pick.Card.Id)); await EventFrames(10); continue;
            }
            if (confirm is null)
            {
                var candidates = (_chosen?.TargetIds ?? []).Concat(legalTiles).Where(id => _tiles.Any(t => t.Card.Id == id) && pickedRows.Add("tile:" + id)).ToArray();
                var tray = SweepButtons(_root, b => !b.Disabled && HasMeta(b, "candidate_key") && pickedRows.Add("tray:" + b.GetMeta("candidate_key").AsString())).FirstOrDefault();
                if (candidates.Length > 0) { var t = _tiles.First(x => x.Card.Id == candidates[0]); await SweepClickCard(t); walk.Steps.Add("target"); walk.Clicks.Add("target " + SweepName(t.Card.Id)); await EventFrames(10); continue; }
                if (tray is not null) { await SweepPress(tray, walk, "target"); continue; }
                var listRow = SweepButtons(_inspector, b => !b.Disabled && HasMeta(b, "choice_card") && b.GetParent()?.Name != "ReactionPerformerPicker" && !b.Text.StartsWith("✓", StringComparison.Ordinal)
                    && pickedRows.Add("row:" + b.GetMeta("choice_card").AsString() + b.Text)).FirstOrDefault();
                if (listRow is not null) { await SweepPress(listRow, walk, "target"); continue; } // a target listed in the sidebar (a card in a discard pile has no table tile)
                var group = SweepButtons(_inspector, b => !b.Disabled && HasMeta(b, "slot") && pickedRows.Add("slot:" + b.GetMeta("slot").AsString())).FirstOrDefault();
                if (group is not null) { await SweepPress(group, walk, "target"); continue; } // a multi-target group opened from the sidebar, then its cards are clicked
            }
            if (confirm is null && payments.Length > paid) { await SweepPress(payments[paid++], walk, "payment"); continue; }
            if (confirm is null && _chosen is not null)
            {
                // A decision chooser's answers ("How do you pay?": Bow him / Discard the Imperial Favor) are plain buttons: the first not yet tried.
                var plain = SweepButtons(_inspector, b => !b.Disabled && b.GetMetaList().Count == 0 && b.Text.Trim().Length > 0 && !b.Text.StartsWith("Inspect", StringComparison.Ordinal) && !b.Text.StartsWith("Play instead", StringComparison.Ordinal)
                    && pickedRows.Add("plain:" + b.Text)).FirstOrDefault();
                if (plain is not null) { await SweepPress(plain, walk, "choice"); continue; }
            }
            break;
        }
        if (confirm is null)
        {
            Fail("C1", "S2", "The draft cannot be completed by clicks", "A play the engine allows can be completed with clicks (brief C1).",
                $"No enabled confirm after: {string.Join(" > ", walk.Clicks)}. Sidebar: {string.Join(" | ", SweepButtons(_decisionActions, _ => true).Select(b => b.Text + (b.Disabled ? " (disabled)" : "")))}. Notice: {_notice.Text}", "client:draft-cannot-complete", "medium");
            return (walk, Done(false));
        }
        // C2: every field in which the engine's options for this printed action differ was answered by a click.
        var related = truth.Where(o => SweepActionKey(o) == actionKey || actionKey == "*").ToArray();
        var covered = new Dictionary<string, string[]>
        {
            ["PerformerId"] = ["performer"],
            ["TargetId"] = ["target", "reaction"],
            ["CardIds"] = ["target"],
            ["Selections"] = ["target"],
            ["TargetPlayerId"] = ["player", "province"],
            ["Province"] = ["province"],
            ["Provinces"] = ["province"],
            ["Choice"] = ["choice", "action"],
            ["CostOption"] = ["choice"],
            ["DeckPosition"] = ["choice", "action"],
            ["CreatedCard"] = ["choice", "action"]
        };
        var unasked = new List<string>(); var defaulted = new List<string>();
        foreach (var (field, steps) in covered)
        {
            var values = related.SelectMany(o => SweepFieldValues(o, field)).Distinct(StringComparer.Ordinal).ToArray();
            if (values.Length <= 1 || steps.Any(walk.Steps.Contains)) continue;
            (steps.Any(walk.Changeable.Contains) ? defaulted : unasked).Add($"{field} ({values.Length} legal values)");
        }
        if (unasked.Count > 0) Fail("C2", "S2", "The client chose for the player, with no way to choose", "When the engine offers several answers the player is asked and clicks one before Confirm (brief C2; #1520).",
            $"Confirm was enabled with no click for, and no control to choose: {string.Join(", ", unasked)}. Clicks: {string.Join(" > ", walk.Clicks)}", "client:chosen-for-player:" + string.Join("+", unasked.Select(u => u.Split(' ')[0])));
        else if (defaulted.Count > 0) Fail("C2", "S3", "An answer is pre-chosen and Confirm is enabled before the player chooses", "The player clicks an answer before Confirm is enabled, unless a documented default applies (brief C2).",
            $"Pre-chosen (changeable, but confirmable at once): {string.Join(", ", defaulted)}. Clicks: {string.Join(" > ", walk.Clicks)}", "client:defaulted-for-player:" + string.Join("+", defaulted.Select(u => u.Split(' ')[0])), "medium");
        else Pass("C2");
        if (walk.Prompts.Count == 0 && walk.Steps.Overlaps(["performer", "province", "player", "target", "choice"]))
            Fail("C3", "S3", "A choice was asked with no instruction", "A pending choice says what to choose (brief C3).", $"Steps {string.Join(",", walk.Steps)} showed no 'choose' text", "client:no-instruction", "medium");
        else Pass("C3");
        // C6: the confirm button is in view.
        var viewport = GetViewport().GetVisibleRect();
        if (!viewport.Encloses(confirm.GetGlobalRect())) Fail("C6", "S3", "The confirm button is out of view", "Confirm is visible without scrolling (brief C6).", $"Confirm '{confirm.Text}' at {confirm.GetGlobalRect()}", "client:confirm-out-of-view", "medium");
        else Pass("C6");
        if (cancel)
        {
            if (!walk.CancelAlwaysOffered) Fail("C5", "S3", "Cancel action was missing at a step", "Cancel action is present below Confirm at every step (brief C5).", $"Steps: {string.Join(" > ", walk.Clicks)}", "client:cancel-missing", "medium");
            var cancelButton = SweepCancel();
            if (cancelButton is null) Fail("C5", "S3", "No Cancel with the draft ready", "Cancel action is offered (brief C5).", "None found", "client:cancel-missing");
            else
            {
                await SweepPress(cancelButton, walk, "cancel");
                await EventFrames(10);
                if (engine.Version != version || _chosen is not null || _playPrompt is not null) Fail("C5", "S2", "Cancel did not cancel", "Cancel leaves the engine unchanged and nothing drafted (brief C5).", $"version moved={engine.Version != version}, draft left={_chosen?.Label}", "client:cancel-ineffective");
                else Pass("C5");
            }
        }
        else
        {
            var confirmText = confirm.Text; // the button is freed when the sidebar redraws after the click
            await SweepPress(confirm, walk, "confirm");
            await SweepAnswerDialogs(walk);
            try { await WaitReactionCapture(); } catch (Exception) { } // a play that opens its own panel (Scouting the Pass: look at two cards) waits for the player: the engine's version says whether it was taken
            await EventFrames(20);
            if (engine.Version == version) Fail("C8", "S2", "The engine refused what the client submitted", "Nothing the client offers enabled is refused (brief C8).", $"Pressed '{confirmText}'; nothing happened. Notice: {_notice.Text}", "client:submission-refused");
            else Pass("C8");
        }
        return (walk, Done(true));

        bool Done(bool reached)
        {
            // Issue #1538: a play that leaves its own trait holding a Reaction window (a trait without "may") keeps a picture of the held window as evidence.
            if (_decisionActions.FindChild("ReactionDeclineHeld", true, false) is Label held)
            {
                var shot = $"shots/{def.Id}.{position.Replace('/', '.')}.s{seat}.held.png";
                try { System.IO.Directory.CreateDirectory(System.IO.Path.Combine(_sweepOut, "shots")); GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_sweepOut, shot)); } catch { }
                GD.Print($"CARD_SWEEP_HELD {def.Id} {position}: {held.Text}");
            }
            Record(); return reached;
        }
        string Record()
        {
            checks.TryAdd("C9", "NOT_RUN");
            var status = checks.Values.Contains("FAIL") ? "FAIL" : "PASS";
            var key = cancel ? probeKey + "|cancel" : probeKey;
            if (!cancel) _sweepDone.Add(probeKey);
            SweepResult(key, def, actionKey, position, seat, checks, status, findings, null, walk);
            return key;
        }
    }

    // A card on the table by a visible part (an attachment lies under its wielder), else its centre, as a player would click it.
    private async Task SweepClickCard(CardTile tile)
    {
        if (tile.Card.Zone != Zone.Hand)
            try { await SupportClick(tile, reachable: true); return; } catch (Exception) { } // no separately visible part: the card is on top
        await SupportClick(tile);
    }

    private async Task SweepPress(Button b, SweepWalk walk, string kind)
    {
        walk.Clicks.Add($"{kind}: {b.Text.Split('\n')[0]}");
        if (kind is not ("start" or "entry" or "payment" or "cancel" or "confirm")) walk.Steps.Add(kind);
        if (kind == "entry") walk.Steps.Add("action"); // a sidebar entry per variant ("· compare against Force") is the answer to that choice
        // The sidebar can redraw between finding a button and clicking it; the walk then looks again on its next step.
        if (!IsInstanceValid(b)) { walk.Clicks.Add("(redrawn before the click)"); await EventFrames(5); return; }
        try { await SupportClick(b); } catch (ObjectDisposedException) { walk.Clicks.Add("(redrawn during the click)"); }
        await EventFrames(10);
    }

    private static IEnumerable<string> SweepEngineValues(ActionOption[] truth, string actionKey, Func<ActionOption, string?> value) =>
        truth.Where(o => SweepActionKey(o) == actionKey || actionKey == "*").Select(value).OfType<string>().Distinct(StringComparer.Ordinal);
    private static IEnumerable<string> SweepEngineValues(ActionOption[] truth, string actionKey, Func<ActionOption, IEnumerable<string>> values) =>
        truth.Where(o => SweepActionKey(o) == actionKey || actionKey == "*").SelectMany(values).Distinct(StringComparer.Ordinal);

    // The values one option allows for a command field: a TargetId field ranges over the option's TargetIds (the player picks among them), the others are the command's own.
    private static IEnumerable<string> SweepFieldValues(ActionOption o, string field)
    {
        var c = o.Command!;
        switch (field)
        {
            case "TargetId": foreach (var t in o.TargetIds ?? (c.TargetId is { } one ? [one] : [])) yield return t; break;
            case "PerformerId": if (c.PerformerId is { } p) yield return p; break;
            case "TargetPlayerId": if (c.TargetPlayerId is { } tp) yield return tp.ToString(); break;
            case "Province": if (c.Province is { } pr) yield return pr.ToString(); break;
            case "Provinces": if (c.Provinces is { } ps) yield return string.Join(",", ps.Order()); break;
            case "Choice": if (c.Choice is { } ch) yield return ch; break;
            case "CostOption": if (c.CostOption is { } co) yield return co.ToString()!; break;
            case "CardIds": if (c.CardIds is { Length: > 0 } ids) yield return string.Join(",", ids); break;
            case "Selections": if (c.Selections is { } sel) yield return JsonSerializer.Serialize(sel); break;
            case "DeckPosition": if (c.DeckPosition is { } dp) yield return dp; break;
            case "CreatedCard": if (c.CreatedCard is { } cc) yield return cc; break;
        }
    }

    private string SweepName(string id) => FindCard(id)?.Definition?.Name is { } name ? $"{name} ({id})" : id;
    private IEnumerable<string> StabilizationLabels(Node root) => root.FindChildren("*", "Label", true, false).OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text);

    private void SweepResult(string key, CardDefinition def, string ability, string position, int seat, Dictionary<string, string> checks, string status, List<string> findings, string? note, SweepWalk? walk = null)
    {
        var run = System.IO.Path.GetFileName(_sweepOut.TrimEnd('/'));
        _sweepResults!.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["run"] = run,
            ["case"] = key,
            ["card_id"] = def.Id,
            ["card"] = def.Name,
            ["type"] = def.Type.ToString(),
            ["ability"] = ability,
            ["timing"] = AbilityCatalog.All.TryGetValue(ability, out var a) ? a.Timing : null,
            ["position"] = position,
            ["seat"] = seat,
            ["layer"] = "client",
            ["expected"] = "Every play the engine allows here can be made by clicks, each choice is asked, Cancel and Confirm work (brief C1-C9).",
            ["checks"] = checks,
            ["status"] = status,
            ["findings"] = findings,
            ["fixture"] = "generic",
            ["note"] = note,
            ["clicks"] = walk?.Clicks,
            ["prompts"] = walk?.Prompts,
            ["resolution"] = $"{GetViewport().GetVisibleRect().Size.X}x{GetViewport().GetVisibleRect().Size.Y}"
        }));
    }

    private string SweepFinding(string code, string severity, CardDefinition def, string ability, string position, int seat, string title, string expected, string actual, List<string> repro, string classKey, string confidence)
    {
        var id = $"FC-{++_sweepFindingSeq:D6}";
        _sweepFindings!.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = id,
            ["code"] = code,
            ["severity"] = severity,
            ["card_id"] = def.Id,
            ["card"] = def.Name,
            ["ability"] = ability,
            ["position"] = position,
            ["seat"] = seat,
            ["layer"] = "client",
            ["title"] = title,
            ["expected"] = expected,
            ["actual"] = actual,
            ["rule_ref"] = "Printed text; docs/audits/card-validation-brief.md",
            ["repro"] = repro.ToArray(),
            ["evidence"] = new { clicks = repro.ToArray() },
            ["class_key"] = classKey,
            ["also_affects"] = Array.Empty<string>(),
            ["confidence"] = confidence
        }));
        GD.Print($"CARD_SWEEP_FINDING {id} {code} {def.Name} {title}");
        return id;
    }
}
