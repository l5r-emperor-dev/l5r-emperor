using System.Text.RegularExpressions;
using L5R.Core;

namespace L5R.AI;

// Issue #1740 (Mendon, 2026-12-29): how dangerous an opposing card is to this deck (docs/bots/experiments/2026-12-29-highlander-danger.md). An ability counts for what it does (EffectDescriptors, read
// from its printed text, never a card's name) times how much the bot's deck and its cards in play mind it. Each rule is off unless named.
//   hlDangerAim  hlAim's Prize of a face-up Personality or Holding is its danger, not its cost and Force.
//   hlDanger     among enemy cards an action may take, the most dangerous is chosen, in the Action phase and in battle.
public static partial class TrainingOpponent
{
    // "bow all of his attachments", "destroy his attachments", "bow all Followers in it": the cards a Personality carries, not the Personality
    private static readonly Regex HitsCarried = new(@"\b(?:bow|destroy|discard)\b(?<all>\s+(?:all|each|every)(?:\s+of)?)?(?:\s+(?:his|her|their|its|the|target's|unit's))*\s+(?<what>attachments|followers?|items|weapons|spells)\b", RegexOptions.IgnoreCase);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, CardType?> CarriedCache = new(StringComparer.Ordinal);
    /// <summary>The carried cards an ability hits: Follower, or Item for attachments of any kind; null when it hits the Personality or nothing.</summary>
    private static CardType? Carried(string id) => CarriedCache.GetOrAdd(id, k =>
        HitsCarried.Match(AbilityIntent.EffectText(AbilityCatalog.All.GetValueOrDefault(k)?.Label ?? "")) is { Success: true } m ? m.Groups["what"].Value.StartsWith("follower", StringComparison.OrdinalIgnoreCase) ? CardType.Follower : CardType.Item : null);
    private const double DangerScale = 1.6; // over the 851 Personalities of the catalogue and the 22 pool decks, danger averages 6.4 and cost and Force 10.1: hlAimW keeps its meaning

    private static DeckProfile? Profile(Ctx x)
    {
        if (x.Memory.Profile is null && x.Memory.Sampler is { } sampler) x.Memory.Profile = DeckProfile.Of(sampler(0), x.Self.Id);
        return x.Memory.Profile;
    }

    /// <summary>What this deck minds about one opposing ability: 1 for an ordinary deck, about 0.1 when it has nothing to lose to it, 2 when it is built on what the ability hits.</summary>
    public static double Exposure(DeckProfile deck, PlayerView self, CardDefinition source, EffectDescriptor e)
    {
        var play = self.Home.Concat(self.Army).ToArray(); var people = play.Where(c => c.Definition?.Type == CardType.Personality).ToArray();
        // half the deck, half what it has in play; the deck alone while it has nobody in play
        double Lean(double inDeck, double typical, Func<CardView, bool> kind, double each) =>
            Math.Clamp(people.Length == 0 ? inDeck / typical : .5 * inDeck / typical + .5 * play.Count(kind) / (each * people.Length), .1, 2);
        double Share(Func<int, int, bool> hit)
        {
            var printed = deck.People.Length == 0 ? .5 : (double)deck.People.Count(p => hit(p.Force, p.Chi)) / deck.People.Length;
            return people.Length == 0 ? printed : .5 * printed + .5 * people.Count(c => hit(Math.Max(0, c.Force), c.Chi)) / people.Length;
        }
        static bool Attached(CardView c) => c.AttachedTo is not null;
        static bool Follower(CardView c) => c.AttachedTo is not null && c.Definition?.Type == CardType.Follower;
        var factor = 1.0;
        if (Carried(e.Id) is { } what && e.Side != TargetSide.Own)
            return what == CardType.Follower ? Lean(deck.Followers, DeckProfile.TypicalFollowers, Follower, .3) : Lean(deck.Attachments, DeckProfile.TypicalAttachments, Attached, .8);
        if (e.Target == TargetKind.Attachment) return Lean(deck.Attachments, DeckProfile.TypicalAttachments, Attached, .8);
        if (e.Target == TargetKind.Follower) return Lean(deck.Followers, DeckProfile.TypicalFollowers, Follower, .3);
        if (e.Neutralises)
        {
            foreach (var condition in e.Conditions)
                factor *= condition.Kind switch
                {
                    "force-at-most" when condition.Value is { } n => .2 + 1.2 * Share((force, _) => force <= n),
                    "force-less-than-performer" or "force-less-than-source-unit" => .2 + 1.2 * Share((force, _) => force < source.Force),
                    "chi-at-most-performer" => .2 + 1.2 * Share((_, chi) => chi <= source.Chi),
                    // attachments shield their bearer from these, so a deck without them minds more; the attachments themselves stay targets of a "card without attachments"
                    "without-attachments" => 1.3 - .4 * Lean(deck.Attachments, DeckProfile.TypicalAttachments, Attached, .8) * (e.Target == TargetKind.Personality ? 1 : .5),
                    "without-followers" => 1.2 - .2 * Lean(deck.Followers, DeckProfile.TypicalFollowers, Follower, .3),
                    "bowed" or "dishonorable" or "with-keyword" => .6,
                    _ => 1
                };
            if (e.Class == EffectClass.Duel) factor *= .3 + 1.4 * Share((_, chi) => chi < source.Chi);
            if (e.Class == EffectClass.Bow) factor *= Math.Clamp(1.5 - .5 * deck.Straighteners / DeckProfile.TypicalStraighteners, .5, 1.5);
            if (people.Length > 0) // one unit that is most of the army: losing it is losing the army
            {
                var forces = people.Select(p => (double)Math.Max(0, p.UnitForce ?? p.Force)).ToArray();
                if (forces.Sum() > 0) factor *= .85 + .3 * forces.Max() / forces.Sum();
            }
        }
        if (e.Class is EffectClass.HonorTax or EffectClass.Dishonor)
            factor *= self.Honor <= 5 ? 2 : deck.Archetype.Primary == WinRoute.Honor ? 1.75 : deck.Archetype.Secondary == WinRoute.Honor ? 1.25 : .6;
        return Math.Clamp(factor, .1, 2.5);
    }

    /// <summary>What an ability does, on Force's scale, before the deck is asked. An ability nothing can read counts as a middling one (2).</summary>
    private static double Strength(EffectClass c, int? magnitude) => c switch
    {
        EffectClass.Destroy => 6,
        EffectClass.Bow => 5,
        EffectClass.SendHome => 4,
        EffectClass.Lock or EffectClass.Duel or EffectClass.Negate or EffectClass.Recruit => 3,
        EffectClass.ForceCut or EffectClass.ForceAdd => Math.Clamp(magnitude ?? 2, 1, 5),
        EffectClass.Create => Math.Clamp(magnitude ?? 2, 1, 4),
        EffectClass.HonorTax or EffectClass.HonorGain => Math.Clamp(magnitude ?? 2, 1, 4),
        EffectClass.Straighten or EffectClass.MoveIn or EffectClass.ProvinceStrength or EffectClass.Dishonor or EffectClass.Draw or EffectClass.GoldTax or EffectClass.Attach or EffectClass.Unknown => 2,
        _ => 1
    };

    /// <summary>The danger of one opposing card's abilities to this deck; <paramref name="spent"/> says which were used this turn.</summary>
    public static double AbilityDanger(DeckProfile deck, PlayerView self, CardDefinition card, IEnumerable<string> abilities, Func<string, bool>? spent = null)
    {
        double total = 0;
        foreach (var id in abilities.Distinct())
        {
            if (!AbilityCatalog.All.TryGetValue(id, out var ability) || !TimedAbilities.Contains(ability.Timing ?? "")) continue;
            var e = EffectDescriptors.Of(id);
            var power = Strength(e.Class, e.Magnitude) + .3 * e.Secondary.Sum(c => Strength(c, null));
            total += power * Exposure(deck, self, card, e) * (e.Conditional ? .75 : 1) * (e.Targets > 1 ? 1.3 : 1) * (spent?.Invoke(id) == true ? SpentDiscount : 1);
        }
        return total;
    }

    /// <summary>A card in a Province: its Force and its abilities, all of them still to come.</summary>
    private static double PrizeDanger(Ctx x, DeckProfile deck, CardDefinition def) =>
        DangerScale * ((def.Type == CardType.Personality ? Math.Max(0, def.Force) : 0) + AbilityDanger(deck, x.Self, def, def.Abilities ?? []));

    /// <summary>A card in play, with what is attached to it when it is a Personality: what bowing, destroying or sending it home takes away this turn.</summary>
    private static double Danger(Ctx x, DeckProfile deck, CardView card)
    {
        if (card.Definition is not { } def) return 1;
        var turn = x.View.TurnNumber;
        double Of(CardView c)
        {
            if (c.Definition is not { } d || c.Bowed) return 0;
            var abilities = (d.Abilities ?? []).Concat((c.GrantedAbilities ?? []).Select(g => g.AbilityId));
            var tactician = d.Keywords?.Contains("Tactician", StringComparer.OrdinalIgnoreCase) == true && x.Opponent.HandCount > 0 && !x.Memory.SpentThisTurn(turn, d.Name, "tactical-advantage") ? TacticianPotential : 0;
            return (d.Type is CardType.Personality or CardType.Follower ? Math.Max(0, c.Force) : 0) + tactician
                + AbilityDanger(deck, x.Self, d, abilities, id => c.SpentAbilityIds?.Contains(id) == true || x.Memory.SpentThisTurn(turn, d.Name, id));
        }
        var value = Of(card) + (def.Type == CardType.Personality ? x.Cards.Values.Where(c => c.AttachedTo == card.Id).Sum(Of) : 0);
        return value + .01 * BattlePolicy.UnitGold(card, x.Cards.Values); // printed Gold only separates equals
    }

    /// <summary>hlDanger (Mendon, 2026-12-29: "aiming attacks should always require that the target can be killed by the attack"): the enemy cards this Attack would destroy as it stands, by the engine's
    /// own prediction (every bonus and defence that applies now; an augment not yet played does not count), each with the least Gold that does it when the Attack is priced by the Gold paid (null
    /// otherwise). Null when the rule is off or the engine predicts nothing for this Attack.</summary>
    private static Dictionary<string, int?>? Kills(Ctx x, ActionOption action)
    {
        if (!Rule(x, "hlDanger") || action.Attack is not { } cue || Profile(x) is null) return null;
        bool Enemy(string id) => x.Card(id) is { } c && c.OwnerId != x.Self.Id;
        if (cue.DestroysByGold is { } byGold)
        {
            var kills = new Dictionary<string, int?>();
            foreach (var (amount, ids) in byGold.OrderBy(p => p.Key))
                if (action.Gold?.PaymentsByAmount?.GetValueOrDefault(amount) is { Length: > 0 } || amount == 0) foreach (var id in ids.Where(Enemy)) kills.TryAdd(id, amount);
            return kills;
        }
        return cue.DestroysTargets?.Where(Enemy).Distinct().ToDictionary(id => id, _ => (int?)null);
    }

    /// <summary>Whether an Attack ability still does something when its Attack destroys nothing (a Force token, a card drawn). Its costs are never a reason: what stands before the last colon, or before a
    /// "·" ahead of the Attack ("Destroy a Fire token · Ranged 3 Attack").</summary>
    private static bool WorthWithoutKill(AbilityDefinition ability)
    {
        if (ability.AttackTargetsProvince) return true;
        var label = ability.Label ?? ""; var effect = label[(label.LastIndexOf(':') + 1)..];
        if (AttackClause.Match(effect) is { Success: true } attack && effect.LastIndexOf('·', attack.Index) is >= 0 and var dot) effect = effect[(dot + 1)..];
        effect = WithoutAttack(effect);
        return effect.Any(char.IsLetter) && AbilityIntent.Of(new AbilityDefinition(ability.Timing, effect, "none")) is var rest && (rest.Rank != EffectRank.Neutral || rest.HonorGain || rest.Draws);
    }
    public static bool WorthWithoutKillForTest(string abilityId) => WorthWithoutKill(AbilityCatalog.All[abilityId]);

    /// <summary>hlDanger: the enemy card to take among those offered, unbowed first; null when the rule is off or no enemy card is offered.</summary>
    private static CardView? MostDangerous(Ctx x, IEnumerable<string> ids, Func<CardView, bool>? among = null)
    {
        if (!Rule(x, "hlDanger") || Profile(x) is not { } deck) return null;
        var enemies = ids.Select(x.Card).OfType<CardView>().Where(c => c.OwnerId != x.Self.Id && among?.Invoke(c) != false).ToArray();
        return enemies.OrderBy(c => c.Bowed).ThenByDescending(c => Danger(x, deck, c)).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
    }
}
