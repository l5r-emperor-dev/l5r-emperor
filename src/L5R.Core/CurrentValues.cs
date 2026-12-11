namespace L5R.Core;

// ======================================================================================================================================================================================
// CURRENT VALUES ON HOVER, AND KEIGO'S DISCARD CHOICES (issue #1505).
//
//   * CardView.CurrentValues: what a face-up card in play currently adds by a value that depends on the game, read from the same rules that apply it, so the client shows it and never derives it.
//       - an Item's Force bonus to its bearer that its own text varies (a Celestial Sword's "+1F for each <Clan> Personality you control", Kensai's Blade): ItemForceToWielder;
//       - a Gold-producing card whose production now differs from its printed production, or whose text varies it ("for each"): Sheltered Port, The Imperial Treasury, a Festival's
//         change, The Moon's Imperative. GoldProduced is the amount it produces.
//     "Current Bonus" when the value adds, "Current Penalty" when it subtracts. Public: it is derived from public cards.
//   * PaymentSource.Discards: a source whose Gold is the Focus Value of the hand card it discards (Asahina Keigo) lists each card of its player's hand with the Gold it would give, so the payer can
//     click the source and then the card. The command still names the discard in GameCommand.PaymentDiscards, as before; the quote is only shown to the paying player.
// ======================================================================================================================================================================================

/// <summary>A value of a card that depends on the game (issue #1505): its label ("Current Bonus" / "Current Penalty"), the varying part, the stat ("Force", "Gold") and the total it gives now.</summary>
public sealed record CurrentValueView(string Label, int Amount, string Stat, int Total);

/// <summary>One hand card a Focus-Value Gold source (Asahina Keigo) may discard, and the Gold it would produce (issue #1505).</summary>
public sealed record PaymentDiscardOption(string CardId, int Produced);

public sealed partial class MatchEngine
{
    private static string CurrentValueLabel(int amount) => amount < 0 ? "Current Penalty" : "Current Bonus";

    private static bool VariableItemForce(CardDefinition def) =>
        def.Effect is "force-to-kensai-wielder" || def.Effect.StartsWith("celestial-sword-force-", StringComparison.Ordinal);

    private static bool TextVaries(CardDefinition def) => def.Text.Contains("for each", StringComparison.OrdinalIgnoreCase);

    private CurrentValueView[]? CurrentValuesView(CardInstance card, CardDefinition def)
    {
        if (!card.FaceUp || !InPlay(card)) return null;
        List<CurrentValueView>? values = null;
        if (def.Type == CardType.Item && VariableItemForce(def) && card.AttachedTo is { } wielderId && _state.Cards.TryGetValue(wielderId, out var wielder))
        {
            var bonus = ItemForceToWielder(card, wielder);
            (values ??= []).Add(new(CurrentValueLabel(bonus), bonus, "Force", def.Force + bonus));
        }
        if (def.GoldProduction > 0 && ProducerZone(card, def))
        {
            var produced = GoldProduced(card.Id, LentBorrower(card) ?? card.OwnerId);
            var change = produced - def.GoldProduction;
            if (change != 0 || TextVaries(def)) (values ??= []).Add(new(CurrentValueLabel(change), change, "Gold", produced));
        }
        return values?.ToArray();
    }

    // Keigo's discard choices: every card in the paying player's hand, with its Focus Value.
    private PaymentDiscardOption[]? PaymentDiscardOptions(CardInstance source, int playerId) =>
        IsVariableGoldSource(source)
            ? Player(playerId).Hand.Select(Card).Select(c => new PaymentDiscardOption(c.Id, Definition(c).Focus)).ToArray()
            : null;
}
