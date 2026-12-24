using System.Text.Json;
using L5R.Core;

// #1633. Preserve the frequency of each original pair of deck lists, including
// edits to decks that kept the same name. Deal fresh games, never replay a draw.
internal static class ProxyPairs
{
    public static readonly (string, Action)[] Tests =
    [
        ("proxy-pairs: fresh games with the diagnosis deck pairs (opt-in, set L5R_PX_ARENA and L5R_PX_BLOCK)", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_PX_ARENA") is not { Length: > 0 } output)
            {
                Console.WriteLine("  SKIP: set L5R_PX_ARENA and L5R_PX_BLOCK");
                return;
            }
            if (!ulong.TryParse(Environment.GetEnvironmentVariable("L5R_PX_BLOCK"), out var block) ||
                block < 13000 || block % 100 != 0) throw new ArgumentException("Expected a fresh campaign block");
            if (Environment.GetEnvironmentVariable("L5R_TOURN_ORACLE") == "1") throw new ArgumentException("No oracle");
            var pilot = Environment.GetEnvironmentVariable("L5R_PX_PILOT") ?? "proxysearch";
            Run(output, block, pilot);
        })
    ];

    private sealed record PairGame(string File, string Pilot, BotTournament.GameRecord Game, ProxyMeasures.Seat[] Measures);

    private static void Run(string output, ulong block, string pilot)
    {
        using var split = JsonDocument.Parse(File.ReadAllText(Path.Combine("docs", "bots", "highlander", "holdout.json")));
        string[] Files(string part) => split.RootElement.GetProperty(part).EnumerateArray().Select(e => e.GetString()!).ToArray();
        var names = Files("diagnosis").Order(StringComparer.Ordinal).ToArray();
        if (names.Intersect(Files("heldOut")).Any() || names.Distinct().Count() != names.Length)
            throw new InvalidDataException("Invalid diagnosis split");
        var hard = BotTournament.Arms["hard"];
        var challenger = BotTournament.Arms[pilot];
        var parallelism = Math.Min(3, Environment.ProcessorCount / 3);
        if (parallelism < 1) throw new InvalidOperationException("Run the three arms together on separate cores");
        Directory.CreateDirectory(output);
        int completed = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Parallel.For(0, names.Length, new ParallelOptions { MaxDegreeOfParallelism = parallelism }, i =>
        {
            string name = names[i];
            var replay = JsonSerializer.Deserialize<ReplayRecord>(File.ReadAllText(Path.Combine("replays", "games", name)),
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (replay?.CustomDecks is not { Length: 2 } decks) throw new InvalidDataException(name);
            ulong seed = checked(BotTournament.DevSeedBase + block * 10000UL + (ulong)i);
            // Only the challenger label changes between the two controls. The experimental
            // pilot always has Mendon's list in seat 0. No second game after a loss or timeout.
            void Play(string label, string arm, int seat)
            {
                var path = Path.Combine(output, $"{i:D3}-{label}.json");
                if (File.Exists(path))
                {
                    var previous = JsonSerializer.Deserialize<PairGame>(File.ReadAllText(path));
                    if (previous is null || previous.File != name || previous.Pilot != arm || previous.Game.Seed != seed ||
                        previous.Game.ChallengerSeat != seat) throw new InvalidDataException("Different run in output directory");
                    return;
                }
                var measures = new ProxyMeasures();
                var result = BotTournament.Play("human deck", decks[0], "opponent deck", decks[1],
                    [arm == "hard" ? hard : challenger, hard], seat, seed, TimeSpan.FromMinutes(20), measures);
                var record = new PairGame(name, arm, result, measures.Finish());
                File.WriteAllText(path + ".part", JsonSerializer.Serialize(record));
                File.Move(path + ".part", path);
            }

            Parallel.Invoke(() => Play("a", "hard", 0), () => Play("b", "hard", 1), () => Play("test", pilot, 0));
            Console.WriteLine($"  {Interlocked.Increment(ref completed)}/{names.Length} triples, {clock.Elapsed.TotalMinutes:0.0} min");
        });
    }
}
