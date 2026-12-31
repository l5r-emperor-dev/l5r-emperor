using L5R.Core;

namespace L5R.AI;

// Highlander stage 5, the card rules (issue #1677, docs/bots/HIGHLANDER_ARCHITECTURE.md 5.5). They read what a card does, never its name. A barred move scores under a pass and is kept out of
// the search, which would otherwise compare it from a handful of samples. Each rule is off unless named.
//   hlRedraw  CR-6 (Contemplate the Void; interview Q3, Q13): an ability that costs the whole hand is used only when at most one card of the hand is of use and nothing can be attached first
//             ("attach most of its spells and only discard the remainder to redraw"; a "draw 4" when the hand is empty). A card that only does that is not bought before then, nor with the
//             Gold for the bot's second Personality ("focus on recruitment").
//   hlLoad    Q5, Q15: while the opponent can send a unit home from play or by the Favor, a Personality whose unit beats every standing Province by hlLoadM (2) gets no further attachment in
//             the Action phase: "14 force is a liability as much as a threat"; the card waits for the next Personality.
public static partial class TrainingOpponent
{
    private static bool CardRuleBars(Ctx x, GameCommand command) =>
        Rule(x, "hlRedraw") && BarsRedraw(x, command) || Rule(x, "hlLoad") && BarsLoad(x, command)
        || Rule(x, "hlMore") && BarsOneMore(x, command) || Rule(x, "hlFavor") && BarsBowingTheAttacker(x, command); // TrainingOpponent.Attachments.cs (issue #1820)

    private static bool BarsRedraw(Ctx x, GameCommand command)
    {
        if (command.Type == "useAbility") return CostsTheHand(command.AbilityId) && !HandSpent(x, null);
        if (command.Type != "equip" || x.Card(command.CardId) is not { } card || !OnlyRedraws(card)) return false;
        return !HandSpent(x, card.Id) || Personalities(x.Self) < 2 && RecruitLost(x, card);
    }

    /// <summary>Nothing in hand can be attached now, and at most one card is of use: a card the bot's whole production could pay for, other than another redraw.</summary>
    private static bool HandSpent(Ctx x, string? except)
    {
        var hand = x.Self.Hand.Where(c => c.Id != except && c.Definition is not null && !OnlyRedraws(c)).ToArray();
        if (x.Actions.Any(a => a.Enabled && a.Type == "equip" && hand.Any(c => c.Id == (a.CardId ?? a.Command?.CardId)))) return false;
        return hand.Count(c => c.Definition!.GoldCost <= Capacity(x)) <= 1;
    }

    /// <summary>A Personality in the bot's Provinces can be paid for now, and could not be after this card.</summary>
    private static bool RecruitLost(Ctx x, CardView card)
    {
        var costs = ProvinceCards(x).Where(c => c.Definition?.Type == CardType.Personality).Select(c => EffectiveCost(x, c)).Where(c => c <= Ready(x)).ToArray();
        return costs.Length > 0 && costs.Min() > Ready(x) - (card.Definition?.GoldCost ?? 0);
    }

    private static bool OnlyRedraws(CardView card) => card.Definition?.Abilities is { Length: > 0 } abilities && abilities.All(CostsTheHand);

    private static bool CostsTheHand(string? abilityId) =>
        abilityId is not null && AbilityCatalog.All.TryGetValue(abilityId, out var ability) && (ability.Costs ?? []).Any(c => c.Verb == CostVerbs.DiscardHand);

    private static bool BarsLoad(Ctx x, GameCommand command) =>
        command.Type == "equip" && x.View.Phase == Phase.Action && x.Card(command.TargetId) is { Definition.Type: CardType.Personality } bearer && bearer.OwnerId == x.Self.Id
        && UnitForce(x, bearer) >= x.Opponent.Provinces.Where(p => !p.Destroyed).Select(p => p.Strength).DefaultIfEmpty(int.MaxValue / 2).Max() + Knob(x, "hlLoadM", 2)
        && FreeSendHome(x);

    /// <summary>The opponent holds the Favor, or has a card in play that sends an enemy unit home in a battle and is still there afterwards.</summary>
    private static bool FreeSendHome(Ctx x) =>
        x.View.FavorPlayerId == x.Opponent.Id
        || x.Opponent.Home.Concat(x.Opponent.Army).Append(x.Opponent.Stronghold).OfType<CardView>().SelectMany(EffectDescriptors.Of)
            .Any(d => d is { IsBattle: true, Class: EffectClass.SendHome, Side: not TargetSide.Own, DestroysSource: false });
}
