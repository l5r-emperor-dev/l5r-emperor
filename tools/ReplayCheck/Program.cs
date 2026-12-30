using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using L5R.Core;

// Issue #1262, stage 2 of the replay checks: every replay under replays/games is rebuilt by the engine from its seed and its two decks (deck legality exactly as practice
// checks it) and every logged command is executed; a refused command is a finding with its number and the engine's reason. The facts the engine reaches (commands, turns,
// winner, the decks' strongholds and fingerprints) must match replays/index.json. Only games the current rules accept are kept: there is no exemption list. Before that, every file is proved a plain replay (ReplayShape.cs), the file names and the index hashes included.
//
//   dotnet run -c Release --project tools/ReplayCheck                 check every replay against the engine and the index
//   dotnet run -c Release --project tools/ReplayCheck -- --write-index    add new replays to the index and refresh its facts (notes and status are kept)
//   dotnet run -c Release --project tools/ReplayCheck -- --decks          print the plays-by-Stronghold tables and the games still needed for bot training (reads the index only)
//   dotnet run -c Release --project tools/ReplayCheck -- --write-index --reverify "REASON"
//       issue #1449 (Mendon's choice): a game whose every command is still accepted but whose end state is now represented differently (a lasting Event discarded, with a reminder) keeps
//       its file untouched; its index entry records the export's digest, the digest the engine now reaches, and the reason. The check then accepts exactly that pair -- any other
//       difference is still a finding. Only with --reverify, never by a plain --write-index.
//   dotnet run -c Release --project tools/ReplayCheck -- --convert FROM TO
//       issue #1718: writes every JSON export of before online version 7 in the folder FROM as a .l5r file in the folder TO, and proves each holds the same. Nothing in FROM is changed.
//   (run from the repository root, or pass --root DIR)

if (args is ["--convert", var from, var to]) return ConvertOld(from, to);
var root = Directory.GetCurrentDirectory(); var write = false; var deckTable = false; string? reverify = null;
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--root" && i + 1 < args.Length) root = args[++i];
    else if (args[i] == "--write-index") write = true;
    else if (args[i] == "--decks") deckTable = true;
    else if (args[i] == "--reverify" && i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1])) reverify = args[++i];
    else { Console.Error.WriteLine($"unknown argument {args[i]}"); return 2; }
}
var games = Path.Combine(root, "replays", "games"); var indexPath = Path.Combine(root, "replays", "index.json");
var findings = new List<string>();
if (deckTable) return DeckTable.Print(root);
if (reverify is not null && !write) { Console.Error.WriteLine("--reverify records into the index: use it with --write-index"); return 2; }


var strict = Strict();
var index = File.Exists(indexPath) ? JsonSerializer.Deserialize<ReplayIndex>(File.ReadAllText(indexPath), strict) ?? new ReplayIndex(1, [], []) : new ReplayIndex(1, [], []);
var listed = index.Games.ToDictionary(g => g.File, StringComparer.Ordinal);
var rows = new List<IndexEntry>();
// Stage 1 for every file first: nothing is executed while any of them is not a plain replay.
var replays = new Dictionary<string, ReplayRecord>(StringComparer.Ordinal);
foreach (var entry in new DirectoryInfo(games).GetFileSystemInfos())
{
    if (entry is not FileInfo file || file.LinkTarget is not null || !ReplayShape.Name.IsMatch(entry.Name)) { findings.Add($"{entry.Name}: expected only plain files named with lower-case letters, digits and hyphens, ending {ReplayFile.Extension}"); continue; }
    if (ReplayShape.Problem(File.ReadAllBytes(entry.FullName), out var plain) is { } problem) findings.Add($"{entry.Name}: not a plain replay: {problem}"); else replays[entry.Name] = plain!;
}
if (findings.Count > 0) { foreach (var f in findings) Console.WriteLine(f); return 1; }
var replayed = new System.Collections.Concurrent.ConcurrentDictionary<string, (ReplayFacts? Facts, string? Problem, Reverified? Reverified)>(StringComparer.Ordinal);
Parallel.ForEach(replays, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 2, 8) }, r =>
{
    var facts = Check(r.Value, listed.GetValueOrDefault(r.Key), out var problem, out var reverified);
    replayed[r.Key] = (facts, problem, reverified);
});
foreach (var path in Directory.GetFiles(games, "*.l5r").OrderBy(p => p, StringComparer.Ordinal))
{
    var name = Path.GetFileName(path); var bytes = File.ReadAllBytes(path);
    listed.TryGetValue(name, out var entry);
    var (facts, problem, reverified) = replayed[name];
    if (problem is not null) findings.Add($"{name}: {problem} (a game the current rules refuse is retired: move it out of replays/games and add it to the index's retired list with the reason)");
    var row = new IndexEntry(name, Convert.ToHexStringLower(SHA256.HashData(bytes)), facts?.Commands ?? entry?.Commands ?? 0, facts?.Turns ?? entry?.Turns ?? 0, facts is null ? entry?.Winner : facts.Winner,
        facts?.Decks ?? entry?.Decks ?? [], entry?.Note ?? "", facts?.Practice ?? entry?.Practice, facts?.Digest ?? entry?.Digest ?? false, reverified);
    if (entry is null && !write) findings.Add($"{name}: not in replays/index.json (run with --write-index)");
    else if (entry is not null && !write && facts is not null && !Same(entry, row)) findings.Add($"{name}: the index's facts differ from the engine's ({Facts(entry)} listed, {Facts(row)} replayed); run with --write-index");
    rows.Add(row);
    Console.WriteLine($"  {(problem is null ? "ok  " : "FAIL")} {name}: {Facts(row)}");
}
foreach (var gone in listed.Keys.Except(rows.Select(r => r.File), StringComparer.Ordinal)) findings.Add($"replays/index.json lists {gone}, which is not in replays/games (a retired game belongs in the retired list)");
foreach (var back in index.Retired.Where(r => File.Exists(Path.Combine(games, r.File)))) findings.Add($"{back.File} is in replays/games and in the retired list");
if (write)
{
    var json = JsonSerializer.Serialize(new ReplayIndex(1, rows.ToArray(), index.Retired), new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    File.WriteAllText(indexPath, json.Replace("\r\n", "\n") + "\n");
    Console.WriteLine($"wrote replays/index.json ({rows.Count} games)");
}
foreach (var f in findings) Console.WriteLine(f);
Console.WriteLine($"{rows.Count} replay(s) rebuilt by engine content {MatchEngine.ContentVersion}: {(findings.Count == 0 ? "every card and every move legal" : $"{findings.Count} finding(s)")}");
return findings.Count == 0 ? 0 : 1;

ReplayFacts? Check(ReplayRecord replay, IndexEntry? entry, out string? problem, out Reverified? reverified)
{
    problem = null; reverified = entry?.Reverified;
    if (replay.ContentVersion != MatchEngine.ContentVersion) { problem = $"recorded with content {replay.ContentVersion}; this engine is {MatchEngine.ContentVersion}"; return null; }
    MatchEngine game;
    try { game = MatchEngine.Setup(replay); } // the match exactly as recorded: seed, both decks reviewed as practice reviews them, idle battle passes
    catch (ArgumentException e) { problem = $"the match cannot be set up: {e.Message}"; return null; }
    for (var i = 0; i < replay.Commands.Length; i++)
    {
        var c = replay.Commands[i];
        CommandResult result;
        // Issue #1394 (T4): an engine fault on one replay is a finding about that replay, named, not the end of the whole check.
        try { result = game.Execute(c); }
        catch (Exception e) when (e is not OutOfMemoryException) { problem = $"command {i} ({c.Type}, seat {c.PlayerId}, version {c.ExpectedVersion}) made the engine fail: {e.GetType().Name}: {e.Message}"; break; }
        if (!result.Accepted) { problem = $"command {i} ({c.Type}, seat {c.PlayerId}, version {c.ExpectedVersion}) refused: {result.Error}"; break; } // the facts then describe the game as far as it replays
        // Issue #1436 (Mendon, Moksha Patam): Honor an action's effects gained is read when that action is done. With no decision open, nothing may be left unread: an action that ended
        // another way (Shinden Asahina's answer did) skipped its after-action traits and Reactions.
        if (game.State is { CurrentActionHonorGained: true, PendingChoice: null, PendingAttack: null, PendingDuel: null }) { problem = $"command {i} ({c.Type}, seat {c.PlayerId}) ended an action whose Honor gain was never seen by its after-action traits (Moksha Patam)"; break; }
    }
    // issue #1266: an export that carries its final state's digest must reach it, so a game that diverges under today's rules while every command is still accepted is caught
    if (problem is null && replay.FinalDigest is { } digest && digest != game.Digest())
    {
        // Issue #1449: a difference the index records, with its reason, is the one difference accepted; --reverify records a new one.
        if (entry?.Reverified is { } known && known.Recorded == digest && known.Replayed == game.Digest()) { }
        else if (reverify is not null) reverified = new Reverified(digest, game.Digest(), reverify);
        else problem = $"every command is accepted but the game ends in a different state than recorded ({digest} recorded, {game.Digest()} replayed)";
    }
    else reverified = null;
    var decks = (replay.CustomDecks ?? []).Select((d, seat) => Deck(d, game, seat)).ToArray();
    return new ReplayFacts(replay.Commands.Length, game.TurnNumber, problem is null ? game.WinnerId : null, decks, replay.Practice, replay.FinalDigest is not null);
}

static JsonSerializerOptions Strict() => new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

static int ConvertOld(string from, string to)
{
    var strict = Strict(); Directory.CreateDirectory(to); long before = 0, after = 0; var files = Directory.GetFiles(from, "*.json");
    foreach (var path in files)
    {
        var old = File.ReadAllBytes(path); var replay = JsonSerializer.Deserialize<ReplayRecord>(old, strict)!; var made = ReplayFile.Write(replay);
        if (JsonSerializer.Serialize(ReplayFile.Read(made), strict) != JsonSerializer.Serialize(replay, strict)) { Console.Error.WriteLine($"{path}: the new file does not hold the same"); return 1; }
        AtomicFile.WriteAllBytes(Path.Combine(to, Path.GetFileNameWithoutExtension(path) + ReplayFile.Extension), made, overwrite: false);
        before += old.Length; after += made.Length;
    }
    Console.WriteLine($"{files.Length} replays, {before:N0} bytes as JSON, {after:N0} now");
    return 0;
}

// a deck's stronghold as the engine set it up (the printing the deck names, experienced or not), its size and a fingerprint of its list
DeckFacts Deck(Deck deck, MatchEngine game, int seat)
{
    var stronghold = game.State.Cards.Values.FirstOrDefault(c => c.OwnerId == seat && c.Zone == Zone.Stronghold) is { } card ? CardCatalog.Get(card.DefinitionId).Name : "?";
    return new DeckFacts(stronghold, deck.Entries.Sum(e => e.Count), DeckTable.Fingerprint(deck));
}

bool Same(IndexEntry a, IndexEntry b) => a.Sha256 == b.Sha256 && a.Commands == b.Commands && a.Turns == b.Turns && a.Winner == b.Winner && a.Decks.SequenceEqual(b.Decks) && a.Practice == b.Practice && a.Digest == b.Digest && a.Reverified == b.Reverified;
string Facts(IndexEntry e) => $"{(e.Practice is { } p ? $"{p.YourDeck} v {p.OpponentDeck} ({p.BotLevel}), " : "")}{(e.Digest ? "final state verified, " : "")}{e.Commands} commands, turn {e.Turns}, {(e.Winner is { } w ? $"seat {w} won" : "unfinished")}, {string.Join(" v ", e.Decks.Select(d => $"{d.Stronghold} ({d.Cards}, {d.Fingerprint})"))}";


record DeckFacts(string Stronghold, int Cards, string Fingerprint);
record ReplayFacts(int Commands, int Turns, int? Winner, DeckFacts[] Decks, PracticeLabels? Practice, bool Digest);
record IndexEntry(string File, string Sha256, int Commands, int Turns, int? Winner, DeckFacts[] Decks, string Note, PracticeLabels? Practice = null, bool Digest = false, Reverified? Reverified = null);
/// <summary>Issue #1449: the export's recorded end-state digest, the one the engine now reaches with every command accepted, and why they differ.</summary>
record Reverified(string Recorded, string Replayed, string Reason);
/// <summary>A game taken out of replays/games because the current rules refuse it: the file's last commit keeps it; the reason says which change.</summary>
record RetiredEntry(string File, string Sha256, string Reason);
record ReplayIndex(int Version, IndexEntry[] Games, RetiredEntry[] Retired);
