using System.Text.RegularExpressions;
using L5R.Core;

namespace L5R.AI;

// Issue #1740 (Mendon, 2026-12-29): how dangerous an opposing card is to this deck (docs/bots/experiments/2026-12-29-highlander-danger.md). An ability counts for what it does (EffectDescriptors, read
// from its printed text, never a card's name) times how much the bot's deck and its cards in play mind it. Each rule is off unless named.
//   hlDangerAim  hlAim's Prize of a face-up Personality or Holding is its danger, not its cost and Force.
//   hlUnseen     a face-down card in a Province is worth the chance that it is a Personality, from the Dynasty cards seen, times what theirs are worth; without it 4.
//   hlDanger     among enemy cards an action may take, the most dangerous is chosen, in the Action phase and in battle.
public static partial class TrainingOpponent
{
    // "bow all of his attachments", "destroy his attachments", "bow all Followers in it": the cards a Personality carries, not the Personality
    private static readonly Regex HitsCarried = new(@"\b(?:bow|destroy|discard)\b(?<all>\s+(?:all|each|every)(?:\s+of)?)?(?:\s+(?:his|her|their|its|the|target's|unit's))*\s+(?<what>attachments|followers?|items|weapons|spells)\b", RegexOptions.IgnoreCase);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, CardType?> CarriedCache = new(StringComparer.Ordinal);
    /// <summary>The carried cards an ability hits: Follower, or Item for attachments of any kind; null when it hits the Personality or nothing.</summary>
    private static CardType? Carried(string id) => CarriedCache.GetOrAdd(id, k =>
        HitsCarried.Match(AbilityIntent.EffectText(AbilityCatalog.All.GetValueOrDefault(k)?.Label ?? "")) is { Success: true } m ? m.Groups["what"].Value.StartsWith("follower", StringComparison.OrdinalIgnoreCase) ? CardType.Follower : CardType.Item : null);
    private const double HoldingScale = 1.6; // a Holding's one ability against a Personality's Force and several

    // an effect on a Terrain, a token or a Holding leaves the bot's units alone
    private static readonly Regex HitsOther = new(@"\btarget (?:a |an |another player's |non-Unique )*(?:Terrain|Holding)\b|\bA target Holding\b|\bdestroy an? [A-Z][a-z]+ token\b", RegexOptions.None);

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
            factor *= self.Honor <= 5 ? 2 : deck.Archetype.Primary == WinRoute.Honor ? 1.75 : deck.Archetype.Secondary == WinRoute.Honor ? 1.25 : e.Class == EffectClass.Dishonor ? 1 : .6;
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
        EffectClass.Dishonor => 4, // Mendon names Slanderer among the few Holdings worth a Province
        EffectClass.Straighten or EffectClass.MoveIn or EffectClass.ProvinceStrength or EffectClass.Draw or EffectClass.GoldTax or EffectClass.Attach or EffectClass.Unknown => 2,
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
            total += power * Exposure(deck, self, card, e) * (e.Conditional ? .75 : 1) * (e.DestroysSource ? .6 : 1) * (HitsOther.IsMatch(ability.Label ?? "") ? .3 : 1) * (e.Targets > 1 ? 1.3 : 1) * (spent?.Invoke(id) == true ? SpentDiscount : 1);
        }
        return total;
    }

    /// <summary>A Personality in a Province: 4 for the defender it is whatever it does (Mendon: "denying the opponent more defenders is much more valuable"), its Force and its abilities. The catalogue's
    /// average is 10.4, against 10.1 by cost and Force, so hlAimW keeps its meaning.</summary>
    private static double PrizeDanger(Ctx x, DeckProfile deck, CardDefinition def) => 4 + Math.Max(0, def.Force) + AbilityDanger(deck, x.Self, def, def.Abilities ?? []);

    /// <summary>A Holding in a Province (Mendon, 2026-12-29: "Personalities are almost always better. In rare circumstances, a holding that is very useful is worth hitting (Slanderer, Oracle of the Void)"):
    /// 2, and what it does to the bot turn after turn or the cards it brings its owner; what only helps its owner's units or Gold counts a quarter. At most 8, below an ordinary Personality.</summary>
    public static double HoldingDanger(DeckProfile deck, PlayerView self, CardDefinition def)
    {
        static bool Matters(string id)
        {
            var e = EffectDescriptors.Of(id);
            return e.Neutralises || e.Side != TargetSide.Own && e.Class is EffectClass.Dishonor or EffectClass.HonorTax or EffectClass.GoldTax or EffectClass.Negate || e.Has(EffectClass.Draw) || Refills.IsMatch(AbilityCatalog.All.GetValueOrDefault(id)?.Label ?? "");
        }
        return 2 + Math.Min(6, HoldingScale * (def.Abilities ?? []).Distinct().Sum(id => AbilityDanger(deck, self, def, [id]) * (Matters(id) ? 1 : .25)));
    }
    private static readonly Regex Refills = new(@"\brefill\b|\bsearch\b[^.;]*\bdeck\b", RegexOptions.IgnoreCase);

    // hlUnseen (Mendon, 2026-12-29: "a probability rating based on dynasty cards seen and inferred to choose face down province cards based on the likelihood of them containing a personality").
    // The 17 different decks of the preloaded pool hold 42% to 70% Personalities, 51% on average with a spread of 7 points.
    private const double PeopleShare = .51, PeopleSpread = .07;

    /// <summary>The chance that a card not yet seen from a Dynasty deck of <paramref name="start"/> cards is a Personality, after <paramref name="people"/> Personalities among <paramref name="seen"/> of its
    /// cards: every make-up of the deck is weighed by how common it is and by how well it explains the cards seen. It stays near one half: a run of Personalities leaves fewer, but also says the deck
    /// holds more of them.</summary>
    public static double UnseenPersonality(int start, int seen, int people)
    {
        if (start <= 0) return PeopleShare;
        seen = Math.Clamp(seen, 0, start - 1); people = Math.Clamp(people, 0, seen);
        double LogChoose(int n, int k) { double s = 0; for (var i = 1; i <= k; i++) s += Math.Log((double)(n - k + i) / i); return s; }
        double weight = 0, sum = 0;
        for (var total = people; total <= start - (seen - people); total++)
        {
            var z = ((double)total / start - PeopleShare) / PeopleSpread;
            var w = Math.Exp(-z * z / 2 + LogChoose(total, people) + LogChoose(start - total, seen - people) - LogChoose(start, seen));
            weight += w; sum += w * (total - people) / (start - seen);
        }
        return weight > 0 ? sum / weight : PeopleShare;
    }

    /// <summary>Their Dynasty cards a player at the table has seen: how many have left the hidden cards (deck and face-down Provinces), and the Personalities among them. Public counts and faces only.</summary>
    public static (int Start, int Seen, CardDefinition[] People) SeenDynasty(PlayerView them)
    {
        var down = them.Provinces.SelectMany(DynastyCards).Count(c => !c.FaceUp);
        var start = them.DynastyDeckStart ?? 0; var hidden = (them.DynastyDeckCount ?? 0) + down;
        var people = them.Home.Concat(them.Army).Concat(them.Discard).Concat(them.RemovedFromGame).Concat(them.Provinces.SelectMany(DynastyCards).Where(c => c.FaceUp))
            .Where(c => c.OwnerId == them.Id && c.Definition is { Type: CardType.Personality }).DistinctBy(c => c.Id).Select(c => c.Definition!).ToArray();
        // the engine counts the cards dealt to the Provinces as part of the deck's start; were it not so, hidden could exceed start and nothing would count as seen
        return (start, Math.Max(0, start - hidden), people);
    }

    /// <summary>A face-down card's worth: the chance it is a Personality times what this opponent's Personalities are worth (those seen, with two ordinary ones of 9.5), and otherwise a plain Holding.</summary>
    private static double UnseenPrize(Ctx x, Func<CardDefinition, double> worth, double bodies)
    {
        var (start, seen, people) = SeenDynasty(x.Opponent); var chance = UnseenPersonality(start, seen, people.Length);
        return chance * (2 * 9.5 * bodies + people.Sum(worth)) / (2 + people.Length) + (1 - chance) * 2;
    }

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

    /// <summary>hlDanger: an Attack that would destroy nothing, whatever else the action does (Mendon's "always", and his pass at Q11, an Attack card from hand into an undefended battle). An Attack on
    /// the Province, one whose targets are named in slots, and one the engine predicts nothing for are not judged here.</summary>
    private static bool Fruitless(Ctx x, ActionOption action, GameCommand command)
    {
        if (!Rule(x, "hlDanger") || Profile(x) is null || action.Attack is null || action.Slots is { Length: > 0 } || !AbilityIntent.Of(command.AbilityId).IsAttack
            || AbilityCatalog.All.GetValueOrDefault(command.AbilityId ?? "")?.AttackTargetsProvince != false) return false;
        return action.TargetIds?.Any(id => x.Card(id) is { } c && c.OwnerId != x.Self.Id) != true || Kills(x, action) is { Count: 0 };
    }

    /// <summary>hlDanger: the enemy card to take among those offered, unbowed first; null when the rule is off or no enemy card is offered.</summary>
    private static CardView? MostDangerous(Ctx x, IEnumerable<string> ids, Func<CardView, bool>? among = null)
    {
        if (!Rule(x, "hlDanger") || Profile(x) is not { } deck) return null;
        var enemies = ids.Select(x.Card).OfType<CardView>().Where(c => c.OwnerId != x.Self.Id && among?.Invoke(c) != false).ToArray();
        return enemies.OrderBy(c => c.Bowed).ThenByDescending(c => Danger(x, deck, c)).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
    }
}
