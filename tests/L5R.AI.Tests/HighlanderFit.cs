using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using L5R.AI;
using L5R.Core;

// Issue #1577: two instruments that use Mendon's recorded games (the diagnosis set; never the held-out fifth) to screen a change before the arena. Both opt-in.
//
// highlander-fit: at each of Mendon's Battle actions with a real choice, every move the bot compares (and his, if it is not among them) is played out to the end of the
// attack on the same redealt samples, as a battle search does, and the end is recorded as the terms of the search's score (Material): the game won or lost, standing
// Provinces, the Gold Cost and Force of units in play, Honor and cards in hand, each side. A conditional-logit fit then finds the weights under which his move is the
// likeliest; the report gives them on Material's scale (a unit's Gold and Force = 1), beside today's (lkP 12, lkU 1, lkH 1.5, lkC 1.5), with how often each set ranks his move
// first, in sample and by five-fold cross-validation over games. The playouts are made once and kept; refitting takes seconds.
//   L5R_HL_FIT=1                 run it
//   L5R_HL_FIT_DATA=<path>       where the playout ends are kept (default artifacts/bots/hl-fit.jsonl); reused if present, so delete it to extract again
//   L5R_HL_FIT_SAMPLES=<n>       redealt samples a move (default 4); L5R_HL_JOBS games side by side (default 3); L5R_HL_GAMES as for highlander-agree
//   L5R_HL_FIT_TERMS=<set>       diff (default: each term as Material uses it, the bot's side minus the opponent's), split (each side its own weight), harm (diff, with
//                                the hand also as 1 + 1/2 + ... + 1/n, the shape hlHand gives it)
//   dotnet run -c Release --project tests/L5R.AI.Tests -- --filter highlander-fit
//
// highlander-fork: the arms are walked through Mendon's games as in highlander-agree, each deciding his seat at every decision. Where two arms choose differently, each one's move
// is played on to the end of the game on the same redealt samples, the Contender playing both seats afterwards, and the wins are compared: a paired, decision-by-decision test of
// the change at the positions he reached, much cheaper than the arena's full games.
//   L5R_HL_FORK=<a>;<b>[;<c>...] a base arm and arms compared with it, as in L5R_HL_AGREE (for example  highlander;pass:+hlPass); "mendon" is his recorded move, so  hard;mendon  prices each of
//                                Hard's departures from his play by what it cost to the end of the game, by phase (where to work next)
//   L5R_HL_FORK_SAMPLES=<n>      redealt samples a position (default 8); L5R_HL_FORK_PHASE=<phase> only decisions in that phase (for example Battle)
//   L5R_HL_FORK_OUT=<path>       one JSON line per position (default artifacts/bots/hl-fork.jsonl)
//   dotnet run -c Release --project tests/L5R.AI.Tests -- --filter highlander-fork
internal static class HighlanderFit
{
    private static string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;
    private static int Int(string name, int fallback) => int.TryParse(Env(name), out var v) ? v : fallback;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static readonly (string, Action)[] Tests =
    [
        ("highlander-fit: Material's weights fitted to Mendon's Battle actions (opt-in, set L5R_HL_FIT=1; see HighlanderFit.cs)", () =>
        {
            if (Env("L5R_HL_FIT") is null) { Console.WriteLine("  SKIP: set L5R_HL_FIT=1"); return; }
            Console.WriteLine(Fit());
        }),
    ];

    public static readonly (string, Action)[] ForkTests =
    [
        ("highlander-fork: two arms' differing moves at Mendon's positions, each played to the end of the game (opt-in, set L5R_HL_FORK; see HighlanderFit.cs)", () =>
        {
            if (Env("L5R_HL_FORK") is not { } spec) { Console.WriteLine("  SKIP: set L5R_HL_FORK"); return; }
            Console.WriteLine(Fork(spec));
        }),
    ];

    // ---- the weight fit ------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>One move at one decision: the mean of each raw term over the samples it was played out on (Terms), and whether it was Mendon's.</summary>
    private sealed record Move(string Text, bool Mendon, int Rank, double[] Terms);
    private sealed record Position(string Game, int Index, int Turn, Move[] Moves);

    // The raw terms of a playout's end, the bot's side then the opponent's: won (1, -1 or 0), standing Provinces, units (Gold Cost + Force), Honor, cards in hand.
    private static readonly string[] RawNames = ["won", "prov me", "prov them", "units me", "units them", "honor me", "honor them", "hand me", "hand them"];

    private static double[] Raw(MatchView after)
    {
        var me = after.Players.Single(p => p.Id == after.ViewerId); var them = after.Players.Single(p => p.Id != after.ViewerId);
        static double Units(PlayerView p) => p.Home.Concat(p.Army).Where(c => c.Definition?.Type is CardType.Personality or CardType.Follower or CardType.Item).Sum(c => c.Definition!.GoldCost + Math.Max(0, c.Definition.Force));
        return [after.WinnerId is { } w ? w == after.ViewerId ? 1 : -1 : 0, me.Provinces.Count(q => !q.Destroyed), them.Provinces.Count(q => !q.Destroyed), Units(me), Units(them), me.Honor, them.Honor, me.HandCount, them.HandCount];
    }

    private static List<Position> Extract(string path)
    {
        var samples = Int("L5R_HL_FIT_SAMPLES", 4); var games = HighlanderDecisions.GamesFrom(); var found = new ConcurrentBag<Position>(); var failed = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Parallel.ForEach(games, new ParallelOptions { MaxDegreeOfParallelism = HighlanderDecisions.Jobs }, name =>
        {
            try
            {
                var game = HighlanderDecisions.Load(name, out var replay);
                for (var index = 0; index < replay.Commands.Length; index++)
                {
                    var command = replay.Commands[index];
                    if (HighlanderDecisions.CountedBattle(game, command) && Ask(game, command) is { } moves) found.Add(new(name, index, game.TurnNumber, moves));
                    if (!game.Execute(command).Accepted) throw new Exception($"command {index} refused");
                }
            }
            catch (Exception e) { Interlocked.Increment(ref failed); Console.WriteLine($"  {name}: {e.GetType().Name}: {e.Message}"); }
        });
        var list = found.OrderBy(p => p.Game, StringComparer.Ordinal).ThenBy(p => p.Index).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, list.Select(p => JsonSerializer.Serialize(p)));
        Console.WriteLine($"  extracted {list.Count} decisions from {games.Length} games ({failed} failed), {samples} samples a move, {clock.Elapsed.TotalMinutes:0.0} min -> {path}");
        return list;

        Move[]? Ask(MatchEngine game, GameCommand human)
        {
            var view = game.GetView(0); var actions = game.QueryActions(0); var bot = BotContext.Highlander();
            var commands = TrainingOpponent.Moves(view, actions, bot).ToList();
            var humanKey = HumanReplayCompare.Key(human);
            // passing and passing every remaining battle end this battle the same way; his pass is matched by either
            bool IsHis(GameCommand c) => HumanReplayCompare.Key(c) == humanKey || HighlanderDecisions.IsPass(c) && HighlanderDecisions.IsPass(human);
            if (!commands.Any(IsHis)) commands.Add(human);
            // one pass only: his, if he passed, else the first offered
            var keptPass = commands.FirstOrDefault(c => HighlanderDecisions.IsPass(c) && IsHis(c)) ?? commands.FirstOrDefault(HighlanderDecisions.IsPass);
            commands = commands.Where(c => !HighlanderDecisions.IsPass(c) || ReferenceEquals(c, keptPass)).ToList();
            if (commands.Count < 2) return null;
            var sums = commands.Select(_ => new double[RawNames.Length]).ToArray(); var used = 0;
            for (var s = 0; s < samples; s++)
            {
                var seed = (ulong)view.Version * 1_000_003UL + (ulong)s * 7919UL;
                var ends = new double[commands.Count][];
                try
                {
                    for (var i = 0; i < commands.Count; i++)
                        ends[i] = TrainingOpponent.PlayOutAttack(view, game.Sample(0, seed), commands[i], bot) is { } after ? Raw(after) : throw new InvalidOperationException("refused");
                }
                catch (Exception) { continue; } // a redealt copy the engine cannot play is no evidence; the sample is dropped for every move, so the moves stay paired
                for (var i = 0; i < commands.Count; i++) for (var t = 0; t < RawNames.Length; t++) sums[i][t] += ends[i][t];
                used++;
            }
            if (used == 0) return null;
            return commands.Select((c, i) => new Move(HumanReplayCompare.Describe(game, c), IsHis(c), i, sums[i].Select(v => v / used).ToArray())).ToArray();
        }
    }

    /// <summary>The features a term set fits, from a move's raw terms.</summary>
    private static (string[] Names, Func<double[], double[]> Of) TermSet(string set) => set switch
    {
        "split" => (RawNames, r => r),
        "harm" => (["won", "prov", "units", "honor", "hand", "hand 1/k"], r => [r[0], r[1] - r[2], r[3] - r[4], r[5] - r[6], r[7] - r[8], Harmonic(r[7]) - Harmonic(r[8])]),
        _ => (["won", "prov", "units", "honor", "hand"], r => [r[0], r[1] - r[2], r[3] - r[4], r[5] - r[6], r[7] - r[8]]),
    };

    // 1 + 1/2 + ... + 1/n, linearly between whole counts (a mean over samples need not be whole)
    private static double Harmonic(double n)
    {
        if (n <= 0) return 0;
        var whole = (int)Math.Floor(n); var h = 0.0;
        for (var k = 1; k <= whole; k++) h += 1.0 / k;
        return h + (n - whole) / (whole + 1);
    }

    private static string Fit()
    {
        var path = Env("L5R_HL_FIT_DATA") ?? Path.Combine("artifacts", "bots", "hl-fit.jsonl");
        var data = File.Exists(path) ? File.ReadAllLines(path).Select(l => JsonSerializer.Deserialize<Position>(l)!).ToList() : Extract(path);
        var (names, of) = TermSet(Env("L5R_HL_FIT_TERMS") ?? "diff");
        // one pass a decision (data extracted before the pass was deduplicated flags both pass and passAllBattles as his)
        data = data.Select(p => p with { Moves = p.Moves.Where((m, i) => !IsPassText(m.Text) || !p.Moves.Take(i).Any(o => IsPassText(o.Text))).ToArray() }).ToList();
        var rows = data.Select(p => (p.Game, X: p.Moves.Select(m => of(m.Terms)).ToArray(), Y: Array.FindIndex(p.Moves, m => m.Mendon), First: p.Moves.Select(m => m.Rank).ToArray())).Where(r => r.Y >= 0).ToArray();
        var lines = new List<string> { $"  {rows.Length} decisions, {rows.Average(r => r.X.Length):0.0} moves each, {rows.Select(r => r.Game).Distinct().Count()} games; terms {Env("L5R_HL_FIT_TERMS") ?? "diff"} ({path})" };

        // today's weights on the same terms: a decided playout 1000, then Material
        double[] today = names.Select(n => n switch { "won" => 1000.0, "prov" or "prov me" => 12, "prov them" => -12, "units" or "units me" => 1, "units them" => -1, "honor" or "honor me" => 1.5, "honor them" => -1.5, "hand" or "hand me" => 1.5, "hand them" => -1.5, _ => 0 }).ToArray();
        lines.Add($"  ranks his move first: the Contender's order {Pct(rows.Count(r => r.First[r.Y] == 0), rows.Length)}; today's score {Pct(Top(rows, today), rows.Length)}");

        var w = Logit(rows, names.Length);
        var scale = names.ToList().FindIndex(n => n is "units" or "units me") is var u && u >= 0 && Math.Abs(w[u]) > 1e-9 ? w[u] : 1;
        lines.Add($"  fitted, in sample: ranks his move first {Pct(Top(rows, w), rows.Length)}; mean log-likelihood {LogLik(rows, w) / rows.Length:0.000} (today's scale-free best {LogLik(rows, Scaled(rows, today)) / rows.Length:0.000}, uniform {rows.Average(r => -Math.Log(r.X.Length)):0.000})");
        lines.Add("  weights on Material's scale (a unit's Gold and Force = 1): " + string.Join(", ", names.Select((n, i) => $"{n} {w[i] / scale:0.00}")) + $"   [raw: {string.Join(", ", w.Select(v => v.ToString("0.0000", Inv)))}]");
        lines.Add("  today's:                                       " + string.Join(", ", names.Select((n, i) => $"{n} {today[i]:0.00}")));

        // five-fold cross-validation over games: fitted on four fifths, scored on the fifth
        var folds = rows.Select(r => r.Game).Distinct().OrderBy(g => g, StringComparer.Ordinal).Select((g, i) => (g, i % 5)).ToDictionary(p => p.g, p => p.Item2);
        var held = 0.0; var heldLik = 0.0;
        for (var f = 0; f < 5; f++)
        {
            var train = rows.Where(r => folds[r.Game] != f).ToArray(); var test = rows.Where(r => folds[r.Game] == f).ToArray();
            var wf = Logit(train, names.Length);
            held += Top(test, wf); heldLik += LogLik(test, wf);
        }
        lines.Add($"  cross-validated (5 folds by game): ranks his move first {Pct(held, rows.Length)}; mean log-likelihood {heldLik / rows.Length:0.000}");
        return string.Join('\n', lines);
    }

    private static bool IsPassText(string text) => text is "pass" or "passAllBattles" || text.StartsWith("pass ") || text.StartsWith("passAllBattles ");

    private static string Pct(double a, int b) => b == 0 ? "n/a" : $"{100.0 * a / b:0.0}%";

    /// <summary>How many decisions a weight set ranks his move first in; a tie at the top counts as his share of it.</summary>
    private static double Top((string Game, double[][] X, int Y, int[] First)[] rows, double[] w)
    {
        var total = 0.0;
        foreach (var r in rows)
        {
            var s = r.X.Select(x => Dot(w, x)).ToArray(); var best = s.Max();
            if (s[r.Y] >= best - 1e-9) total += 1.0 / s.Count(v => v >= best - 1e-9);
        }
        return total;
    }

    private static double Dot(double[] w, double[] x) { var s = 0.0; for (var i = 0; i < w.Length; i++) s += w[i] * x[i]; return s; }

    private static double LogLik((string Game, double[][] X, int Y, int[] First)[] rows, double[] w)
    {
        var total = 0.0;
        foreach (var r in rows)
        {
            var s = r.X.Select(x => Dot(w, x)).ToArray(); var m = s.Max();
            total += s[r.Y] - m - Math.Log(s.Sum(v => Math.Exp(v - m)));
        }
        return total;
    }

    /// <summary>A fixed weight set's best likelihood over its overall scale (its ratios kept), so it is compared fairly with the fit.</summary>
    private static double[] Scaled((string Game, double[][] X, int Y, int[] First)[] rows, double[] w)
    {
        var best = w; var bestLik = double.MinValue;
        for (var e = -6.0; e <= 1.0; e += 0.05) { var c = w.Select(v => v * Math.Pow(10, e)).ToArray(); var l = LogLik(rows, c); if (l > bestLik) { bestLik = l; best = c; } }
        return best;
    }

    /// <summary>Conditional logit by Newton's method, with a small ridge so a term that never varies stays at zero.</summary>
    private static double[] Logit((string Game, double[][] X, int Y, int[] First)[] rows, int k)
    {
        var w = new double[k];
        for (var iter = 0; iter < 50; iter++)
        {
            var g = new double[k]; var h = new double[k, k];
            for (var i = 0; i < k; i++) { g[i] = -1e-3 * w[i]; h[i, i] = -1e-3; }
            foreach (var r in rows)
            {
                var s = r.X.Select(x => Dot(w, x)).ToArray(); var m = s.Max(); var e = s.Select(v => Math.Exp(v - m)).ToArray(); var z = e.Sum();
                var mean = new double[k];
                for (var j = 0; j < r.X.Length; j++) for (var i = 0; i < k; i++) mean[i] += e[j] / z * r.X[j][i];
                for (var i = 0; i < k; i++) g[i] += r.X[r.Y][i] - mean[i];
                for (var j = 0; j < r.X.Length; j++)
                {
                    var p = e[j] / z;
                    for (var a = 0; a < k; a++) for (var b = 0; b < k; b++) h[a, b] -= p * (r.X[j][a] - mean[a]) * (r.X[j][b] - mean[b]);
                }
            }
            var step = Solve(h, g);
            for (var i = 0; i < k; i++) w[i] -= step[i];
            if (step.Max(Math.Abs) < 1e-8) break;
        }
        return w;
    }

    private static double[] Solve(double[,] a, double[] b)
    {
        var n = b.Length; var m = new double[n, n + 1];
        for (var i = 0; i < n; i++) { for (var j = 0; j < n; j++) m[i, j] = a[i, j]; m[i, n] = b[i]; }
        for (var c = 0; c < n; c++)
        {
            var p = Enumerable.Range(c, n - c).MaxBy(r => Math.Abs(m[r, c]));
            for (var j = 0; j <= n; j++) (m[c, j], m[p, j]) = (m[p, j], m[c, j]);
            if (Math.Abs(m[c, c]) < 1e-12) continue;
            for (var r = 0; r < n; r++)
            {
                if (r == c) continue;
                var f = m[r, c] / m[c, c];
                for (var j = c; j <= n; j++) m[r, j] -= f * m[c, j];
            }
        }
        return Enumerable.Range(0, n).Select(i => Math.Abs(m[i, i]) < 1e-12 ? 0 : m[i, n] / m[i, i]).ToArray();
    }

    // ---- the fork test -------------------------------------------------------------------------------------------------------------------------------------------------------------

    private sealed record Forked(string Arm, string Game, int Index, int Turn, string Phase, string A, string B, string Mendon, int WinsA, int WinsB, int OnlyA, int OnlyB, int Samples);

    private static string Fork(string spec)
    {
        // "mendon" is no bot: it answers with his recorded move, so hard;mendon prices each of Hard's departures from his play in games won.
        // The first arm is the base; every later arm is compared with it where they differ, the base's playouts shared between them.
        var arms = spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(a => a == "mendon" ? (Label: "mendon", Make: (Func<BotContext>)null!) : HighlanderDecisions.ArmsFrom(a)[0]).ToArray();
        if (arms.Length < 2) return "  L5R_HL_FORK needs two arms or more";
        var samples = Int("L5R_HL_FORK_SAMPLES", 8); var phase = Env("L5R_HL_FORK_PHASE"); var games = HighlanderDecisions.GamesFrom();
        var found = new ConcurrentBag<Forked>(); var failed = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
        Parallel.ForEach(games, new ParallelOptions { MaxDegreeOfParallelism = HighlanderDecisions.Jobs }, name =>
        {
            try
            {
                var game = HighlanderDecisions.Load(name, out var replay);
                var memories = arms.Select(a => { if (a.Make is null) return null; var m = a.Make(); if (m.Has("look")) m.Sampler = sample => game.Sample(0, sample); return m; }).ToArray();
                for (var index = 0; index < replay.Commands.Length; index++)
                {
                    var command = replay.Commands[index];
                    if (command.PlayerId == 0 && game.WinnerId is null)
                    {
                        var answers = memories.Select(m => m is null ? command : HumanReplayCompare.Ask(game, 0, m, roundTrip: false)).ToArray(); // every decision, so each memory keeps step with the game
                        var view = game.GetView(0);
                        if ((phase is null || view.Phase.ToString() == phase) && answers[0] is { } a)
                        {
                            var baseEnds = new int?[samples]; var baseDone = false;
                            for (var arm = 1; arm < arms.Length; arm++)
                            {
                                if (answers[arm] is not { } b || HumanReplayCompare.Key(a) == HumanReplayCompare.Key(b) || HighlanderDecisions.IsPass(a) && HighlanderDecisions.IsPass(b)
                                    || HumanReplayCompare.Describe(game, a) == HumanReplayCompare.Describe(game, b)) continue;
                                if (!baseDone) { for (var s = 0; s < samples; s++) baseEnds[s] = PlayToEnd(game.Sample(0, Seed(view, s)), a); baseDone = true; }
                                var (winsA, winsB, onlyA, onlyB, played) = (0, 0, 0, 0, 0);
                                for (var s = 0; s < samples; s++)
                                {
                                    if (baseEnds[s] is not { } wa || PlayToEnd(game.Sample(0, Seed(view, s)), b) is not { } wb) continue; // paired: both or neither
                                    played++; if (wa == 0) winsA++; if (wb == 0) winsB++; if (wa == 0 && wb != 0) onlyA++; if (wb == 0 && wa != 0) onlyB++;
                                }
                                if (played > 0) found.Add(new(arms[arm].Label, name, index, view.TurnNumber, view.Phase.ToString(), HumanReplayCompare.Describe(game, a), HumanReplayCompare.Describe(game, b), HumanReplayCompare.Describe(game, command), winsA, winsB, onlyA, onlyB, played));
                            }
                        }
                    }
                    if (!game.Execute(command).Accepted) throw new Exception($"command {index} refused");
                }
            }
            catch (Exception e) { Interlocked.Increment(ref failed); Console.WriteLine($"  {name}: {e.GetType().Name}: {e.Message}"); }
        });
        var all = found.OrderBy(f => f.Arm, StringComparer.Ordinal).ThenBy(f => f.Game, StringComparer.Ordinal).ThenBy(f => f.Index).ToList();
        var output = Env("L5R_HL_FORK_OUT") ?? Path.Combine("artifacts", "bots", "hl-fork.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllLines(output, all.Select(f => JsonSerializer.Serialize(f)));
        var la = arms[0].Label;
        var lines = new List<string> { $"  {games.Length} games ({failed} failed), base {la}{(phase is null ? "" : $", {phase} decisions only")}, {samples} samples a position; {clock.Elapsed.TotalMinutes:0.0} min -> {output}" };
        foreach (var lb in arms.Skip(1).Select(a => a.Label))
        {
            var list = all.Where(f => f.Arm == lb).ToList();
            int n = list.Sum(f => f.Samples), wa = list.Sum(f => f.WinsA), wb = list.Sum(f => f.WinsB), oa = list.Sum(f => f.OnlyA), ob = list.Sum(f => f.OnlyB);
            int better = list.Count(f => f.WinsA > f.WinsB), worse = list.Count(f => f.WinsA < f.WinsB);
            lines.Add($"  {lb}: {list.Count} positions differ from {la}; won {Pct(wb, n)} against {Pct(wa, n)} ({100.0 * (wb - wa) / Math.Max(1, n):+0.0;-0.0} points); samples won only by {lb} / only by {la} {ob} / {oa}, p = {BotTournament.TwoSided(oa, ob).ToString("0.000", Inv)}; positions {worse} / {better}, p = {BotTournament.TwoSided(better, worse).ToString("0.000", Inv)}; plays Mendon's move {Pct(list.Count(f => f.B == f.Mendon), list.Count)} of them, {la} {Pct(list.Count(f => f.A == f.Mendon), list.Count)}");
            foreach (var g in list.GroupBy(f => f.Phase).OrderByDescending(g => g.Count()).Where(_ => phase is null))
                lines.Add($"    {g.Key,-18} {g.Count(),4} positions: {lb} {Pct(g.Sum(f => f.WinsB), g.Sum(f => f.Samples))}, {la} {Pct(g.Sum(f => f.WinsA), g.Sum(f => f.Samples))}; samples {g.Sum(f => f.OnlyB)} / {g.Sum(f => f.OnlyA)}");
        }
        return string.Join('\n', lines);
    }

    private static ulong Seed(MatchView view, int s) => (ulong)view.Version * 1_000_003UL + (ulong)s * 7919UL + 17;

    /// <summary>The winner after <paramref name="first"/> is played on this copy and the Contender then plays both seats to the end; null when the copy cannot be played to an end.</summary>
    private static int? PlayToEnd(MatchEngine game, GameCommand first)
    {
        try
        {
            if (!game.Execute(first).Accepted) return null;
            BotContext[] bots = [BotContext.Contender(rules: BotContext.TunedRules), BotContext.Contender(rules: BotContext.TunedRules)];
            for (var n = 0; n < 6000; n++)
            {
                if (game.WinnerId is { } winner) return winner;
                if (game.TurnNumber > BotSoak.TurnLimit) return null;
                var seat = game.PendingChoicePlayerId ?? game.PriorityPlayerId;
                var actions = game.QueryActions(seat);
                if (!actions.Any(x => x.Enabled && x.Type != "concede")) { seat = 1 - seat; actions = game.QueryActions(seat); }
                var command = TrainingOpponent.Choose(game.GetView(seat), actions, bots[seat]).Command;
                if (command is null) return null;
                var version = game.Version;
                if (!game.Execute(command).Accepted) bots[seat].NoteRejection(version, command, null);
            }
            return null;
        }
        catch (Exception) { return null; }
    }
}
