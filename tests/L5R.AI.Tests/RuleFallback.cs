using System.Collections.Concurrent;
using System.Text.Json;
using L5R.AI;
using L5R.Core;

// Issue #1811 (Mendon, 2026-12-31): a search that passes its time limit plays the choice the older rules make. A rule that is often cut off is then compared with itself in the arena.
// This check runs before a long arena run (skill rule-fallback-check). Two bots, with the rule and without it, are asked at the same positions of bot games at the arena's own limits and
// load. A decision whose search was cut off is asked again with more time (BotContext.SecondLook), and every decision falls in one of four classes:
//   shown    the rule changes the move, in play as well as with time
//   hidden   with time the rule changes the move, in play the cut-off hides it
//   false    in play the moves differ, with time they do not: the cut-off made the difference, not the rule
//   same     no difference either way
// A sample is one turn of a game: the turns before it are played by the rules alone, which is quick, and the bot without the rule makes every move. Turns 1 to 16 are drawn evenly and a
// game that ended earlier counts as a turn without decisions, so sixteen times the mean over the samples is a whole game.
//   L5R_RF_RULES=<rule,rule=value>   the rules under test. One that Highlander already has is taken out of the other bot; "none" compares Highlander with itself (what the clock alone does)
//   L5R_RF_BASE=<rule,-rule>         changes both bots start from
//   L5R_RF_MINUTES=<n>  (12)         no sample starts after this; those running are finished, so the slow turns are not lost
//   L5R_RF_JOBS=<n>     (10)         samples side by side: use the arena's number of games, because the limit is in seconds and a loaded computer reaches it sooner
//   L5R_RF_TIME=<n>     (5)          how many times the limit the second look gets
//   L5R_RF_SEED=<n>     (0)          another set of samples; L5R_RF_OUT=<file> every sample as a JSON line
//   dotnet run -c Release --project tests/L5R.AI.Tests -- --filter rule-fallback-run
internal static class RuleFallback
{
    internal const int Turns = 16;
    internal enum Kind { Same, Shown, Hidden, False }
    internal sealed record Decided(string Phase, Kind Kind, bool RuleCut, bool BaseCut, bool Unsure, bool RuleAsFull, bool BaseAsFull, string? Move);
    internal sealed record Looked(string Phase, double Seconds, bool Cut, double? Needed);
    internal sealed record Sample(string Decks, ulong Seed, int Turn, bool Reached, Decided[] Decisions, Looked[] Rule, Looked[] Base, string? Error = null);

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private static string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;
    private static int Number(string name, int fallback) => int.TryParse(Env(name), out var n) ? n : fallback;

    public static readonly (string, Action)[] RunTests =
    [
        ("rule-fallback-run: how often a rule under test falls back to the older rules (opt-in, set L5R_RF_RULES; see RuleFallback.cs)", () =>
        {
            if (Env("L5R_RF_RULES") is null) { Console.WriteLine("  SKIP: set L5R_RF_RULES"); return; }
            Console.WriteLine(Run(HighlanderDecisions.RulesFrom("L5R_RF_RULES")));
        })
    ];

    public static readonly (string, Action)[] Tests =
    [
        ("rule fallback: a decision is shown, hidden, false or the same by what was played and what more time would have played", Classes),
        ("rule fallback: a rule in Highlander is taken out of the other bot, a new one is added, a knob's value is replaced", Arms),
        ("rule fallback: the report says fix, not clean, too rare, ready or too little data", Verdicts),
        ("rule fallback: a second look finds the full search's move and changes neither the move played nor what the bot remembers", SecondLook)
    ];

    // ---- the comparison ---------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>What each bot played and what it would play with time (the same when its search was not cut off).</summary>
    internal static Kind Classify(string rule, string ruleWithTime, string without, string withoutWithTime) =>
        (rule != without, ruleWithTime != withoutWithTime) switch { (true, true) => Kind.Shown, (false, true) => Kind.Hidden, (true, false) => Kind.False, _ => Kind.Same };

    /// <summary>The two bots' changes to Highlander.</summary>
    internal static (string[] Rule, string[] Base) ArmsFor(string[] rules, string[] start)
    {
        if (rules is ["none"]) return (start, start);
        var own = BotContext.HighlanderRules.Select(r => r.Split('=')[0]).ToHashSet(StringComparer.Ordinal);
        List<string> rule = [.. start], without = [.. start];
        foreach (var r in rules)
        {
            var name = r.TrimStart('-').Split('=')[0];
            if (r.StartsWith('-')) rule.Add(r);
            else if (!own.Contains(name)) rule.Add(r);
            else if (r.Contains('=')) rule.AddRange(["-" + name, r]);
            else without.Add("-" + name);
        }
        return ([.. rule], [.. without]);
    }

    private static string Key(GameCommand? c) => c is null ? "(none)" : HumanReplayCompare.Key(c);

    private static Sample Play(string decks, Deck first, Deck second, ulong seed, int turn, string[] rule, string[] without, double time)
    {
        var decisions = new List<Decided>();
        BotContext Bot(string[] changes) => new Func<BotContext>(() => { var b = BotContext.Highlander(changes); b.Searches = []; b.SecondLook = time; return b; })();
        BotContext[] under = [Bot(rule), Bot(rule)], old = [Bot(without), Bot(without)];
        Sample End(bool reached, string? error = null) => new(decks, seed, turn, reached, [.. decisions], Looks(under), Looks(old), error);
        try
        {
            var game = MatchEngine.CreateCustomMatch(seed, first, second);
            for (var seat = 0; seat < 2; seat++) under[seat].Archetype = old[seat].Archetype = DeckArchetypeTests.Of(seat == 0 ? first : second);
            var measuring = false;
            for (var step = 0; step < 6000; step++)
            {
                if (game.WinnerId is not null || game.Phase == Phase.Finished) return End(measuring);
                if (game.TurnNumber > turn) return End(measuring);
                if (!measuring && game.TurnNumber == turn)
                {
                    measuring = true;
                    for (var s = 0; s < 2; s++) { var own = s; under[s].Sampler = old[s].Sampler = x => game.Sample(own, x); }
                }
                var seat = game.PendingChoicePlayerId ?? game.PriorityPlayerId;
                bool Free(ActionOption a) => a.Enabled && a.Type is not ("concede" or "wait");
                var offered = game.QueryActions(seat).Where(Free).ToArray();
                if (offered.Length == 0) { seat = 1 - seat; offered = game.QueryActions(seat).Where(Free).ToArray(); }
                if (HumanReplayCompare.Ask(game, seat, old[seat], roundTrip: false) is not { } played) return End(measuring, $"no move for seat {seat} in {game.Phase}");
                var tried = HumanReplayCompare.Ask(game, seat, under[seat], roundTrip: false);
                if (measuring && offered.Length > 1)
                {
                    var more = under[seat].Unhurried; var oldMore = old[seat].Unhurried;
                    string mine = Key(tried), withTime = more is null ? mine : Key(more.Command), theirs = Key(played), theirsWithTime = oldMore is null ? theirs : Key(oldMore.Command);
                    var kind = Classify(mine, withTime, theirs, theirsWithTime);
                    decisions.Add(new(game.Phase.ToString(), kind, more is not null, oldMore is not null, more is { Cut: true } || oldMore is { Cut: true }, mine == withTime, theirs == theirsWithTime,
                        kind == Kind.Same ? null : $"with the rule {Say(game, tried)}, with time {(more is null ? "the same" : Say(game, more.Command))}; without {Say(game, played)}, with time {(oldMore is null ? "the same" : Say(game, oldMore.Command))}"));
                }
                if (!game.Execute(played).Accepted) return End(measuring, $"the engine refused {played.Type}");
            }
            return End(true, "6000 decisions");
        }
        catch (Exception e) { return End(true, $"{e.GetType().Name}: {e.Message.Split('\n')[0]}"); }
    }

    private static string Say(MatchEngine game, GameCommand? c) => c is null ? "nothing" : HumanReplayCompare.Describe(game, c);

    /// <summary>Each search with the time it needed: its own, or the second look's when it was cut off (null when that was cut off too).</summary>
    internal static Looked[] Looks(BotContext[] seats) => [.. seats.SelectMany(b =>
    {
        var all = b.Searches ?? []; var looks = new List<Looked>();
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i].SecondLook) continue;
            var again = all[i].Cut ? all.Skip(i + 1).FirstOrDefault(s => s.SecondLook) : null;
            looks.Add(new(all[i].Phase.ToString(), all[i].Seconds, all[i].Cut, !all[i].Cut ? all[i].Seconds : again is { Cut: false } ? again.Seconds : null));
        }
        return looks;
    })];

    private static string Run(string[] rules)
    {
        var start = HighlanderDecisions.RulesFrom("L5R_RF_BASE"); var (rule, without) = ArmsFor(rules, start);
        var pool = DeckArchetypeTests.PoolDecks(Env("L5R_TOURN_DECKS") ?? "src/L5R.Client/Content/preloaded-decks.json").Where(p => CustomPractice.Review(p.Deck).Ready).ToArray();
        var held = BotTournament.HoldoutNames(pool.Select(p => p.Name)).ToHashSet(); pool = [.. pool.Where(p => !held.Contains(p.Name))]; // the held-out decks are kept for a final confirmation
        int minutes = Number("L5R_RF_MINUTES", 12), jobs = Number("L5R_RF_JOBS", 10), time = Number("L5R_RF_TIME", 5), next = -1;
        var draw = new Random(1811 + Number("L5R_RF_SEED", 0)); var clock = System.Diagnostics.Stopwatch.StartNew(); var samples = new ConcurrentBag<Sample>();
        var plan = Enumerable.Range(0, 4000).Select(i => { var a = draw.Next(pool.Length); var b = (a + 1 + draw.Next(pool.Length - 1)) % pool.Length; return (A: pool[a], B: pool[b], Seed: 18_110_000UL + (ulong)Number("L5R_RF_SEED", 0) * 10_000 + (ulong)i, Turn: 1 + draw.Next(Turns)); }).ToArray();
        var workers = Enumerable.Range(0, jobs).Select(_ => new Thread(() =>
        {
            while (clock.Elapsed.TotalMinutes < minutes && Interlocked.Increment(ref next) is var i && i < plan.Length)
            {
                var p = plan[i]; var s = Play($"{p.A.Name} v {p.B.Name}", p.A.Deck, p.B.Deck, p.Seed, p.Turn, rule, without, time); samples.Add(s);
                if (Env("L5R_RF_OUT") is { } path) lock (samples) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!); File.AppendAllText(path, JsonSerializer.Serialize(s, Web) + "\n"); }
            }
        }, 16 * 1024 * 1024)).ToArray();
        foreach (var w in workers) w.Start(); foreach (var w in workers) w.Join();
        return $"  With the rule: Highlander {string.Join(",", rule)}; without: Highlander {string.Join(",", without)}\n  {jobs} side by side, {clock.Elapsed.TotalMinutes:0.0} min, second look {time} times the limit\n" + Report([.. samples]);
    }

    // ---- the report ------------------------------------------------------------------------------------------------------------------------------------------------------------------

    internal const int Enough = 10; // changed decisions below which no share is read
    internal const double Tolerated = .2; // the share of the rule's changes the cut-off may hide, or make up, before the arena is misleading
    internal const double Rare = .5; // games the rule never changes

    internal static (double Low, double High) Range(Sample[] samples, Func<Sample[], double> of)
    {
        var random = new Random(7); var values = new List<double>(); // whole samples are redrawn: decisions of one turn are not independent
        for (var i = 0; i < 1000; i++) { var v = of([.. samples.Select(_ => samples[random.Next(samples.Length)])]); if (!double.IsNaN(v)) values.Add(v); }
        if (values.Count == 0) return (double.NaN, double.NaN);
        values.Sort(); return (values[(int)(.025 * values.Count)], values[(int)(.975 * (values.Count - 1))]);
    }

    private static int Count(Sample[] s, params Kind[] kinds) => s.Sum(x => x.Decisions.Count(d => kinds.Contains(d.Kind)));
    internal static double HiddenShare(Sample[] s) => (double)Count(s, Kind.Hidden) / Count(s, Kind.Hidden, Kind.Shown);
    internal static double FalseShare(Sample[] s) => (double)Count(s, Kind.False) / Count(s, Kind.False, Kind.Shown);
    /// <summary>The chance that a whole game holds no such decision: the turns' chances multiplied, so turns are taken as independent.</summary>
    internal static double GamesWithout(Sample[] s, params Kind[] kinds) => Math.Pow(1 - (double)s.Count(x => x.Decisions.Any(d => kinds.Contains(d.Kind))) / s.Length, Turns);

    internal static string Verdict(Sample[] s)
    {
        int real = Count(s, Kind.Shown, Kind.Hidden), played = Count(s, Kind.Shown, Kind.False);
        if (real >= Enough && HiddenShare(s) > Tolerated) return "FIX FIRST: the cut-off hides too many of the rule's changes";
        if (played >= Enough && FalseShare(s) > Tolerated) return "NOT CLEAN: too many differences come from the cut-off, not the rule";
        // rare only when even the high end of the range of changed turns leaves most games unchanged: a handful of samples without a change proves nothing
        var changed = BotTournament.Wilson(s.Count(x => x.Decisions.Any(d => d.Kind is Kind.Shown or Kind.False)), s.Length).High;
        if (Math.Pow(1 - changed, Turns) > Rare) return "TOO RARE: most arena games would be the bot against itself";
        return real < Enough ? "TOO LITTLE DATA: run longer" : "READY for the arena";
    }

    internal static string Report(Sample[] samples)
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture; // the same report on every computer
        var good = samples.Where(s => s.Error is null).ToArray(); var lines = new List<string>();
        if (good.Length == 0) return "  no sample finished: " + string.Join("; ", samples.Select(s => s.Error).Distinct().Take(3));
        string Share(Func<Sample[], double> of) { var v = of(good); if (double.IsNaN(v)) return "none"; var (low, high) = Range(good, of); return $"{v:P0} (95% range {low:P0} to {high:P0})"; }
        double PerGame(double total) => total * Turns / good.Length;
        lines.Add($"  {good.Length} samples ({good.Count(s => s.Reached)} reached their turn), {good.Sum(s => s.Decisions.Length)} decisions with a choice; {samples.Length - good.Length} samples failed");
        lines.Add($"  RESULT: {Verdict(good)}");
        lines.Add($"  The rule's changes: {Count(good, Kind.Shown)} shown, {Count(good, Kind.Hidden)} hidden by the cut-off, {Count(good, Kind.False)} false; about {PerGame(Count(good, Kind.Shown)):0.0}, {PerGame(Count(good, Kind.Hidden)):0.0} and {PerGame(Count(good, Kind.False)):0.0} a game");
        lines.Add($"  Hidden share of the rule's changes: {Share(HiddenShare)}");
        lines.Add($"  False share of the differences seen: {Share(FalseShare)}");
        lines.Add($"  Games played exactly as without the rule: {Share(s => GamesWithout(s, Kind.Shown, Kind.False))}");
        var all = good.SelectMany(s => s.Decisions).ToArray();
        string Fell(string bot, Decided[] cut, Func<Decided, bool> asFull) => $"  Decisions cut off {bot} the rule: {cut.Length}, about {PerGame(cut.Length):0.0} a game; {cut.Count(asFull)} still played what the full search would";
        lines.Add(Fell("with", [.. all.Where(d => d.RuleCut)], d => d.RuleAsFull)); lines.Add(Fell("without", [.. all.Where(d => d.BaseCut)], d => d.BaseAsFull));
        lines.Add($"  Decisions cut off even with more time, so their class is a guess: {all.Count(d => d.Unsure)}");
        lines.Add($"  Thinking a game: {PerGame(good.Sum(s => s.Rule.Sum(l => l.Seconds))) / 60:0.0} min with the rule, {PerGame(good.Sum(s => s.Base.Sum(l => l.Seconds))) / 60:0.0} without");
        lines.Add("  | Search | with: searches | cut off | without: searches | cut off | shown | hidden | false | limit that finishes 95% |");
        lines.Add("  | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
        foreach (var phase in good.SelectMany(s => s.Rule.Concat(s.Base).Select(l => l.Phase).Concat(s.Decisions.Where(d => d.Kind != Kind.Same).Select(d => d.Phase))).Distinct().Order(StringComparer.Ordinal))
        {
            var mine = good.SelectMany(s => s.Rule).Where(l => l.Phase == phase).ToArray(); var theirs = good.SelectMany(s => s.Base).Where(l => l.Phase == phase).ToArray();
            int Of(Kind k) => good.Sum(s => s.Decisions.Count(d => d.Phase == phase && d.Kind == k));
            string Cut(Looked[] l) => l.Length == 0 ? "-" : $"{l.Count(x => x.Cut)} ({(double)l.Count(x => x.Cut) / l.Length:P0})";
            lines.Add($"  | {phase} | {mine.Length} | {Cut(mine)} | {theirs.Length} | {Cut(theirs)} | {Of(Kind.Shown)} | {Of(Kind.Hidden)} | {Of(Kind.False)} | {Limit(mine)} |");
        }
        foreach (var (s, d) in good.SelectMany(s => s.Decisions.Where(d => d.Kind is Kind.Hidden or Kind.False).Select(d => (s, d))).Take(8)) lines.Add($"  {d.Kind.ToString().ToLowerInvariant()}: {s.Decks}, seed {s.Seed}, turn {s.Turn}, {d.Phase}: {d.Move}");
        foreach (var e in samples.Where(s => s.Error is not null).GroupBy(s => s.Error)) lines.Add($"  failed x{e.Count()}: {e.Key}");
        return string.Join('\n', lines);
    }

    /// <summary>The seconds within which 95% of these searches finished, counting one that never did as the longest.</summary>
    internal static string Limit(Looked[] looks)
    {
        if (looks.Length < 20) return "too few";
        var at = looks.Select(l => l.Needed ?? double.MaxValue).Order().ElementAt((95 * looks.Length + 99) / 100 - 1); // whole numbers: .95 * 20 may come out just above 19
        return at == double.MaxValue ? "more than tried" : FormattableString.Invariant($"{at:0.0} s");
    }

    // ---- its own tests ----------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static void Classes()
    {
        Check(Classify("a", "a", "b", "b") == Kind.Shown, "a difference with and without time is shown");
        Check(Classify("b", "a", "b", "b") == Kind.Hidden, "the fallback hides the rule's move");
        Check(Classify("a", "b", "b", "b") == Kind.False, "a difference that time removes is false");
        Check(Classify("b", "a", "b", "a") == Kind.Same, "both cut off, both would change alike: the rule changes nothing");
    }

    private static void Arms()
    {
        var (rule, without) = ArmsFor(["hlCounter", "hlDuel", "lkT=8", "-hlWon"], ["lkAny"]);
        Check(string.Join(",", rule) == "lkAny,hlDuel,-lkT,lkT=8,-hlWon", string.Join(",", rule));
        Check(string.Join(",", without) == "lkAny,-hlCounter", string.Join(",", without));
        Check(BotContext.Highlander(without).Has("lkAny") && !BotContext.Highlander(without).Has("hlCounter") && BotContext.Highlander(rule).Knob("lkT", 0) == 8, "the arms are not what the names say");
        var (a, b) = ArmsFor(["none"], []); Check(a.Length == 0 && b.Length == 0, "none compares the bot with itself");
    }

    private static void Verdicts()
    {
        static Sample[] Of(int samples, int shown, int hidden, int made)
        {
            var kinds = Enumerable.Repeat(Kind.Shown, shown).Concat(Enumerable.Repeat(Kind.Hidden, hidden)).Concat(Enumerable.Repeat(Kind.False, made)).ToArray();
            return [.. Enumerable.Range(0, samples).Select(i => new Sample("a v b", (ulong)i, 1, true, [.. kinds.Where((_, k) => k % samples == i).Select(k => new Decided("Action", k, k != Kind.Shown, false, false, k == Kind.Shown, true, null))], [], []))];
        }
        void Says(string start, Sample[] s) => Check(Verdict(s).StartsWith(start, StringComparison.Ordinal) && Report(s).Contains(start), $"expected {start}: {Verdict(s)}");
        Says("FIX FIRST", Of(40, 12, 8, 0)); Says("NOT CLEAN", Of(40, 12, 0, 8)); Says("READY", Of(40, 20, 2, 2)); Says("TOO RARE", Of(200, 1, 0, 0)); Says("TOO LITTLE DATA", Of(2, 0, 0, 0)); Says("TOO LITTLE DATA", Of(20, 4, 1, 0));
        Check(Math.Abs(GamesWithout(Of(32, 1, 0, 0), Kind.Shown) - Math.Pow(31 / 32.0, 16)) < 1e-9, "a whole game is sixteen turns");
        Looked L(double s, double? need) => new("Action", s, need != s, need);
        var limit = Limit([.. Enumerable.Range(1, 18).Select(i => L(i, i)), L(18, 44), L(18, null)]); Check(limit == "44.0 s", "a cut-off search needs what its second look took: " + limit);
        Check(Limit([.. Enumerable.Range(1, 18).Select(i => L(i, i)), L(18, null), L(18, null)]) == "more than tried", "a search that never finished has no known limit");
    }

    private static void SecondLook()
    {
        var replay = ReplayFile.Load("replays/games/practice-20261203-143600-080.l5r"); var game = MatchEngine.Setup(replay with { ContentVersion = MatchEngine.ContentVersion });
        BotContext Bot(double limit, double again) { var b = BotContext.Conan(rules: [.. BotContext.TunedRules, .. BotContext.HardRules, "lkN=1", FormattableString.Invariant($"lkT={limit}")]); b.Searches = []; b.SecondLook = again; return b; }
        var found = 0;
        foreach (var command in replay.Commands)
        {
            var seat = command.PlayerId;
            GameCommand? Ask(BotContext bot) { bot.Sampler = s => game.Sample(seat, s); return HumanReplayCompare.Ask(game, seat, bot, roundTrip: false); }
            if (game.Phase == Phase.Battle)
            {
                var full = Bot(600, 0); var best = Ask(full);
                if (full.Searches is [{ Cut: false }])
                {
                    BotContext cut = Bot(1e-6, 0), twice = Bot(1e-6, 6e8); var played = Ask(cut); var same = Ask(twice);
                    Check(cut.SearchesCut == 1 && cut.Unhurried is null && twice.SearchesCut == 1, $"the search was not cut off: {cut.SearchesCut}, {twice.SearchesCut}");
                    Check(Key(played) == Key(same), "the second look changed the move played");
                    Check(twice.Unhurried is { Cut: false } u && Key(u.Command) == Key(best), $"with time the bot plays {best?.Type}, the second look says {twice.Unhurried?.Command?.Type}");
                    Check(twice.LookLog.Count == cut.LookLog.Count && twice.ThinkMs.Count == cut.ThinkMs.Count && twice.Searches is [{ SecondLook: false, Cut: true }, { SecondLook: true, Cut: false }], "the second look was remembered");
                    if (Key(best) != Key(played)) found++;
                    if (found > 0) return;
                }
            }
            Check(game.Execute(command).Accepted, $"the replay refuses {command.Type}");
        }
        throw new Exception("no position where time changes the move: the test proves nothing");
    }
}
