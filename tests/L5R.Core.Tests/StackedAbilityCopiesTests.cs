using L5R.Core;
using static RegressionAssertions;
using static Batch336Support;

// Issue #1515, core rules (Abilities): "Abilities given to a card or player 'stack,' unlike keywords and traits. A card or player can have more than one identical copy of an ability,
// each of which is used separately." Spirit of the Scout played twice on Moshi Madoka (already a Scout) gives her the Battle Ranged 4 Attack twice: with Reconnaissance she does not
// bow, and each copy may be used once a turn. Before the fix a card's uses were counted per ability, so the second copy read as already used.
internal static class StackedAbilityCopiesTests
{
    private const string Madoka = "oracle-l5r-5271", SpiritOfTheScout = "oracle-l5r-7426", Attack = "spirit-scout-attack";

    public static void Run(TestRunner runner) => runner.Run("stacked-ability-copies", [
        ("Spirit of the Scout played twice on Moshi Madoka: with Reconnaissance she makes two Ranged 4 Attacks in a turn, a third is refused, one copy alone gives one, and both return next turn", MadokaTwoScoutAttacks),
        ("Every permanently granted ability: two copies from two sources are each used once a turn, one copy once", EveryPermanentGrantStacks),
        ("Spirit of the Paragon twice: the granted bow is taken twice in one turn", ParagonBowTwice),
        ("Issue #1524 (ruling): Spirit of the Scout recycled from the discard pile to the hand and played on Moshi Madoka again gives her a second copy: two Ranged 4 Attacks a turn; a match on the older rules keeps one", RecycledSpiritGrantsAgain),
    ]);

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null) => Batch336Support.Add(s, def, owner, zone, bowed, province);

    // Madoka at home in the Action phase plays two Spirits of the Scout from the hand, as a player would; the grants are then put into a battle with Reconnaissance.
    private static List<GrantedAbility> PlayTwoSpirits(string personality, string spirit, string spiritAbility)
    {
        string holder = "", first = "", second = "";
        var s = Table(Phase.Action, 0);
        holder = Add(s, personality, 0, Zone.Home).Id;
        first = Add(s, spirit, 0, Zone.Hand).Id; second = Add(s, spirit, 0, Zone.Hand).Id;
        var e = MatchEngine.FromTestState(s);
        Accept(e, Enabled(e, 0, spiritAbility, first, holder).Command!);
        e = Edit(e, st => st.PriorityPlayerId = 0);
        Accept(e, Enabled(e, 0, spiritAbility, second, holder).Command!);
        var grants = e.State.Cards[holder].GrantedAbilities;
        Eq(grants.Count, 2, "two Spirits give two permanent copies");
        Check(grants.All(g => g.Duration == GrantDuration.Permanent) && grants.Select(g => g.Source).ToHashSet().SetEquals([first, second]), "each copy is sourced to its own Spirit");
        return grants;
    }

    private static void MadokaTwoScoutAttacks()
    {
        Check(CardCatalog.Get(Madoka).Keywords!.Contains("Scout"), "Moshi Madoka is a Scout, so the Spirit gives her the Attack");
        var grants = PlayTwoSpirits(Madoka, SpiritOfTheScout, "spirit-of-the-scout");
        foreach (var copies in new[] { 2, 1 })
            foreach (var recon in new[] { true, false })
            {
                var s = Table(Phase.Battle, 0); s.PriorityPlayerId = 0;
                var madoka = Add(s, Madoka, 0, Zone.Battlefield, province: 0);
                madoka.GrantedAbilities.AddRange(grants.Take(copies));
                var targets = Enumerable.Range(0, 3).Select(_ => Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0)).ToArray(); // Force 3
                if (recon) s.Players[1].Provinces[0].Reconnaissance[0] = true;
                var e = MatchEngine.FromTestState(s);
                var label = $"{copies} cop{(copies == 1 ? "y" : "ies")}, {(recon ? "with" : "without")} Reconnaissance";
                Accept(e, Enabled(e, 0, Attack, madoka.Id).Command! with { TargetId = targets[0].Id });
                Eq(e.State.Cards[targets[0].Id].Zone, Zone.Dead, label + ": the first Attack destroys its target");
                Eq(e.State.Cards[madoka.Id].Bowed, !recon, label + ": she bows only without Reconnaissance");
                e = Edit(e, st => st.PriorityPlayerId = 0);
                var remaining = e.GetView(0).Players.SelectMany(p => p.Army.Concat(p.Home)).Single(c => c.Id == madoka.Id).GrantedAbilities!.Select(g => g.UsesRemaining).ToArray();
                Check(remaining.SequenceEqual(copies == 2 ? [0, 1] : [0]), $"{label}: the inspector shows the first copy used and the other still to use ({string.Join(",", remaining)})");
                var second = copies == 2 && recon;
                Eq(CanUse(e, 0, Attack, madoka.Id), second, label + ": a second Attack is offered only for the second copy, unbowed");
                if (!second) continue;
                Accept(e, Enabled(e, 0, Attack, madoka.Id).Command! with { TargetId = targets[1].Id });
                Eq(e.State.Cards[targets[1].Id].Zone, Zone.Dead, label + ": the second copy's Attack destroys its target");
                e = Edit(e, st => st.PriorityPlayerId = 0);
                Check(!CanUse(e, 0, Attack, madoka.Id), label + ": each copy is used once a turn, so a third Attack is refused");
                Reject(e, Use(e, 0, Attack, madoka.Id, targets[2].Id));
                e = Edit(e, st => { st.TurnNumber++; st.PriorityPlayerId = 0; });
                Accept(e, Enabled(e, 0, Attack, madoka.Id).Command! with { TargetId = targets[2].Id });
                e = Edit(e, st => st.PriorityPlayerId = 0);
                Check(CanUse(e, 0, Attack, madoka.Id), label + ": next turn both copies are fresh again");
            }
    }

    // Every ability a card permanently grants (the Spirit Strategies, the Emperor's appointments, Honor of the Lion, the Dragon Tattoo, Forthrightness, the Onyx Championship, Cast Aside
    // Appearances): two copies from two sources give two uses a turn; one copy gives one.
    private static readonly string[] PermanentGrants =
    [
        "spirit-monk-bow", "spirit-yojimbo-redirect", "spirit-scout-attack", "spirit-paragon-bow", "spirit-duelist-duel", "spirit-berserker-delay", "spirit-kensai-destroy",
        "spirit-magistrate-bow", "spirit-commander-destroy", "spirit-tactician-draw", EmperorP2Abilities.ShadowsSwitch, "honor-lion-bow", "dragon-tattoo-fire-token", "forthrightness-honor",
        Wave829Abilities.OnyxMaho, WlSpellsRingsAbilities.CastAsideBow, PromoEmperorEventAbilities.AmethystCopy, PromoEmperorEventAbilities.EmeraldStraighten,
        PromoEmperorEventAbilities.ObsidianBow, PromoEmperorEventAbilities.RubyBow, PromoEmperorEventAbilities.TopazDestroy, PromoEmperorEventAbilities.TurquoiseHonor,
    ];

    private static void EveryPermanentGrantStacks()
    {
        foreach (var id in PermanentGrants)
        {
            Check(AbilityCatalog.All[id].UsesPerTurn == 1 && !AbilityCatalog.All[id].OncePerGame && AbilityCatalog.All[id].UsesPer is null, id + " is a once-per-turn ability");
            foreach (var copies in new[] { 1, 2, 3 })
            {
                var s = Table(Phase.Battle, 0);
                var holder = Add(s, "training-lion-samurai", 0, Zone.Battlefield, province: 0);
                for (var i = 0; i < copies; i++) holder.GrantedAbilities.Add(new(id, "test-source-" + i, GrantDuration.Permanent));
                var e = MatchEngine.FromTestState(s);
                for (var used = 0; used < copies; used++)
                {
                    Check(!e.CardAbilityUseSpentForTest(holder.Id, id), $"{id}, {copies} copies: unspent after {used} use(s)");
                    e.SpendCardAbilityUseForTest(holder.Id, id);
                }
                Check(e.CardAbilityUseSpentForTest(holder.Id, id), $"{id}, {copies} copies: spent after {copies} use(s)");
            }
        }
    }

    // A second granted Battle action through the real offer: Spirit of the Paragon's bow, two copies, bows two enemies in one turn; a third is refused.
    private static void ParagonBowTwice()
    {
        var s = Table(Phase.Battle, 0); s.PriorityPlayerId = 0;
        var holder = Add(s, "training-lion-samurai", 0, Zone.Battlefield, province: 0);
        holder.GrantedAbilities.Add(new("spirit-paragon-bow", "oracle-paragon-a", GrantDuration.Permanent));
        holder.GrantedAbilities.Add(new("spirit-paragon-bow", "oracle-paragon-b", GrantDuration.Permanent));
        var enemies = Enumerable.Range(0, 3).Select(_ => Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0)).ToArray();
        var e = MatchEngine.FromTestState(s);
        for (var i = 0; i < 2; i++)
        {
            Accept(e, Offer(e, 0, "spirit-paragon-bow", holder.Id, enemies[i].Id));
            Check(e.State.Cards[enemies[i].Id].Bowed, $"copy {i + 1} bows its target");
            e = Edit(e, st => st.PriorityPlayerId = 0);
        }
        Check(!CanUse(e, 0, "spirit-paragon-bow", holder.Id), "two copies, two uses: a third bow is refused");
    }

    private static void RecycledSpiritGrantsAgain()
    {
        foreach (var revision in new[] { MatchEngine.CurrentRulesRevision, 4 })
        {
            var s = Table(Phase.Action, 0); s.RulesRevision = revision;
            var madoka = Add(s, Madoka, 0, Zone.Home);
            var spirit = Add(s, SpiritOfTheScout, 0, Zone.Hand);
            var e = MatchEngine.FromTestState(s);
            Accept(e, Enabled(e, 0, "spirit-of-the-scout", spirit.Id, madoka.Id).Command!);
            Eq(e.State.Cards[spirit.Id].Zone, Zone.FateDiscard, "the Spirit is in the discard pile");
            // Recycled: from the discard pile back to the hand (as a card that returns a Strategy would), then played on Madoka again.
            e = Edit(e, st => { var card = st.Cards[spirit.Id]; card.Zone = Zone.Hand; card.FaceUp = true; MatchEngine.ResetCardStateForTest(card); card.AbilityUses.Clear(); st.Players[0].Hand.Add(card.Id); st.PriorityPlayerId = 0; });
            Accept(e, Enabled(e, 0, "spirit-of-the-scout", spirit.Id, madoka.Id).Command!);
            var grants = e.State.Cards[madoka.Id].GrantedAbilities.Where(g => g.AbilityId == Attack).ToArray();
            var expected = revision >= 5 ? 2 : 1;
            Eq(grants.Length, expected, $"revision {revision}: copies of the Attack from the one recycled Spirit");

            var b = Table(Phase.Battle, 0); b.PriorityPlayerId = 0; b.RulesRevision = revision;
            var fighter = Add(b, Madoka, 0, Zone.Battlefield, province: 0);
            fighter.GrantedAbilities.AddRange(grants);
            var targets = Enumerable.Range(0, 3).Select(_ => Add(b, "training-crane-samurai", 1, Zone.Battlefield, province: 0)).ToArray();
            b.Players[1].Provinces[0].Reconnaissance[0] = true;
            var battle = MatchEngine.FromTestState(b);
            for (var i = 0; i < expected; i++)
            {
                Accept(battle, Enabled(battle, 0, Attack, fighter.Id).Command! with { TargetId = targets[i].Id });
                battle = Edit(battle, st => st.PriorityPlayerId = 0);
            }
            Check(!CanUse(battle, 0, Attack, fighter.Id), $"revision {revision}: {expected} Attack(s) a turn, then refused");
        }
    }
}
