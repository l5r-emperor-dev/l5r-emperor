using L5R.Core;

// Issue #1384: Comprehensive Rules, Honor: "Before a player gains one or more points of Honor from an action or trait that targeted, came from, or was performed by one or more of his or her
// dishonorable Personalities, if rehonoring the Personalities is not one of that action or trait's effects, the dishonorable Personalities' rehonoring is substituted for the Honor gain."
// Doji Yoshitada won The Aerie's duel while dishonorable and the Crane player gained 1 Honor; he should have been rehonored instead. Each case pairs the dishonorable performer (rehonored,
// no Honor) with the honorable one (Honor gained), so the rule is proved, not assumed.
internal static class ActionRehonorTests
{
    public static void Run(TestRunner runner) => runner.Run("action-rehonor", [
        ("The Aerie (the reported game): a dishonorable performing Samurai who wins the duel is rehonored and his controller gains no Honor; an honorable one gains 1 Honor", Aerie),
        ("The Aerie, the other way: the opponent's dishonorable target wins, and is rehonored instead of his controller gaining the Honor (issue #1386: 'targeted')", AerieTargetWins),
        ("Performer and target in common (The Compassion of the Unicorn): the dishonorable performer, the dishonorable target, or both are rehonored and the 1 Honor is not gained; neither dishonorable, it is gained (issue #1386)", PerformerAndTargetInCommon),
        ("Pure Intent: a dishonorable performer is rehonored and the 2 Honor is not gained, his Force bonus still given; an honorable one gains 2 Honor", PureIntent),
        ("Sheathing the Sword: a dishonorable performing Courtier is rehonored instead of the 1 Honor; an enemy's dishonorable target does not stop the honorable performer's gain", SheathingTheSword),
        ("Kitsu Akai: the performing Ancestor bowed as the cost was dishonorable when he performed, so he is rehonored instead of the 1 Honor", KitsuAkai),
        ("A Gentle Word: rehonoring its target is its own effect, so the target does not replace the 2 Honor; a dishonorable performing Magistrate still does", GentleWord),
    ]);

    private static void Check(bool ok, string message) => Batch336Support.Check(ok, message);
    private static void Eq<T>(T actual, T expected, string message) => Batch336Support.Eq(actual, expected, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null, string? parent = null) => Batch336Support.Add(s, def, owner, zone, bowed, province, parent);
    private static CardInstance Kw(CardInstance card, params string[] keywords) { foreach (var k in keywords) card.GrantedKeywords.Add(new(k, "test-fixture", GrantDuration.Permanent)); return card; }
    private static string Def(string ability) => CardCatalog.PlayableFromDecks.Where(c => (c.Abilities ?? []).Contains(ability)).Select(c => c.Id).OrderBy(i => i, StringComparer.Ordinal).First();
    private static int Honor(MatchEngine e, int player) => e.State.Players[player].Honor;
    private static void Accept(MatchEngine e, GameCommand command) { var r = e.Execute(command); Check(r.Accepted, $"{command.AbilityId ?? command.Type} refused: {r.Error}"); }
    private static void Settle(MatchEngine e)
    {
        for (var i = 0; i < 12 && e.State.PendingChoice is not null; i++)
            Accept(e, e.QueryActions(e.State.PriorityPlayerId).First(a => a.Enabled && a.Type is "declineReaction" or "pass" && a.Command is not null).Command!);
    }

    // ---- The Aerie -----------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static MatchEngine AerieRig(bool mineWins, bool samuraiDishonorable, bool rivalDishonorable, out CardInstance aerie, out CardInstance samurai, out CardInstance rival)
    {
        var s = Batch336Support.Table(Phase.Battle, 0);
        aerie = s.Cards.Values.First(c => c.OwnerId == 0 && c.Zone == Zone.Stronghold);
        aerie.DefinitionId = Def("aerie-duel");
        samurai = Add(s, "training-honor-strike-samurai", 0, Zone.Battlefield, province: 0);
        rival = Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        samurai.Dishonorable = samuraiDishonorable; rival.Dishonorable = rivalDishonorable;
        (mineWins ? samurai : rival).Modifiers.Add(new("test", "test", "Chi", 8));
        return MatchEngine.FromTestState(s);
    }

    private static void FinishDuel(MatchEngine e)
    {
        for (var guard = 0; e.State.PendingDuel is { } pending && guard < 8; guard++)
            Accept(e, pending.Stage == "DuelistRefocus" ? new GameCommand("duelistRefocus", e.State.PriorityPlayerId, e.Version) : new GameCommand("strike", pending.TurnPlayerId, e.Version));
        Settle(e);
    }

    private static void Aerie()
    {
        var e = AerieRig(mineWins: true, samuraiDishonorable: true, rivalDishonorable: false, out var aerie, out var samurai, out var rival);
        var mine = Honor(e, 0);
        Accept(e, Batch336Support.Offer(e, 0, "aerie-duel", aerie.Id, rival.Id, samurai.Id));
        FinishDuel(e);
        Check(!e.State.Cards[samurai.Id].Dishonorable, "the dishonorable Samurai who won is rehonored");
        Eq(Honor(e, 0), mine, "and his controller gains no Honor (the rehonoring replaced it)");
        Check(e.State.Cards[rival.Id].Dishonorable && e.State.Cards[rival.Id].Bowed, "the loser is still bowed and dishonored");
        Check(e.State.Events.Any(x => x.Type == "honorGainRehonored" && x.CardId == samurai.Id), "the replacement is in the log");

        var honorable = AerieRig(mineWins: true, samuraiDishonorable: false, rivalDishonorable: false, out var aerie2, out var samurai2, out var rival2);
        var mine2 = Honor(honorable, 0);
        Accept(honorable, Batch336Support.Offer(honorable, 0, "aerie-duel", aerie2.Id, rival2.Id, samurai2.Id));
        FinishDuel(honorable);
        Eq(Honor(honorable, 0), mine2 + 1, "an honorable winner's controller gains the 1 Honor");
    }

    private static void AerieTargetWins()
    {
        var e = AerieRig(mineWins: false, samuraiDishonorable: false, rivalDishonorable: true, out var aerie, out var samurai, out var rival);
        var theirs = Honor(e, 1);
        Accept(e, Batch336Support.Offer(e, 0, "aerie-duel", aerie.Id, rival.Id, samurai.Id));
        FinishDuel(e);
        Check(!e.State.Cards[rival.Id].Dishonorable, "the targeted dishonorable Personality who won is rehonored");
        Eq(Honor(e, 1), theirs, "and his controller gains no Honor");
        Check(e.State.Cards[samurai.Id].Dishonorable, "the losing Samurai is dishonored by the duel");
    }

    // ---- Pure Intent ---------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void PureIntent()
    {
        (MatchEngine E, CardInstance Card, CardInstance Performer) Rig(bool dishonorable)
        {
            var s = Batch336Support.Table(Phase.Battle, 0);
            var card = Add(s, Def("pure-intent"), 0, Zone.Hand);
            var performer = Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0);
            performer.Dishonorable = dishonorable;
            Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
            return (MatchEngine.FromTestState(s), card, performer);
        }
        var (e, card, performer) = Rig(true);
        var honor = Honor(e, 0);
        Accept(e, Batch336Support.Enabled(e, 0, "pure-intent", card.Id, performer.Id).Command!);
        Settle(e);
        Check(!e.State.Cards[performer.Id].Dishonorable, "the dishonorable performer is rehonored");
        Eq(Honor(e, 0), honor, "the 2 Honor is not gained");
        Check(e.State.Cards[performer.Id].Modifiers.Any(m => m.Stat == "Force"), "his Force bonus is still given (only the gain is replaced)");

        var (h, hCard, hPerformer) = Rig(false);
        var hHonor = Honor(h, 0);
        Accept(h, Batch336Support.Enabled(h, 0, "pure-intent", hCard.Id, hPerformer.Id).Command!);
        Settle(h);
        Eq(Honor(h, 0), hHonor + 2, "an honorable performer's player gains 2 Honor");
    }

    // ---- Sheathing the Sword ------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void SheathingTheSword()
    {
        (MatchEngine E, CardInstance Card, CardInstance Courtier, CardInstance Enemy) Rig(bool courtierDishonorable, bool enemyDishonorable)
        {
            var s = Batch336Support.Table(Phase.Battle, 0);
            var card = Add(s, Def("sheathing-sword-move"), 0, Zone.Hand);
            var courtier = Kw(Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0), "Courtier");
            courtier.Dishonorable = courtierDishonorable;
            var enemy = Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
            enemy.Dishonorable = enemyDishonorable;
            return (MatchEngine.FromTestState(s), card, courtier, enemy);
        }
        var (e, card, courtier, enemy) = Rig(courtierDishonorable: true, enemyDishonorable: false);
        var honor = Honor(e, 0);
        Accept(e, Batch336Support.Offer(e, 0, "sheathing-sword-move", card.Id, enemy.Id, courtier.Id));
        Settle(e);
        Eq(e.State.Cards[enemy.Id].Zone, Zone.Home, "the enemy is moved home");
        Check(!e.State.Cards[courtier.Id].Dishonorable, "the dishonorable performing Courtier is rehonored");
        Eq(Honor(e, 0), honor, "the 1 Honor is not gained");

        var (o, oCard, oCourtier, oEnemy) = Rig(courtierDishonorable: false, enemyDishonorable: true);
        var oHonor = Honor(o, 0);
        Accept(o, Batch336Support.Offer(o, 0, "sheathing-sword-move", oCard.Id, oEnemy.Id, oCourtier.Id));
        Settle(o);
        Eq(Honor(o, 0), oHonor + 1, "the enemy's dishonorable target is not the gaining player's: the 1 Honor is gained");
        Check(o.State.Cards[oEnemy.Id].Dishonorable, "and the enemy is not rehonored");
    }

    // ---- Kitsu Akai ---------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void KitsuAkai()
    {
        var s = Batch336Support.Table(Phase.Battle, 0);
        var akai = Add(s, Def("kitsu-akai-battle"), 0, Zone.Battlefield, province: 0);
        var ancestor = Kw(Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0), "Ancestor");
        ancestor.Dishonorable = true;
        var enemy = Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        var e = MatchEngine.FromTestState(s);
        var honor = Honor(e, 0);
        Accept(e, Batch336Support.Offer(e, 0, "kitsu-akai-battle", akai.Id, enemy.Id, ancestor.Id));
        Settle(e);
        Check(e.State.Cards[ancestor.Id].Bowed, "the performing Ancestor bowed as the cost");
        Check(e.State.Cards[enemy.Id].Zone != Zone.Battlefield, "the target is destroyed");
        Check(!e.State.Cards[ancestor.Id].Dishonorable, "the dishonorable performer is rehonored");
        Eq(Honor(e, 0), honor, "the 1 Honor is not gained");
    }

    // ---- A Gentle Word ------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void GentleWord()
    {
        (MatchEngine E, CardInstance Card, CardInstance Magistrate, CardInstance Target) Rig(bool magistrateDishonorable)
        {
            var s = Batch336Support.Table(Phase.Action, 0);
            var card = Add(s, Def("gentle-word-rehonor"), 0, Zone.Hand);
            var magistrate = Kw(Add(s, "training-crane-samurai", 0, Zone.Home), "Magistrate");
            magistrate.Dishonorable = magistrateDishonorable;
            var target = Add(s, "training-crane-veteran", 0, Zone.Home);
            target.Dishonorable = true;
            return (MatchEngine.FromTestState(s), card, magistrate, target);
        }
        var (e, card, magistrate, target) = Rig(false);
        var honor = Honor(e, 0);
        Accept(e, Batch336Support.Offer(e, 0, "gentle-word-rehonor", card.Id, target.Id, magistrate.Id));
        Settle(e);
        Check(!e.State.Cards[target.Id].Dishonorable, "the target is rehonored by the action's own effect");
        Eq(Honor(e, 0), honor + 2, "rehonoring the target is one of its effects, so the 2 Honor is gained");

        var (d, dCard, dMagistrate, dTarget) = Rig(true);
        var dHonor = Honor(d, 0);
        Accept(d, Batch336Support.Offer(d, 0, "gentle-word-rehonor", dCard.Id, dTarget.Id, dMagistrate.Id));
        Settle(d);
        Check(!d.State.Cards[dTarget.Id].Dishonorable && !d.State.Cards[dMagistrate.Id].Dishonorable, "the target is rehonored by the effect, the dishonorable Magistrate instead of the gain");
        Eq(Honor(d, 0), dHonor, "the 2 Honor is not gained");
    }

    // ---- performer and target in common --------------------------------------------------------------------------------------------------------------------------------------------------

    // A plain Unicorn Clan Personality from the catalogue (the performer must be aligned with the Unicorn Clan).
    private static readonly string UnicornPersonality = CardCatalog.PlayableFromDecks.Where(c => c.Type == CardType.Personality && c.Clan == "Unicorn" && (c.Abilities ?? []).Length == 0 && !(c.Keywords ?? []).Contains("Unique"))
        .Select(c => c.Id).OrderBy(i => i, StringComparer.Ordinal).First();

    private static void PerformerAndTargetInCommon()
    {
        const string ability = "compassion-unicorn-straighten"; // "Choose your performing unbowed Unicorn Clan Personality and target another unit: Straighten it. Gain 1 Honor, or 2 ..."
        foreach (var (performerDis, targetDis) in new[] { (true, false), (false, true), (true, true), (false, false) })
        {
            var s = Batch336Support.Table(Phase.Battle, 0);
            var card = Add(s, Def(ability), 0, Zone.Hand);
            var performer = Add(s, UnicornPersonality, 0, Zone.Battlefield, province: 0);
            var target = Add(s, "training-crane-veteran", 0, Zone.Battlefield, bowed: true, province: 0);
            performer.Dishonorable = performerDis; target.Dishonorable = targetDis;
            Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
            var e = MatchEngine.FromTestState(s);
            var honor = Honor(e, 0);
            var label = $"performer {(performerDis ? "dishonorable" : "honorable")}, target {(targetDis ? "dishonorable" : "honorable")}";
            Accept(e, Batch336Support.Offer(e, 0, ability, card.Id, target.Id, performer.Id));
            Settle(e);
            Check(!e.State.Cards[target.Id].Bowed, $"{label}: the target is straightened");
            Check(!e.State.Cards[performer.Id].Dishonorable && !e.State.Cards[target.Id].Dishonorable, $"{label}: whichever was dishonorable is rehonored");
            Eq(Honor(e, 0), honor + (performerDis || targetDis ? 0 : 1), $"{label}: Honor");
        }
    }
}
