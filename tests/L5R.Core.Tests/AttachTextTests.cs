using System.Text.RegularExpressions;
using L5R.Core;
using static Batch336Support;

// Issue #1765 (Mendon): "Attaches to [X] ignoring costs" / "paying N less Gold" is a price for that Personality, not a restriction; only "Will only attach to" and "Will not attach to" restrict.
internal static class AttachTextTests
{
    private const string Crane = "training-crane-samurai";
    private static void Check(bool ok, string message) => Batch336Support.Check(ok, message);
    private static void Eq<T>(T actual, T expected, string message) => Batch336Support.Eq(actual, expected, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, string? parent = null) => Batch336Support.Add(s, def, owner, zone, false, null, parent);
    private static CardInstance Kw(CardInstance card, params string[] keywords) { foreach (var k in keywords) card.GrantedKeywords.Add(new(k, "test-fixture", GrantDuration.Permanent)); return card; }
    private static bool IsAttachment(CardDefinition d) => !d.ScenarioOnly && !d.CreatedOnly && d.Type is (CardType.Item or CardType.Follower or CardType.Spell);

    public static void Run(TestRunner runner) => runner.Run("attach-text", [
        ("The eight Champion Items: any Personality may have one for its printed cost, and the named Champion alone has it free", ChampionItems),
        ("The Weapon and Armor limits still apply to them: one each, and two Weapons for a Kensai, Champion or not", WeaponAndArmorLimits),
        ("Every Item, Follower and Spell restricts its wielder exactly when its text says 'Will only attach' or 'Will not attach'", EveryRestrictionIsPrinted),
        ("A discount printed on an attachment is given by every way of attaching it: Equip, Equip (Battle), Low Market, On the Hunt and Soshi Neiru; a revision 24 game keeps its prices", DiscountsEverywhere),
        ("Extend the Soul's Boundaries: 1 less Gold for each Ring its player controls, never below 0, by either Equip", RingDiscount),
        ("Cultist Infiltrator is offered on an opponent's Personality too, at home or at the battle, and no other attachment is", InfiltratorOffer),
    ]);

    private static ActionOption? EquipOption(MatchEngine e, CardInstance card) => e.QueryActions(0).SingleOrDefault(a => a.Type == "equip" && a.CardId == card.Id);
    private static GameCommand Equip(MatchEngine e, CardInstance card, CardInstance host, int gold) =>
        new("equip", 0, e.Version, CardId: card.Id, SourceIds: gold == 0 ? [] : e.PaymentOptions(0, gold).First().SourceIds, TargetId: host.Id);

    private static void ChampionItems()
    {
        Eq(PromoEmperorItemsAbilities.FreeAttachKeyword.Count, 8, "eight Champion Items");
        foreach (var (id, champion) in PromoEmperorItemsAbilities.FreeAttachKeyword)
        {
            var def = CardCatalog.Get(id);
            Check(Regex.IsMatch(def.Text, $"^Attaches to an? {champion} ignoring costs"), $"{def.Name}: the keyword is the printed one");
            var s = Table(Phase.Action, 0);
            var plain = Add(s, Crane, 0, Zone.Home); var named = Kw(Add(s, Crane, 0, Zone.Home), champion);
            var other = Kw(Add(s, Crane, 0, Zone.Home), champion == "Ruby Champion" ? "Jade Champion" : "Ruby Champion"); var card = Add(s, id, 0, Zone.Hand);
            var offer = EquipOption(MatchEngine.FromTestState(s), card);
            Check(offer is { Enabled: true } && new[] { plain, named, other }.All(h => offer.TargetIds!.Contains(h.Id)), $"{def.Name}: offered on all three");
            Eq(offer!.TargetGold![named.Id].Cost, 0, $"{def.Name}: free on a {champion}");
            Eq(offer.TargetGold[plain.Id].Cost, def.GoldCost, $"{def.Name}: printed cost on anyone else");
            Eq(offer.TargetGold[other.Id].Cost, def.GoldCost, $"{def.Name}: printed cost on another kind of Champion");
            foreach (var (host, cost) in new[] { (plain, def.GoldCost), (other, def.GoldCost), (named, 0) })
            {
                var e = MatchEngine.FromTestState(s);
                if (cost > 0) Check(!e.Execute(Equip(e, card, host, 0)).Accepted, $"{def.Name}: not free on him");
                var result = e.Execute(Equip(e, card, host, cost));
                Check(result.Accepted, $"{def.Name}: {result.Error}");
                Eq(e.State.Cards[card.Id].AttachedTo, host.Id, $"{def.Name}: attached");
            }
            // With no Gold at all only the Champion can have it.
            foreach (var c in s.Cards.Values.Where(c => c.OwnerId == 0 && CardCatalog.Get(c.DefinitionId).Type is (CardType.Holding or CardType.Stronghold))) c.Bowed = true;
            var poor = EquipOption(MatchEngine.FromTestState(s), card);
            Check(poor is { Enabled: true } && poor.TargetIds!.SequenceEqual([named.Id]), $"{def.Name}: with no Gold only the {champion} is offered");
        }
    }

    private static void WeaponAndArmorLimits()
    {
        foreach (var (id, champion) in PromoEmperorItemsAbilities.FreeAttachKeyword)
        {
            var def = CardCatalog.Get(id); var weapon = def.Keywords!.Contains("Weapon"); var armor = def.Keywords!.Contains("Armor");
            if (!weapon && !armor) continue;
            // "Simple Spears" and "Patchwork Armor": a plain Weapon and a plain Armor.
            var same = weapon ? PromoEmperorItemsAbilities.SimpleSpears : PromoEmperorItemsAbilities.PatchworkArmor;
            foreach (var (keywords, already, allowed) in new (string[], int, bool)[] { ([], 0, true), ([], 1, false), (["Kensai"], 1, weapon), (["Kensai"], 2, false) })
                foreach (var isChampion in new[] { false, true })
                {
                    var s = Table(Phase.Action, 0);
                    var host = Kw(Add(s, Crane, 0, Zone.Home), isChampion ? [.. keywords, champion] : keywords);
                    for (var i = 0; i < already; i++) Add(s, same, 0, Zone.Attached, parent: host.Id);
                    var card = Add(s, id, 0, Zone.Hand); var e = MatchEngine.FromTestState(s);
                    var label = $"{def.Name}: {string.Join(",", keywords)} with {already} already, champion {isChampion}";
                    Eq(EquipOption(e, card)?.Enabled == true && EquipOption(e, card)!.TargetIds!.Contains(host.Id), allowed, label + ", offered");
                    Eq(e.Execute(Equip(e, card, host, isChampion ? 0 : def.GoldCost)).Accepted, allowed, label + ", accepted");
                }
        }
    }

    private static void EveryRestrictionIsPrinted()
    {
        var seen = new Dictionary<CardType, int>();
        foreach (var def in CardCatalog.Cards.Values.Where(IsAttachment))
        {
            seen[def.Type] = seen.GetValueOrDefault(def.Type) + 1;
            var only = Regex.Match(def.Text, @"Will only attach to (an? )?(?<who>[^.\n]*)", RegexOptions.IgnoreCase); var not = Regex.Match(def.Text, @"Will not attach to (an? )?(?<who>[^.\n]*)", RegexOptions.IgnoreCase);
            var required = def.AttachRequiresKeyword?.Split('|') ?? (def.AttachRequiresName is { } name ? [name] : []);
            if (def.Type == CardType.Spell) required = required.Where(k => k != "Shugenja").ToArray(); // every Spell needs a Shugenja (core rules)
            Eq(required.Length > 0, only.Success, $"{def.Name}: a required wielder exactly when 'Will only attach' is printed");
            Check(required.All(k => only.Groups["who"].Value.Contains(k)), $"{def.Name}: requires {string.Join("|", required)} but prints '{only.Groups["who"].Value}'");
            Eq(def.AttachExcludesKeyword is not null, not.Success, $"{def.Name}: an excluded wielder exactly when 'Will not attach' is printed");
            // Whatever else the engine asks: a Personality of no use to a restriction may have every card that prints none, and none that prints 'only'.
            var s = Table(Phase.Action, 0);
            var host = Add(s, "training-lion-samurai", 0, Zone.Home); host.Modifiers.Add(new("test", "test", "PersonalHonor", 20));
            if (def.Type == CardType.Spell) Kw(host, "Shugenja");
            var card = Add(s, def.Id, 0, Zone.Hand); var e = MatchEngine.FromTestState(s);
            var expected = !only.Success || required.Any(k => k == "Human" || e.HasKeyword(host.Id, k));
            Eq(e.AttachmentLegalTargetForTest(card.Id, host.Id), expected, $"{def.Name}: legal on a plain Personality");
            Eq(EquipOption(e, card)?.TargetIds?.Contains(host.Id) == true, expected, $"{def.Name}: offered on a plain Personality");
        }
        Check(seen[CardType.Item] > 100 && seen[CardType.Follower] > 100 && seen[CardType.Spell] > 100, "the whole catalogue was read: " + string.Join(", ", seen));
    }

    private const string Tempest = "oracle-l5r-7866", Storms = "oracle-l5r-10541", Boundaries = "oracle-l5r-10126", Infiltrator = "oracle-l5r-1595", Neiru = "oracle-l5r-7360", Purify = "oracle-l5r-9887", Bokken = PromoEmperorItemsAbilities.Bokken;

    private static int Quote(MatchEngine e, string ability, CardInstance source, CardInstance performer, CardInstance attachment) =>
        e.QuoteAbilityGold(new("useAbility", 0, e.Version, CardId: source.Id, TargetId: attachment.Id, AbilityId: ability, PerformerId: ability == "neiru-equip" ? null : performer.Id))!.Cost;

    private static int EquipCost(MatchEngine e, CardInstance card, CardInstance host) => EquipOption(e, card)!.TargetGold is { } by && by.TryGetValue(host.Id, out var quote) ? quote.Cost : EquipOption(e, card)!.Gold!.Cost;

    private static void DiscountsEverywhere()
    {
        // The attachment, what earns its discount, and the Gold it saves.
        foreach (var (id, keyword, less) in new[] { (Tempest, "Fire", 1), (Tempest, "Void", 1), (Storms, "Thunder", 1), (Purify, "Air", 2), (Bokken, "Ruby Champion", 4) })
            foreach (var earned in new[] { true, false })
                foreach (var revision in new[] { MatchEngine.CurrentRulesRevision, 24 })
                {
                    var printed = CardCatalog.Get(id).GoldCost; var price = earned ? printed - less : printed; var label = $"{CardCatalog.Get(id).Name}, {keyword} {earned}, revision {revision}";
                    var s = Table(Phase.Action, 0); s.RulesRevision = revision;
                    var host = Kw(Add(s, Crane, 0, Zone.Home), earned ? ["Shugenja", "Samurai", keyword] : ["Shugenja", "Samurai"]);
                    var card = Add(s, id, 0, Zone.Hand); var market = Add(s, CardCatalog.Cards.Values.First(c => c.Abilities?.Contains("low-market-equip") == true).Id, 0, Zone.Home);
                    var hunt = Add(s, CardCatalog.Cards.Values.First(c => c.Abilities?.Contains("on-the-hunt-equip") == true).Id, 0, Zone.Hand);
                    var e = MatchEngine.FromTestState(s);
                    Eq(EquipCost(e, card, host), price, label + ": Equip");
                    if (revision == 24) { if (id != Purify) Eq(Quote(e, "equip-battle", host, host, card), printed, label + ": Equip (Battle) as recorded"); continue; }
                    Eq(Quote(e, "equip-battle", host, host, card), price, label + ": Equip (Battle)");
                    Eq(Quote(e, "low-market-equip", market, host, card), price == 0 ? 0 : Math.Max(1, price - 2), label + ": Low Market, 2 less to a minimum of 1");
                    Eq(Quote(e, "on-the-hunt-equip", hunt, host, card), Math.Max(0, price - 4), label + ": On the Hunt, 4 less");
                }
        // Soshi Neiru is the wielder herself: Purify the Soul is an Air Spell, and costs 2 less if she is Air.
        foreach (var air in new[] { true, false })
        {
            var s = Table(Phase.Action, 0); var neiru = Add(s, Neiru, 0, Zone.Home); var card = Add(s, Purify, 0, Zone.Hand);
            if (air) Kw(neiru, "Air");
            var e = MatchEngine.FromTestState(s);
            Eq(Quote(e, "neiru-equip", neiru, neiru, card), e.HasKeyword(neiru.Id, "Air") ? 0 : 2, "Soshi Neiru, Air " + air);
        }
    }

    private static void RingDiscount()
    {
        var rings = CardCatalog.Cards.Values.Where(c => c.Type == CardType.Ring && !c.ScenarioOnly).Select(c => c.Id).Take(3).ToArray();
        foreach (var revision in new[] { MatchEngine.CurrentRulesRevision, 24 })
            for (var mine = 0; mine <= 3; mine++)
            {
                var s = Table(Phase.Action, 0); s.RulesRevision = revision;
                var host = Kw(Add(s, Crane, 0, Zone.Home), "Shugenja"); var card = Add(s, Boundaries, 0, Zone.Hand);
                for (var i = 0; i < mine; i++) Add(s, rings[i], 0, Zone.Home);
                Add(s, rings[0], 1, Zone.Home); Add(s, rings[2], 0, Zone.Hand); // an opponent's Ring and one in hand do not count
                var e = MatchEngine.FromTestState(s); var price = Math.Max(0, 2 - mine);
                Eq(EquipCost(e, card, host), revision == 24 ? 2 : price, $"{mine} Rings, revision {revision}: Equip");
                Eq(Quote(e, "equip-battle", host, host, card), price, $"{mine} Rings, revision {revision}: Equip (Battle)");
                if (revision == 24) continue;
                Check(e.Execute(Equip(e, card, host, price)).Accepted, $"{mine} Rings: paid {price}");
                Eq(e.State.Cards[card.Id].AttachedTo, host.Id, "attached");
            }
    }

    private static void InfiltratorOffer()
    {
        foreach (var revision in new[] { MatchEngine.CurrentRulesRevision, 24 })
        {
            var s = Table(Phase.Action, 0); s.RulesRevision = revision;
            var own = Add(s, Crane, 0, Zone.Home); var enemy = Add(s, "training-lion-samurai", 1, Zone.Home); var away = Add(s, "training-lion-samurai", 1, Zone.Dead);
            var card = Add(s, Infiltrator, 0, Zone.Hand); var other = Add(s, CardCatalog.Cards.Values.First(c => c.Name == "Legion of the Bat").Id, 0, Zone.Hand);
            var e = MatchEngine.FromTestState(s); var offer = EquipOption(e, card)!;
            Check(offer.Enabled && offer.TargetIds!.Contains(own.Id) && !offer.TargetIds.Contains(away.Id), "offered on his own Personality, not on a dead one");
            Eq(offer.TargetIds!.Contains(enemy.Id), revision != 24, $"revision {revision}: offered on the opponent's");
            Check(offer.Command!.TargetId is { } first && e.State.Cards[first].OwnerId == 0, "his own is still the first choice");
            Check(EquipOption(e, other)!.TargetIds!.All(id => e.State.Cards[id].OwnerId == 0), "no other attachment is offered on an opponent's Personality");
            if (revision == 24) continue;
            Check(e.Execute(offer.Command with { TargetId = enemy.Id }).Accepted, "the offer is accepted for the opponent's Personality");
            Check(e.State.Cards[card.Id].AttachedTo == enemy.Id && e.State.Cards[card.Id].OwnerId == 0, "attached to him, and still its player's card");
        }
        // At a battle (a grant to Equip there): an opponent's Personality at the current battlefield, not one at home.
        var b = Table(Phase.Battle, 1); b.PriorityPlayerId = 0;
        var mine = Add(b, Crane, 0, Zone.Battlefield); mine.ProvinceIndex = 0; var foe = Add(b, "training-lion-samurai", 1, Zone.Battlefield); foe.ProvinceIndex = 0; var home = Add(b, "training-lion-samurai", 1, Zone.Home);
        var spy = Add(b, Infiltrator, 0, Zone.Hand); var battle = MatchEngine.FromTestState(b); battle.GrantPlayerTiming(0, ActionClass.EquipAny, "BattleOrOpen", oncePerTurn: true);
        var there = EquipOption(battle, spy)!;
        Check(there.TargetIds!.ToHashSet().SetEquals([mine.Id, foe.Id]), "at the battle: both Personalities there, none at home");
        Check(battle.Execute(there.Command! with { TargetId = foe.Id }).Accepted && battle.State.Cards[spy.Id].AttachedTo == foe.Id, "attached to the enemy at the battle");
    }
}
