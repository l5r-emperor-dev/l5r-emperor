using L5R.Core;
using static RegressionAssertions;
using static Batch336Support;

// Issue #1664 (Mendon): cards reprinted in Ivory Edition keep their Emperor-era printed costs and Follower Honor Requirements (ruling R-118). Oracle's numbers are the Ivory reprint's;
// the scans are Kitsu Miro (EoW 37) 7 Gold, Yasuki Tono (EE 71) 4, Togashi Korimi (EE 98) 7, Bounty Hunter (TDoW) Honor Requirement 1, Oriole Imperial Vanguard (TA 81) 2.
// A game recorded before rules revision 19 keeps the old numbers (PrintingCorrections.cs).
internal static class PrintingCorrectionsTests
{
    private const string KitsuMiro = "oracle-l5r-4386", YasukiTono = "oracle-l5r-9467", TogashiKorimi = "oracle-l5r-8545", BountyHunter = "oracle-l5r-1119", Oriole = "oracle-l5r-10337",
        NinubeShiho = "oracle-l5r-5591" /* Personal Honor 0 */;

    public static void Run(TestRunner runner) => runner.Run("printing-corrections", [
        ("The card data carries the Emperor-era scans' numbers", PrintedNumbers),
        ("Recruiting costs the corrected Gold; a game recorded before revision 19 pays the old cost", RecruitCost),
        ("A Follower's corrected Honor Requirement bars a Personality with less Personal Honor; before revision 19 it did not", FollowerHonorRequirement),
    ]);

    private static CardInstance Add(MatchState s, string def, int owner, Zone zone) => Batch336Support.Add(s, def, owner, zone);

    private static void PrintedNumbers()
    {
        Eq(CardCatalog.Get(KitsuMiro).GoldCost, 7, "Kitsu Miro");
        Eq(CardCatalog.Get(YasukiTono).GoldCost, 4, "Yasuki Tono");
        Eq(CardCatalog.Get(TogashiKorimi).GoldCost, 7, "Togashi Korimi");
        Eq(CardCatalog.Get(BountyHunter).HonorRequirement, (int?)1, "Bounty Hunter's Honor Requirement");
        Eq(CardCatalog.Get(BountyHunter).GoldCost, 4, "Bounty Hunter's cost (unchanged)");
        Eq(CardCatalog.Get(Oriole).HonorRequirement, (int?)2, "Oriole Imperial Vanguard's Honor Requirement");
        Eq(CardCatalog.Get(Oriole).GoldCost, 7, "Oriole Imperial Vanguard's cost (unchanged)");
    }

    private static void RecruitCost()
    {
        int Cost(string card, int revision)
        {
            var s = MatchEngine.CreateEconomyScenario().State; s.RulesRevision = revision;
            var id = s.Players[0].Provinces[0].CardId!; s.Cards[id].DefinitionId = card; s.Cards[id].FaceUp = true;
            return MatchEngine.FromTestState(s).QuotePurchase(0, id).Cost;
        }
        foreach (var (card, now, before) in new[] { (KitsuMiro, 7, 5), (YasukiTono, 4, 2), (TogashiKorimi, 7, 5) })
        {
            Eq(Cost(card, MatchEngine.CurrentRulesRevision), now, $"{CardCatalog.Get(card).Name} now");
            Eq(Cost(card, 18), before, $"{CardCatalog.Get(card).Name} in a revision 18 game");
        }
    }

    private static void FollowerHonorRequirement()
    {
        // Bounty Hunter (Honor Requirement 1) onto Ninube Shiho (Personal Honor 0); Oriole Imperial Vanguard (2) onto Yasuki Tono (1).
        foreach (var (follower, wielderDef, cost) in new[] { (BountyHunter, NinubeShiho, 4), (Oriole, YasukiTono, 7) })
        {
            foreach (var revision in new[] { MatchEngine.CurrentRulesRevision, 18 })
            {
                var s = Table(Phase.Action, actor: 0); s.RulesRevision = revision;
                var wielder = Add(s, wielderDef, 0, Zone.Home);
                var card = Add(s, follower, 0, Zone.Hand);
                for (var i = 0; i < 8; i++) Add(s, "training-marketplace", 0, Zone.Home);
                var e = MatchEngine.FromTestState(s);
                var equip = new GameCommand("equip", 0, e.Version, CardId: card.Id, SourceIds: e.PaymentOptions(0, cost).First().SourceIds, TargetId: wielder.Id);
                var name = $"{CardCatalog.Get(follower).Name} onto {CardCatalog.Get(wielderDef).Name}";
                if (revision == MatchEngine.CurrentRulesRevision) Rejection(e, equip);
                else { Accept(e, equip); Eq(e.State.Cards[card.Id].AttachedTo, wielder.Id, $"{name}: a revision 18 game attaches him"); }
            }
        }
    }
}
