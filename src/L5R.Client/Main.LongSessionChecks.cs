using Godot;
using L5R.AI;
using L5R.Core;

namespace L5R.Client;

// Issue #1394, work package 3 (the client over a long session): measurements and native checks.
//   --perf=games [--perf-games=N]  plays N complete practice games in one process (both seats by the Contender, one move a frame), starting each as the menu does, and after each game
//                                  prints PERF_GAME with memory, nodes, objects and texture memory after a full collection: what grows from game to game.
//   --perf=menu-behind             a practice is open, then the main menu is shown over it: PERF lines measure what the hidden table still costs.
//   --capture-mode=published-long-session   C1, C2, C3: dialogs closed with Escape are freed, a "Barred by" dialog closed with Escape lets the next one show, and a seat switched in a duel
//                                  does not leave later quick-start matches without their bot. Prints LONG_SESSION_PASS or LONG_SESSION_FAIL with the findings.
public partial class Main
{
    private int _perfGamesWanted = 5, _perfGamesDone;
    private bool _perfMenuShown;

    private void StartPerfExtras(string scenario)
    {
        foreach (var arg in OS.GetCmdlineUserArgs()) if (arg.StartsWith("--perf-games=")) _perfGamesWanted = int.Parse(arg[13..], System.Globalization.CultureInfo.InvariantCulture);
        if (scenario == "games") PrintGameMemory(0);
        if (scenario == "games" && OS.GetCmdlineUserArgs().Contains("--perf-varied")) { var d = PreloadedDecks.Embedded(); ResetMatchPresentation(); _session.StartCustomPractice(DeckFormat.Parse(d[^1].Text), DeckFormat.Parse(d[^2].Text)); _session.AllowIdleBattlePasses(); EnterTable(); }
    }

    private void PrintGameMemory(int games)
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var proc = System.Diagnostics.Process.GetCurrentProcess(); proc.Refresh();
        GD.Print($"PERF_GAME games={games} rss_mb={proc.WorkingSet64 / 1048576.0:0} managed_mb={GC.GetTotalMemory(true) / 1048576.0:0.0} nodes={Performance.GetMonitor(Performance.Monitor.ObjectNodeCount):0} " +
                 $"orphan_nodes={Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount):0} objects={Performance.GetMonitor(Performance.Monitor.ObjectCount):0} resources={Performance.GetMonitor(Performance.Monitor.ObjectResourceCount):0} " +
                 $"tex_mb={Performance.GetMonitor(Performance.Monitor.RenderTextureMemUsed) / 1048576:0} vram_mb={Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576:0} main_children={GetChildCount()}");
    }

    /// <summary>Called every frame in the games and menu-behind scenarios; returns true when it handled the frame.</summary>
    private bool ProcessPerfExtras()
    {
        if (_perfScenario == "menu-behind")
        {
            if (!_perfMenuShown && _perfClock > 2) { _perfMenuShown = true; ShowMainMenu(); GD.Print("PERF_NOTE the main menu is now shown over the open practice"); }
            return false;
        }
        if (_perfScenario != "games" || _session.Snapshot is null) return false;
        if (View.WinnerId is not null)
        {
            _perfGamesDone++;
            PrintGameMemory(_perfGamesDone);
            if (_perfGamesDone >= _perfGamesWanted) { GD.Print("PERF_GAMES_DONE"); GetTree().Quit(); return true; }
            ShowMainMenu();
            if (OS.GetCmdlineUserArgs().Contains("--perf-varied"))
            {
                // A different pair of shipped decks each game, so the card faces the table loads vary as they would over an evening of practice.
                var decks = PreloadedDecks.Embedded();
                var (a, b) = (decks[(2 * _perfGamesDone) % decks.Length], decks[(2 * _perfGamesDone + 1) % decks.Length]);
                ResetMatchPresentation(); _session.StartCustomPractice(DeckFormat.Parse(a.Text), DeckFormat.Parse(b.Text)); _session.AllowIdleBattlePasses(); EnterTable();
                GD.Print($"PERF_NOTE game {_perfGamesDone + 1}: {a.Name} v {b.Name}");
            }
            else StartFromMenu(_perfGamesDone % 2); // a new game as a player starts one, through the menu
            return true;
        }
        try
        {
            _session.FollowPracticePriority();
            var command = TrainingOpponent.Choose(View, Actions).Command;
            if (command is not null) { _session.Submit(command).GetAwaiter().GetResult(); _perfCommands++; }
            else if (View.TurnNumber > 40 || Actions.FirstOrDefault(a => a.Type == "concede" && a.Enabled)?.Command is { } concede && _perfCommands > 3000) _session.Submit(Actions.First(a => a.Type == "concede").Command!).GetAwaiter().GetResult();
        }
        catch (Exception e) { GD.Print($"PERF_NOTE game stopped: {e.Message}"); _session.Submit(Actions.First(a => a.Type == "concede").Command!).GetAwaiter().GetResult(); }
        return true;
    }

    private bool _longSessionStarted;
    private void ProcessLongSessionCapture(double delta)
    {
        if (_longSessionStarted) return;
        _longSessionStarted = true;
        _ = RunLongSessionCapture();
    }

    private int _escapeByInput, _escapeByCancel;
    /// <summary>Closes a dialog as Escape does: first a real Escape key through Godot's input (it reaches the dialog as ui_cancel); if the window has no OS focus and the key does not
    /// arrive, the same cancel Godot runs for ui_cancel (hide, then the canceled signal). The check reports which path closed each dialog.</summary>
    private async Task EscapeDialog(AcceptDialog dialog)
    {
        dialog.GrabFocus(); await EventFrames(2);
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false });
        await EventFrames(6);
        if (IsInstanceValid(dialog) && dialog.Visible) { dialog.Hide(); dialog.EmitSignal(AcceptDialog.SignalName.Canceled); _escapeByCancel++; await EventFrames(6); }
        else _escapeByInput++;
    }

    private async Task RunLongSessionCapture()
    {
        var failures = new List<string>();
        try
        {
            await EventFrames(20);
            // C1: three dialogs of the shared helper, each closed with Escape.
            var before = GetChildCount();
            var opened = new List<AcceptDialog>();
            for (var i = 0; i < 3; i++) { var (dialog, body) = Dialog("Escape check", 400, 200); body.AddChild(Palette.Wrapped("closed with Escape", 18)); await EventFrames(4); opened.Add(dialog); await EscapeDialog(dialog); }
            var hidden = opened.Count(d => !IsInstanceValid(d) || !d.Visible);
            var alive = opened.Count(d => IsInstanceValid(d) && d.IsInsideTree());
            GD.Print($"LONG_SESSION C1: {hidden} of 3 dialogs hidden ({_escapeByInput} by the Escape key, {_escapeByCancel} by Godot's ui_cancel path); {alive} still in the tree; Main children {before} -> {GetChildCount()}");
            if (hidden < 3) failures.Add("C1 check could not close the dialogs with Escape");
            if (alive > 0) failures.Add($"C1: {alive} of 3 dialogs closed with Escape were left in the tree, hidden, for the rest of the session");

            // C2: a "Barred by" dialog closed with Escape, then another bar.
            ShowBarred(new BarNotice("Attacking", "Test Card A")); await EventFrames(6);
            var first = _barDialog;
            if (first is null) failures.Add("C2 check: the first barred dialog did not open");
            else await EscapeDialog(first);
            ShowBarred(new BarNotice("Moving", "Test Card B")); await EventFrames(6);
            var second = _barDialog;
            var secondShown = second is not null && second != first && IsInstanceValid(second) && second.Visible;
            GD.Print($"LONG_SESSION C2: second barred dialog shown: {secondShown}");
            if (!secondShown) failures.Add("C2: after one barred dialog was closed with Escape, the next one never appeared");
            if (second is not null && IsInstanceValid(second)) second.QueueFree();
            _barQueue.Clear(); _barDialog = null; _barShown = null;

            // C3: "Switch seat" in a duel turns the bot off; a later quick start must turn it back on.
            _autoOpponent = false; // what the duel's Switch seat does
            StartFromMenu(0); await EventFrames(6);
            GD.Print($"LONG_SESSION C3: bot on after a later quick start: {_autoOpponent}");
            if (!_autoOpponent) failures.Add("C3: after Switch seat in a duel, a later quick-start match had no practice opponent");
        }
        catch (Exception e) { failures.Add("the check itself failed: " + e.Message); }
        GD.Print(failures.Count == 0 ? "LONG_SESSION_PASS" : "LONG_SESSION_FAIL: " + string.Join("; ", failures));
        GetTree().Quit(failures.Count == 0 ? 0 : 1);
    }
}
