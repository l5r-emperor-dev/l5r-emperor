using L5R.Core;

namespace L5R.AI;

// Issue #1698: which Province to attack, from Mendon's games (docs/bots/experiments/2026-12-27-highlander-targets.md). Each rule is off unless named.
//   hlAim  a destroyed Province also counts for the card it held (Prize, hlAimW percent), the attack shapes break ties on Strength by Prize, and attacks on the Province with the best Prize are
//          searched beside those on the weakest. In 106 attacks where some but not all standing Provinces showed a Personality he attacked one that did in 94; a random choice gives 47. The chance of
//          beating the defenders, and of taking both them and the Province, is what the search plays out: the units lost on each side are already in Material.
//   hlRow  the bot's own units lost in its attack count for less (hlRowN percent back) as far as face-up Personalities in its Provinces that it can pay for replace them. Mendon: "Having no
//          personalities in provinces makes attacking risky"; his recorded attacks near even odds do not show it either way.
public static partial class TrainingOpponent
{
    private static IEnumerable<CardView> DynastyCards(ProvinceView p) => (p.DynastySlots?.Select(s => s.Card) ?? [p.Card]).OfType<CardView>();
    private static int Worth(CardDefinition d) => d.GoldCost + Math.Max(0, d.Force);

    /// <summary>What the opponent loses with a Province besides the Province, on Material's scale: a face-up Personality its cost and Force (half when they cannot pay for it, half again more when they
    /// have fewer Personalities than the bot), a face-down card 4 (it may be one), a Holding 2, or 5 when it draws or gains Honor.</summary>
    private static double Prize(Ctx x, ProvinceView province)
    {
        // every Gold source of theirs straightens before their next Dynasty phase, so bowed ones count
        var gold = (x.Opponent.Stronghold.Definition?.GoldProduction ?? 0) + x.Opponent.Home.Sum(c => c.Definition?.GoldProduction ?? 0);
        var bodies = Personalities(x.Opponent) < Personalities(x.Self) ? 1.5 : 1;
        var danger = Rule(x, "hlDangerAim") ? Profile(x) : null;
        double Person(CardDefinition def) => (danger is not null ? PrizeDanger(x, danger, def) : Worth(def)) * (def.GoldCost <= gold ? 1 : danger is not null ? .7 : .5) * bodies;
        double Of(CardView card)
        {
            if (!card.FaceUp || card.Definition is not { } def) return Rule(x, "hlUnseen") ? UnseenPrize(x, Person, bodies) : 4;
            if (def.Type == CardType.Holding) return danger is not null ? HoldingDanger(danger, x.Self, def) : BattlePolicy.Printed(card).Any(p => p.Intent.Draws || p.Intent.HonorGain) ? 5 : 2;
            return def.Type == CardType.Personality ? Person(def) : 2;
        }
        return DynastyCards(province).Sum(Of);
    }

    /// <summary>The Provinces an attack is planned on, the weakest first; under hlAim the better Prize first among equals.</summary>
    private static ProvinceView[] ByAim(Ctx x, IEnumerable<ProvinceView> provinces, Func<ProvinceView, int> strength) =>
        [.. provinces.OrderBy(strength).ThenByDescending(p => Rule(x, "hlAim") ? Prize(x, p) : 0).ThenBy(p => p.Index)];

    /// <summary>hlAim and hlRow at a playout's end: the Prizes of the Provinces destroyed in it, and the part of the bot's losses its own row replaces.</summary>
    private static double AimScore(Ctx x, MatchView after)
    {
        double score = 0;
        if (Rule(x, "hlAim"))
        {
            var fallen = after.Players.Single(p => p.Id != after.ViewerId).Provinces.Where(p => p.Destroyed).Select(p => p.Index).ToHashSet();
            score += Knob(x, "hlAimW", 50) / 100 * x.Opponent.Provinces.Where(p => !p.Destroyed && fallen.Contains(p.Index)).Sum(p => Prize(x, p));
        }
        if (Rule(x, "hlRow") && x.View.ActivePlayerId == x.Self.Id && x.View.Phase is >= Phase.AttackDeclaration and <= Phase.Battle)
        {
            var me = after.Players.Single(p => p.Id == after.ViewerId); var alive = me.Home.Concat(me.Army).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
            var lost = x.Self.Home.Concat(x.Self.Army).Where(c => c.Definition?.Type == CardType.Personality && !alive.Contains(c.Id)).Sum(c => Worth(c.Definition!));
            var gold = Ready(x); var spare = 0;
            foreach (var card in ProvinceCards(x).Where(c => c.Definition!.Type == CardType.Personality).OrderByDescending(c => EffectiveCost(x, c)))
                if (EffectiveCost(x, card) is var cost && cost <= gold) { gold -= cost; spare += Worth(card.Definition!); }
            score += Knob(x, "hlRowN", 50) / 100 * Math.Min(lost, spare);
        }
        return score;
    }
}
