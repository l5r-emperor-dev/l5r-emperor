using Godot;
using L5R.Core;
using System.Text.Json;

namespace L5R.Client;

// Issue #1560 (Highlander interview): a recorded practice game shown at chosen decisions, as the normal table from one seat, for interviewing Mendon on real positions.
// Developer capture, opt-in only (tools/bots/highlander/capture-positions.sh):
//   L5R_POS_REPLAY=<file in replays/games, or a path>   the recorded game
//   L5R_POS_STOPS=<i[:seat],...>                         stop just before each of these (0-based) commands; the view is the acting seat's unless a seat is given
// Each stop writes <capture>-<i>-s<seat>.png and, during a battle, <capture>-<i>-s<seat>-battle.png framing the contested Province. The viewing seat sees what that player saw:
// its own hand, the other side's hidden cards hidden.
public partial class Main
{
    private async Task CaptureReplayPositions()
    {
        var root = OS.GetEnvironment("L5R_PROJECT_ROOT") is { Length: > 0 } r ? r : Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        var file = OS.GetEnvironment("L5R_POS_REPLAY");
        var path = Path.IsPathRooted(file) ? file : Path.Combine(root, "replays", "games", file);
        var replay = JsonSerializer.Deserialize<ReplayRecord>(File.ReadAllBytes(path), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var stops = OS.GetEnvironment("L5R_POS_STOPS").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.Split(':')).Select(p => (Index: int.Parse(p[0]), Seat: p.Length > 1 ? int.Parse(p[1]) : -1)).OrderBy(s => s.Index).ToArray();
        var engine = MatchEngine.Setup(replay); var done = 0;
        foreach (var stop in stops)
        {
            for (; done < stop.Index; done++)
                if (!engine.Execute(replay.Commands[done]).Accepted) throw new Exception($"{file}: command #{done} was refused when replayed");
            var seat = stop.Seat >= 0 ? stop.Seat : replay.Commands[stop.Index].PlayerId;
            await LoadSupportFixture(engine.Clone(), seat);
            _autoOpponent = true; Render(); await EventFrames(30); // as in a practice game: no hot-seat "Pass device" control. Nothing moves: the bot only steps when no capture runs
            await SupportCapture($"-{stop.Index}-s{seat}");
            if (BattleActive) { FocusBattle(); await EventFrames(12); await SupportCapture($"-{stop.Index}-s{seat}-battle"); }
            GD.Print($"REPLAY_POSITION: {file} #{stop.Index} seat {seat} turn {View.TurnNumber} {View.Phase}");
        }
        GD.Print("REPLAY_POSITION_PASS"); GetTree().Quit();
    }
}
