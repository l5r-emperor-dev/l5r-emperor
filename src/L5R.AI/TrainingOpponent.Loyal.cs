using L5R.Core;

namespace L5R.AI;

// Issue #1374 (Mendon): every bot discards a Loyal Personality it cannot recruit. Loyal (core rules Glossary): a Personality with a Clan alignment may only be controlled by a player of a
// matching Clan, so for any other bot he only holds a province that could show a card it can use (Yoritomo Sachina in a Crab Control deck). The bot buys first: the discard replaces the
// choice to end the Dynasty Phase, or to discard another card, never a purchase (a discard ends the bot's purchases for the turn).
public static partial class TrainingOpponent
{
    private static (ActionOption Action, GameCommand Command, double Score)? LoyalDiscard(Ctx x, (ActionOption Action, GameCommand Command, double Score)[] candidates, GameCommand chosen)
    {
        if (chosen.Type is not ("endDynasty" or "discardProvince") || chosen.Type == "discardProvince" && CannotRecruitLoyal(x, chosen.CardId)) return null;
        return candidates.FirstOrDefault(c => c.Command.Type == "discardProvince" && CannotRecruitLoyal(x, c.Command.CardId)) is { Action: not null } loyal ? loyal : null;
    }

    /// <summary>
    /// True when the bot can never recruit this face-up province Personality because he is Loyal to another Clan. The engine's verdict comes first: in the Dynasty Phase each purchase option
    /// for him carries its refusal (<see cref="MatchEngine.LoyalRecruitRefusal"/>), and an enabled one means he is recruitable after all (a waiver). Once the bot has discarded, no purchase is
    /// listed, so the card itself decides: a Loyal keyword it has not lost, a Clan alignment, and none of them the bot's Clan.
    /// </summary>
    private static bool CannotRecruitLoyal(Ctx x, string? cardId)
    {
        if (x.Card(cardId) is not { Definition: { Type: CardType.Personality } def } card) return false;
        var buys = x.Actions.Where(a => a.Type == "purchase" && a.CardId == cardId).ToArray();
        if (buys.Length > 0) return buys.All(a => !a.Enabled) && buys.Any(a => a.Reason == MatchEngine.LoyalRecruitRefusal);
        var loyal = ((def.Keywords ?? []).Contains("Loyal") || card.GrantedKeywords?.Any(k => k.Keyword == "Loyal") == true) && card.RemovedPrintedKeywords?.Contains("Loyal") != true;
        var clans = (def.Clans ?? [def.Clan]).Where(c => c != "Unaligned").ToArray();
        return loyal && clans.Length > 0 && !clans.Contains(x.Self.Clan, StringComparer.Ordinal);
    }
}
