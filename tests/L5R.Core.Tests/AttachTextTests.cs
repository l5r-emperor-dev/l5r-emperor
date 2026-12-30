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
}
