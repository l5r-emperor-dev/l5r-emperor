using System.Collections.Concurrent;
using System.Text.Json;
using L5R.Core;
using static Batch336Support;

/// <summary>Issue #1761 (Mendon, 2026-12-30): a card under another player's control is that player's in every respect, except that it leaves play for its owner's piles, hand and deck; and nothing that
/// happens to it in a match reaches the deck it came from. Comprehensive Rules: "Card ownership", "Card control", "Discard piles".</summary>
internal static class ControlOwnershipTests
{
    public static void Run(TestRunner runner)
    {
        (string Name, Action Test)[] tests = [
            ("Whole matches between real decks with units, Holdings and hand cards under the other player's control: after every move each card is in its owner's piles and decks, or its controller's side", WholeMatches),
            ("A gift is its new player's through the whole of its play, and goes to its owner's deck when his hand is shuffled or put under his deck", Gifts),
            ("A match with changed control leaves both deck lists as they were, and the next match is dealt from them unchanged", DeckListsStay),
        ];
        runner.Run("control-ownership", tests);
    }

    private static Deck[] RealDecks()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(Batch336Support.RepoRoot(), "src/L5R.Client/Content/preloaded-decks.json")));
        return [.. file.RootElement.EnumerateArray().Select(d => DeckFormat.Parse(d.GetProperty("text").GetString()!)).Where(d => CustomPractice.Review(d).Ready)];
    }

    // Each player starts with cards of the other's: two Personalities, each with an attachment, two Holdings, and four cards in the hand as gifts.
    private static (MatchEngine E, Dictionary<string, int> Owners) Swapped(int n, Deck first, Deck second)
    {
        var e = MatchEngine.CreateCustomMatch((ulong)(1761 + n), first, second);
        var owners = e.State.Cards.Values.ToDictionary(c => c.Id, c => c.OwnerId);
        return (Batch336Support.Edit(e, s =>
        {
            foreach (var owner in s.Players)
            {
                var other = s.Players[1 - owner.Id];
                CardInstance Give(CardInstance card, Zone zone, string? host = null)
                {
                    owner.DynastyDeck.Remove(card.Id); owner.FateDeck.Remove(card.Id);
                    card.OriginalOwnerId = owner.Id; card.OwnerId = other.Id; card.Zone = zone; card.FaceUp = true; card.AttachedTo = host;
                    if (zone == Zone.Hand) other.Hand.Add(card.Id);
                    return card;
                }
                CardInstance[] Of(List<string> deck, params CardType[] types) => [.. deck.Select(id => s.Cards[id]).Where(c => types.Contains(CardCatalog.Get(c.DefinitionId).Type)).OrderBy(c => c.Id, StringComparer.Ordinal)];
                var attachments = Of(owner.FateDeck, CardType.Follower, CardType.Item).Take(2).ToArray();
                foreach (var (personality, i) in Of(owner.DynastyDeck, CardType.Personality).DistinctBy(c => c.DefinitionId).Take(2).Select((c, i) => (c, i)))
                {
                    Give(personality, Zone.Home);
                    if (i < attachments.Length) Give(attachments[i], Zone.Attached, personality.Id);
                }
                foreach (var holding in Of(owner.DynastyDeck, CardType.Holding).DistinctBy(c => c.DefinitionId).Take(2)) Give(holding, Zone.Home);
                foreach (var gift in Of(owner.FateDeck, CardType.Strategy).DistinctBy(c => c.DefinitionId).Skip(n % 5).Take(4)) Give(gift, Zone.Hand);
            }
        }), owners);
    }

    /// <summary>What is wrong with where the cards are, or null.</summary>
    private static string? Misplaced(MatchState s, Dictionary<string, int> owners)
    {
        foreach (var (id, owner) in owners)
        {
            if (!s.Cards.TryGetValue(id, out var card)) return $"{id} is gone";
            var name = $"{CardCatalog.Get(card.DefinitionId).Name} ({id}) of player {owner} in {card.Zone}";
            if ((card.OriginalOwnerId ?? card.OwnerId) != owner) return $"{name}: its owner is lost (controller {card.OwnerId})";
            if (card.Zone is Zone.DynastyDiscard or Zone.FateDiscard or Zone.Dead or Zone.DynastyDeck or Zone.FateDeck or Zone.RemovedFromGame && card.OwnerId != owner) return $"{name}: still player {card.OwnerId}'s";
            foreach (var player in s.Players)
            {
                if ((player.DynastyDeck.Contains(id) || player.FateDeck.Contains(id)) && player.Id != owner) return $"{name}: in player {player.Id}'s deck";
                if (player.Hand.Contains(id) && player.Id != card.OwnerId) return $"{name}: in player {player.Id}'s hand, under player {card.OwnerId}'s control";
            }
            if (card.Zone == Zone.Hand && !s.Players[card.OwnerId].Hand.Contains(id)) return $"{name}: in nobody's hand";
        }
        foreach (var entry in s.ResolutionArea) if (s.Cards[entry.CardId].OwnerId != entry.OwnerId) return $"{entry.CardId}: played by player {entry.OwnerId}, controlled by player {s.Cards[entry.CardId].OwnerId} while it resolves";
        return null;
    }

    private static void WholeMatches()
    {
        var decks = RealDecks(); var problems = new ConcurrentDictionary<string, string>(); var left = 0; var played = 0;
        Parallel.For(0, decks.Length * 2, n =>
        {
            var (e, owners) = Swapped(n, decks[n % decks.Length], decks[(n * 3 + 1) % decks.Length]);
            var given = e.State.Cards.Values.Where(c => c.OriginalOwnerId is not null).Select(c => c.Id).ToArray();
            var random = new Random(n);
            for (var move = 0; move < 110 && e.WinnerId is null; move++)
            {
                var turn = e.State.PendingChoice?.PlayerId ?? e.PriorityPlayerId;
                var options = e.QueryActions(turn).Where(a => a.Enabled && a.Command is not null && a.Type != "concede").ToArray();
                if (options.Length == 0) options = e.QueryActions(1 - turn).Where(a => a.Enabled && a.Command is not null && a.Type != "concede").ToArray();
                if (options.Length == 0) break;
                // The cards that changed hands are used whenever they can be.
                var theirs = options.Where(a => a.CardId is { } id && given.Contains(id)).ToArray();
                GameCommand? last = null;
                for (var tries = 0; tries < 12 && last is null; tries++)
                {
                    var pool = theirs.Length > 0 && tries < 4 ? theirs : options;
                    var option = pool[random.Next(pool.Length)]; var command = option.Command!;
                    if (command.TargetId is null && option.TargetIds is { Length: > 0 } targets) command = command with { TargetId = targets[random.Next(targets.Length)] };
                    if (e.Execute(command).Accepted) last = command;
                }
                if (last is null) break;
                Interlocked.Increment(ref played);
                if (Misplaced(e.State, owners) is { } problem) { problems.TryAdd($"{last.Type} {last.AbilityId}", $"match {n}, move {move}: {problem}"); break; }
            }
            var end = e.State;
            Interlocked.Add(ref left, given.Count(id => end.Cards[id].Zone is Zone.Dead or Zone.DynastyDiscard or Zone.FateDiscard or Zone.RemovedFromGame));
        });
        Console.WriteLine($"  control: {decks.Length * 2} matches, {played} moves, {left} cards under changed control left play");
        Batch336Support.Check(problems.IsEmpty, string.Join("\n    ", problems.Select(p => $"{p.Key}: {p.Value}").Prepend($"{problems.Count} kinds of move misplace a card")));
        Batch336Support.Check(left > 30, $"enough of the cards left play ({left})");
    }

    private static void Gifts()
    {
        foreach (var revision in new[] { MatchEngine.CurrentRulesRevision, 23 })
        {
            // Border Keep - experienced: one of his own cards and one gift go to the bottom.
            var s = Batch336Support.Table(Phase.Action, 0); s.PriorityPlayerId = 0; s.RulesRevision = revision;
            var keep = Batch336Support.Add(s, "oracle-l5r-1107", 0, Zone.Home);
            var own = Batch336Support.Add(s, "training-item", 0, Zone.Hand); var gift = Batch336Support.Add(s, "training-focus-strategy", 0, Zone.Hand); gift.OriginalOwnerId = 1;
            var e = MatchEngine.FromTestState(s);
            var result = e.Execute(Batch336Support.Use(e, 0, "border-keep-exp-cycle", keep.Id, selections: [Batch336Support.Pick("cards", own.Id, gift.Id)]));
            Batch336Support.Check(result.Accepted, result.Error ?? "refused");
            var end = e.State; var holder = revision >= 24 ? 1 : 0;
            Batch336Support.Check(end.Players[0].FateDeck.Contains(own.Id), "his own card is in his deck");
            Batch336Support.Check(end.Players[holder].FateDeck[^1] == gift.Id && !end.Players[1 - holder].FateDeck.Contains(gift.Id), revision >= 24 ? "the gift is at the bottom of its owner's deck" : "a recorded game replays as it was played");
            Batch336Support.Eq(end.Cards[gift.Id].OwnerId, 1, "it belongs to its owner again");

            // Face of Ninube: the hand is shuffled in, the gift "in the same manner" into its owner's deck (Comprehensive Rules, Fate and Dynasty decks).
            s = Batch336Support.Table(Phase.Action, 0); s.PriorityPlayerId = 0; s.RulesRevision = revision;
            var face = Batch336Support.Add(s, "oracle-l5r-2431", 0, Zone.Hand);
            own = Batch336Support.Add(s, "training-item", 0, Zone.Hand); gift = Batch336Support.Add(s, "training-focus-strategy", 0, Zone.Hand); gift.OriginalOwnerId = 1;
            int[] before = [.. s.Players.Select(p => p.FateDeck.Count)]; var theirs = s.Players[1].FateDeck.ToArray();
            e = MatchEngine.FromTestState(s);
            result = e.Execute(Batch336Support.Enabled(e, 0, "face-ninube-draw", face.Id).Command!);
            Batch336Support.Check(result.Accepted, result.Error ?? "refused");
            end = e.State;
            Batch336Support.Eq(end.Players[0].Hand.Count, 2, "two shuffled in, two drawn");
            Batch336Support.Eq(end.Players[1].FateDeck.Contains(gift.Id), revision >= 24, "the gift is in its owner's deck");
            Batch336Support.Eq(end.Players[1].FateDeck.Count, before[1] + (revision >= 24 ? 1 : 0), "and nothing else is");
            Batch336Support.Eq(end.Players[1].FateDeck.Where(id => id != gift.Id).SequenceEqual(theirs), revision < 24, "whose deck is shuffled");
        }
    }

    private static void DeckListsStay()
    {
        var decks = RealDecks(); Deck first = decks[0], second = decks[1];
        var before = JsonSerializer.Serialize(new[] { first, second });
        static string Dealt(MatchEngine e, Dictionary<string, int>? owners = null) => string.Join(' ', e.State.Cards.Values.GroupBy(c => (Owner: owners?[c.Id] ?? c.OwnerId, c.DefinitionId)).OrderBy(g => g.Key.Owner).ThenBy(g => g.Key.DefinitionId, StringComparer.Ordinal).Select(g => $"{g.Key.Owner}:{g.Key.DefinitionId}x{g.Count()}"));
        var fresh = Dealt(MatchEngine.CreateCustomMatch(5, first, second));
        var (e, owners) = Swapped(0, first, second);
        Batch336Support.Eq(Dealt(e, owners), fresh, "the same cards belong to the same players, whoever controls them");
        Batch336Support.Check(e.State.Cards.Values.Any(c => c.OwnerId != owners[c.Id]), "control did change");
        Batch336Support.Eq(JsonSerializer.Serialize(new[] { first, second }), before, "the deck lists are as they were");
        Batch336Support.Eq(Dealt(MatchEngine.CreateCustomMatch(5, first, second)), fresh, "and the next match is dealt from them");
    }
}
