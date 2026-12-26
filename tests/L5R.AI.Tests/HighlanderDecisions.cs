using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using L5R.AI;
using L5R.Core;

// Issue #1568 (Highlander stage 0, docs/bots/HIGHLANDER_ARCHITECTURE.md section 7): two instruments, both opt-in because each replays whole games.
//
// highlander-decisions: the positions of Mendon's interview (docs/bots/highlander/decisions.json) as decision tests. Each game is rebuilt to the position with the arm
// deciding every earlier choice of that seat with its search, as in play, so its memory and its attack plan are what they would be. The arm passes a position when its
// move matches `want`, or does not match `avoid` (regular expressions over HumanReplayCompare.Describe). It reports; it does not fail the run, because today's Hard is
// expected to miss most of them.
//   L5R_HL_DECISIONS=1        run it
//   L5R_HL_ARM=<arm>          the tournament arm asked (default highlander; hard for the baseline)
//   L5R_HL_ONLY=<Q9,Q14>      only these positions
//   L5R_HL_JOBS=<n>           games side by side (default 3); L5R_HL_LOG=1 prints the search's log lines under each asked position
//   dotnet run -c Release --project tests/L5R.AI.Tests -- --filter highlander-decisions
//
// highlander-agree: how often an arm, by its rules alone, picks Mendon's recorded Battle action in the diagnosis games, and how often it passes where he passes. This is
// the check on the sparring opponent (the brief's 5.4): a playout opponent is only useful if it behaves more like him than the Contender does.
//   L5R_HL_AGREE=<spec>       arms separated by ';': a tournament arm name, label:rule,rule for the Contender's tuned rules plus those, or label:+rule,rule for Highlander plus
//                             those (a searching arm gets a sampler of the replayed game, as in the arena)
//                             (for example  contender;hold:hold;holdall:hold,holdall)
//   L5R_HL_GAMES=<a,b,...>    only these replay files (default: the diagnosis set of docs/bots/highlander/holdout.json)
//   dotnet run -c Release --project tests/L5R.AI.Tests -- --filter highlander-agree
internal static class HighlanderDecisions
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;
    internal static string[] RulesFrom(string name) => Env(name)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

    private sealed record Decision(string Q, string Game, int I, int Seat, string? Want, string? Avoid, string Note);

    public static readonly (string, Action)[] Tests =
    [
        ("highlander-decisions: the interview positions as decision tests (opt-in, set L5R_HL_DECISIONS=1; see HighlanderDecisions.cs)", () =>
        {
            if (Env("L5R_HL_DECISIONS") is null) { Console.WriteLine("  SKIP: set L5R_HL_DECISIONS=1"); return; }
            Console.WriteLine(Decisions(Env("L5R_HL_ARM") ?? "highlander"));
        })
    ];

    public static readonly (string, Action)[] AgreeTests =
    [
        ("highlander-agree: an arm's rules against Mendon's recorded Battle actions (opt-in, set L5R_HL_AGREE; see HighlanderDecisions.cs)", () =>
        {
            if (Env("L5R_HL_AGREE") is not { } spec) { Console.WriteLine("  SKIP: set L5R_HL_AGREE"); return; }
            Console.WriteLine(Agree(spec));
        })
    ];

    internal static int Jobs => int.TryParse(Env("L5R_HL_JOBS"), out var j) ? j : 3;

    internal static MatchEngine Load(string game, out ReplayRecord replay)
    {
        replay = JsonSerializer.Deserialize<ReplayRecord>(File.ReadAllText(Path.Combine("replays", "games", game)), Web) ?? throw new Exception("not a replay");
        return MatchEngine.Setup(replay with { ContentVersion = MatchEngine.ContentVersion });
    }

    private static bool Passes(Decision d, string move) =>
        (d.Want is null || Regex.IsMatch(move, d.Want)) && (d.Avoid is null || !Regex.IsMatch(move, d.Avoid));

    private static string Decisions(string armName)
    {
        var arm = BotTournament.Arms[armName];
        var all = JsonSerializer.Deserialize<Decision[]>(File.ReadAllText(Path.Combine("docs", "bots", "highlander", "decisions.json")), Web) ?? [];
        if (Env("L5R_HL_ONLY")?.Split(',', StringSplitOptions.TrimEntries) is { } only) all = [.. all.Where(d => only.Contains(d.Q))];
        var results = new ConcurrentDictionary<string, (bool Ok, string Move)>(); var clock = System.Diagnostics.Stopwatch.StartNew();
        Parallel.ForEach(all.GroupBy(d => d.Game), new ParallelOptions { MaxDegreeOfParallelism = Jobs }, group =>
        {
            try
            {
                var game = Load(group.Key, out var replay); var wanted = group.ToLookup(d => d.I); var last = group.Max(d => d.I);
                var memories = group.Select(d => d.Seat).Distinct().ToDictionary(seat => seat, seat => { var m = arm(); m.Sampler = s => game.Sample(seat, s); return m; });
                for (var index = 0; index <= last; index++)
                {
                    var command = replay.Commands[index];
                    if (memories.TryGetValue(command.PlayerId, out var memory))
                    {
                        var seen = memory.LookLog.Count;
                        var answer = HumanReplayCompare.Ask(game, command.PlayerId, memory, roundTrip: false);
                        var move = answer is null ? "(none)" : HumanReplayCompare.Describe(game, answer);
                        // L5R_HL_LOG=1: the search's own lines for an asked position, under its result
                        var log = Env("L5R_HL_LOG") == "1" ? string.Concat(memory.LookLog.Skip(seen).Select(l => "\n        " + l)) : "";
                        // declaring costs nothing by itself, so the last position of a game also says whom the arm then sends (issue #1691); it does not change the result
                        if (index == last && answer?.Type == "declareAttack") log = " => " + Sent(game, answer, memory) + log;
                        foreach (var d in wanted[index].Where(d => d.Seat == command.PlayerId)) results[d.Q] = (Passes(d, move), move + log);
                    }
                    if (!game.Execute(command).Accepted) throw new Exception($"command {index} refused");
                }
            }
            catch (Exception e) { foreach (var d in group) results.TryAdd(d.Q, (false, $"FAILED {e.GetType().Name}: {e.Message}")); }
        });
        var lines = all.Select(d => results.TryGetValue(d.Q, out var r)
            ? $"  {(r.Ok ? "PASS" : "FAIL")} {d.Q,-4} {(d.Want is null ? "avoid " + d.Avoid : "want " + d.Want)} | {armName}: {r.Move}"
            : $"  FAIL {d.Q,-4} not reached").ToList();
        lines.Add($"  {armName}: {all.Count(d => results.TryGetValue(d.Q, out var r) && r.Ok)} of {all.Length} decisions, {clock.Elapsed.TotalMinutes:0.0} min");
        return string.Join('\n', lines);
    }

    /// <summary>The arm's Infantry assignment after declaring; when it holds everything back, its Cavalry assignment too, with the defender passing in between.</summary>
    private static string Sent(MatchEngine game, GameCommand declare, BotContext memory)
    {
        var seat = declare.PlayerId; var trial = game.Clone();
        memory.Sampler = s => trial.Sample(seat, s);
        if (!trial.Execute(declare).Accepted) return "(refused)";
        var steps = new List<string>();
        for (var step = 0; step < 6 && trial.GetView(seat).Phase is not (Phase.Battle or Phase.Dynasty); step++)
        {
            if (trial.QueryActions(seat).Any(a => a.Enabled && a.Type is "attack" or "pass"))
            {
                if (HumanReplayCompare.Ask(trial, seat, memory, roundTrip: false) is not { } next) break;
                steps.Add(HumanReplayCompare.Describe(trial, next));
                if (next.Type != "pass" || !trial.Execute(next).Accepted) break;
            }
            else if (trial.QueryActions(1 - seat).FirstOrDefault(a => a.Enabled && a.Type == "pass") is null
                || !trial.Execute(new GameCommand("pass", 1 - seat, trial.GetView(1 - seat).Version)).Accepted) break;
        }
        return steps.Count == 0 ? "(nothing asked)" : string.Join(" ; ", steps);
    }

    internal static readonly HashSet<string> BattleActionTypes = ["pass", "passAllBattles", "useAbility", "playStrategy", "equip"];
    internal static bool IsPass(GameCommand? c) => c?.Type is "pass" or "passAllBattles";

    private sealed class Tally { public int N, Same, Class, HumanPass, ArmPass, Ahead, AheadHumanPass, AheadArmPass; }

    /// <summary>Arms separated by ';': a tournament arm name, label:rule,rule for the Contender's tuned rules plus those, or label:+rule,rule for Highlander plus those.</summary>
    internal static (string Label, Func<BotContext> Make)[] ArmsFrom(string spec) => spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(a =>
        {
            var parts = a.Split(':', 2);
            var rules = parts.Length == 2 ? parts[1].TrimStart('+').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
            Func<BotContext> make = parts.Length != 2 ? BotTournament.Arms[a]
                : parts[1].StartsWith('+') ? () => BotContext.Highlander(rules)
                : () => BotContext.Contender(rules: [.. BotContext.TunedRules, .. rules]);
            return (Label: parts[0], Make: make);
        }).ToArray();

    /// <summary>The replays asked: L5R_HL_GAMES, or the diagnosis set of docs/bots/highlander/holdout.json (never the held-out fifth).</summary>
    internal static string[] GamesFrom() => Env("L5R_HL_GAMES") is { } list ? list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        : JsonDocument.Parse(File.ReadAllText(Path.Combine("docs", "bots", "highlander", "holdout.json"))).RootElement.GetProperty("diagnosis").EnumerateArray().Select(e => e.GetString()!).ToArray();

    /// <summary>A Battle action of Mendon's (seat 0) with a real choice: what the agreement counts and the weight fit asks.</summary>
    internal static bool CountedBattle(MatchEngine game, GameCommand command)
    {
        var view = game.GetView(0);
        return command.PlayerId == 0 && view.Phase == Phase.Battle && view.PendingDuel is null && BattleActionTypes.Contains(command.Type)
            && game.QueryActions(0).Count(a => a.Enabled && a.Type != "concede") > 1;
    }

    private static string Agree(string spec)
    {
        var arms = ArmsFrom(spec); var games = GamesFrom();
        var tallies = arms.Select(_ => new Tally()).ToArray(); var failed = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
        Parallel.ForEach(games, new ParallelOptions { MaxDegreeOfParallelism = Jobs }, name =>
        {
            try
            {
                var game = Load(name, out var replay); var memories = arms.Select(a => { var m = a.Make(); if (m.Has("look")) m.Sampler = sample => game.Sample(0, sample); return m; }).ToArray(); var local = arms.Select(_ => new Tally()).ToArray();
                foreach (var command in replay.Commands)
                {
                    if (command.PlayerId == 0)
                    {
                        var view = game.GetView(0);
                        var counted = CountedBattle(game, command);
                        var ahead = counted && BattlePolicy.Assess(view) is { Satisfied: true };
                        for (var a = 0; a < arms.Length; a++)
                        {
                            var answer = HumanReplayCompare.Ask(game, 0, memories[a], roundTrip: false); // every decision, so the memory keeps step with the game
                            if (!counted) continue;
                            var t = local[a]; var humanPass = IsPass(command); var armPass = IsPass(answer);
                            t.N++; if (humanPass) t.HumanPass++; if (armPass) t.ArmPass++; if (humanPass == armPass) t.Class++;
                            if (humanPass && armPass || answer is not null && HumanReplayCompare.Key(answer) == HumanReplayCompare.Key(command)) t.Same++;
                            if (ahead) { t.Ahead++; if (humanPass) t.AheadHumanPass++; if (armPass) t.AheadArmPass++; }
                        }
                    }
                    if (!game.Execute(command).Accepted) throw new Exception("refused");
                }
                lock (tallies)
                    for (var a = 0; a < arms.Length; a++)
                    {
                        var (t, l) = (tallies[a], local[a]);
                        t.N += l.N; t.Same += l.Same; t.Class += l.Class; t.HumanPass += l.HumanPass; t.ArmPass += l.ArmPass; t.Ahead += l.Ahead; t.AheadHumanPass += l.AheadHumanPass; t.AheadArmPass += l.AheadArmPass;
                    }
            }
            catch (Exception) { Interlocked.Increment(ref failed); }
        });
        static string Pct(int a, int b) => b == 0 ? "n/a" : $"{100.0 * a / b:0.0}%";
        var lines = new List<string> { $"  {games.Length} games ({failed} failed), Mendon's Battle actions with a real choice; {clock.Elapsed.TotalMinutes:0.0} min" };
        for (var a = 0; a < arms.Length; a++)
        {
            var t = tallies[a];
            lines.Add($"  {arms[a].Label,-12} decisions {t.N}; same move {Pct(t.Same, t.N)}; same pass-or-act {Pct(t.Class, t.N)}; passes: Mendon {Pct(t.HumanPass, t.N)}, arm {Pct(t.ArmPass, t.N)}; ahead on paper ({t.Ahead}): Mendon passes {Pct(t.AheadHumanPass, t.Ahead)}, arm {Pct(t.AheadArmPass, t.Ahead)}");
        }
        return string.Join('\n', lines);
    }
}
