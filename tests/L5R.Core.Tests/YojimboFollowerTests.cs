using L5R.Core;
using static Batch336Support;

// Issue #1692 (Mendon, 2026-12-26; ruling R-119): "your performing Yojimbo" names no card type, and a Follower may perform an action (Comprehensive Rules, Perform), so the Clay Yojimbo that
// Yojimbo of Earth creates and Devoted Yojimbo may perform it. "Yojimbo Personality" still means a Personality.
internal static class YojimboFollowerTests
{
    private const string Clay = "oracle-l5r-11332", Devoted = "oracle-l5r-1992", YojimboOfEarth = "oracle-l5r-10924", Devotion = "oracle-l5r-3774", Vigil = "oracle-l5r-10139", Duty = "oracle-l5r-101",
        Lessons = "oracle-l5r-9914", Selfless = "oracle-l5r-6584", Assemble = "oracle-l5r-9507", Shugenja = "training-shugenja", Enemy = "training-lion-samurai";
    private static readonly string[] Followers = [Clay, Devoted];

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);
    private static void Accept(MatchEngine e, GameCommand command) { var result = e.Execute(command); Check(result.Accepted, $"{command.Type} {command.AbilityId}: {result.Error}"); }
    private static CardInstance Add(MatchState s, string id, int owner, Zone zone, int? province = null, string? parent = null) => Batch336Support.Add(s, id, owner, zone, province: province, parent: parent);

    public static void Run(TestRunner runner) => runner.Run("yojimbo-followers", [
        ("Yojimbo of Earth's Clay Yojimbo performs Inspired Devotion: +2F, or the highest Chi of a Courtier or Shugenja, on him", ClayPerformsInspiredDevotion),
        ("Both Yojimbo Followers may perform every action that calls for a Yojimbo; 'Yojimbo Personality', 'unbowed' and the battlefield still hold", EveryYojimboAction),
        ("A Follower destroyed as the cost leaves his Personality in play: Selfless Defense, A Yojimbo's Duty (his Gold Cost plus 1 less)", FollowerAsCost),
        ("Ceaseless Vigil redirects to the Follower; Lessons Never Forgotten and Yojimbo Assemble resolve from him", FollowerEffects),
        ("A game recorded before rules revision 20 keeps Personalities only", OlderGamesAsPlayed),
    ]);

    // A battle (player 0 to act) with a Shugenja of player 0's carrying the Follower, and an enemy Personality without attachments.
    private static (MatchState S, CardInstance Host, CardInstance Follower, CardInstance Foe) Battle(string follower)
    {
        var s = Table(Phase.Battle, 0); s.PriorityPlayerId = 0;
        var host = Add(s, Shugenja, 0, Zone.Battlefield, 0);
        return (s, host, Add(s, follower, 0, Zone.Attached, 0, host.Id), Add(s, Enemy, 1, Zone.Battlefield, 0));
    }

    private static bool Performs(MatchState s, string ability, CardInstance card, CardInstance performer) => CanUse(MatchEngine.FromTestState(s), 0, ability, card.Id, performer.Id);

    private static void ClayPerformsInspiredDevotion()
    {
        var s = Table(Phase.Action, 0);
        var caster = Add(s, Shugenja, 0, Zone.Home);
        var spell = Add(s, YojimboOfEarth, 0, Zone.Attached, parent: caster.Id);
        var card = Add(s, Devotion, 0, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        Check(!CanUse(e, 0, "inspired-devotion-bonus", card.Id, caster.Id), "the Shugenja is no Yojimbo");
        Accept(e, Use(e, 0, CreatedProxies677Abilities.YojimboEarth, spell.Id, caster.Id));
        var clay = e.State.Cards.Values.Single(c => c.DefinitionId == Clay);
        e = Edit(e, st => { st.ActivePlayerId = 0; st.PriorityPlayerId = 0; st.Phase = Phase.Action; });
        foreach (var (ability, bonus) in new[] { ("inspired-devotion-bonus", 2), ("inspired-devotion-chi", CardCatalog.Get(Shugenja).Chi) })
        {
            var f = Edit(e, _ => { });
            var hostForce = f.CardForceForTest(caster.Id);
            Accept(f, Enabled(f, 0, ability, card.Id, clay.Id).Command!);
            Eq(f.CardForceForTest(clay.Id), 1 + bonus, $"{ability}: the bonus is on the Clay Yojimbo");
            Eq(f.CardForceForTest(caster.Id), hostForce, $"{ability}: not on the Shugenja he is attached to");
        }
    }

    private static void EveryYojimboAction()
    {
        foreach (var definition in Followers)
        {
            foreach (var (card, ability, unbowed) in new[] { (Devotion, "inspired-devotion-bonus", false), (Devotion, "inspired-devotion-chi", false), (Vigil, "ceaseless-vigil-watch", false),
                (Lessons, "lessons-never-forgotten-attack", true), (Selfless, "selfless-defense-destroy", false), (Assemble, "yojimbo-assemble-bow", true) })
            {
                var (s, host, follower, _) = Battle(definition);
                var weak = Add(s, "training-courtier-personality", 1, Zone.Battlefield, 0); weak.Modifiers.Add(new("test", "test", "Force", -5)); // Yojimbo Assemble's target, whatever the Follower's Force
                var strategy = Add(s, card, 0, Zone.Hand);
                Check(Performs(s, ability, strategy, follower), $"{definition} performs {ability}");
                Check(!Performs(s, ability, strategy, host), $"{ability}: his Personality is no Yojimbo");
                follower.Bowed = true;
                Eq(Performs(s, ability, strategy, follower), !unbowed, $"{ability}: bowed");
                follower.Bowed = false;
                host.Zone = Zone.Home; host.ProvinceIndex = null; follower.ProvinceIndex = null;
                Add(s, "training-crane-samurai", 0, Zone.Battlefield, 0);
                Check(!Performs(s, ability, strategy, follower), $"{ability}: not from home in a battle");
            }
            var (t, _, bodyguard, _) = Battle(definition);
            var move = Add(t, Selfless, 0, Zone.Hand);
            Check(!Performs(t, "selfless-defense-move", move, bodyguard), "\"Yojimbo Personality\": a Follower may not");
        }
    }

    private static void FollowerAsCost()
    {
        foreach (var definition in Followers)
        {
            var (s, host, follower, _) = Battle(definition);
            var card = Add(s, Selfless, 0, Zone.Hand);
            var e = MatchEngine.FromTestState(s);
            Accept(e, Enabled(e, 0, "selfless-defense-destroy", card.Id, follower.Id).Command! with { Selections = [new("targets", [host.Id])], TargetId = host.Id });
            Check(!e.State.Cards.TryGetValue(follower.Id, out var spent) || spent.Zone != Zone.Attached, "the Follower was destroyed");
            Eq(e.State.Cards[host.Id].Zone, Zone.Home, "his Shugenja moved home");

            var a = Table(Phase.Action, 0); a.Players[0].Honor = 10;
            var home = Add(a, Shugenja, 0, Zone.Home); var guard = Add(a, definition, 0, Zone.Attached, parent: home.Id);
            var duty = Add(a, Duty, 0, Zone.Hand); var fallen = Add(a, "training-courtier-personality", 0, Zone.DynastyDiscard);
            fallen.GrantedKeywords.Add(new("Courtier", "test-fixture", GrantDuration.Permanent));
            for (var i = 0; i < 4; i++) Add(a, "training-marketplace", 0, Zone.Home);
            var f = MatchEngine.FromTestState(a);
            var option = Enabled(f, 0, "yojimbos-duty-recruit", duty.Id, guard.Id);
            var cost = Math.Max(0, f.QuotePurchase(0, fallen.Id, fromDeadPile: true).Cost - CardCatalog.Get(definition).GoldCost - 1);
            Eq(option.TargetGold![fallen.Id].Cost, cost, "less the Follower's printed Gold Cost plus 1");
            Accept(f, option.Command! with { TargetId = fallen.Id, SourceIds = cost == 0 ? [] : f.PaymentOptions(0, cost).First().SourceIds });
            Check(!f.State.Cards.TryGetValue(guard.Id, out var gone) || gone.Zone != Zone.Attached, "the Follower was destroyed as the cost");
            Check(f.State.Cards[fallen.Id].Zone == Zone.Home && f.State.Cards[home.Id].Zone == Zone.Home, "the Courtier entered play; the Shugenja stays");
        }
    }

    private static void FollowerEffects()
    {
        // Ceaseless Vigil: the enemy destroys a card without attachments; aimed at the Samurai, it takes the Clay Yojimbo instead, and his Shugenja is untouched.
        var (s, host, clay, _) = Battle(Clay);
        var samurai = Add(s, "training-crane-samurai", 0, Zone.Battlefield, 0);
        var destroyer = Add(s, "training-no-attachments-destroyer", 1, Zone.Battlefield, 0);
        var vigil = Add(s, Vigil, 0, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        Accept(e, Enabled(e, 0, "ceaseless-vigil-watch", vigil.Id, clay.Id).Command!);
        Accept(e, new("pass", 0, e.Version));
        Accept(e, Offer(e, 1, "training-destroy-no-attachments", destroyer.Id, samurai.Id));
        Check(e.State.Cards[samurai.Id].Zone == Zone.Battlefield && e.State.Cards[host.Id].Zone == Zone.Battlefield, "the target and the Shugenja are safe");
        Check(!e.State.Cards.TryGetValue(clay.Id, out var taken) || taken.Zone != Zone.Attached, "the Clay Yojimbo was destroyed instead");

        // Lessons Never Forgotten: Melee 4 from the Follower.
        var (l, _, clay2, victim) = Battle(Clay);
        var lessons = Add(l, Lessons, 0, Zone.Hand);
        var g = MatchEngine.FromTestState(l);
        Accept(g, Offer(g, 0, "lessons-never-forgotten-attack", lessons.Id, victim.Id, clay2.Id));
        for (var guard = 0; g.State.PendingAttack is not null && guard < 4; guard++) Accept(g, new("declineReaction", g.State.PriorityPlayerId, g.Version));
        Eq(g.State.Cards[victim.Id].Zone, Zone.Dead, "Melee 4 destroyed the Force 4 Personality");

        // Yojimbo Assemble: the Follower's own Force (1) plus his Shugenja's Chi is the limit.
        var limit = 1 + CardCatalog.Get(Shugenja).Chi;
        foreach (var (force, legal) in new[] { (limit - 1, true), (limit, false) })
        {
            var (a, _, clay3, target) = Battle(Clay);
            target.Modifiers.Add(new("test", "test", "Force", force - CardCatalog.Get(Enemy).Force));
            var assemble = Add(a, Assemble, 0, Zone.Hand);
            var h = MatchEngine.FromTestState(a);
            Eq(Options(h, 0, "yojimbo-assemble-bow", assemble.Id).Any(o => o.Enabled && o.Command?.PerformerId == clay3.Id && o.TargetIds?.Contains(target.Id) == true), legal, $"Force {force} against {limit}");
        }
    }

    private static void OlderGamesAsPlayed()
    {
        var (s, _, clay, _) = Battle(Clay);
        var card = Add(s, Devotion, 0, Zone.Hand);
        s.RulesRevision = 19;
        Check(!Performs(s, "inspired-devotion-bonus", card, clay), "revision 19: Personalities only");
    }
}
