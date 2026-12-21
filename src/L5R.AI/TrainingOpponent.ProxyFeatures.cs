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
        var siblings = moves.CountBy(m => (m.Command.Type, m.Command.CardId, m.Command.AbilityId, m.Command.PerformerId)).ToDictionary();
        int affordable = me.Provinces.Count(q => q.Card?.Definition is not null && EffectiveCost(x, q.Card) <= ready);
        int items = moves.Where(m => m.Command.Type == "equip").Select(m => m.Command.CardId).Distinct().Count();
        int strongest = me.Home.Where(q => Body(q) && !q.Bowed).Select(Power).DefaultIfEmpty().Max();
        bool later = v.UnresolvedBattlefields.Any(k => k != v.CurrentBattleProvince &&
            me.Army.Concat(them.Army).Any(q => q.ProvinceIndex == k));
        static bool Body(CardView? c) => c?.Definition?.Type == CardType.Personality;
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
            // Competing offers. The number of ways to play one card is different
            // from having several cards to choose from. Do not retain source IDs.
            var peers = siblings[(c.Type, c.CardId, c.AbilityId, c.PerformerId)];
            N("alternatives", Math.Log2(peers) / 3.0);
            B("original.target", a.Command?.TargetId == c.TargetId && c.TargetId is not null);
            B("suggested", a.Default);
            B("discard.cost", x.Card(c.Choice)?.Zone == Zone.Hand);
            B("alternative.cost", c.CostOption is not null);
            if (source is not null)
            {
                N("source.gold", (source.GoldProduced ?? 0) / 3.0);
                B("source.sole", source.Zone == Zone.Home && mine == 1 && Body(source));
                B("source.opposed", source.Zone == Zone.Battlefield && source.ProvinceIndex is int pos && EnemyForceAt(x, pos) > 0);
                B("source.in.clan", def?.Clan == me.Clan);
                B("source.shugenja", Keyword(source, "Shugenja"));
                B("source.scout", Keyword(source, "Scout"));
                B("source.duelist", Keyword(source, "Duelist"));
                B("source.trait", def?.Type == CardType.Holding && def.GoldProduction == 0);
                B("source.no.force", Body(source) && Power(source) == 0);
                B("source.dishonored", source.Dishonorable);
                N("printed.price", (def?.GoldCost ?? 0) / 6.0);
            }
            if (target is not null)
            {
                int side = target.OwnerId == me.Id ? 1 : -1;
                N("target.relative", side * Power(target) / 5.0);
                B("target.cavalry", Keyword(target, "Cavalry"));
                B("target.tactician", Keyword(target, "Tactician"));
                B("target.own.bowed", target.Bowed && side > 0);
                B("target.foe.bowed", target.Bowed && side < 0);
                B("target.opposed", target.Zone == Zone.Battlefield && target.ProvinceIndex == v.CurrentBattleProvince);
                B("target.can.act", !target.Bowed && !target.ActionLocked &&
                    EffectDescriptors.Of(target).Any(d => d.IsBattle && !(target.SpentAbilityIds?.Contains(d.Id) ?? false)));
                N("target.gold", (target.GoldProduced ?? 0) / 3.0);
            }
            var actor = x.Card(c.PerformerId);
            if (actor is not null)
            {
                B("performer.bowed", actor.Bowed);
                B("performer.target", actor == target);
                N("performer.force", Power(actor) / 4.0);
                N("performer.chi", actor.Chi / 4.0);
                N("performer.honor", (actor.Definition?.PersonalHonor ?? 0) / 3.0);
            }
            if (effect is not null)
            {
                var intent = AbilityIntent.Of(c.AbilityId);
                B("intent." + intent.Rank);
                B("side." + effect.Side);
                B("aim." + effect.Target);
                B("negate", intent.Negates);
                B("gain.favor", intent.TakesFavor);
                B("lose.favor", intent.DiscardsFavor);
                B("deal.honor", intent.HonorLoss && !intent.SelfHonorLoss);
                B("creates", intent.CreatesPersonality);
                B("recurring", effect.Repeatable);
                B("pays.honor", effect.HonorCost > 0 || intent.SelfHonorLoss);
                B("cost.action", effect.BowsSource && Body(source));
                B("cost.production", effect.BowsSource && source?.GoldProduced is > 0);
                foreach (var secondary in effect.Secondary) B("also." + secondary);
                B("attack.type", intent.IsAttack);
                B("draw.full", intent.Draws && hand >= x.MaxHand);
                B("gain.favor.race", intent.TakesFavor && me.Honor >= them.Honor);
                B("draw.early", intent.Draws && me.TurnsTaken < 3);
                B("spare", intent.TakesFavor && v.FavorPlayerId == me.Id);
                B("target.wasted", effect.Neutralises && target?.Bowed == true);
                B("printed.free", c.Type == "useAbility" && !fromHand && !effect.BowsSource && price == 0);
                B("depletes", effect.BowsSource && source?.GoldProduced is int lost && ready >= cheapest && ready - price - lost < cheapest);
                B("ahead.on.honor", intent.HonorGain && me.Honor > them.Honor);
                N("force.at.stake", effect.Neutralises && target is not null && !target.Bowed ? Power(target) / 6.0 : 0);
            }
            if (IsEquip(a, c) && Attachment(x, a, c) is { } item)
            {
                var host = a.Type == "equip" ? target : actor;
                N("equip.value", (AttachmentValue(item) ?? 0) / 80.0);
                N("equip.force", EquipForce(item) / 4.0);
                N("equip.swing", (Power(host) + EquipForce(item) - weakest) / 4.0);
                B("equip.shugenja", Keyword(host, "Shugenja"));
                B("equip.cav", Keyword(host, "Cavalry"));
                B("equip.ready", host is { Bowed: false });
                B("equip.defender", !active);
                B("equip.last", ready - price < cheapest && cheapest <= ready);
                B("equip.attack", force <= weakest + guard && force + EquipForce(item) > weakest + guard);
                B("equip.plan", x.Plan?.Intent == PlanIntent.Attack);
                B("equip.battle", odds is not null);
                B("equip.tipping", odds is not null && odds.Margin < 0 && odds.Margin + EquipForce(item) >= 0);
            }
            if (pass)
            {
                N("pass.plays", Math.Log2(1 + siblings.Count) / 3.0);
                N("pass.payable", Math.Log2(1 + affordable) / 3.0);
                N("pass.equips", Math.Log2(1 + items) / 3.0);
                B("pass.can.buy", ready >= cheapest);
                B("pass.has.slate", x.Plan?.Slate.Length > 0);
                B("pass.plan." + x.Plan?.Intent);
                B("pass.sole", mine == 1);
                B("pass.split", v.UnresolvedBattlefields.Length > 1);
                B("pass.strong", force > guard);
                B("pass.final", enemy == 1);
                B("pass.must.hold", own == 1);
                B("pass.honor", me.Honor > them.Honor);
                B("pass.active", active);
                B("pass.ready", active && me.Home.Any(q => Body(q) && !q.Bowed));
                N("pass.development", holdings / 5.0);
                N("pass.strongest", strongest / 5.0);
                B("pass.empty.army", me.Army.Length == 0);
                B("pass.later", later);
                B("pass.all.later", later && c.Type == "passAllBattles");
                B("pass.empty.battle", odds is { Own: 0, Enemy: 0 });
                B("pass.all.empty", odds is { Own: 0, Enemy: 0 } && c.Type == "passAllBattles");
                B("pass.unopposed", odds is { IsAttacker: true, Enemy: 0 });
                B("pass.losing", odds is { Winning: false });
                B("pass.bad", odds is { Satisfied: false, Winning: true });
                B("pass.safe", odds is { Satisfied: true, Margin: > 3 });
                B("pass.opp.ends", odds is { Satisfied: true } && v.BattleStep?.ConsecutivePasses > 0);
            }
            if (c.Type == "purchase")
            {
                var body = Body(source);
                B("ready.body", body && mine == 0);
                B("reserve.body", body && force < guard);
                B("switch.body", body && holdings >= 3);
                B("can.counter", body && force + Power(source) > weakest + guard);
                B("late.holding", !body && holdings >= 6);
                B("early.holding", !body && holdings < 3);
                B("buy.honor", !c.ClanDiscount && me.Honor >= 30 && a.Quote?.ProclaimEligible == true);
                B("decline.honor", c.ClanDiscount && me.ProclaimUsedThisTurn);
                B("sole.slate", body && x.Plan?.Slate.Length == 1);
                B("other.slate", body && x.Plan?.Slate.Length > 1);
                N("producers", c.SourceIds?.Length ?? 0);
                N("waste", (a.Quote?.Payments.FirstOrDefault()?.Excess ?? 0) / 3.0);
                N("position", source?.ProvinceIndex / 3.0 ?? 0);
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
                var units = assignment.Keys.Select(x.Card).OfType<CardView>().ToArray();
                N("front.strong", units.Select(Power).DefaultIfEmpty().Max() / 6.0);
                N("front.battle", units.Count(q => EffectDescriptors.Of(q).Any(d => d.IsBattle)) / 3.0);
                N("front.tactic", units.Count(q => Keyword(q, "Tactician")) / 2.0);
                N("front.cavalry", units.Count(q => Keyword(q, "Cavalry")) / 2.0);
                N("fronts.touched", assignment.Values.Distinct().Count(k => EnemyForceAt(x, k) > 0));
                B("only.one", mine == 1);
                B("all.ready", assignment.Count == me.Home.Count(q => Body(q) && !q.Bowed));
                B("enough.split", fronts > 1 && enough > 1);
                B("safe.single", fronts == 1 && enough == 1 && clear == 1);
                B("opposed", assignment.Values.Any(k => EnemyForceAt(x, k) > 0));
                B("last.stand", own == 1);
                B("leaves.guard", force - committed >= guard);
                B("no.guard", guard == 0);
                B("no.reserve", force - committed <= 0);
                B("all.late", v.TurnNumber > 10 && assignment.Count == mine);
                B("unspent", hand > them.HandCount);
                B("cavalry", v.Phase is Phase.CavalryDeclaration or Phase.CavalryDefense);
                B("holds", enough == fronts);
                B("safe", clear == fronts);
                N("position", assignment.Values.Min() / 3.0);
            }
        }
    }
}
