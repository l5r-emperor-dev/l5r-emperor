using L5R.Core;

namespace L5R.AI;

// Issue #1820 (Mendon, 2026-12-31): what one more Follower on a Personality is worth, against waiting for another Personality. For every deck: the rules read Force, attachments, Gold and
// Provinces, never a Clan or a name. Measured on his recorded games (docs/bots/experiments/2026-12-31-follower-value.md): with a choice he attaches to the least loaded Personality 80 times in
// 100 (the bot 42); of 591 attachments 9 were a fourth or later one (the bot with one Personality: 83 of 298); and he gives up a recruit for an attachment only on a turn he attacks (32 of 37).
// Part of Hard since 2027-01-01 (issue #1856).
//   hlSpread  where an attachment goes: the unbowed Personality with the fewest attachments, then the highest Force; a Spell to the weakest unit among them.
//   hlMore    whether it goes on now. Its worth is its Force and its abilities. On this Personality: Force past the strongest Province counts half, each attachment already there takes a share off
//             (one bow, one kill or one send-home answers them all), and it counts double when the unit comes to beat a Province with it. Kept in hand: all of its worth when a Personality in the
//             bot's Provinces can be recruited, half when none can, little when the hand is full; and the recruit's Force on top when its Gold is what this card would spend, unless the bot attacks.
//   hlFavor   the Favor is not taken by bowing the only unbowed unit that beats a standing Province by itself: that unit is the attack, and the defence.
public static partial class TrainingOpponent
{
    private static int AttachmentsOn(Ctx x, CardView card) => x.Self.Home.Concat(x.Self.Army).Count(a => a.AttachedTo == card.Id);

    private static int[] StandingStrengths(Ctx x) => x.Opponent.Provinces.Where(p => !p.Destroyed).Select(p => p.Strength).ToArray();

    private static IOrderedEnumerable<CardView> SpreadOrder(Ctx x, CardView[] targets, CardView? card)
    {
        var weapon = card is not null && HasKeyword(card, "Weapon");
        int Load(CardView c)
        {
            var on = x.Self.Home.Concat(x.Self.Army).Where(a => a.AttachedTo == c.Id).ToArray();
            return weapon && HasKeyword(c, "Kensai") && on.Length == 1 && HasKeyword(on[0], "Weapon") ? 0 : on.Length; // a Kensai may carry two Weapons
        }
        var spread = targets.OrderBy(c => c.OwnerId == x.Self.Id && c.Definition?.Type == CardType.Personality ? 0 : 1).ThenBy(c => c.Bowed).ThenBy(Load);
        return card?.Definition?.Type == CardType.Spell ? spread.ThenBy(c => UnitForce(x, c)) : spread.ThenByDescending(c => c.Force);
    }

    private static bool BarsOneMore(Ctx x, GameCommand command)
    {
        if (command.Type != "equip" || x.View.Phase != Phase.Action || x.Card(command.CardId) is not { Definition: { } def } card
            || x.Card(command.TargetId) is not { Definition.Type: CardType.Personality } bearer || bearer.OwnerId != x.Self.Id || StandingStrengths(x) is not { Length: > 0 } strengths) return false;
        var (now, kept) = OneMore(x, card, def, bearer, strengths);
        return now < kept;
    }

    /// <summary>What the card is worth on this Personality now, and what it is worth kept for the next one.</summary>
    private static (double Now, double Kept) OneMore(Ctx x, CardView card, CardDefinition def, CardView bearer, int[] strengths)
    {
        var force = Math.Max(0, def.Force); var ability = BattlePolicy.Printed(card).Any() ? 2 : 0;
        if (force + ability == 0) return (0, 0);
        var unit = UnitForce(x, bearer);
        var needed = Math.Min(force, Math.Max(0, strengths.Max() + 2 - unit));
        double now = needed + (force - needed) / 2.0 + ability;
        if (!bearer.Bowed && x.View.ActivePlayerId == x.Self.Id && unit <= strengths.Min() && unit + force > strengths.Min()) now *= 2;
        now /= 1 + AttachmentsOn(x, bearer) * Knob(x, "hlMoreD", 25) / 100.0;

        var recruits = ProvinceCards(x).Where(c => c.Definition?.Type == CardType.Personality && EffectiveCost(x, c) <= Capacity(x)).ToArray();
        var kept = (force + ability) * (x.Self.HandCount >= 8 ? 0.3 : Knob(x, recruits.Length > 0 ? "hlMoreP" : "hlMoreQ", recruits.Length > 0 ? 100 : 50) / 100.0);
        if (x.View.ActivePlayerId == x.Self.Id && RecruitLost(x, card) && DeclareScore(x) <= PassScore)
            kept += recruits.Where(c => EffectiveCost(x, c) <= Ready(x)).Select(c => c.Definition!.Force).DefaultIfEmpty(0).Max();
        return (now, kept);
    }

    private static bool BarsBowingTheAttacker(Ctx x, GameCommand command)
    {
        if (command.AbilityId is null || !AbilityIntent.Of(command.AbilityId).TakesFavorBowing || (x.Card(command.PerformerId) ?? x.Card(command.TargetId)) is not { Bowed: false } bowing || bowing.OwnerId != x.Self.Id) return false;
        var strengths = StandingStrengths(x);
        bool Beats(CardView c) => strengths.Any(s => UnitForce(x, c) > s);
        return Beats(bowing) && !x.Self.Home.Any(c => c.Id != bowing.Id && !c.Bowed && c.Definition?.Type == CardType.Personality && Beats(c));
    }
}
