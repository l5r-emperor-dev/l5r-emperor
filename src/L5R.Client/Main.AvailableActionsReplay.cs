using Godot;
using L5R.Core;
using System.Diagnostics;
using System.Text.Json;

namespace L5R.Client;

// Issue #1549 (Mendon, 2026-12-14): one of his long Kyuden Kitsune games replayed through the Action menu. Every command of his seat is begun from the menu where the menu offers it:
// the toggle is clicked, the menu is scrolled with the mouse wheel until the line shows, the line (or the menu's own pass button) is clicked; the recorded command is then submitted
// so the game follows his exactly. The opponent's commands are submitted as recorded. A command of his the menu does not offer is a finding. At each of his decisions the sidebar's
// cost is measured: Render() with the menu closed and open, the menu's rows alone, its node count and height, and memory over the game.
public partial class Main
{
    private sealed record AvailStep(int Index, int Version, string Type, string Phase, string? Pending, string Route, int Rows, int Lines, int Nodes, float MenuHeight, float ViewHeight,
        int WheelSteps, double RenderClosedMs, double RenderOpenMs, double RowsMs, int NodeCountClosed, int NodeCountOpen);

    private async Task CaptureAvailableReplay(int seat)
    {
        var root = OS.GetEnvironment("L5R_PROJECT_ROOT") is { Length: > 0 } r ? r : Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        var file = OS.GetEnvironment("L5R_AVAILABLE_REPLAY") is { Length: > 0 } f ? f : "practice-20261208-164520-262.json";
        var replay = JsonSerializer.Deserialize<ReplayRecord>(File.ReadAllBytes(Path.Combine(root, "replays", "games", file)), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var engine = MatchEngine.Setup(replay);
        await LoadSupportFixture(engine, seat);
        var steps = new List<AvailStep>(); var findings = new List<string>();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var managedStart = GC.GetTotalMemory(true); var staticStart = Performance.GetMonitor(Performance.Monitor.MemoryStatic); var nodesStart = (int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        long managedPeak = managedStart; double staticPeak = staticStart;
        var wall = Stopwatch.StartNew();
        for (var i = 0; i < replay.Commands.Length; i++)
        {
            var command = replay.Commands[i];
            await SettleReplay();
            if (engine.Version != command.ExpectedVersion) { findings.Add($"#{i}: the game is at version {engine.Version}, the command expects {command.ExpectedVersion}"); break; }
            if (command.PlayerId != seat || View.ViewerId != seat)
            {
                await _session.Submit(command);
                if (engine.Version == command.ExpectedVersion) { findings.Add($"#{i} {command.Type} (seat {command.PlayerId}): refused when submitted as recorded"); break; }
                continue;
            }
            var step = await MenuStep(i, command);
            steps.Add(step);
            if (step.Route.StartsWith("NOT IN MENU", StringComparison.Ordinal)) findings.Add($"#{i} v{command.ExpectedVersion} {command.Type} {CardName(command.CardId)} [{step.Phase}{(step.Pending is null ? "" : " / " + step.Pending)}]: {step.Route}");
            if (engine.Version == command.ExpectedVersion) await _session.Submit(command); // the draft (or nothing) did not act: his recorded command, as he made it
            if (engine.Version == command.ExpectedVersion) { findings.Add($"#{i} {command.Type}: refused when submitted as recorded"); break; }
            if (i % 10 == 0)
            {
                managedPeak = Math.Max(managedPeak, GC.GetTotalMemory(false)); staticPeak = Math.Max(staticPeak, Performance.GetMonitor(Performance.Monitor.MemoryStatic));
            }
        }
        await SettleReplay();
        _availableOpen = false; Render(); await EventFrames(10);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); await EventFrames(10);
        var managedEnd = GC.GetTotalMemory(true); var staticEnd = Performance.GetMonitor(Performance.Monitor.MemoryStatic); var nodesEnd = (int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        var orphans = (int)Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);

        // The frame cost of leaving the menu open: average process time over 60 frames, menu closed and open, at the final position.
        double FrameMs() => Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000;
        async Task<double> Frames(bool open) { _availableOpen = open; Render(); await EventFrames(10); var sum = 0.0; for (var k = 0; k < 60; k++) { await EventFrames(1); sum += FrameMs(); } return sum / 60; }
        var frameClosed = await Frames(false); var frameOpen = await Frames(true); _availableOpen = false; Render();

        var dir = Path.GetDirectoryName(_capturePath)!;
        File.WriteAllText(Path.Combine(dir, OS.GetEnvironment("L5R_AVAILABLE_BASELINE") == "1" ? "available-replay-baseline.json" : "available-replay-steps.json"), JsonSerializer.Serialize(steps, new JsonSerializerOptions { WriteIndented = true }));
        var mine = steps.Count; var viaMenu = steps.Count(s => s.Route.StartsWith("menu", StringComparison.Ordinal));
        string P(IEnumerable<double> xs) { var a = xs.OrderBy(x => x).ToArray(); return a.Length == 0 ? "-" : $"median {a[a.Length / 2]:0.00} ms, p95 {a[(int)(a.Length * .95)]:0.00} ms, max {a[^1]:0.00} ms"; }
        GD.Print($"AVAILABLE_REPLAY: {file}: {replay.Commands.Length} commands replayed to version {engine.Version} in {wall.Elapsed.TotalSeconds:0}s; final digest {(engine.Digest() == replay.FinalDigest ? "matches" : "DIFFERS")}");
        GD.Print($"AVAILABLE_REPLAY: his commands {mine}: begun from the menu {viaMenu}; by route: " + string.Join(", ", steps.GroupBy(s => s.Route.Split(':')[0]).Select(g => $"{g.Key} {g.Count()}")));
        GD.Print($"AVAILABLE_REPLAY: menu rows: max {steps.Max(s => s.Rows)} actions, {steps.Max(s => s.Lines)} lines, {steps.Max(s => s.Nodes)} nodes; height max {steps.Max(s => s.MenuHeight):0} px in a {steps.Max(s => s.ViewHeight):0} px view; wheel steps max {steps.Max(s => s.WheelSteps)}, total {steps.Sum(s => s.WheelSteps)}");
        GD.Print($"AVAILABLE_REPLAY: Render() menu closed: {P(steps.Select(s => s.RenderClosedMs))}");
        GD.Print($"AVAILABLE_REPLAY: Render() menu open:   {P(steps.Select(s => s.RenderOpenMs))}");
        GD.Print($"AVAILABLE_REPLAY: rows alone (paid on every Render, open or closed, for the count): {P(steps.Select(s => s.RowsMs))}");
        GD.Print($"AVAILABLE_REPLAY: scene nodes closed vs open: median +{steps.Select(s => s.NodeCountOpen - s.NodeCountClosed).OrderBy(x => x).ElementAt(steps.Count / 2)}, max +{steps.Max(s => s.NodeCountOpen - s.NodeCountClosed)} (of ~{steps.Max(s => s.NodeCountClosed)})");
        GD.Print($"AVAILABLE_REPLAY: frame process time at the end: closed {frameClosed:0.00} ms, open {frameOpen:0.00} ms");
        GD.Print($"AVAILABLE_REPLAY: memory: managed {managedStart / 1048576.0:0.0} -> peak {managedPeak / 1048576.0:0.0} -> end {managedEnd / 1048576.0:0.0} MB; Godot static {staticStart / 1048576.0:0.0} -> peak {staticPeak / 1048576.0:0.0} -> end {staticEnd / 1048576.0:0.0} MB; nodes {nodesStart} -> {nodesEnd}; orphan nodes {orphans}");
        foreach (var finding in findings) GD.Print("AVAILABLE_REPLAY_FINDING: " + finding);
        GD.Print(findings.Count == 0 ? "AVAILABLE_REPLAY_PASS" : $"AVAILABLE_REPLAY_DONE with {findings.Count} finding(s)");
        GetTree().Quit();
    }

    private string CardName(string? id) => id is null ? "" : FindCard(id)?.Definition?.Name ?? id;

    // One of his commands: open the menu with a click, measure, scroll to the matching line with the wheel and click it.
    private async Task<AvailStep> MenuStep(int index, GameCommand command)
    {
        // Measurements first, at this decision, before anything is drafted.
        _availableOpen = false; Render(); await EventFrames(2);
        var nodesClosed = (int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        var closed = TimeRender(); var rowsMs = Clock(() => AvailableRows(), 5);
        if (OS.GetEnvironment("L5R_AVAILABLE_BASELINE") == "1") // the control run: the menu is never opened, the command is played as recorded
            return new(index, (int)command.ExpectedVersion, command.Type, View.Phase.ToString(), View.PendingChoice?.Type, "baseline", 0, 0, 0, 0, 0, 0, closed, 0, rowsMs, nodesClosed, nodesClosed);
        await SupportClick(_availableToggle); await EventFrames(6);
        if (!_availableMenu.Visible) await SupportClick(_availableToggle);
        var open = TimeRender(); await EventFrames(4);
        var nodesOpen = (int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        var rows = AvailableRows();
        var lines = MenuLines();
        var menuHeight = _availableList.Size.Y; var viewHeight = _availableMenu.Size.Y;
        var nodes = Descendants(_availableList).Count();
        var phase = View.Phase.ToString(); var pending = View.PendingChoice?.Type;
        StepRecord Make(string route, int wheel) => new(route, wheel);

        StepRecord result;
        var match = lines.FirstOrDefault(l => SameAction(l.Option, command, exactCard: true)) ?? lines.FirstOrDefault(l => SameAction(l.Option, command, exactCard: false));
        if (match is not null)
        {
            var wheel = await WheelTo(match.Control);
            var before = View.Version;
            await SupportClick(match.Control); await EventFrames(6);
            var drafted = _chosen is { } c && c.Type == command.Type && c.CardId == match.Option.CardId;
            var acted = View.Version != before;
            result = Make(match.Turn ? $"menu button: {match.Label}" : drafted ? $"menu line: {match.Label}" : acted ? $"menu line acted: {match.Label}" : $"menu line, no draft: {match.Label}", wheel);
        }
        else
        {
            var offered = Actions.Where(a => a.Enabled && a.Command is not null && a.Type == command.Type).ToArray();
            var why = offered.Length == 0 ? $"the engine offers no enabled '{command.Type}' to this seat (answered elsewhere: a tray, the table, or a pick list)"
                : $"the engine offers '{command.Type}' ({offered.Length}: {string.Join(" | ", offered.Take(3).Select(a => a.Label))}) but no menu line matches";
            result = Make("NOT IN MENU: " + why, 0);
        }
        _availableOpen = false; _availableDraftAtOpen = null;
        return new(index, (int)command.ExpectedVersion, command.Type, phase, pending, result.Route, rows.Length, lines.Count, nodes, menuHeight, viewHeight, result.Wheel, closed, open, rowsMs, nodesClosed, nodesOpen);
    }

    private sealed record StepRecord(string Route, int Wheel);
    private sealed record MenuLine(Control Control, ActionOption Option, string Label, bool Turn);

    // Every clickable entry of the open menu: card lines (their option is the row's) and the turn buttons at the bottom.
    private List<MenuLine> MenuLines()
    {
        var lines = new List<MenuLine>();
        foreach (var panel in Descendants(_availableList).OfType<PanelContainer>().Where(p => p.HasMeta("available_option")))
        {
            var key = (int)panel.GetMeta("available_option");
            if (_availableOptions.TryGetValue(key, out var option)) lines.Add(new(panel, option, BattleActionText.WithoutIds(option.Label), false));
        }
        foreach (var button in Descendants(_availableList).OfType<Button>())
            if (Actions.FirstOrDefault(a => TurnTypes.Contains(a.Type) && a.Enabled && button.Text == a.Label) is { } option) lines.Add(new(button, option, option.Label, true));
        return lines;
    }

    private static bool SameAction(ActionOption option, GameCommand command, bool exactCard) =>
        option.Command is { } c && c.Type == command.Type && (TurnTypes.Contains(command.Type) || (c.AbilityId ?? option.AlternativeCost?.AbilityId) == command.AbilityId
            && (exactCard ? option.CardId == command.CardId : option.CardId is not null && command.CardId is not null));

    // Scrolls the menu with wheel notches over it until the control is wholly in view; returns the notches used.
    private async Task<int> WheelTo(Control control)
    {
        var steps = 0;
        for (; steps < 200; steps++)
        {
            var view = _availableMenu.GetGlobalRect(); var rect = control.GetGlobalRect();
            if (rect.Position.Y >= view.Position.Y - 1 && rect.End.Y <= view.End.Y + 1) break;
            var down = rect.Position.Y > view.Position.Y;
            var at = view.GetCenter();
            foreach (var pressed in new[] { true, false })
            {
                var wheel = new InputEventMouseButton { ButtonIndex = down ? MouseButton.WheelDown : MouseButton.WheelUp, Pressed = pressed, Position = at, GlobalPosition = at, Factor = 1 };
                wheel.SetMeta(CaptureMouseTag, true); GetViewport().PushInput(wheel, true);
            }
            await EventFrames(2);
        }
        return steps;
    }

    private double TimeRender() => Clock(Render, 3);
    private static double Clock(Action act, int times)
    {
        act(); // warm
        var sw = Stopwatch.StartNew(); for (var i = 0; i < times; i++) act(); return sw.Elapsed.TotalMilliseconds / times;
    }


    // Lets the presentation finish; a held beat (shown cards, a Proceed) is answered as a player would.
    private async Task SettleReplay()
    {
        for (var i = 0; i < 1500; i++)
        {
            if (!PresentationBusy && !PlayShowcaseBusy && !_session.Busy && !_playHeld) break;
            if (i % 60 == 59)
                foreach (var b in GetTree().Root.FindChildren("*", "Button", true, false).OfType<Button>().Where(b => b.IsVisibleInTree() && !b.Disabled && b.Text.Trim() is "Proceed" or "Continue" or "OK" or "Done"))
                    b.EmitSignal(BaseButton.SignalName.Pressed);
            await EventFrames(1);
        }
        await EventFrames(3);
    }
}
