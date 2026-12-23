using L5R.Core;

namespace L5R.AI;

public static partial class TrainingOpponent
{
    // #1633. All names in the fitted table denote features, never cards, deck names or
    // individual actions. State features interact with a move since a common offset
    // cancels out of the conditional logit.
    private static void ProxyFeatures(Ctx x, string family, ProxyOption[] moves, int originals)
    {
        var v = x.View;
        var me = x.Self;
        var them = x.Opponent;
        var mine = me.Home.Count(Body);
        var theirs = them.Home.Count(Body);
        int ready = me.Home.Append(me.Stronghold).Sum(c => c.GoldProduced ?? 0);
        int capacity = me.Home.Append(me.Stronghold).Sum(c => c.Definition?.GoldProduction ?? 0);
        var own = me.Provinces.Count(p => !p.Destroyed);
        var enemy = them.Provinces.Count(p => !p.Destroyed);
        int weakest = them.Provinces.Where(q => !q.Destroyed).Select(q => q.Strength).DefaultIfEmpty().Min();
        var hand = me.HandCount;
        int guard = ArmyForce(them.Home);
        int force = ArmyForce(me.Home);
        var race = family == "declare" ? ReadAnswers(x) : null;
        var odds = x.Odds;
        int options = moves.Length;
        bool active = v.ActivePlayerId == me.Id;
        bool readyToAttack = force > weakest;
        var cheapest = me.Provinces.Where(q => q.Card?.Definition?.Type == CardType.Personality)
            .Select(q => EffectiveCost(x, q.Card!)).DefaultIfEmpty(99).Min();
        var holdings = me.Home.Count(c => c.Definition?.Type == CardType.Holding);
        var board = v.BattleActions ?? [];
        static bool Body(CardView c) => c.Definition?.Type == CardType.Personality;
        static int Power(CardView? c) => c is null ? 0 : Math.Max(0, c.UnitForce ?? c.Force);
        static bool Keyword(CardView? c, string k) => c?.Definition?.Keywords?.Contains(k, StringComparer.OrdinalIgnoreCase) == true;
        for (int i = 0; i < options; i++)
        {
            var move = moves[i];
            var c = move.Command;
            var a = move.Offer;
            var f = move.Features;
            void N(string key, double n) { if (n != 0) f[key] = Math.Clamp(n, -4, 4); }
            void B(string key, bool b = true) { if (b) f[key] = 1; }
            var source = x.Card(c.CardId);
            var def = source?.Definition;
            var target = x.Card(c.TargetId);
            var effect = c.AbilityId is { } id ? EffectDescriptors.Of(id) : null;
            bool fromHand = source?.Zone == Zone.Hand;
            int price = a.Quote?.Cost ?? (c.TargetId is { } t ? a.TargetGold?.GetValueOrDefault(t)?.Cost : null)
                ?? c.GoldAmount ?? a.Gold?.Cost ?? effect?.GoldCost ?? 0;
            bool pass = IsPass(c) || c.Type is "endDynasty" or "declineReaction";
            var kind = c.AbilityId is "lobby" or "favor-cycle" or "favor-battle" ? c.AbilityId : c.Type;
            B("move." + kind);
            B("base.first", i == 0);
            B("base.prepared", i < originals);
            N("base.score", Math.Asinh(move.HardScore / 80));
            N("base.gap", Math.Asinh((move.HardScore - moves[0].HardScore) / 80));
            N("base.rank", 1.0 / (i + 1));
            N("cost", price / 4.0);
            B("free", price == 0);
            B("exhausts", price > 0 && price >= ready);
            B("blocks.buy", price > 0 && ready >= cheapest && ready - price < cheapest);
            B("leaves.buy", ready - price >= cheapest);
            B("reused", x.Memory.UsesThisTurn(v.TurnNumber, c.AbilityId, c.CardId) > 0);
            B("owns.turn." + kind, active);
            B("from.hand", fromHand);
            if (def is not null)
            {
                B("source." + def.Type);
                B("zone." + source!.Zone);
                B("source.bowed", source.Bowed);
                N("source.force", Power(source) / 4.0);
                N("source.chi", def.Chi / 4.0);
                N("source.honor", def.PersonalHonor / 3.0);
                N("source.focus", def.Focus / 4.0);
                N("source.production", def.GoldProduction / 3.0);
                B("source.battle", EffectDescriptors.Of(source).Any(d => d.IsBattle));
                B("source.removal", EffectDescriptors.Of(source).Any(d => d.Neutralises));
                B("source.cavalry", Keyword(source, "Cavalry"));
                B("source.tactician", Keyword(source, "Tactician"));
                B("source.unique", Keyword(source, "Unique"));
            }
            if (target is not null)
            {
                B("target." + target.Definition?.Type);
                B("friendly", target.OwnerId == me.Id);
                B("target.bowed", target.Bowed);
                B("target.dishonorable", target.Dishonorable);
                B("target.hand", target.Zone == Zone.Hand);
                N("target.force", Power(target) / 4.0);
                N("target.cost", (target.Definition?.GoldCost ?? 0) / 6.0);
                N("target.honor", (target.Definition?.PersonalHonor ?? 0) / 3.0);
                N("target.chi", target.Chi / 4.0);
                N("target.focus", (target.Definition?.Focus ?? 0) / 4.0);
                N("target.load", x.Cards.Values.Count(q => q.AttachedTo == target.Id) / 2.0);
                B("target.answers", EffectDescriptors.Of(target).Any(d => d.Neutralises));
                B("target.ready", !target.Bowed && Power(target) > weakest);
                B("target.crosses", c.Type == "equip" && Power(target) <= weakest && Power(target) + (def?.Force ?? 0) > weakest);
            }
            if (effect is not null)
            {
                B("effect." + effect.Class);
                B("timing." + effect.Timing);
                B("neutralise", effect.Neutralises);
                B("cost.bow", effect.BowsSource);
                B("cost.card", effect.DiscardsCard || effect.DestroysSource);
                B("draw", effect.Has(EffectClass.Draw));
                B("gain", effect.Has(EffectClass.HonorGain));
                B("gain.close", effect.Has(EffectClass.HonorGain) && me.Honor >= 30);
                B("conditional", effect.Conditional);
                N("magnitude", (effect.Magnitude ?? 0) / 4.0);
                N("targets", Math.Log2(1 + (a.TargetIds?.Length ?? 0)));
                N("live.targets", (a.TargetIds?.Count(k => x.Card(k) is { Bowed: false }) ?? 0) / 3.0);
            }
            if (c.CardIds is { Length: > 0 } selected)
            {
                N("selected", selected.Length);
                var cards = selected.Select(x.Card).OfType<CardView>().ToArray();
                N("selected.bodies", cards.Count(Body));
                N("selected.holdings", cards.Count(k => k.Definition?.Type == CardType.Holding));
                N("selected.affordable", cards.Count(k => k.Definition is not null && k.Definition.GoldCost <= ready));
                N("selected.focus", cards.Sum(k => k.Definition?.Focus ?? 0) / 4.0);
                B("selected.all", selected.Length == a.TargetIds?.Length);
            }

            // Hand pressure, opportunity cost, the two clocks and standing posture.
            if (pass || c.Type is "equip" or "purchase" || kind is "lobby" or "favor-cycle" || fromHand)
            {
                string k = pass ? "pass" : c.Type == "purchase" ? (def?.Type == CardType.Holding ? "gold" : "body")
                    : kind is "lobby" or "favor-cycle" or "equip" ? kind : "hand";
                N(k + ".turn", v.TurnNumber / 10.0);
                N(k + ".hand", (hand - 5) / 3.0);
                N(k + ".opHand", them.HandCount / 5.0);
                N(k + ".bodies", mine / 3.0);
                N(k + ".opBodies", theirs / 3.0);
                N(k + ".ready", ready / 12.0);
                N(k + ".capacity", capacity / 16.0);
                N(k + ".honor", me.Honor / 30.0);
                N(k + ".opHonor", them.Honor / 30.0);
                N(k + ".force", force / 12.0);
                N(k + ".guard", guard / 12.0);
                N(k + ".options", Math.Log2(options) / 3);
                B(k + ".full", hand >= x.MaxHand);
                B(k + ".early", me.TurnsTaken < 3);
                B(k + ".empty", mine == 0);
                B(k + ".open", guard == 0);
                B(k + ".last", own <= 1 || enemy <= 1);
                B(k + ".opWin", them.Honor >= 40);
                B(k + ".win", me.Honor >= 40);
                B(k + ".attack", readyToAttack);
                B(k + ".threat", force > guard + weakest);
                B(k + ".favor", v.FavorPlayerId == me.Id);
            }
            if (c.Type == "purchase" && source is not null)
            {
                B("clan.discount", c.ClanDiscount);
                B("clan.allegiance", c.ClanAllegiance);
                B("proclaim", a.Quote?.ProclaimEligible == true);
                B("proclaimed", me.ProclaimUsedThisTurn && c.ClanDiscount);
                B("in.plan", x.Plan?.Slate.Contains(source.Id) == true);
                B("first.buy", x.Plan?.Slate.FirstOrDefault() == source.Id);
                B("expands", Body(source) && Power(source) > weakest);
                B("efficient", def?.Type == CardType.Holding && price <= def.GoldProduction + 1);
                N("gold.count", def?.Type == CardType.Holding ? holdings / 4.0 : 0);
                N("remaining", (ready - price) / 8.0);
                N("allegiance.honor", c.ClanAllegiance ? me.Honor / 30.0 : 0);
                N("discount.honor", c.ClanDiscount ? me.Honor / 30.0 : 0);
                N("discount.gain", c.ClanDiscount ? def?.PersonalHonor ?? 0 : 0);
            }
            if (pass && race is not null)
            {
                B("read." + race.Posture);
                B("read.attack", race.Opportunity.Attacks);
                N("read.clock", Math.Min(6, race.Clocks.MyFastest) / 6);
                N("read.theirClock", Math.Min(6, race.Clocks.TheirFastest) / 6);
                N("read.swing", race.Opportunity.Best.Gain / 4);
                N("read.threat", race.Threat.Gap / 8.0);
            }
            if (odds is not null)
            {
                if (pass || fromHand)
                {
                    var prefix = pass ? "stop." : "spend.";
                    B(prefix + "ahead", odds.Satisfied);
                    B(prefix + "winning", odds.Winning);
                    B(prefix + "attack", odds.IsAttacker);
                    B(prefix + "zero", odds.Enemy == 0);
                    B(prefix + "alone", odds.Own == 0);
                    B(prefix + "ends", v.BattleStep?.ConsecutivePasses > 0);
                    N(prefix + "margin", odds.Margin / 5.0);
                    N(prefix + "theirForce", odds.Enemy / 8.0);
                    N(prefix + "force", odds.Own / 8.0);
                    N(prefix + "actions", board.Length / 4.0);
                    N(prefix + "ours", board.Count(b => b.PlayerId == me.Id) / 3.0);
                }
                int delta = effect?.Neutralises == true ? Power(target) : effect?.Class == EffectClass.ForceAdd ? effect.Magnitude ?? 0 : 0;
                B("turns.battle", !odds.Satisfied && odds.Margin + delta >= 0);
                B("removal.ahead", odds.Satisfied && effect?.Neutralises == true);
                B("bow.risk", effect?.BowsSource == true && Power(source) > odds.Margin);
            }
            if (c.Type == "selectBattle" && c.Province is int province)
            {
                int at = ArmyForce(me.Army.Where(q => q.ProvinceIndex == province));
                int against = ArmyForce(them.Army.Where(q => q.ProvinceIndex == province));
                N("select.our", at / 6.0);
                N("select.their", against / 6.0);
                B("select.open", against == 0);
                B("select.empty", at == 0);
                N("select.position", province / 3.0);
            }
            if (c.Assignments is { Count: > 0 } assignment)
            {
                int committed = assignment.Keys.Sum(id => Power(x.Card(id)));
                int fronts = 0, enough = 0, clear = 0, worst = int.MaxValue;
                bool attack = c.Type == "attack";
                foreach (var group in assignment.GroupBy(p => p.Value))
                {
                    int extra = group.Sum(p => Power(x.Card(p.Key)));
                    int ours = ArmyForce(me.Army.Where(q => q.ProvinceIndex == group.Key)) + extra;
                    int facing = ArmyForce(them.Army.Where(q => q.ProvinceIndex == group.Key));
                    int strength = (attack ? them : me).Provinces.FirstOrDefault(p => p.Index == group.Key)?.Strength ?? 0;
                    int margin = ours - facing + (attack ? -strength - 1 : strength);
                    if (margin >= 0) enough++;
                    if (attack ? margin >= guard : ours >= facing) clear++;
                    worst = Math.Min(worst, margin);
                    fronts++;
                }
                N("fronts", fronts);
                N("enough", enough);
                N("clear", clear);
                N("margin", worst / 5.0);
                N("committed", committed / 8.0);
                N("reserve", (force - committed) / 8.0);
                N("sent", assignment.Count / 3.0);
                B("solo", assignment.Count == 1);
                B("all", assignment.Count == mine);
                B("split", fronts > 1);
                B("lethal", attack && enough >= enemy);
                B("holds", enough == fronts);
                B("safe", clear == fronts);
                N("position", assignment.Values.Min() / 3.0);
            }
        }
        if (family is "action" or "battle") JointOpportunities(moves);
    }

    // Gideon #1633. Keep the opportunity distinct from the number of ways
    // to target it. These are the same public categories as joint.py.
    private static void JointOpportunities(ProxyOption[] moves)
    {
        static string Kind(Dictionary<string, double> f, string prefix, bool category = false)
        {
            foreach (var key in f.Keys)
                if (key.StartsWith(prefix, StringComparison.Ordinal) && (!category || char.IsUpper(key[prefix.Length])))
                    return key[prefix.Length..];
            return "-";
        }
        var groups = new (string Verb, string Effect, string Source)[moves.Length];
        var counts = new Dictionary<(string, string, string), int>();
        for (int i = 0; i < moves.Length; i++)
        {
            var f = moves[i].Features;
            var group = groups[i] = (Kind(f, "move."), Kind(f, "effect."), Kind(f, "source.", true));
            counts[group] = counts.GetValueOrDefault(group) + 1;
        }
        for (int i = 0; i < moves.Length; i++)
        {
            var f = moves[i].Features;
            var (verb, effect, source) = groups[i];
            if (verb is "pass" or "passAllBattles")
            {
                f["menu.groups"] = Math.Log2(counts.Count);
                continue;
            }
            double size = Math.Log2(counts[groups[i]]);
            if (size > 0)
            {
                f["pool.size"] = size;
                f["pool." + verb] = size;
            }
            f[$"group.{verb}/{effect}/{source}"] = 1;
            var op = effect == "-" ? verb : effect;
            foreach (var key in WithinPlay)
                if (f.TryGetValue(key, out var value)) f[$"within.{op}.{key}"] = value;
            foreach (var key in WhenToUse)
                if (f.TryGetValue(key, out var value)) f[$"use.{op}.{key}"] = value;
            if (f.TryGetValue("owns.turn." + verb, out var own)) f[$"use.{op}.owns.turn.{verb}"] = own;
        }
    }

    private static readonly string[] WithinPlay = ["target.force", "target.bowed", "target.load", "target.cost", "target.chi",
        "target.focus", "target.answers", "target.ready", "friendly", "cost", "free",
        "source.force", "source.focus", "base.first", "base.rank", "from.hand", "reused"];
    private static readonly string[] WhenToUse = ["blocks.buy", "exhausts", "hand.full", "equip.full", "spend.ahead",
        "spend.ends", "spend.zero", "turns.battle", "neutralise"];
}
