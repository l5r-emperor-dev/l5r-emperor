using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using L5R.Core;

// Issue #1301, by Stronghold since #1335: plays across replays/index.json, and the games each remaining Stronghold still needs for bot training (issue #1708).
//
// The practice client seats the human at 0 and the bot at 1. A game counts for each seat's Stronghold as the index records it. Fingerprint names a list in the index.
//
// Targets (per Stronghold), from what the bot work uses Mendon's games for (docs/bots/CONAN_STRATEGY_BRIEF.md, strategy/PLAYER_MODEL.md, README's decision test set):
// - Played by him: 5. His decisions with a Stronghold are where its rules are mined; rules taken from his decisions at real positions are the only ones that gained.
//   A Stronghold-specific habit is written as a rule only once it shows in at least 3 separate games, and its characteristic situations (its Cavalry segment,
//   its win route) arise in most games but not all, so 5 games give 3 sightings with margin. They also give the decision test set positions from every Stronghold.
// - Played by the bot against him, at Hard: 10. These measure whether the bot is a challenging opponent with the Stronghold. If the bot loses all 10, the 95%
//   upper bound on its win rate against him is 26% (exact binomial), so 10 is the fewest games that can show a Stronghold is not yet challenging; 3 or more wins
//   show it can be. Easy and Normal games show his play but not the bot's challenge.
internal static class DeckTable
{
    private const int HumanTarget = 5, BotTarget = 10;

    // Issue #1708 (Mendon): the table shows what the remaining Strongholds need. The first set is the 16 the bot's pool played on 2026-12-27; it is fixed here, so a remaining
    // Stronghold stays in the table when it later gets a pool deck. Every other Stronghold is remaining.
    private static readonly HashSet<string> FirstSet = new(StringComparer.Ordinal)
    {
        "Yasuki Palaces", "Kyuden Otomo", "Shinden Asahina", "The Aerie", "Monastery of New Thought", "Pillars of Virtue", "Eternal Victory Dojo", "Halls of Memory", "Shamate Keep",
        "Koshin Keep", "Kyuden Kitsune", "Library of Rebirth", "The Towers of the Yogo", "Steel Soul Dojo", "Plains of the Maiden", "The Temple of Death"
    };

    // Mendon, 2026-12-28: of the remaining Strongholds, the table shows those the player has a deck for. The decks are read from the folder the game itself reads in a development
    // checkout (L5R_DECKS_DIR, set by tools/env.sh); they are never part of the repository. Null: no folder here, so every remaining Stronghold is shown.
    private static Dictionary<string, List<string>>? LocalDecks()
    {
        if (Environment.GetEnvironmentVariable("L5R_DECKS_DIR") is not { Length: > 0 } folder || !Directory.Exists(folder)) return null;
        var decks = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(folder, "*.txt").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(file); string? stronghold = null;
            try { stronghold = CustomPractice.Review(DeckFormat.Parse(File.ReadAllText(file))).StrongholdId; }
            catch (Exception e) when (e is IOException or FormatException or ArgumentException or InvalidOperationException) { Console.Error.WriteLine($"{name}: {e.Message}"); }
            if (stronghold is null) { Console.Error.WriteLine($"{name}: no Stronghold could be read, so this deck is not in the table"); continue; }
            var key = CardCatalog.Get(stronghold).Name;
            if (!decks.TryGetValue(key, out var names)) decks[key] = names = [];
            names.Add(name);
        }
        return decks;
    }

    public static string Fingerprint(Deck deck)
    {
        var lines = deck.Entries.OrderBy(e => e.Name, StringComparer.Ordinal).Select(e => $"{e.Count} {e.Name}");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", lines))))[..12];
    }

    private sealed class Row { public int Human, HumanWon, BotHard, BotHardWon, BotOther; }

    // Issue #1335: one row per Stronghold in the game (every printing a deck may name, experienced printings under their Stronghold's name, as the index records
    // them), grouped by clan, so the bot can be trained per Stronghold and, once a clan's Strongholds are covered, per clan. The targets apply to every Stronghold.
    public static int Print(string root)
    {
        var rows = new Dictionary<string, Row>(StringComparer.Ordinal);
        var clans = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var g in CardCatalog.PlayableFromDecks.Where(c => c.Type == CardType.Stronghold).GroupBy(c => c.Name))
        {
            rows[g.Key] = new Row();
            clans[g.Key] = string.Join("/", g.Select(c => c.Clan).Distinct().Order(StringComparer.Ordinal));
        }
        Row RowOf(string stronghold)
        {
            if (!rows.TryGetValue(stronghold, out var row)) { rows[stronghold] = row = new Row(); clans[stronghold] = "?"; }
            return row;
        }
        using var index = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "replays", "index.json")));
        var games = index.RootElement.GetProperty("games").EnumerateArray().ToArray();
        foreach (var g in games)
        {
            var winner = g.TryGetProperty("winner", out var w) && w.ValueKind == JsonValueKind.Number ? w.GetInt32() : (int?)null;
            var level = g.TryGetProperty("practice", out var p) && p.ValueKind == JsonValueKind.Object && p.TryGetProperty("botLevel", out var l) ? l.GetString() : null;
            for (var seat = 0; seat < 2; seat++)
            {
                var row = RowOf(g.GetProperty("decks")[seat].GetProperty("stronghold").GetString()!);
                if (seat == 0) { row.Human++; if (winner == 0) row.HumanWon++; }
                else if (level == "Hard") { row.BotHard++; if (winner == 1) row.BotHardWon++; }
                else row.BotOther++;
            }
        }

        static (int Human, int Bot) Needed(Row row) => (Math.Max(0, HumanTarget - row.Human), Math.Max(0, BotTarget - row.BotHard));
        static string Short((int Human, int Bot) need) => need == (0, 0) ? "none"
            : string.Join(", ", new[] { need.Human > 0 ? $"{need.Human} played by you" : null, need.Bot > 0 ? $"{need.Bot} played by the bot" : null }.Where(x => x is not null));
        var ordered = rows.OrderBy(r => clans[r.Key], StringComparer.Ordinal).ThenBy(r => r.Key, StringComparer.Ordinal).ToArray();
        var first = ordered.Where(r => FirstSet.Contains(r.Key)).ToArray(); var outside = ordered.Where(r => !FirstSet.Contains(r.Key)).ToArray();
        var local = LocalDecks(); var remaining = local is null ? outside : outside.Where(r => local.ContainsKey(r.Key)).ToArray();
        Console.WriteLine($"Needed games, remaining Strongholds: {games.Length} games in replays/index.json, {rows.Count} Strongholds, {first.Length} in the first set, {outside.Length} remaining{(local is null ? " (no local deck folder, so all are listed)" : $", {remaining.Length} of them with a local deck")}. " +
            $"Targets per Stronghold: {HumanTarget} played by you, {BotTarget} played by the bot (Hard) against you.");
        Console.WriteLine();
        Console.WriteLine("| Clan | Stronghold | Your deck | You played (won) | Bot played at Hard (bot won) | Bot played, other level | Needed |");
        Console.WriteLine("|---|---|---|---|---|---|---|");
        foreach (var (name, row) in remaining)
            Console.WriteLine($"| {clans[name]} | {name} | {(local is null ? "" : string.Join("; ", local[name]))} | {row.Human} ({row.HumanWon}) | {row.BotHard} ({row.BotHardWon}) | {row.BotOther} | {Short(Needed(row))} |");
        Console.WriteLine();
        Console.WriteLine("| Clan | Remaining Strongholds | At your target | At both targets | Still needed |");
        Console.WriteLine("|---|---|---|---|---|");
        foreach (var clan in remaining.GroupBy(r => clans[r.Key]).OrderBy(c => c.Key, StringComparer.Ordinal))
            Console.WriteLine($"| {clan.Key} | {clan.Count()} | {clan.Count(r => Needed(r.Value).Human == 0)} | {clan.Count(r => Needed(r.Value) == (0, 0))} | {Short((clan.Sum(r => Needed(r.Value).Human), clan.Sum(r => Needed(r.Value).Bot)))} |");
        Console.WriteLine();
        Console.WriteLine($"Still needed: {Short((remaining.Sum(r => Needed(r.Value).Human), remaining.Sum(r => Needed(r.Value).Bot)))} at Hard, across the {remaining.Length} remaining Strongholds " +
            "(one game can count for both: your Stronghold and the bot's).");
        if (outside.Length > remaining.Length) Console.WriteLine($"Remaining Strongholds without a local deck: {string.Join(", ", outside.Except(remaining).Select(r => r.Key))}.");
        var open = first.Where(r => Needed(r.Value) != (0, 0)).Select(r => $"{r.Key} ({Short(Needed(r.Value))})").ToArray();
        Console.WriteLine($"First set: {first.Length - open.Length} of {first.Length} Strongholds at both targets{(open.Length == 0 ? "" : "; still short: " + string.Join(", ", open))}.");
        return 0;
    }
}
