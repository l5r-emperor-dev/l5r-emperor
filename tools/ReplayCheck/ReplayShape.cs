using System.Text.RegularExpressions;
using L5R.Core;

/// <summary>Issue #1262, stage 1 of the replay checks: a file holds a plain practice replay and nothing else, before the engine executes anything from it. The repository is public, so no text in
/// it may be a path, an address or a link. The file's form is checked by ReplayFile, which refuses unknown fields; every text in it is checked here, whatever field it is in.</summary>
internal static partial class ReplayShape
{
    private const int MaximumBytes = 1 << 20, MaximumCommands = 20000;

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{0,80}\.l5r\z")] public static partial Regex Name { get; }
    // Letters of any script, digits, space and the punctuation of card names and ids; never / \ @
    [GeneratedRegex(@"^[\w !&'(),.:\-#]{0,80}\z")] private static partial Regex Plain { get; }
    [GeneratedRegex(@"https?|www\.|\.com\b|\.exe\b", RegexOptions.IgnoreCase)] private static partial Regex Link { get; }
    [GeneratedRegex(@"^d[0-9]+:[0-9a-f]{32}\z")] private static partial Regex Digest { get; }

    /// <summary>What is wrong with a file, or null.</summary>
    public static string? Problem(byte[] bytes, out ReplayRecord? replay)
    {
        replay = null;
        if (bytes.Length > MaximumBytes) return $"{bytes.Length} bytes, over the {MaximumBytes} limit";
        try
        {
            if (Texts(ReplayFile.Contents(bytes)) is { } text) return text;
            replay = ReplayFile.Read(bytes);
        }
        catch (InvalidDataException e) { return e.Message; }
        if (replay.Commands is not { Length: >= 1 and <= MaximumCommands }) return $"expected 1 to {MaximumCommands} commands";
        var last = 0L;
        foreach (var (command, i) in replay.Commands.Select((c, i) => (c, i)))
        {
            if (command?.Type is null || command.PlayerId is not (0 or 1)) return $"command {i} has no type or no such player";
            if (command.ExpectedVersion < last) return $"command {i}: its version goes backwards";
            last = command.ExpectedVersion;
        }
        if (replay.FinalDigest is { } digest && !Digest.IsMatch(digest)) return "the final digest is not one";
        if (replay.CustomDecks is { } decks && (decks.Length != 2 || decks.Any(d => d?.Entries is not { Length: >= 1 and <= 200 } || d.Entries.Any(e => e?.Name is null || e.Count is < 1 or > 60)))) return "expected two decks with 1 to 200 entries of 1 to 60 cards";
        return null;
    }

    private static string? Texts(WireNode node) => node switch
    {
        WireText { Text: var text } when !Plain.IsMatch(text) || Link.IsMatch(text) => $"the text \"{text[..Math.Min(40, text.Length)]}\" is outside the allowed form",
        WireBytes => "it holds data that no replay has",
        WireList list => list.Items.Select(Texts).FirstOrDefault(t => t is not null),
        WireObject o => o.Names.Select(n => Texts(new WireText(n))).Concat(o.Values.Select(Texts)).FirstOrDefault(t => t is not null),
        _ => null,
    };
}
