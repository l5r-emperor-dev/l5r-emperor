using System.Collections.Concurrent;
using System.Text.Json;
using L5R.AI;
using L5R.Core;

// Issue #1556 (Highlander, docs/bots/HIGHLANDER_BRIEF.md): the bulk position extractor. Every Hard game of replays/index.json is rebuilt command by command; before each
// command, whichever seat decides, today's Hard (BotContext.Hard(), no Archetype, a sampler of the match for that seat, exactly as Main.ChooseHard plays it) is asked what it
// would do there, with its full lookahead. One memory per seat sees every position of the game, as the practice client's does. Each decision is written as one JSON line: the
// position (game, command index, turn, phase, seat), the move played, Hard's move, whether they agree, whether Hard searched and whether its search ran past the time limit, the
// ValueModel win chance of the deciding seat and of the bot's seat (public facts and the seat's own hand size only), and the events the played move caused. The held-out fifth
// (docs/bots/highlander/holdout.json) is skipped unless asked for. Opt-in:
//   L5R_HL_OUT=<dir>          one <replay>.jsonl per game (default artifacts/bots/highlander/positions); a game whose file exists is skipped, so a run resumes
//   L5R_HL_SET=diagnosis|heldout|all   which games (default diagnosis)
//   L5R_HL_GAMES=<a,b,...>    only these replay files (names as in the index)
//   L5R_HL_JOBS=<n>           games played side by side (default 3). Hard's search limit is wall-clock (lkT), so the summary counts searches over the limit
//   L5R_HL_SEARCH=0           ask Hard without a sampler (its rules alone), for a fast dry run
//   dotnet run -c Release --project tests/L5R.AI.Tests -- --filter highlander-extract
internal static class HighlanderPositions
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions Line = new() { WriteIndented = false };
    private static string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;

    public static readonly (string, Action)[] Tests =
    [
        ("highlander-extract: every decision of every Hard game, beside what today's Hard chooses there with its search (opt-in, set L5R_HL_OUT or L5R_HL_SET; see HighlanderPositions.cs)", () =>
        {
            if (Env("L5R_HL_OUT") is null && Env("L5R_HL_SET") is null && Env("L5R_HL_GAMES") is null) { Console.WriteLine("  SKIP: set L5R_HL_OUT, L5R_HL_SET or L5R_HL_GAMES"); return; }
            Console.WriteLine(Run(Env("L5R_HL_OUT") ?? Path.Combine("artifacts", "bots", "highlander", "positions")));
        })
    ];

    private static string[] Games()
    {
        if (Env("L5R_HL_GAMES") is { } list) return list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var split = JsonDocument.Parse(File.ReadAllText(Path.Combine("docs", "bots", "highlander", "holdout.json"))).RootElement;
        string[] Of(string key) => split.GetProperty(key).EnumerateArray().Select(e => e.GetString()!).ToArray();
        return (Env("L5R_HL_SET") ?? "diagnosis") switch { "heldout" => Of("heldOut"), "all" => [.. Of("diagnosis"), .. Of("heldOut")], _ => Of("diagnosis") };
    }

    private static string Run(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var games = Games().Where(g => !File.Exists(Path.Combine(outDir, Path.GetFileNameWithoutExtension(g) + ".jsonl"))).ToArray();
        var jobs = int.TryParse(Env("L5R_HL_JOBS"), out var j) ? j : 3; var search = Env("L5R_HL_SEARCH") != "0";
        var done = new ConcurrentBag<string>(); var clock = System.Diagnostics.Stopwatch.StartNew();
        Parallel.ForEach(games, new ParallelOptions { MaxDegreeOfParallelism = jobs }, game =>
        {
            var started = clock.Elapsed; string line;
            try { line = Extract(Path.Combine("replays", "games", game), outDir, search); }
            catch (Exception e) { line = $"{game}: FAILED {e.GetType().Name}: {e.Message}"; }
            done.Add(line);
            Console.WriteLine($"  [{done.Count}/{games.Length}] {(clock.Elapsed - started).TotalSeconds:0}s {line}");
        });
        return $"  {games.Length} games in {clock.Elapsed.TotalMinutes:0.0} min; output {outDir}";
    }

    private static Dictionary<string, double> Features(MatchView view) => ValueModel.Features(view).Select((v, i) => (ValueModel.Names[i], v)).ToDictionary(p => p.Item1, p => Math.Round(p.v, 3));
    private static double Chance(MatchView view) => Math.Round(1 / (1 + Math.Exp(-ValueModel.Logit(view))), 4);

    private static string Extract(string replayPath, string outDir, bool search)
    {
        var replay = JsonSerializer.Deserialize<ReplayRecord>(File.ReadAllText(replayPath), Web) ?? throw new Exception("not a replay");
        var game = MatchEngine.Setup(replay with { ContentVersion = MatchEngine.ContentVersion });
        var memories = new[] { BotContext.Hard(), BotContext.Hard() }; // as BotLevels.NewMemory gives the practice client: no Archetype
        if (search) { memories[0].Sampler = s => game.Sample(0, s); memories[1].Sampler = s => game.Sample(1, s); }
        var lines = new List<string>(); long lastEvent = game.State.Events.LastOrDefault()?.Sequence ?? -1;
        int agree = 0, choices = 0, searched = 0, over = 0, refused = 0;
        var start = game.GetView(0);
        lines.Add(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["header"] = true,
            ["game"] = Path.GetFileName(replayPath),
            ["humanStronghold"] = start.Players[0].Stronghold.Definition?.Name,
            ["botStronghold"] = start.Players[1].Stronghold.Definition?.Name,
            ["humanDeck"] = replay.Practice?.YourDeck,
            ["botDeck"] = replay.Practice?.OpponentDeck,
            ["botLevel"] = replay.Practice?.BotLevel,
            ["commands"] = replay.Commands.Length,
            ["search"] = search
        }, Line));
        for (var index = 0; index < replay.Commands.Length; index++)
        {
            var command = replay.Commands[index]; var seat = command.PlayerId;
            var view = game.GetView(seat); var botView = seat == 1 ? view : game.GetView(1);
            var offered = game.QueryActions(seat).Where(a => a.Enabled && a.Type != "concede").ToArray();
            var forced = offered is [{ Command: { } only }] && HumanReplayCompare.Key(only) == HumanReplayCompare.Key(command);
            var memory = memories[seat]; var logged = memory.LookLog.Count; var timer = System.Diagnostics.Stopwatch.StartNew();
            var answer = HumanReplayCompare.Ask(game, seat, memory, roundTrip: false);
            timer.Stop();
            var looks = memory.LookLog.Skip(logged).ToArray();
            var didSearch = looks.Any(l => l.Contains("ms ") || l.Contains("limit")); var overLimit = looks.Any(l => l.Contains("over the limit"));
            var same = answer is not null && HumanReplayCompare.Key(answer) == HumanReplayCompare.Key(command);
            if (!forced) { choices++; if (same) agree++; }
            if (didSearch) searched++; if (overLimit) over++;
            var played = HumanReplayCompare.Describe(game, command); var hard = answer is null ? null : HumanReplayCompare.Describe(game, answer);
            var cardType = command.CardId is { } id && game.State.Cards.TryGetValue(id, out var card) && CardCatalog.Cards.TryGetValue(card.DefinitionId, out var def) ? def.Type.ToString() : null;
            var hardCardType = answer?.CardId is { } hid && game.State.Cards.TryGetValue(hid, out var hcard) && CardCatalog.Cards.TryGetValue(hcard.DefinitionId, out var hdef) ? hdef.Type.ToString() : null;
            var record = new Dictionary<string, object?>
            {
                ["i"] = index,
                ["seat"] = seat,
                ["turn"] = view.TurnNumber,
                ["phase"] = view.Phase.ToString(),
                ["active"] = view.ActivePlayerId,
                ["type"] = command.Type,
                ["cardType"] = cardType,
                ["played"] = played,
                ["hard"] = hard,
                ["hardType"] = answer?.Type,
                ["hardCardType"] = hardCardType,
                ["agree"] = same,
                ["equivalent"] = same || ProxyMoves.Equivalent(view, command, answer),
                ["forced"] = forced,
                ["options"] = offered.Length,
                ["searched"] = didSearch,
                ["overLimit"] = overLimit,
                ["ms"] = (int)timer.Elapsed.TotalMilliseconds,
                ["look"] = looks.Length == 0 ? null : looks,
                ["p"] = Chance(view),
                ["pBot"] = Chance(botView),
                ["f"] = Features(view),
            };
            // During an attack: each Personality in an army (seat, Province, the unit's Force, bowed) and the defender's Province Strengths, so a battle's paper odds at its start
            // can be set beside its result. Public facts only.
            if (view.Phase is Phase.DefenseAssignment or Phase.CavalryDeclaration or Phase.CavalryDefense or Phase.BattleSelection or Phase.Battle)
            {
                record["battle"] = view.CurrentBattleProvince;
                record["armies"] = view.Players.SelectMany(pl => pl.Army.Where(c => c.Definition?.Type == CardType.Personality).Select(c => new[] { pl.Id, c.ProvinceIndex ?? -1, c.UnitForce ?? c.Force, c.Bowed ? 1 : 0 })).ToArray();
                record["strength"] = view.Players.Single(pl => pl.Id != view.ActivePlayerId).Provinces.Where(q => !q.Destroyed).Select(q => new[] { q.Index, q.Strength }).ToArray();
            }
            var result = game.Execute(command);
            if (!result.Accepted) { refused++; record["refused"] = result.Error; lines.Add(JsonSerializer.Serialize(record, Line)); break; }
            record["events"] = game.State.Events.Where(e => e.Sequence > lastEvent).Select(e => new { e.Type, e.Message, e.PlayerId, e.Amount }).ToArray();
            lastEvent = game.State.Events.LastOrDefault()?.Sequence ?? lastEvent;
            lines.Add(JsonSerializer.Serialize(record, Line));
        }
        var end = game.GetView(0);
        lines.Add(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["footer"] = true,
            ["winner"] = end.WinnerId,
            ["reason"] = end.VictoryReason,
            ["turn"] = end.TurnNumber,
            ["digest"] = game.Digest(),
            ["finalDigest"] = replay.FinalDigest,
            ["refused"] = refused,
            ["choices"] = choices,
            ["agree"] = agree,
            ["searched"] = searched,
            ["overLimit"] = over
        }, Line));
        var path = Path.Combine(outDir, Path.GetFileNameWithoutExtension(replayPath) + ".jsonl"); var temp = path + ".part";
        File.WriteAllLines(temp, lines); File.Move(temp, path, overwrite: true);
        return $"{Path.GetFileName(replayPath)}: winner {end.WinnerId}, {choices} choices, Hard agrees {agree}, searched {searched}, over limit {over}{(refused > 0 ? ", REFUSED" : "")}";
    }
}
