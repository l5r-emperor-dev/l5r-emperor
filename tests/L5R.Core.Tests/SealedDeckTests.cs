using System.Text.Json;
using System.Text.RegularExpressions;
using L5R.Core;
using static RegressionAssertions;
using static Support337;

/// <summary>Issue #1717: every deck order is sealed, each card shown can be proved, and a card shuffled back cannot be followed.</summary>
internal static class SealedDeckTests
{
    private const string Room = "ABCDEFGH";

    public static void Run(TestRunner runner)
    {
        (string Name, Action Test)[] tests = [
            ("Every card either player sees in whole matches opens against its seal, and the seals say nothing more", WholeMatches),
            ("A swapped card, a moved card, a missing proof, a changed seal and a skipped card are each caught", Cheating),
            ("Whole matches between real decks are proved too: an Event whose effect lasts becomes two cards, and both, and a created card, may be shuffled into a deck (issue #1759)", RealDecks),
            ("A gift the opponent takes, from Naoharu's Gift or Sadahako's Artistry, is proved to both players and does not say when it was drawn (issue #1783)", Gifts),
            ("A card put back on top of its deck by Sandalwood Incense is sealed there again, whichever card was drawn last (issue #1783)", PutBack),
            ("Every salt is used once", Salts),
        ];
        runner.Run("sealed-decks", tests);
    }

    private static void Check(bool ok, string message) => Expect(ok, message);
    private static void Eq<T>(T actual, T expected, string message) => Expect(EqualityComparer<T>.Default.Equals(actual, expected), $"{message}: {actual} is not {expected}");
    private static byte[] Key(int n) => [.. Enumerable.Range(0, 32).Select(i => (byte)(i * 7 + n))];

    /// <summary>One player's end of the connection: what the server would send them, checked as the game checks it.</summary>
    private sealed class Seat(int player)
    {
        public readonly SealedTable Table = new(Room, player);
        private readonly HashSet<string> sent = [];
        public WireNode View = WireObject.Empty; public DeckSeal[] Seals = []; public CardOpening[] Openings = [];
        public string Text = ""; public int FirstBytes, LaterBytes;

        public string? See(MatchEngine match)
        {
            View = match.NamesOutside(OnlineMapper.Write(match.GetView(player) with { Events = [] }));
            Text = JsonSerializer.Serialize(OnlineMapper.Read<MatchView>(View, strict: true), JsonSerializerOptions.Web);
            Seals = match.SealsFrom(Room, Table.SealCount);
            Openings = [.. DeckSealing.ShownCards(View).Select(c => c.Id).Distinct().Where(sent.Add).Select(id => match.OpeningOf(Room, id, player)).OfType<CardOpening>()];
            var bytes = OnlineCodec.Pack(new { Seals, Openings }).Length;
            if (FirstBytes == 0) FirstBytes = bytes; else LaterBytes += bytes;
            return Table.Problem(Seals, Openings, View);
        }
    }

    private static void WholeMatches()
    {
        var shuffles = 0; var opened = 0; var moves = 0;
        var results = new (int Shuffles, int Opened, int Moves)[4];
        Parallel.For(0, results.Length, n => results[n] = Play(n));
        foreach (var r in results) { shuffles += r.Shuffles; opened += r.Opened; moves += r.Moves; }
        Check(shuffles > 2, $"the matches shuffled decks in play ({shuffles})");
        Check(opened > 150, $"the matches showed cards ({opened} in {moves} moves)");
    }

    private static void RealDecks()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(Batch336Support.RepoRoot(), "src/L5R.Client/Content/preloaded-decks.json")));
        var decks = file.RootElement.EnumerateArray().Select(d => DeckFormat.Parse(d.GetProperty("text").GetString()!)).Where(d => CustomPractice.Review(d).Ready).ToArray();
        var halves = new int[decks.Length];
        Parallel.For(0, decks.Length, n =>
        {
            var match = MatchEngine.CreateKeyedMatch(Key(100 + n), decks[n], decks[(n + 1) % decks.Length]);
            Play(n, match, 60);
            var half = match.State.Cards.Keys.FirstOrDefault(id => id.EndsWith("-discarded", StringComparison.Ordinal));
            if (half is null) return;
            halves[n] = 1;
            Seat[] seats = [new(0), new(1)];
            foreach (var seat in seats) Eq(seat.See(match), null, "a player who comes back while the discarded Event is all that is left of it");
            // Back into the deck, first as its bottom card and then shuffled: a new name, sealed with the rest.
            var made = new CardInstance { Id = "created-0999", DefinitionId = match.State.Cards[half].DefinitionId, OwnerId = match.State.Cards[half].OwnerId, Zone = Zone.DynastyDeck };
            void Arrange(Action<CardInstance, List<string>> change, int? shuffle = null) => match.SealDecksForTests(s => change(s.Cards[half], s.Players[made.OwnerId].DynastyDeck), shuffle);
            match.SealDecksForTests(s => s.Cards.Add(made.Id, made));
            Arrange((card, deck) => { card.Zone = Zone.DynastyDeck; deck.Add(half); deck.Add(made.Id); });
            foreach (var seat in seats) Eq(seat.See(match), null, "put on the bottom of a deck");
            var (before, first) = (match.NamesOutside(half), match.NamesOutside(made.Id));
            Arrange((_, _) => { }, shuffle: made.OwnerId);
            var (after, second) = (match.NamesOutside(half), match.NamesOutside(made.Id));
            Check(before != after && first == made.Id && Regex.IsMatch(after, @"^deal-\d+$") && Regex.IsMatch(second, @"^deal-\d+$") && match.NamesInside(after) == half && match.NamesInside(before) == "deal-0000", $"a shuffled card cannot be followed: {before} {after} {second}");
            Arrange((_, deck) => { deck.Remove(half); deck.Insert(0, half); });
            Arrange((card, deck) => { deck.Remove(half); card.Zone = Zone.DynastyDiscard; }); // drawn from the top
            foreach (var seat in seats) Eq(seat.See(match), null, "seen again after the shuffle");
        });
        Check(halves.Sum() > 2, $"the matches had lasting Events ({halves.Sum()} of {decks.Length})");
    }

    private static (int, int, int) Play(int n) => Play(n, MatchEngine.CreateKeyedMatch(n % 2 == 0 ? PublishedContent.Scenario : MatchEngine.DeckSearchScenario, Key(n)), 90);
    private static (int, int, int) Play(int n, MatchEngine match, int most)
    {
        var random = new Random(n); Seat[] seats = [new(0), new(1)]; var moves = 0; var first = match.SealsFrom(Room, 0).Length;
        for (; moves < most && match.WinnerId is null; moves++)
        {
            foreach (var seat in seats)
            {
                var problem = seat.See(match);
                Check(problem is null, $"match {n}, move {moves}: {problem}");
                Check(!Regex.IsMatch(seat.Text, @"\bcard-\d"), "the engine's own numbers stay inside");
            }
            foreach (var opening in seats[0].Openings.Where(o => o.Seal > 0 && match.SealsFrom(Room, o.Seal)[0].Player == 1))
                Check(opening.Position is null || DeckSealing.ShownCards(seats[0].View).Any(c => c.Id == opening.Card && c.Zone == Zone.Province), "an opponent's card does not say when it was drawn");
            var cards = match.State.Cards;
            if (match.GetView(0).PendingSearch is null && match.GetView(1).PendingSearch is null && match.GetView(0).PendingChoice is null)
            {
                var hidden = cards.Values.Where(c => c.Zone is Zone.DynastyDeck or Zone.FateDeck).Select(c => match.NamesOutside(c.Id)).ToHashSet();
                foreach (var seat in seats)
                    foreach (Match named in Regex.Matches(seat.Text + match.NamesOutside(JsonSerializer.Serialize(match.QueryActions(Array.IndexOf(seats, seat)))), @"deal-\d+"))
                        Check(!hidden.Contains(named.Value), $"match {n}, move {moves}: seat {Array.IndexOf(seats, seat)} is told the number of a card in a deck ({cards.Values.First(c => match.NamesOutside(c.Id) == named.Value).DefinitionId}) near {Near(seat.Text, named.Value)}");
            }
            var turn = match.PriorityPlayerId;
            var options = match.QueryActions(turn).Where(a => a.Enabled && a.Command is not null && a.Type != "concede").ToArray();
            if (options.Length == 0) break;
            // Shuffles come from searches, so those are preferred now and then.
            var search = options.Where(a => a.Type.Contains("search", StringComparison.OrdinalIgnoreCase) || a.CardId is string id && cards.TryGetValue(id, out var c) && c.DefinitionId == "training-search-source").ToArray();
            var pool = search.Length > 0 && random.Next(2) == 0 ? search : options;
            for (var tries = 0; tries < 20; tries++)
            {
                var command = pool[random.Next(pool.Length)].Command!;
                var named = OnlineMapper.Read<GameCommand>(match.NamesInside(match.NamesOutside(OnlineMapper.Write(command))), strict: true);
                Eq(JsonSerializer.Serialize(named), JsonSerializer.Serialize(command), "a move means the same after its names went out and came back");
                if (match.Execute(named).Accepted) break;
                pool = options;
            }
        }
        var again = MatchEngine.Replay(match.ExportReplay(), Key(most == 90 ? n : 100 + n));
        Check(again.SealsFrom(Room, 0).SequenceEqual(match.SealsFrom(Room, 0)), "a restart rebuilds the same seals");
        foreach (var shuffle in match.State.Events.Where(e => e.Type == "deckShuffled").Take(1))
        {
            var id = match.State.Cards.Values.First(c => c.Zone is Zone.FateDeck or Zone.DynastyDeck && c.OwnerId == shuffle.PlayerId && shuffle.Message.Contains(c.Zone == Zone.FateDeck ? "Fate" : "Dynasty")).Id;
            var before = match.NamesOutside(id, 1); var after = match.NamesOutside(id);
            Check(before != after && match.NamesInside(before) == "deal-0000" && match.NamesInside(after) == id, "a shuffled card has a new number and the old one is dead");
        }
        Eq(match.NamesInside(match.State.Cards.Keys.First()), "deal-0000", "an inside number means nothing from outside");
        if (n == 0) Console.WriteLine($"  sealed decks: {first} seals and {seats[0].FirstBytes} bytes of proofs with the first state, {seats[0].LaterBytes / Math.Max(1, moves)} bytes a move after it");
        return (match.SealsFrom(Room, 0).Length - first, seats.Sum(s => s.Table.OpenedCount), moves);
    }

    private static string Near(string text, string name) => text.IndexOf(name, StringComparison.Ordinal) is >= 0 and var at ? text[Math.Max(0, at - 80)..at] : "an action";

    private static void Cheating()
    {
        var match = MatchEngine.CreateKeyedMatch("starter", Key(1));
        var honest = new Seat(0); Check(honest.See(match) is null, "the honest state is accepted");
        var hand = DeckSealing.ShownCards(honest.View).Where(c => c.Zone == Zone.Hand).Select(c => c.Id).ToArray();
        CardOpening Of(string id) => honest.Openings.Single(o => o.Card == id);
        void Caught(string what, string expected, DeckSeal[]? seals = null, Func<CardOpening, CardOpening>? change = null, Func<CardOpening, bool>? keep = null, string? view = null, string room = Room)
        {
            var problem = new SealedTable(room, 0).Problem(seals ?? honest.Seals, [.. honest.Openings.Where(keep ?? (_ => true)).Select(change ?? (o => o))], view is null ? honest.View : OnlineMapper.Write(JsonSerializer.Deserialize<MatchView>(view, JsonSerializerOptions.Web)!));
            Check(problem?.Contains(expected, StringComparison.Ordinal) == true, $"{what}: {problem ?? "accepted"}");
        }
        var one = Of(hand[0]); var two = honest.Openings.First(o => o.Seal == one.Seal && o.Definition != one.Definition && o.Position is not null);
        Caught("a card swapped for another", "not the card that was sealed", change: o => o == one ? o with { Definition = two.Definition } : o);
        Caught("a card shown as another", "shown as", view: honest.Text.Replace($"\"id\":\"{one.Definition}\"", "\"id\":\"training-other\""));
        Caught("a missing proof", "without its proof", keep: o => o != one);
        Caught("a card said to lie elsewhere", "not where the seal says", change: o => o == one ? o with { Position = two.Position, PositionSalt = two.PositionSalt, PositionPath = two.PositionPath } : o);
        Caught("a drawn card without its place", "without saying where", change: o => o == one ? o with { Position = null } : o);
        Caught("another match's cards", "not the card that was sealed", room: "HGFEDCBA");
        Caught("a skipped card", "top of the deck", view: honest.Text.Replace("\"fateDeckCount\":34", "\"fateDeckCount\":38"));
        Check(honest.Table.Problem([honest.Seals[1] with { Order = honest.Seals[2].Order }], [], honest.View)?.Contains("changed", StringComparison.Ordinal) == true, "a changed seal");
        for (var count = 1; count <= 9; count++)
        {
            var leaves = Enumerable.Range(0, count).Select(i => DeckSealing.PositionLeaf(Room, 1, i, "x", Key(i))).ToArray(); var tree = DeckSealing.Tree(leaves);
            for (var i = 0; i < count; i++)
                for (var j = 0; j < count; j++)
                    Eq(DeckSealing.Verify(DeckSealing.Root(tree), count, j, leaves[i], DeckSealing.Path(tree, i)), i == j, $"leaf {i} of {count} opens only at its own place, not at {j}");
        }
    }

    /// <summary>A card the match made itself, so that a test may lay it where it likes: it needs no proof.</summary>
    private static CardInstance Made(MatchState s, int number, string definition, int owner, Zone zone, int? province = null)
    {
        var card = new CardInstance { Id = $"created-{number:D4}", DefinitionId = definition, OwnerId = owner, Zone = zone, ProvinceIndex = province, FaceUp = zone != Zone.Province };
        s.Cards.Add(card.Id, card);
        return card;
    }

    private static void SeeBoth(Seat[] seats, MatchEngine match, string when) { foreach (var seat in seats) Eq(seat.See(match), null, when); }

    private static void Gifts()
    {
        void Taken(string card, Action<MatchState, int> arrange, Action<MatchEngine, int, string> offer)
        {
            var match = MatchEngine.CreateKeyedMatch("starter", Key(3)); Seat[] seats = [new(0), new(1)];
            SeeBoth(seats, match, card + ": the first state");
            var giver = match.State.ActivePlayerId;
            match.SealDecksForTests(s => arrange(s, giver));
            var gift = match.State.Players[giver].Hand[0]; var name = match.NamesOutside(gift);
            offer(match, giver, gift);
            Check(match.State.Players[1 - giver].Hand.Contains(gift), card + ": the gift was taken");
            SeeBoth(seats, match, card + ": the gift is in the other player's hand");
            var back = new Seat(1 - giver); Eq(back.See(match), null, card + ": the taker comes back with the gift in hand");
            Check(back.Openings.Single(o => o.Card == name) is { Position: null, PositionSalt: null, PositionPath: null }, card + ": the taker is not told when it was drawn");
            // What the taker drew himself still has to say where it lay.
            var own = back.Openings.First(o => o.Position is not null && DeckSealing.ShownCards(back.View).Any(c => c.Id == o.Card && c.Zone == Zone.Hand)).Card;
            var bare = back.Openings.Select(o => o.Card == own ? o with { Position = null } : o).ToArray();
            Eq(new SealedTable(Room, 1 - giver).Problem(back.Seals, bare, back.View), own + " was drawn without saying where it lay", card + ": a drawn card without its place");
        }
        Taken("Sadahako's Artistry", (s, giver) => Made(s, 901, Wave821Abilities.Sadahako, giver, Zone.Celestial), (match, giver, gift) =>
        {
            Batch336Support.RunUntil(match, () => Batch336Support.CanUse(match, giver, Wave821Abilities.SadahakoGift, "created-0901"));
            Accept(match, Batch336Support.Use(match, giver, Wave821Abilities.SadahakoGift, "created-0901", gift));
            Accept(match, match.QueryActions(1 - giver).Single(a => a.Label.StartsWith("Put ", StringComparison.Ordinal)).Command!);
        });
        Taken("Naoharu's Gift", (s, giver) =>
        {
            Made(s, 902, "oracle-l5r-5510", giver, Zone.Province, 3);
            var province = s.Players[giver].Provinces[3];
            if (province.CardId is { } old) { s.Cards[old].Zone = Zone.DynastyDiscard; s.Cards[old].ProvinceIndex = null; }
            province.CardId = "created-0902";
        }, (match, giver, gift) =>
        {
            Batch336Support.RunUntil(match, () => match.State.PendingChoice?.Type == "eventChoice");
            void Answer(string? target, string? choice) => Accept(match, new GameCommand("eventChoice", match.PriorityPlayerId, match.Version, TargetId: target, Choice: choice));
            Answer(gift, null); Answer(null, "yes");
        });
    }

    private static void PutBack()
    {
        const string Incense = "oracle-l5r-10123";
        var preset = CustomPractice.Preset("Crane"); var deck = preset with { Entries = [.. preset.Entries, new(CardCatalog.Get(Incense).Name, 1)] };
        foreach (var drawnAfter in new[] { 0, 1 })
        {
            var match = MatchEngine.CreateKeyedMatch(Key(4), deck, deck); Seat[] seats = [new(0), new(1)]; var player = match.State.ActivePlayerId;
            var incense = match.State.Cards.Values.Single(c => c.DefinitionId == Incense && c.OwnerId == player).Id;
            void Draw(string? wanted = null) => match.SealDecksForTests(s =>
            {
                var drawn = s.Players[player].FateDeck[0]; if (wanted is not null) Eq(drawn, wanted, "the top card");
                s.Players[player].FateDeck.RemoveAt(0); s.Players[player].Hand.Add(drawn); s.Cards[drawn].Zone = Zone.Hand;
            });
            match.SealDecksForTests(s => { var p = s.Players[player]; p.Hand.Remove(incense); p.FateDeck.Remove(incense); p.FateDeck.Insert(0, incense); s.Cards[incense].Zone = Zone.FateDeck; });
            SeeBoth(seats, match, "the first state");
            Draw(incense); for (var i = 0; i < drawnAfter; i++) Draw();
            SeeBoth(seats, match, "the Incense is drawn");
            match.SealDecksForTests(s =>
            {
                var wielder = Made(s, 903, "training-crane-samurai", player, Zone.Home); wielder.Bowed = true;
                s.Players[player].Hand.Remove(incense); s.Cards[incense].Zone = Zone.Attached; s.Cards[incense].AttachedTo = wielder.Id;
            });
            Batch336Support.RunUntil(match, () => Batch336Support.CanUse(match, player, "sandalwood-incense-straighten", incense));
            SeeBoth(seats, match, "the Incense is in play");
            var seals = match.SealsFrom(Room, 0).Length;
            Accept(match, Batch336Support.Enabled(match, player, "sandalwood-incense-straighten", incense).Command!);
            Eq(match.State.Players[player].FateDeck[0], incense, "it is on top of the deck");
            Eq(match.SealsFrom(Room, 0).Length, seals + 1, $"the deck is sealed again, which does not say whether the card was drawn last ({drawnAfter} drawn after it)");
            SeeBoth(seats, match, "the Incense is back on top of the deck");
            Draw(incense); SeeBoth(seats, match, "and drawn again"); Draw(); SeeBoth(seats, match, "and the card under it");
            Eq(match.SealsFrom(Room, 0).Length, seals + 1, "drawing seals nothing");
            Eq(new Seat(player).See(match), null, "the player comes back"); Eq(new Seat(1 - player).See(match), null, "the opponent comes back");
        }
    }

    private static void Salts()
    {
        var match = MatchEngine.CreateKeyedMatch("starter", Key(2)); Seat[] seats = [new(0), new(1)];
        foreach (var seat in seats) Check(seat.See(match) is null, "the state is accepted");
        var salts = seats.SelectMany(s => s.Openings).DistinctBy(o => (o.Seal, o.Card, o.Position is null)).SelectMany(o => new[] { ("c" + o.Card, o.Salt), ("p" + o.Card, o.PositionSalt) }).Where(x => x.Item2 is not null).DistinctBy(x => x.Item1).Select(x => Convert.ToHexString(x.Item2!)).ToArray();
        Check(salts.Length > 20 && salts.Distinct().Count() == salts.Length, "no salt is used twice");
    }
}
