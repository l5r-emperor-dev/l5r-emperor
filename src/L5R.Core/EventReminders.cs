namespace L5R.Core;

// Issue #1449 (Mendon, 2026-12-04): "Events should be discarded, even if they have an ongoing effect. Place discarded events in the player's discard pile even while there is a reminder in
// the reminder area of Home." An Event whose effect lasts used to stay in Zone.EventInPlay as the card itself. Now, once the command that resolved it is applied, the card is discarded to its
// owner's Dynasty discard pile and what stays in Zone.EventInPlay is its effect reminder (CardInstance.EffectReminder). The reminder keeps the instance the resolution worked on -- its id and
// every value stamped on it (its expiry, its recorded province, the Personality it named) -- so everything that reads a lasting Event's effect, or remembers which Event it was, reads the same
// instance as before. The card in the discard pile is a fresh instance of the same definition under a new id. When the effect ends, whatever moved the Event out of Zone.EventInPlay now moves
// the reminder; the reminder is then set aside in Zone.RemovedFromGame, where no view lists it: it was never a card.
public sealed partial class MatchEngine
{
    internal const string DiscardedHalf = "-discarded";
    private void DiscardEventsKeptInPlay()
    {
        foreach (var lasting in _state.Cards.Values.Where(c => c.Zone == Zone.EventInPlay && !c.EffectReminder && Definition(c).Type == CardType.Event).OrderBy(c => c.Id, StringComparer.Ordinal).ToArray())
        {
            var card = new CardInstance { Id = DiscardedId(lasting.Id), DefinitionId = lasting.DefinitionId, Printed = lasting.Printed, OwnerId = lasting.OwnerId, OriginalOwnerId = lasting.OriginalOwnerId, Zone = Zone.DynastyDiscard, FaceUp = true };
            _state.Cards.Add(card.Id, card);
            lasting.EffectReminder = true;
            Emit("eventDiscarded", $"{Definition(card).Name} is discarded; its effect lasts, shown by a reminder at {Player(card.OwnerId).Name}'s Home.", card.OwnerId, card.Id);
        }
        foreach (var ended in _state.Cards.Values.Where(c => c.EffectReminder && c.Zone is not (Zone.EventInPlay or Zone.RemovedFromGame)).ToArray())
        {
            foreach (var player in _state.Players) { player.Hand.Remove(ended.Id); player.FateDeck.Remove(ended.Id); player.DynastyDeck.Remove(ended.Id); }
            ended.Zone = Zone.RemovedFromGame;
        }
    }

    // The discarded card's id: the Event's, marked; numbered when that id is taken (the same card discarded, played again and lasting again).
    private string DiscardedId(string eventId)
    {
        var id = eventId + DiscardedHalf;
        for (var n = 2; _state.Cards.ContainsKey(id); n++) id = $"{eventId}{DiscardedHalf}{n}";
        return id;
    }
}
