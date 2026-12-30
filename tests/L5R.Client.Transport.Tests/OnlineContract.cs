using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using L5R.Client;
using L5R.Core;
using L5R.Server;

/// <summary>Issue #1764: the shape of everything that crosses the wire, in both directions, recorded in online-contract.txt beside the online version it belongs to. Two builds of the same version must
/// mean the same messages, so the shapes may change only together with MatchEngine.ProtocolVersion. It knows names and types; a new meaning for an old field, or a new word in a text field, still needs
/// somebody to think of it.</summary>
internal static class OnlineContract
{
    private const string Accepts = "server accepts", Sends = "server sends", GameSends = "game sends", GameReads = "game reads";
    internal sealed record Contract(int Version, int Oldest, string Content, SortedDictionary<string, string> Shapes);

    internal static Contract Current()
    {
        var shapes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var server = new JsonSerializerOptions(Protocol.Json) { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        var game = new JsonSerializerOptions(JsonSerializerDefaults.Web) { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        foreach (var type in new[] { typeof(ClientHello), typeof(ClientCommit), typeof(ClientDeck), typeof(ClientReveal), typeof(ClientRematch), typeof(ClientLeave), typeof(CommandEnvelope) }) Describe(shapes, Accepts, type, server);
        foreach (var type in new[] { typeof(HealthReport), typeof(SeatReservation), typeof(DealMessage), typeof(RoomMessage), typeof(StateMessage), typeof(CommandReply), typeof(ErrorMessage) }) Describe(shapes, Sends, type, server);
        foreach (var type in new[] { typeof(Outgoing.Hello), typeof(Outgoing.Commit), typeof(Outgoing.DeckChoice), typeof(Outgoing.Reveal), typeof(Outgoing.RematchChoice), typeof(Outgoing.Leave), typeof(Outgoing.Command) }) Describe(shapes, GameSends, type, game);
        Describe(shapes, GameSends, MatchSession.ToWire(new GameCommand("pass", 0, 0)).GetType(), game, "GameCommand");
        foreach (var type in new[] { typeof(RoomSeat), typeof(MatchSession.DealProgress), typeof(RoomStatus), typeof(MatchView), typeof(ActionOption) }) Describe(shapes, GameReads, type, game);
        foreach (var header in new[] { OnlineVersion.ProtocolHeader, OnlineVersion.ContentHeader, SealedConnection.DeviceHeader }) shapes[$"{GameSends} header {header}"] = "text";
        return new(MatchEngine.ProtocolVersion, OnlineVersion.OldestAccepted, MatchEngine.ContentVersion, shapes);
    }

    private static string Describe(SortedDictionary<string, string> shapes, string way, Type type, JsonSerializerOptions options, string? called = null)
    {
        if (Nullable.GetUnderlyingType(type) is { } inner) return Describe(shapes, way, inner, options);
        if (type.IsEnum)
        {
            // Enums cross as numbers, so their order is part of the message.
            var written = JsonSerializer.Serialize(Enum.GetValues(type).GetValue(0), type, options).StartsWith('"') ? "words" : "numbers";
            shapes[$"{way} {type.Name}"] = written + " " + string.Join(' ', Enum.GetValues(type).Cast<object>().Select(v => $"{v}={Convert.ToInt64(v)}"));
            return type.Name;
        }
        var info = options.GetTypeInfo(type);
        if (info.Kind == JsonTypeInfoKind.Enumerable) return "list of " + Describe(shapes, way, info.ElementType!, options);
        if (info.Kind == JsonTypeInfoKind.Dictionary) return $"map from {Describe(shapes, way, info.KeyType!, options)} to {Describe(shapes, way, info.ElementType!, options)}";
        if (info.Kind != JsonTypeInfoKind.Object) return type.Name;
        var name = called ?? type.Name;
        if (!shapes.TryAdd($"{way} {name}", "object")) return name;
        foreach (var property in info.Properties)
            shapes[$"{way} {name}.{property.Name}"] = Describe(shapes, way, property.PropertyType, options)
                + (property.IsGetNullable || Nullable.GetUnderlyingType(property.PropertyType) is not null ? " or null" : "") + (way == Accepts ? property.IsRequired ? ", required" : ", optional" : "");
        return name;
    }

    /// <summary>What has changed, and whether a game built before the change can no longer play on the server built after it.</summary>
    internal static (string Line, bool Breaks)[] Changes(Contract old, Contract now)
    {
        var changes = new List<(string, bool)>();
        foreach (var key in old.Shapes.Keys.Union(now.Shapes.Keys).Order(StringComparer.Ordinal))
        {
            var (had, has) = (old.Shapes.GetValueOrDefault(key), now.Shapes.GetValueOrDefault(key));
            if (had == has) continue;
            // What the game sends and reads is no trouble for an older one: it keeps its own.
            var ours = key.StartsWith(GameSends, StringComparison.Ordinal) || key.StartsWith(GameReads, StringComparison.Ordinal);
            if (had is null) changes.Add(($"added    {key}: {has}", !ours && has!.EndsWith(", required", StringComparison.Ordinal) && old.Shapes.ContainsKey(key[..key.LastIndexOf('.')])));
            else if (has is null) changes.Add(($"removed  {key}: {had}", !ours));
            else changes.Add(($"changed  {key}: {had}  ->  {has}", !ours && !has.StartsWith(had + " ", StringComparison.Ordinal))); // a word added at the end of an enum
        }
        if (old.Content != now.Content) changes.Add(($"changed  content version: {old.Content}  ->  {now.Content}", true));
        return [.. changes];
    }

    /// <summary>Why the recorded contract may not be replaced by the present one, or null.</summary>
    internal static string? Refusal(Contract old, Contract now)
    {
        var changes = Changes(old, now);
        if (now.Oldest > now.Version) return $"OnlineVersion.OldestAccepted ({now.Oldest}) is newer than MatchEngine.ProtocolVersion ({now.Version}).";
        if (now.Version < old.Version || now.Oldest < old.Oldest) return $"The online versions went down: {old.Version} from {old.Oldest}, now {now.Version} from {now.Oldest}.";
        if (changes.Length == 0) return null;
        var list = string.Join('\n', changes.Select(c => (c.Breaks ? "  ! " : "    ") + c.Line));
        var breaks = changes.Any(c => c.Breaks);
        var next = old.Version + 1;
        if (now.Version > old.Version && (!breaks || now.Oldest > old.Version)) return null;
        return $"The online messages changed since version {old.Version} was recorded:\n{list}\nDecide what this means for games already installed:\n"
            + $"  1. Set MatchEngine.ProtocolVersion to {next} and add a line about it to its comment.\n"
            + (breaks ? $"  2. Lines with ! stop older games from playing. Set OnlineVersion.OldestAccepted to {next}, or change the messages so that older games still work.\n"
                : $"  2. Older games can ignore this, so OnlineVersion.OldestAccepted may stay {old.Oldest}. Raise it only if they would misunderstand the change.\n")
            + "  3. Record it: dotnet run --project tests/L5R.Client.Transport.Tests -- --record-online-contract\n"
            + "The server and the games must then be updated together. See docs/decisions/2026-12-30-online-versions.md.";
    }

    private static string File
    {
        get
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
                if (System.IO.File.Exists(Path.Combine(folder.FullName, "docs", "rules", "RULINGS.md"))) return Path.Combine(folder.FullName, "tests", "L5R.Client.Transport.Tests", "online-contract.txt");
            throw new DirectoryNotFoundException("The repository was not found above the tests.");
        }
    }

    private static Contract Read()
    {
        var lines = System.IO.File.ReadAllLines(File).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split(": ", 2)).ToDictionary(p => p[0], p => p[1]);
        string Take(string key) { var value = lines[key]; lines.Remove(key); return value; }
        return new(int.Parse(Take("online version")), int.Parse(Take("oldest accepted")), Take("content version"), new(lines, StringComparer.Ordinal));
    }

    public static int Record()
    {
        var now = Current();
        if (System.IO.File.Exists(File) && Refusal(Read(), now) is { } refusal) { Console.Error.WriteLine(refusal); return 1; }
        System.IO.File.WriteAllText(File, "# The shape of every online message (OnlineContract.cs, issue #1764). Written by --record-online-contract; do not edit it to make the check pass.\n"
            + $"online version: {now.Version}\noldest accepted: {now.Oldest}\ncontent version: {now.Content}\n\n" + string.Concat(now.Shapes.Select(s => $"{s.Key}: {s.Value}\n")));
        Console.WriteLine($"Recorded {now.Shapes.Count} lines for online version {now.Version}.");
        return 0;
    }

    public static void Check()
    {
        void Is(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        var now = Current(); var recorded = Read();
        if (Refusal(recorded, now) is { } refusal) throw new InvalidOperationException(refusal);
        Is(recorded.Version == now.Version && recorded.Oldest == now.Oldest && Changes(recorded, now).Length == 0, "The online version was raised but its messages were not recorded: dotnet run --project tests/L5R.Client.Transport.Tests -- --record-online-contract");

        // Whatever the game sends, the server has a place for; whatever it reads of a message, the server sends.
        foreach (var (sent, accepted) in new[] { ("Hello", "ClientHello"), ("Commit", "ClientCommit"), ("DeckChoice", "ClientDeck"), ("Reveal", "ClientReveal"), ("RematchChoice", "ClientRematch"), ("Leave", "ClientLeave"), ("Command", "CommandEnvelope"), ("GameCommand", "WireGameCommand") })
            foreach (var key in now.Shapes.Keys.Where(k => k.StartsWith($"{GameSends} {sent}.", StringComparison.Ordinal))) Is(now.Shapes.ContainsKey($"{Accepts} {accepted}{key[key.LastIndexOf('.')..]}"), $"The server does not know {key}.");
        foreach (var (read, sent) in new[] { ("DealProgress", "DealMessage"), ("RoomStatus", "RoomMessage"), ("ActionOption", "AvailableAction") })
            foreach (var key in now.Shapes.Keys.Where(k => k.StartsWith($"{GameReads} {read}.", StringComparison.Ordinal))) Is(now.Shapes.ContainsKey($"{Sends} {sent}{key[key.LastIndexOf('.')..]}"), $"The server does not send {key}.");

        // The rule itself, on small changes to the real contract.
        Contract With(string key, string? shape, int version = 0, int oldest = 0)
        {
            var shapes = new SortedDictionary<string, string>(now.Shapes, StringComparer.Ordinal); if (shape is null) shapes.Remove(key); else shapes[key] = shape;
            return now with { Shapes = shapes, Version = now.Version + version, Oldest = oldest == 0 ? now.Oldest : now.Version + oldest };
        }
        var added = $"{Sends} PlayerView.somethingNew";
        Is(Refusal(now, With(added, "Int32"))?.Contains(added) == true, "A new field without a new version is refused, and the refusal names it.");
        Is(Refusal(now, With(added, "Int32", version: 1)) is null, "With a new version, older games may still play.");
        Is(Refusal(now, With($"{Accepts} ClientHello.somethingNew", "Int32, required", version: 1)) is not null, "A field older games would have to send shuts them out.");
        Is(Refusal(now, With($"{Accepts} ClientHello.somethingNew", "Int32, optional", version: 1)) is null, "One they may leave out does not.");
        Is(Refusal(now, With($"{Sends} PlayerView.honor", null, version: 1)) is not null, "So does a field they no longer get.");
        Is(Refusal(now, With($"{Sends} PlayerView.honor", null, version: 1, oldest: 1)) is null, "Unless they are no longer accepted.");
        Is(Refusal(now, With($"{Sends} Phase", now.Shapes[$"{Sends} Phase"] + " Later=99", version: 1)) is null, "A new phase at the end changes no older number.");
    }
}
