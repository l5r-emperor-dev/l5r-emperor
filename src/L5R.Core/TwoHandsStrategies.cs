namespace L5R.Core;

// Issue #1540 (Mendon, 2026-12-13): Two Hands -- "You may take two additional Battle actions from cards in his unit" -- also admits a Strategy the Kensai performs: a Strategy played from the hand with
// him as its performer spends one of the two actions like a card in his unit, and the player keeps priority for the other. A Strategy someone else performs is an ordinary action and ends the burst.
// From rules revision 8: a game recorded earlier replays with the Strategy as an ordinary action, as it was played.

public sealed partial class MatchEngine
{
    private bool TwoHandsStrategies => _state.RulesRevision >= 8;

    /// <summary>ConsumeAdditionalActionGrant's further condition for a grant that admits Strategies its Personality performs: the card is a Strategy and he performs it.</summary>
    private bool StrategyPerformerGrantMatches(AdditionalActionGrant grant, string cardId, GameCommand? command) =>
        grant.StrategyPerformerId is { } kensaiId && command is not null && _state.Cards.TryGetValue(cardId, out var card) && Definition(card).Type == CardType.Strategy
        && ActionPerformingPersonality(command)?.Id == kensaiId;
}
