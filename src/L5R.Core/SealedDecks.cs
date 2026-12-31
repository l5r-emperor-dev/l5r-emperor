using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace L5R.Core;

/// <summary>Issue #1717: one sealed deck order. Order is the root over every position (which card lies there), Cards the root over every card (what it is). They are separate because where a
/// card lay says when it was drawn, which the opponent may not know. Number 0 is the cards that start on the table: they have no order.</summary>
public sealed record DeckSeal(int Number, int Player, string Deck, int Count, string Order, string Cards);

/// <summary>What proves one card against its seal. Position, PositionSalt and PositionPath are left out for a player who may not know when the card was drawn.</summary>
public sealed record CardOpening(int Seal, string Card, string Definition, int Index, byte[] Salt, byte[][] Path, int? Position = null, byte[]? PositionSalt = null, byte[][]? PositionPath = null);

/// <summary>The hashing of a seal: a Merkle tree of SHA-256, each leaf with its own secret salt so that nobody can try guesses against it.</summary>
public static class DeckSealing
{
    public static byte[] CardLeaf(string room, int seal, string card, string definition, byte[] salt) => Leaf(FormattableString.Invariant($"card|{room}|{seal}|{card}|{definition}|"), salt);
    public static byte[] PositionLeaf(string room, int seal, int position, string card, byte[] salt) => Leaf(FormattableString.Invariant($"position|{room}|{seal}|{position}|{card}|"), salt);
    private static byte[] Leaf(string text, byte[] salt) => SHA256.HashData([0, .. Encoding.UTF8.GetBytes("l5r seal v1|" + text), .. salt]);
    private static byte[] Join(byte[] left, byte[] right) => SHA256.HashData([1, .. left, .. right]);

    /// <summary>Every level of the tree, the leaves first and the root last. A node without a neighbour moves up unchanged.</summary>
    public static byte[][][] Tree(byte[][] leaves)
    {
        if (leaves.Length == 0) return [[SHA256.HashData("l5r seal v1|empty"u8)]];
        var levels = new List<byte[][]> { leaves };
        while (levels[^1].Length > 1) levels.Add([.. levels[^1].Chunk(2).Select(pair => pair.Length == 2 ? Join(pair[0], pair[1]) : pair[0])]);
        return [.. levels];
    }

    public static string Root(byte[][][] tree) => Convert.ToHexStringLower(tree[^1][0]);

    public static byte[][] Path(byte[][][] tree, int index)
    {
        var path = new List<byte[]>();
        foreach (var level in tree[..^1]) { if ((index ^ 1) < level.Length) path.Add(level[index ^ 1]); index /= 2; }
        return [.. path];
    }

    public static bool Verify(string root, int count, int index, byte[] leaf, byte[][]? path)
    {
        if (index < 0 || index >= count || path is null) return false;
        var used = 0;
        for (var size = count; size > 1; size = (size + 1) / 2, index /= 2)
        {
            if ((index ^ 1) >= size) continue;
            if (used == path.Length || path[used] is not { Length: 32 } other) return false;
            leaf = index % 2 == 0 ? Join(leaf, other) : Join(other, leaf);
            used++;
        }
        return used == path.Length && Convert.ToHexStringLower(leaf) == root;
    }

    /// <summary>An Event whose effect lasts becomes two (EventReminders.cs): the reminder keeps the Event's name and the card in the discard pile has the same name with "-discarded".
    /// This is the Event's name for that card, and the name itself for any other.</summary>
    public static string WholeEvent(string name) => name.IndexOf(MatchEngine.DiscardedHalf, StringComparison.Ordinal) is > 0 and var end ? name[..end] : name;

    /// <summary>Every card a view shows the face of, other than those still in a deck (a search shows them, and says nothing of where they lie).</summary>
    public static IEnumerable<(string Id, string Definition, Zone Zone, int Owner)> ShownCards(WireNode node)
    {
        if (node is WireList list) { foreach (var item in list.Items) foreach (var card in ShownCards(item)) yield return card; yield break; }
        if (node is not WireObject shown) yield break;
        if (shown["id"] is WireText id && shown["zone"] is WireNumber zone && shown["ownerId"] is WireNumber owner && shown["definition"] is WireObject definition && (Zone)zone.Value is not (Zone.DynastyDeck or Zone.FateDeck))
            yield return (id.Text, (definition["id"] as WireText)?.Text ?? "", (Zone)zone.Value, (int)owner.Value);
        for (var i = 0; i < shown.Names.Length; i++)
            if (shown.Names[i] != "definition") foreach (var card in ShownCards(shown.Values[i])) yield return card;
    }
}

/// <summary>The player's side of the seals: keeps what the server has committed to in this match and says what is wrong with a state that does not agree with it.</summary>
public sealed class SealedTable(string room, int player)
{
    private readonly Dictionary<int, DeckSeal> seals = [];
    private readonly Dictionary<string, CardOpening> opened = [];
    public int SealCount => seals.Count;
    public int OpenedCount => opened.Count;

    /// <summary>Null when everything agrees. The view is the message itself, so no card in it can be missed.</summary>
    public string? Problem(DeckSeal[]? newSeals, CardOpening[]? openings, WireNode view)
    {
        foreach (var seal in newSeals ?? [])
        {
            if (seals.TryGetValue(seal.Number, out var known) ? known != seal : seal.Number != seals.Count) return $"seal {seal.Number} changed or is out of turn";
            seals[seal.Number] = seal;
        }
        foreach (var opening in openings ?? [])
        {
            if (!seals.TryGetValue(opening.Seal, out var seal) || !DeckSealing.Verify(seal.Cards, seal.Count, opening.Index, DeckSealing.CardLeaf(room, seal.Number, opening.Card, opening.Definition, opening.Salt), opening.Path))
                return $"{opening.Card} is not the card that was sealed";
            if (opening.Position is int position && !DeckSealing.Verify(seal.Order, seal.Count, position, DeckSealing.PositionLeaf(room, seal.Number, position, opening.Card, opening.PositionSalt ?? []), opening.PositionPath))
                return $"{opening.Card} was not where the seal says";
            if (opened.TryGetValue(opening.Card, out var before) && before.Definition != opening.Definition) return $"{opening.Card} became another card";
            opened[opening.Card] = opening;
        }
        foreach (var (id, definition, zone, owner) in DeckSealing.ShownCards(view))
        {
            if (!id.StartsWith(MatchEngine.DealtName, StringComparison.Ordinal)) { if (id.StartsWith("card-", StringComparison.Ordinal)) return $"{id} is a card without a seal"; continue; }
            var halved = false; // the card of an Event whose effect lasts is proved by the Event it was
            if (!opened.TryGetValue(id, out var opening) && !(halved = opened.TryGetValue(DeckSealing.WholeEvent(id), out opening))) return $"{id} was shown without its proof";
            if (opening!.Definition != definition) return $"{id} was sealed as {opening.Definition} and shown as {definition}";
            // A card of the opponent's deck in this player's hand is a gift they took (issue #1783). It was shown to them, and the server may not say when the opponent drew it.
            if (!halved && zone == Zone.Hand && owner == player && opening.Seal > 0 && seals[opening.Seal].Player == player && opening.Position is null) return $"{id} was drawn without saying where it lay";
        }
        // While an order is the latest of its deck, only its top cards have left it.
        var latest = seals.Values.Where(s => s.Number > 0).GroupBy(s => (s.Player, s.Deck)).ToDictionary(g => g.Max(s => s.Number), g => g.MaxBy(s => s.Number)!);
        foreach (var opening in opened.Values)
            if (opening.Position is int position && latest.TryGetValue(opening.Seal, out var seal)
                && position >= seal.Count - ((view["players"] as WireList)?.Items.ElementAtOrDefault(seal.Player)?[seal.Deck == SearchDeck.Fate ? "fateDeckCount" : "dynastyDeckCount"] as WireNumber)?.Value)
                return $"{opening.Card} did not come from the top of the deck";
        return null;
    }
}

// The server's side. It lives in the engine of a keyed match, beside the match key and outside MatchState: a replay of the same moves with the same key rebuilds exactly the same seals.
public sealed partial class MatchEngine
{
    /// <summary>What the numbers of dealt cards start with outside the engine. A card gets a new one each time its deck is shuffled, so nobody can follow it back into the deck. The engine
    /// itself, its moves and its replays keep one number for a card ("card-0001") for the whole match.</summary>
    public const string DealtName = "deal-";
    private const string UnknownCard = "deal-0000";
    // No word boundary before it, so a name that follows a letter or digit is changed too.
    [GeneratedRegex(@"(?:card|created)-\d{4,}(?:-discarded\d*)?\b")] private static partial Regex EngineNames();
    [GeneratedRegex(@"\b(?:card|deal|created)-\d+(?:-discarded\d*)?\b")] private static partial Regex OutsideNames();

    private sealed record DeckOrder(DeckSeal Seal, string[] Ids, string[] Names, byte[][][] Order, byte[][][] Cards, int[] Sorted);
    private readonly record struct Shuffled(int Player, string Deck, string[] Ids, int Event);
    // Never changed in place, so a clone may share it. Left is how many cards each deck had after the last command, and under which seal.
    private sealed record SealedMatch(DeckOrder[] Orders, Dictionary<string, (int Event, string Name)[]> Names, Dictionary<string, string> Ids, int NextName, (int Seal, int Cards)[] Left);
    private SealedMatch? _sealed;
    private readonly List<Shuffled> _shuffled = [];

    public bool HasSeals => _sealed is not null;

    /// <summary>The seals from number <paramref name="from"/> on.</summary>
    public DeckSeal[] SealsFrom(string room, int from) => SealedFor(room).Orders[from..].Select(o => o.Seal).ToArray();

    private string? _sealedRoom;
    private SealedMatch SealedFor(string room)
    {
        if (_sealed is null) throw new InvalidOperationException("This match has no key.");
        if (_sealedRoom != room) // the room is part of every hash, and an engine does not know its room until it is asked
        {
            _sealed = _sealed with { Orders = [.. _sealed.Orders.Select(o => Seal(room, o.Seal.Number, o.Seal.Player, o.Seal.Deck, o.Ids, o.Names))] };
            _sealedRoom = room;
        }
        return _sealed;
    }

    /// <summary>The proof of a card shown to a player, by its outside name; null when it was never dealt.</summary>
    public CardOpening? OpeningOf(string room, string name, int viewer)
    {
        var match = SealedFor(room);
        if (!match.Ids.TryGetValue(name, out var id)) return null;
        if (match.Orders.LastOrDefault(o => Array.IndexOf(o.Names, name) >= 0) is not { } order) return DeckSealing.WholeEvent(name) is var whole && whole != name ? OpeningOf(room, whole, viewer) : null;
        var position = Array.IndexOf(order.Names, name); var index = Array.IndexOf(order.Sorted, position);
        var card = Card(id);
        var opening = new CardOpening(order.Seal.Number, name, card.DefinitionId, index, Salt("cards", order.Seal.Number, position), DeckSealing.Path(order.Cards, index));
        // Where it lay is for the deck's owner, and for both when it was put into a province straight from the deck, which both players watch.
        return order.Seal.Number == 0 || viewer != order.Seal.Player && card.Zone != Zone.Province ? opening
            : opening with { Position = position, PositionSalt = Salt("positions", order.Seal.Number, position), PositionPath = DeckSealing.Path(order.Order, position) };
    }

    /// <summary>The text as a player sees it: every card under its present name, or the one it had at the given event.</summary>
    public string NamesOutside(string text, long? atEvent = null) => _sealed is null ? text : EngineNames().Replace(text, m =>
    {
        if (!_sealed.Names.TryGetValue(m.Value, out var names)) return UnsealedName(m.Value);
        return atEvent is long at ? names.Last(n => n.Event == 0 || n.Event <= at).Name : names[^1].Name;
    });

    /// <summary>The outside name of a card made during the match, until it is shuffled into a deck.</summary>
    private string UnsealedName(string id) => id.StartsWith("created-", StringComparison.Ordinal) ? id
        : DeckSealing.WholeEvent(id) is var whole && whole != id && _sealed!.Names.TryGetValue(whole, out var names) ? names[^1].Name + id[whole.Length..] : UnknownCard;

    public WireNode NamesOutside(WireNode message) => _sealed is null ? message : message.WithNames(text => NamesOutside(text));
    public WireNode NamesInside(WireNode message) => _sealed is null ? message : message.WithNames(NamesInside);

    /// <summary>A player's text with the engine's own names. A name that is no longer in use, or was never given out, names no card.</summary>
    public string NamesInside(string text) => _sealed is null ? text : OutsideNames().Replace(text, m =>
        _sealed.Ids.TryGetValue(m.Value, out var id) && _sealed.Names[id][^1].Name == m.Value ? id : UnknownCard);

    /// <summary>Seals the decks as they lie before the first card is drawn, and the cards that start on the table.</summary>
    private void SealFirstDecks()
    {
        _sealed = new([], [], [], 1, new (int, int)[2 * _state.Players.Length]);
        var decks = _state.Players.SelectMany(p => p.DynastyDeck.Concat(p.FateDeck)).ToHashSet(StringComparer.Ordinal);
        AddOrder(0, "", [.. _state.Cards.Keys.Where(id => !decks.Contains(id)).Order(StringComparer.Ordinal)], 0);
        foreach (var player in _state.Players) { AddOrder(player.Id, SearchDeck.Dynasty, [.. player.DynastyDeck], 0); AddOrder(player.Id, SearchDeck.Fate, [.. player.FateDeck], 0); }
    }

    /// <summary>After an accepted command: seals each shuffle it made, and any deck whose remaining cards are no longer the end of its sealed order or that has more cards than before. A
    /// card put back on top (issue #1783) may lie just where it was drawn from; the deck is sealed again all the same, or the missing seal would say that it was the last card drawn.</summary>
    private void SealDecks()
    {
        if (_sealed is null) { _shuffled.Clear(); return; }
        if (_state.Cards.Keys.Where(id => !_sealed.Names.ContainsKey(id)).ToArray() is { Length: > 0 } made) // the cards made during the match keep the name they come with
        {
            Dictionary<string, (int, string)[]> names = new(_sealed.Names, StringComparer.Ordinal); Dictionary<string, string> known = new(_sealed.Ids, StringComparer.Ordinal);
            foreach (var id in made) { var name = UnsealedName(id); names[id] = [(0, name)]; known[name] = id; }
            _sealed = _sealed with { Names = names, Ids = known };
        }
        foreach (var shuffle in _shuffled) AddOrder(shuffle.Player, shuffle.Deck, shuffle.Ids, shuffle.Event);
        _shuffled.Clear();
        var left = _sealed.Left.ToArray(); var place = 0;
        foreach (var player in _state.Players)
            foreach (var (deck, ids) in new[] { (SearchDeck.Dynasty, player.DynastyDeck), (SearchDeck.Fate, player.FateDeck) })
            {
                var order = _sealed.Orders.Last(o => o.Seal.Number > 0 && o.Seal.Player == player.Id && o.Seal.Deck == deck);
                var grew = left[place].Seal == order.Seal.Number && ids.Count > left[place].Cards;
                if (grew || ids.Count > order.Ids.Length || !order.Ids.AsSpan(order.Ids.Length - ids.Count).SequenceEqual(ids.ToArray())) AddOrder(player.Id, deck, [.. ids], null);
                left[place++] = (_sealed.Orders.Last(o => o.Seal.Number > 0 && o.Seal.Player == player.Id && o.Seal.Deck == deck).Seal.Number, ids.Count);
            }
        _sealed = _sealed with { Left = left };
    }

    // Test seam (L5R.Core.Tests has InternalsVisibleTo): seals the decks as a test has arranged them, after shuffling one if asked.
    internal void SealDecksForTests(Action<MatchState> arrange, int? shuffleDynastyOf = null) { arrange(_state); if (shuffleDynastyOf is int id) ShuffleDeck(Player(id), SearchDeck.Dynasty); SealDecks(); }

    /// <param name="atEvent">The event from which these cards have new names; null keeps the names they have.</param>
    private void AddOrder(int player, string deck, string[] ids, int? atEvent)
    {
        var match = _sealed!; var next = match.NextName; var number = match.Orders.Length;
        Dictionary<string, (int, string)[]> names = match.Names; Dictionary<string, string> known = match.Ids;
        if (atEvent is int from)
        {
            names = new(names, StringComparer.Ordinal); known = new(known, StringComparer.Ordinal);
            var given = Enumerable.Range(next, ids.Length).Select(n => $"{DealtName}{n:D4}").ToArray(); next += ids.Length;
            new KeyedRandom(_matchKey!, "names " + number, 0).Shuffle(given);
            for (var i = 0; i < ids.Length; i++) { names[ids[i]] = [.. names.GetValueOrDefault(ids[i]) ?? [], (from, given[i])]; known[given[i]] = ids[i]; }
        }
        _sealed = new([.. match.Orders, Seal(_sealedRoom ?? "", number, player, deck, ids, [.. ids.Select(id => names[id][^1].Item2)])], names, known, next, match.Left);
    }

    private DeckOrder Seal(string room, int number, int player, string deck, string[] ids, string[] names)
    {
        var sorted = Enumerable.Range(0, ids.Length).OrderBy(i => names[i], StringComparer.Ordinal).ToArray();
        var cards = DeckSealing.Tree([.. sorted.Select(i => DeckSealing.CardLeaf(room, number, names[i], _state.Cards[ids[i]].DefinitionId, Salt("cards", number, i)))]);
        var order = DeckSealing.Tree(number == 0 ? [] : [.. names.Select((name, i) => DeckSealing.PositionLeaf(room, number, i, name, Salt("positions", number, i)))]);
        return new(new(number, player, deck, ids.Length, DeckSealing.Root(order), DeckSealing.Root(cards)), ids, names, order, cards, sorted);
    }

    private byte[] Salt(string purpose, int seal, int position)
    {
        Span<byte> place = stackalloc byte[8];
        BinaryPrimitives.WriteInt32BigEndian(place, seal); BinaryPrimitives.WriteInt32BigEndian(place[4..], position);
        return HMACSHA256.HashData(HKDF.Expand(HashAlgorithmName.SHA256, _matchKey!, 32, Encoding.ASCII.GetBytes("l5r online v1 salts " + purpose)), place);
    }
}
