using L5R.Core;

namespace L5R.AI;

// Highlander stage 5 (issue #1677, docs/bots/HIGHLANDER_ARCHITECTURE.md 5.5). Each rule is off unless named.
//   hlDuel   focus or strike by Mendon's thresholds (interview round 3; Q9, Q10, Q20): "lost is 'no focus I can make can bring the focus + duel stat to meet or exceed the expected
//            value of the opponent's current focused cards + duel stat'. Outright won is, 'I am >5 ahead in expected value' ... I'd probably strike at a 75% probability of winning if I
//            were playing a dueling deck ... and be willing to strike closer to 50% as a non-dueling deck. Otherwise, keep focusing." A lost or a won duel strikes and keeps the cards.
//            A card is focused from the hand when its Focus Value is above the expected value of a deck focus, the lowest that reaches the threshold if one does; else the deck.
//   hlKeep   a Holding is not discarded while the hand and one more Personality cost more than the bot's Gold (Q14: "there are expensive actions and attachments in hand, the extra gold ... would have been helpful").
public static partial class TrainingOpponent
{
    private const int MaxFocuses = 4; // the engine's limit a duel (Dueling.cs)
    private const double FocusSpread = 1.3; // the standard deviation taken for one unseen focus

    /// <summary>hlDuel: the score of a focus or a strike at the bot's own turn in a duel; null when it cannot read the duel.</summary>
    private static double? DuelScore(Ctx x, ActionOption action, GameCommand command)
    {
        if (x.View.PendingDuel is not { Stage: "Focusing" } duel || duel.TurnPlayerId != x.Self.Id) return null;
        var challenging = duel.ChallengerPlayerId == x.Self.Id;
        if (x.Card(challenging ? duel.ChallengerId : duel.ChallengedId) is not { } mineCard || x.Card(challenging ? duel.ChallengedId : duel.ChallengerId) is not { } theirCard) return null;
        var deck = ExpectedFocus(x, x.Self);
        var seen = (x.Self.Focused ?? []).Where(c => c.Definition is not null).Select(c => c.Definition!.Focus).ToArray();
        var hidden = Math.Max(0, x.Self.FocusCount - seen.Length);
        var mine = DuelStat(mineCard, duel.Stat) + seen.Sum() + hidden * deck;
        var theirs = DuelStat(theirCard, duel.Stat) + x.Opponent.FocusCount * ExpectedFocus(x, x.Opponent);
        // A tie is the Duelist's when only one is a Duelist; otherwise both lose it.
        var need = IsDuelist(mineCard) && !IsDuelist(theirCard) ? -0.5 : 0.5;
        var spread = FocusSpread * Math.Sqrt(x.Opponent.FocusCount + hidden);
        double Win(double lead) => spread == 0 ? lead >= need ? 1 : 0 : 1 / (1 + Math.Exp(-1.7 * (lead - need) / spread)); // the normal curve, by its logistic approximation
        var threshold = DuellingDeck(x) ? Knob(x, "hlDuelD", 75) / 100 : Knob(x, "hlDuelO", 50) / 100;
        var lead = mine - theirs;
        var left = Math.Max(0, MaxFocuses - x.Self.FocusCount);
        // hlSpare (issue #1773, TrainingOpponent.Spare.cs)
        var spare = Rule(x, "hlSpare"); bool Kept(CardView c) => spare && WorthMoreThanAFocus(c.Definition!);
        var hand = x.Self.Hand.Where(c => c.Definition is not null && !Kept(c)).Select(c => (double)c.Definition!.Focus).OrderByDescending(f => f).ToArray();
        var best = lead + Enumerable.Range(0, left).Sum(i => Math.Max(deck, hand.ElementAtOrDefault(i)));
        var strike = lead > 5 || best < 0 || Win(lead) >= threshold;
        if (spare)
        {
            if (!Rule(x, "hlDuel")) strike = lead > 5 || best < 0 || x.Self.FocusCount >= 2 || x.Self.FocusCount == 0 && ChallengedFromBelow(x.View); // DuelOpponent's own two focuses
            // the chance to win once both sides have focused twice, the bot's next card at its best; one Focus Value of a deck varies by .9
            var (mineLeft, theirsLeft) = (Math.Max(0, 2 - x.Self.FocusCount), Math.Max(0, 2 - x.Opponent.FocusCount));
            var ahead = lead + (mineLeft > 0 ? Math.Max(deck, hand.FirstOrDefault()) + (mineLeft - 1) * deck : 0) - theirsLeft * ExpectedFocus(x, x.Opponent);
            var lost = 1 / (1 + Math.Exp(-1.7 * (ahead - need) / (2 * .9))) < Knob(x, "hlSpareL", 20) / 100;
            if (lost)
            {
                var delay = x.Self.FocusCount == 0 ? x.Self.Hand.FirstOrDefault(c => c.Definition is not null && DelaysDuel(c.Definition)) : null;
                if (delay is not null && action.Type == "focus" && command.Choice is null && command.CardId == delay.Id) return 310;
                strike = true;
            }
        }
        if (action.Type == "strike") return strike ? 300 : 50;
        if (strike) return 40;
        if (command.Choice is not null || x.Self.Hand.FirstOrDefault(c => c.Id == command.CardId)?.Definition is not { } card) return 200; // from the deck, or in place of a focus
        if (Kept(x.Self.Hand.First(c => c.Id == command.CardId))) return 45; // below striking: kept even when the deck cannot be focused from
        if (card.Focus <= deck + (spare ? 1 : 0)) return 60; // hlSpare: a deck focus costs no card, so a card from hand must be clearly better
        return Win(lead + card.Focus) >= threshold ? 280 - card.Focus : 210 + card.Focus;
    }

    /// <summary>The mean Focus Value of a side's Fate cards this seat can see (hand, discard, focused); 3 until five are seen.</summary>
    private static double ExpectedFocus(Ctx x, PlayerView side)
    {
        var values = side.Hand.Concat(side.Discard).Concat(side.Focused ?? []).Where(c => c.Definition is { Type: not (CardType.Personality or CardType.Holding or CardType.Event or CardType.Region) })
            .DistinctBy(c => c.Id).Select(c => c.Definition!.Focus).ToArray();
        // hlSpare: both sides start from the average of the 22 preloaded decks (2.8; 1.8 to 3.6), as if ten cards had been seen: 3 for theirs against about 2 for the cards the bot held read even duels as lost
        if (Rule(x, "hlSpare")) return (10 * 2.8 + values.Sum()) / (10 + values.Length);
        return values.Length >= 5 ? values.Average() : Knob(x, "dsE", 3);
    }

    /// <summary>A third or more of the bot's own Personalities seen so far are Duelists.</summary>
    private static bool DuellingDeck(Ctx x)
    {
        var bodies = OwnBodies(x);
        return bodies.Length > 0 && 3 * bodies.Count(IsDuelist) >= bodies.Length;
    }

    /// <summary>hlKeep: the hand's printed Gold costs and one more Personality (the mean cost of the bot's own seen so far) come to more than everything the bot produces.</summary>
    private static bool HandOutrunsGold(Ctx x) =>
        x.Self.Hand.Sum(c => c.Definition?.GoldCost ?? 0) + OwnBodies(x).Select(c => (double)c.Definition!.GoldCost).DefaultIfEmpty(0).Average() > Capacity(x);

    private static CardView[] OwnBodies(Ctx x) =>
        x.Self.Home.Concat(x.Self.Army).Concat(x.Self.Discard).Concat(ProvinceCards(x)).Where(c => c.Definition?.Type == CardType.Personality).DistinctBy(c => c.Id).ToArray();
}
