using System.Security.Cryptography;
using System.Text;

namespace L5R.Core;

/// <summary>Issue #1718: the numbers that stand for texts in compact messages (<see cref="OnlineCodec"/>). Two lists, one after the other:
/// <para>The words of OnlineWords.txt: field names and common texts. Words are only ever added at the end; a game says how many it knows, so an older one is sent only those.</para>
/// <para>The names of this build's cards and its abilities, made from the engine. They are used only when both ends have the same <see cref="CatalogueId"/>. Otherwise names and card
/// definitions are spelled out: larger, and just as right.</para></summary>
public static class OnlineWords
{
    private const int Offset = 1 << 16; // where the second list begins, however long the first one becomes
    private static readonly string[] Words = Read();
    private static readonly Dictionary<string, int> Numbers = Index(Words);
    private static readonly Tree Common = Tree.Of(Words);
    private static readonly Lazy<CardList> Cards = new(() => new CardList());

    /// <summary>How many words this build knows.</summary>
    public static int Count => Words.Length;
    /// <summary>Names the cards and abilities of this build: two builds with the same value read the same numbers alike.</summary>
    public static string CatalogueId => Cards.Value.Id;
    /// <summary>Names the first <paramref name="count"/> words, for the check that none of them ever changes.</summary>
    internal static string Fingerprint(int count) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', Words.Take(count)))))[..16];

    /// <summary>What the word list held when each online version was recorded: "# version 7: 400 words 0123456789abcdef".</summary>
    internal static (int Version, int Count, string Fingerprint)[] Recorded => _recorded!;
    private static (int, int, string)[]? _recorded; // no value here: Read() has set it by then

    /// <summary>How many words a game of this online version knows; none for a version that is not recorded.</summary>
    public static int CountFor(int version) => version >= MatchEngine.ProtocolVersion ? Count : Recorded.LastOrDefault(r => r.Version <= version).Count;

    private static string[] Read()
    {
        using var reader = new StreamReader(typeof(OnlineWords).Assembly.GetManifestResourceStream("L5R.OnlineWords.txt")!);
        var lines = reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        _recorded = [.. lines.Where(l => l.StartsWith("# version ", StringComparison.Ordinal)).Select(l => l.Split(' ')).Select(p => (int.Parse(p[2].TrimEnd(':')), int.Parse(p[3]), p[5]))];
        return [.. lines.Where(l => l.StartsWith('|')).Select(l => l[1..^1])];
    }

    private static Dictionary<string, int> Index(string[] list) { var index = new Dictionary<string, int>(StringComparer.Ordinal); for (var i = 0; i < list.Length; i++) index.TryAdd(list[i], i); return index; }

    internal static int? Whole(string text, int words, bool catalogue) => Numbers.TryGetValue(text, out var at) && at < words ? at
        : catalogue && Cards.Value.Numbers.TryGetValue(text, out at) ? Offset + at : null;

    internal static string At(int number, bool catalogue) => number < Words.Length ? Words[number]
        : catalogue && number >= Offset && number - Offset < Cards.Value.Names.Length ? Cards.Value.Names[number - Offset] : throw new InvalidDataException("An online message uses a word this game does not know.");

    /// <summary>The longest word that stands at this place in a text and is worth a number.</summary>
    internal static (int? Number, int Length) Longest(string text, int at, int words, bool catalogue)
    {
        var (number, length) = Common.Longest(text, at, words);
        if (catalogue && Cards.Value.Tree.Longest(text, at, int.MaxValue) is var (name, longer) && longer > length) (number, length) = (name + Offset, longer);
        return length >= 3 ? (number, length) : (null, 0);
    }

    internal static int? CardAt(WireObject card) => card["id"] is WireText id && Cards.Value.Places.TryGetValue(id.Text, out var at) && WireNode.Same(Cards.Value.Definitions[at], card) ? at : null;
    /// <summary>The catalogue's own card and the way it is written, each found from the other, so that neither is made anew for every message.</summary>
    internal static WireNode? WrittenCard(CardDefinition card) => Cards.Value.Places.TryGetValue(card.Id, out var at) && ReferenceEquals(Cards.Value.Known[at], card) ? Cards.Value.Definitions[at] : null;
    internal static CardDefinition? KnownCard(WireNode node) => Cards.Value.Written.GetValueOrDefault(node);
    internal static WireObject CardNumber(int number) => Cards.Value.Definitions[number];

    private sealed class CardList
    {
        public WireObject[] Definitions { get; }
        public CardDefinition[] Known { get; }
        public Dictionary<WireNode, CardDefinition> Written { get; } = new(ReferenceEqualityComparer.Instance);
        public Dictionary<string, int> Places { get; }
        public string[] Names { get; }
        public Dictionary<string, int> Numbers { get; }
        public Tree Tree { get; }
        public string Id { get; }

        public CardList()
        {
            var cards = CardCatalog.Cards.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => c.Value).ToArray();
            Definitions = [.. cards.Select(c => (WireObject)OnlineMapper.WriteNew(c))]; Known = cards;
            for (var i = 0; i < cards.Length; i++) Written.Add(Definitions[i], cards[i]);
            Places = new(StringComparer.Ordinal); for (var i = 0; i < cards.Length; i++) Places.TryAdd(cards[i].Id, i);
            Names = [.. cards.SelectMany(c => new[] { c.Id, c.Name }).Concat(AbilityCatalog.All.OrderBy(a => a.Key, StringComparer.Ordinal).SelectMany(a => new[] { a.Key, a.Value.Label }))
                .Where(n => n is { Length: >= 3 }).Distinct(StringComparer.Ordinal)];
            Numbers = Index(Names); Tree = Tree.Of(Names);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var definition in Definitions) hash.AppendData(BitConverter.GetBytes(definition.Hash));
            foreach (var name in Names) hash.AppendData(Encoding.UTF8.GetBytes(name + "\n"));
            Id = Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
        }
    }

    /// <summary>Finds the longest known word at a place, letter by letter.</summary>
    private sealed class Tree
    {
        private readonly Dictionary<(int Node, char Letter), int> _next = [];
        private readonly List<int> _words = [-1];

        public static Tree Of(string[] words)
        {
            var tree = new Tree();
            for (var i = 0; i < words.Length; i++)
            {
                var node = 0;
                foreach (var letter in words[i])
                {
                    if (!tree._next.TryGetValue((node, letter), out var next)) { next = tree._words.Count; tree._words.Add(-1); tree._next[(node, letter)] = next; }
                    node = next;
                }
                if (tree._words[node] < 0) tree._words[node] = i;
            }
            return tree;
        }

        public (int? Word, int Length) Longest(string text, int at, int below)
        {
            var (node, word, length) = (0, (int?)null, 0);
            for (var i = at; i < text.Length && _next.TryGetValue((node, text[i]), out node); i++) if (_words[node] is >= 0 and var found && found < below) (word, length) = (found, i + 1 - at);
            return (word, length);
        }
    }
}
