using L5R.Core;

// Issue #1436 (Mendon): Shinden Asahina resolved and its player gained 1 Honor, but Moksha Patam ("After an action resolves, if a player gained Honor from its effects: put a +1F token") got
// no token. The answer to Shinden's choice gained the Honor outside its action, so (1) the action's after-action traits never ran and (2) the Comprehensive Rules' rehonoring substitution
// ("Before a player gains Honor from an action ... performed by one or more of his or her dishonorable Personalities ... the rehonoring is substituted for the Honor gain") could not see its
// performer. The same token was missed after Proclaim (a Reaction), an Either/Or an action opened (Remember Your Ancestors), and an action whose bow-Reaction window opened first (Akodo
// Uehara). tools/ReplayCheck now fails any replay that ends an action with its Honor gain unread; these cases pin the rules.
internal static class HonorActionTraitTests
{
    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);
    private static void Eq<T>(T actual, T expected, string message = "Values differ") => Batch336Support.Eq(actual, expected, message);

    public static void Run(TestRunner runner) => runner.Run("honor-action-traits", [
        ("Shinden Asahina: the opponent lets its player gain 1 Honor -- Moksha Patam gets its token whether it is the opponent's (the answering player's) or the Shinden player's own", ShindenGainTokens),
        ("Shinden Asahina: a dishonorable performing Shugenja is rehonored instead of the Honor gain (no Honor, no token); the opponent's dishonorable target is not his to rehonor", ShindenRehonorsPerformer),
        ("Shinden Asahina: the opponent bows his Personality instead -- no Honor, no token, and the action is finished either way", ShindenBowNoToken),
        ("Proclaim (a Reaction, an action): its Honor gain gives Moksha Patam its token", ProclaimToken),
        ("Governor's Court (another player's decider choice): his declining gives the Court's controller 2 Honor and Moksha Patam its token; with a dishonorable performing Courtier he is rehonored instead (no Honor, no token)", GovernorsCourtDecider),
        ("Remember Your Ancestors (an Either/Or answered by the other player, then the acting player): 'you gain 3 Honor' gives Moksha Patam its token; with a dishonorable performing Courtier he is rehonored instead (no Honor, no token)", AncestorsEitherOr),
    ]);

    private const string Moksha = "oracle-l5r-10121", Shugenja = "oracle-l5r-521", Enemy = "oracle-l5r-3636";

    // The published table: player 0's Stronghold is Shinden Asahina; a Crane Shugenja performs and a Lion Personality is the target.
    private static (MatchState S, CardInstance Shugenja, CardInstance Target) Table()
    {
        var s = MatchEngine.CreatePublishedTestMatch(11).State;
        foreach (var c in s.Cards.Values.Where(c => c.Zone != Zone.Stronghold).ToArray()) s.Cards.Remove(c.Id);
        foreach (var p in s.Players) { p.Hand.Clear(); p.DynastyDeck.Clear(); p.FateDeck.Clear(); p.TurnsTaken = 2; p.Honor = p.Id == 0 ? 10 : 7; foreach (var province in p.Provinces) province.CardId = null; }
        s.Events.Clear(); s.ActivePlayerId = 0; s.PriorityPlayerId = 0; s.Phase = Phase.Action;
        return (s, Batch336Support.Add(s, Shugenja, 0, Zone.Home), Batch336Support.Add(s, Enemy, 1, Zone.Home));
    }

    private static CardInstance AttachMoksha(MatchState s, CardInstance host)
    {
        var item = Batch336Support.Add(s, Moksha, host.OwnerId, Zone.Attached, parent: host.Id);
        return item;
    }

    private static int Tokens(MatchEngine e, string hostId) => e.State.Cards[hostId].Tokens.Count(t => t.Type == "Moksha" && t.Stat == "Force" && t.Amount == 1);

    private static MatchEngine Shinden(MatchState s, CardInstance shugenja, CardInstance target, string answer)
    {
        var e = MatchEngine.FromTestState(s);
        Accept(e, new GameCommand("useAbility", 0, e.Version, s.Players[0].StrongholdId, TargetId: target.Id, AbilityId: "shinden-choice", PerformerId: shugenja.Id));
        Eq(e.State.PendingChoice?.Type, "shinden", "the opponent answers Shinden Asahina");
        Accept(e, new GameCommand("chooseShinden", 1, e.Version, Choice: answer));
        // Whatever after-action windows the finished action opens are passed.
        for (var i = 0; i < 6 && e.State.PendingChoice is { } open && open.Type != "shinden"; i++)
            if (e.QueryActions(e.State.PriorityPlayerId).FirstOrDefault(a => a.Enabled && a.Type == "declineReaction") is { } decline) Accept(e, decline.Command!); else break;
        return e;
    }

    private static void ShindenGainTokens()
    {
        // The opponent's Moksha Patam (Mendon's case: his Item, the other player's Shinden).
        var (s, shugenja, target) = Table();
        AttachMoksha(s, target);
        var e = Shinden(s, shugenja, target, "honor");
        Eq(e.State.Players[0].Honor, 11, "the Shinden player gained 1 Honor");
        Eq(Tokens(e, target.Id), 1, "the opponent's Moksha Patam got its token");
        Check(e.State.PendingChoice is null && !e.State.CurrentActionHonorGained, "the action is finished and its Honor gain was read");
        // The Shinden player's own Moksha Patam.
        (s, shugenja, target) = Table();
        AttachMoksha(s, shugenja);
        e = Shinden(s, shugenja, target, "honor");
        Eq(Tokens(e, shugenja.Id), 1, "the Shinden player's own Moksha Patam got its token");
    }

    private static void ShindenRehonorsPerformer()
    {
        var (s, shugenja, target) = Table();
        shugenja.Dishonorable = true; target.Dishonorable = true;
        AttachMoksha(s, target);
        var e = Shinden(s, shugenja, target, "honor");
        Eq(e.State.Players[0].Honor, 10, "the gain was replaced: no Honor");
        Check(!e.State.Cards[shugenja.Id].Dishonorable, "the dishonorable performing Shugenja is rehonored instead");
        Check(e.State.Cards[target.Id].Dishonorable, "the target is the opponent's: not the gaining player's to rehonor");
        Eq(Tokens(e, target.Id), 0, "no player gained Honor: no token");
    }

    private static void ShindenBowNoToken()
    {
        var (s, shugenja, target) = Table();
        AttachMoksha(s, target);
        var e = Shinden(s, shugenja, target, "bow");
        Check(e.State.Cards[target.Id].Bowed && e.State.Players[0].Honor == 10, "bowed instead of the Honor");
        Eq(Tokens(e, target.Id), 0, "no Honor: no token");
        Check(e.State.PendingChoice is null, "the action is finished");
    }

    private static void ProclaimToken()
    {
        var s = MatchEngine.CreateEconomyScenario().State;
        s.ActivePlayerId = 0; s.PriorityPlayerId = 0; s.Phase = Phase.Dynasty; s.Players[0].Clan = "Crane";
        var proclaimed = Batch336Support.Add(s, "training-crane-samurai", 0, Zone.Home);
        var holder = Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Home);
        AttachMoksha(s, holder);
        s.PendingChoice = new("proclaim", 0, proclaimed.Id, "After entry: Proclaim for Honor or pass.");
        var e = MatchEngine.FromTestState(s);
        var honor = e.State.Players[0].Honor;
        Accept(e, new GameCommand("proclaim", 0, e.Version));
        for (var i = 0; i < 6 && e.State.Players[0].Honor == honor; i++)
            if (e.QueryActions(e.State.PriorityPlayerId).FirstOrDefault(a => a.Enabled && a.Type is "declineReaction" or "pass") is { } step) Accept(e, step.Command!); else break;
        Check(e.State.Players[0].Honor > honor, "Proclaim gained Honor");
        Eq(Tokens(e, holder.Id), 1, "Moksha Patam got its token from Proclaim");
    }

    private const string GovernorsCourt = "oracle-l5r-2878";

    private static void GovernorsCourtDecider()
    {
        foreach (var dishonored in new[] { false, true })
        {
            var s = Batch336Support.Table(Phase.Action, 0); s.PriorityPlayerId = 0;
            Batch336Support.Add(s, GovernorsCourt, 0, Zone.Home).Bowed = true;
            var courtier = Batch336Support.Add(s, "training-courtier-personality", 0, Zone.Home); courtier.Dishonorable = dishonored;
            var enemy = Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Home);
            foreach (var c in s.Cards.Values.Where(c => c.OwnerId == 1 && c.Zone == Zone.Home && c.Id != enemy.Id && CardCatalog.Get(c.DefinitionId).Type == CardType.Personality)) c.Bowed = true;
            AttachMoksha(s, enemy);
            var e = MatchEngine.FromTestState(s);
            var honor = e.State.Players[0].Honor;
            Accept(e, e.QueryActions(0).First(o => o.Type == "useAbility" && o.Enabled && o.Command?.AbilityId == "governors-court-open" && o.Command.TargetPlayerId == 1 && o.Command.PerformerId == courtier.Id).Command!);
            for (var i = 0; i < 6 && e.State.PendingChoice?.Type != "deciderChoice"; i++)
                if (e.QueryActions(e.State.PriorityPlayerId).FirstOrDefault(a => a.Enabled && a.Type == "declineReaction") is { } d) Accept(e, d.Command!); else break;
            Accept(e, e.QueryActions(1).First(o => o.Type == "chooseDecider" && o.Label.StartsWith("Choose none")).Command!);
            for (var i = 0; i < 6 && e.State.PendingChoice is not null; i++)
                if (e.QueryActions(e.State.PriorityPlayerId).FirstOrDefault(a => a.Enabled && a.Type == "declineReaction") is { } d) Accept(e, d.Command!); else break;
            if (!dishonored) { Eq(e.State.Players[0].Honor, honor + 2, "the Court's controller gained 2 Honor"); Eq(Tokens(e, enemy.Id), 1, "Moksha Patam got its token"); }
            else
            {
                Eq(e.State.Players[0].Honor, honor, "the dishonorable performing Courtier's gain was replaced");
                Check(!e.State.Cards[courtier.Id].Dishonorable, "the Courtier was rehonored instead");
                Eq(Tokens(e, enemy.Id), 0, "no Honor gained: no token");
            }
        }
    }

    private const string RememberYourAncestors = "oracle-l5r-6253";

    private static void AncestorsEitherOr()
    {
        foreach (var dishonored in new[] { false, true })
        {
            var s = Batch336Support.Table(Phase.Battle, 1); s.PriorityPlayerId = 0;
            Batch336Support.Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0);
            var courtier = Batch336Support.Add(s, "training-crane-courtier", 0, Zone.Home);
            courtier.GrantedKeywords.Add(new("Courtier", "test-fixture", GrantDuration.Permanent)); courtier.Dishonorable = dishonored;
            var target = Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
            AttachMoksha(s, target);
            Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Hand);
            var card = Batch336Support.Add(s, RememberYourAncestors, 0, Zone.Hand);
            var e = MatchEngine.FromTestState(s);
            var honor = e.State.Players[0].Honor;
            Accept(e, new GameCommand("useAbility", 0, e.Version, card.Id, TargetId: target.Id, AbilityId: "remember-ancestors-choose", PerformerId: courtier.Id));
            Accept(e, e.QueryActions(1).Single(a => a.Type == "chooseEitherOr" && a.Command!.Choice == "refuse").Command!);
            Accept(e, e.QueryActions(0).Single(a => a.Type == "chooseEitherOr" && a.Command!.Choice == "self-gain").Command!);
            for (var i = 0; i < 6 && e.State.PendingChoice is not null; i++)
                if (e.QueryActions(e.State.PriorityPlayerId).FirstOrDefault(a => a.Enabled && a.Type == "declineReaction") is { } decline) Accept(e, decline.Command!); else break;
            if (!dishonored)
            {
                Eq(e.State.Players[0].Honor, honor + 3, "the acting player gained 3 Honor");
                Eq(Tokens(e, target.Id), 1, "Moksha Patam got its token");
            }
            else
            {
                Eq(e.State.Players[0].Honor, honor, "the dishonorable performer's gain was replaced");
                Check(!e.State.Cards[courtier.Id].Dishonorable, "the performing Courtier was rehonored instead");
                Eq(Tokens(e, target.Id), 0, "no Honor gained: no token");
            }
        }
    }

    private static void Accept(MatchEngine e, GameCommand c)
    {
        var r = e.Execute(c with { ExpectedVersion = e.Version });
        Check(r.Accepted, $"{c.Type} refused: {r.Error}");
    }
}
