using L5R.Core;

namespace L5R.AI;

// Cards kept back, from Mendon's thirty decisions (docs/bots/interviews/2026-12-26-thirty-decisions.md). Each rule is off unless named; they read what a card does, never its name.
//   hlWon    T12, Q11: "don't waste cards or actions on a won battle". Where the bot already gets what it came for, and nobody opposes it or it has hlWonM (5) Force to spare, nothing from hand is
//            played, no card in play is used up and no Gold is spent, unless it gains Honor or costs the opponent some, moves units to change another battle, or the hand is at its limit. Players act in turn, so when the
//            opponent changes the battle the bot answers then.
//   hlSpare  in a duel a card that disables a Personality, or that stays in play and pays again (T7: "an incredibly powerful card for disabling an enemy personality"; T18: "a free ring of the void ...
//            you're out of your mind to throw it as a focus"), is never the focus: the deck is, or another card with a higher Focus Value than the deck's average. A duel with less than hlSpareL (20)
//            percent to win gets no more cards (T6, T17: "don't burn fate cards to duels you can't win"), except one first focus that delays its effects. With hlDuel too, hlDuel says when to strike.
public static partial class TrainingOpponent
{
    private static bool SparesWonBattle(Ctx x, ActionOption action, GameCommand command)
    {
        if (!Rule(x, "hlWon") || x.View.Phase != Phase.Battle || x.Odds is not { Satisfied: true } odds || action.Type is not ("useAbility" or "playStrategy" or "equip")) return false;
        if (x.Self.HandCount >= x.MaxHand || odds.Margin < Knob(x, "hlWonM", 5) && EnemyArmyAt(x).Any(c => c.Definition?.Type == CardType.Personality)) return false;
        if (!x.Self.Hand.Any(h => h.Id == command.CardId) && (action.Gold?.Cost ?? 0) == 0 && !UsesUp(command.AbilityId)) return false;
        var intent = action.Type == "useAbility" ? AbilityIntent.Of(command.AbilityId) : StrategyIntent(x.Card(command.CardId));
        if (intent.Negates || intent.IsReaction) return false;
        if ((intent.HonorGain && intent.Side != TargetSide.Enemy || intent.HonorLoss && intent.Side != TargetSide.Own) && HonorResolves(x, action, command, odds)) return false;
        return !MovesToChangeAnotherBattle(x, action, command, odds);
    }

    /// <summary>The ability discards or destroys its own card in play (T12: Hida's Guidance).</summary>
    private static bool UsesUp(string? id) => id is not null && AbilityCatalog.All.TryGetValue(id, out var a)
        && ((a.Costs ?? []).Any(c => c.Verb == CostVerbs.DiscardFromPlay && c.Subject != CostSubject.Target) || EffectDescriptors.Of(id).DestroysSource);

    /// <summary>hlSpare: the card does more for the bot played than focused: it bows, destroys, sends home, locks or duels a Personality, or it is a Ring or an attachment that draws or straightens again and again.</summary>
    public static bool WorthMoreThanAFocus(CardDefinition card)
    {
        var effects = (card.Abilities ?? []).Where(id => AbilityCatalog.All.TryGetValue(id, out var a) && a.Timing != "FocusEffect").Select(EffectDescriptors.Of).ToArray();
        return effects.Any(e => e.Neutralises && e.Class != EffectClass.ForceCut)
            || card.Type is CardType.Item or CardType.Follower or CardType.Spell && (effects.Any(e => e.Has(EffectClass.Draw) || e.Has(EffectClass.Straighten)) || BringsCards.IsMatch(card.Text))
            || card.Type == CardType.Ring;
    }

    // a trait is not an ability, so it is read from the printed text ("After this card enters play: Search your discard pile, then deck, for a Ring")
    private static readonly System.Text.RegularExpressions.Regex BringsCards = new(@"\bsearch your\b|\bdraw (?:a|two|\d+) cards?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private static bool DelaysDuel(CardDefinition card) => (card.Abilities ?? []).Any(id => AbilityCatalog.All.TryGetValue(id, out var a) && a.Timing == "FocusEffect" && (a.Label ?? "").Contains("delay", StringComparison.OrdinalIgnoreCase));
}
