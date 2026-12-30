using L5R.Core;

namespace L5R.AI;

/// <summary>Issue #1740: what the bot's own deck leans on, so an opposing card can be judged by what it does to this deck. Counts of its own printed cards only, never the opponent's.
/// Attachments, Followers and Straighteners (cards that can straighten something) are per 40 cards.</summary>
public sealed record DeckProfile(double Attachments, double Followers, double Straighteners, (int Force, int Chi, int Cost)[] People, DeckArchetype Archetype)
{
    /// <summary>What an ordinary deck of the preloaded pool holds (the medians): a deck's own figure divided by this says whether it leans on that kind of card.</summary>
    public const double TypicalAttachments = 7, TypicalFollowers = 2, TypicalStraighteners = 4;

    public static DeckProfile Of(IEnumerable<CardDefinition> cards)
    {
        var all = cards.ToArray();
        var deck = all.Where(c => c.Type != CardType.Stronghold).ToArray(); var per = 40.0 / Math.Max(1, deck.Length);
        return new(per * deck.Count(c => c.Type is CardType.Item or CardType.Follower or CardType.Spell), per * deck.Count(c => c.Type == CardType.Follower),
            per * all.Count(c => (c.Abilities ?? []).Any(id => EffectDescriptors.Of(id).Has(EffectClass.Straighten))),
            [.. deck.Where(c => c.Type == CardType.Personality).Select(c => (Math.Max(0, c.Force), c.Chi, c.GoldCost))], DeckArchetype.Classify(all.Select(c => (c, 1))));
    }

    /// <summary>The seat's own deck, read from a copy of the match redealt for that seat (MatchEngine.Sample): which cards it holds, never their order.</summary>
    public static DeckProfile Of(MatchEngine redealt, int seat) =>
        Of(redealt.State.Cards.Values.Where(c => c.OwnerId == seat).Select(c => c.Printed ?? CardCatalog.Cards.GetValueOrDefault(c.DefinitionId)).OfType<CardDefinition>());
}
