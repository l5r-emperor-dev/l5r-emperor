using L5R.Core;
using static RegressionAssertions;
using static Batch336Support;

// Issue #418 (stage 4 of Mendon's rulings of 2026-09-21): a province's CURRENT strength against a MAXIMUM (Ancient Feud, beside Times of Strife) -- raises are applied and the limit is enforced
// on what is read, and lifts with its source -- Terrains that are ordinary cards in play with passive traits (Hasty Fortifications' province bonuses, Shiotome Plains' Force by keyword).
internal static class TerrainStaticsTests
{
    private const string AncientFeud = "oracle-l5r-397", Hasty = "oracle-l5r-2996", Shiotome = "oracle-l5r-7001";

    public static void Run(TestRunner runner) => runner.Run("terrain-statics", [
        ("Published shape: Ancient Feud, Hasty Fortifications and Shiotome Plains are the printed Terrains with their Effects and art", PublishedShapes),
        ("Ancient Feud: the battlefield's province reads as its base strength at most -- raises are kept in its current strength and come back when the Terrain leaves play; a lower current strength reads as it is; other provinces are untouched", MaximumStrength),
        ("Ancient Feud caps what a battle's resolution reads: an Attacker that beat the base strength but not the raised current strength destroys the province, and does not without the Terrain", ResolutionReadsTheMaximum),
        ("Ancient Feud destroys the Terrain already at the battlefield when played; Hasty Fortifications and Shiotome Plains may only be played where there is none", PlayingTheTerrains),
        ("Every published Terrain that destroys a Terrain first is offered with one in play, and takes its place; every other Terrain is not (issue #1802)", TerrainsThatClearTheWay),
        ("Every one of them enters play with no Terrain there, and beside a Terrain that will not be destroyed (R-130, issue #1808)", ProtectedTerrainStays),
        ("With several Terrains that can be destroyed the player chooses which, and the play then finishes as it does without a choice (R-130, issue #1812)", PlayerChoosesTheTerrain),
        ("Hasty Fortifications: +1 strength when it is played and after each Battle action of its controller, stacking, counted only while it is in play -- gone when it is destroyed or discarded with the battle", HastyFortifications),
        ("Shiotome Plains: at its battlefield Cavalry Personalities and Followers have +1F and every other one -1F; nothing at home or at another battlefield; lost when it leaves play", ShiotomePlains),
    ]);

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null, string? parent = null) => Batch336Support.Add(s, def, owner, zone, bowed, province, parent);
    private static void GiveKeyword(CardInstance card, string keyword) => card.GrantedKeywords.Add(new(keyword, "test-fixture", GrantDuration.Permanent));
    private static CardDefinition Def(CardInstance card) => CardCatalog.Get(card.DefinitionId);

    private static ProvinceView ProvinceOf(MatchEngine e, int player, int index) => e.GetView(0).Players[player].Provinces.Single(p => p.Index == index);
    private static int Force(MatchEngine e, string id) => e.GetView(0).Players.SelectMany(p => p.Army.Concat(p.Home)).Single(c => c.Id == id).Force;

    private static void PublishedShapes()
    {
        var root = RepoRoot();
        foreach (var (id, name, effect, focus) in new[] { (AncientFeud, "Ancient Feud", "ancient-feud", 3), (Hasty, "Hasty Fortifications", "hasty-fortifications", 3), (Shiotome, "Shiotome Plains", "shiotome-plains", 1) })
        {
            var card = CardCatalog.Get(id);
            Check(card.Name == name && card.Type == CardType.Strategy && card.Keywords!.Contains("Terrain") && card.Effect == effect && card.Focus == focus && card.Abilities!.Length == 0, name);
            Check(File.Exists(Path.Combine(root, "src/L5R.Client/Content/Published", id + ".jpg")), $"{id} art is shipped");
            Eq(card.ArtworkKey, $"res://Content/Published/{id}.jpg");
        }
        Check(CardCatalog.Get(Hasty).Keywords!.Contains("Siege"), "Hasty Fortifications is also a Siege");
    }

    // A battle at province 0: player 1 attacks, player 0 defends; the Terrain (if any) is in play there.
    private static (MatchState S, ProvinceState Province, CardInstance? Terrain) Battle(string? terrainDef = null)
    {
        var s = Table(Phase.Battle, 1);
        var province = s.Players[0].Provinces[0];
        var terrain = terrainDef is null ? null : Add(s, terrainDef, 0, Zone.Battlefield, province: 0);
        return (s, province, terrain);
    }

    private static void MaximumStrength()
    {
        var (s, province, terrain) = Battle(AncientFeud);
        Check(province.PrintedStrength > 0, "a province with a printed strength");
        var printed = province.PrintedStrength!.Value;
        province.Strength = printed + 4; // raised by everything that has acted on it
        var e = MatchEngine.FromTestState(s);
        Eq(ProvinceOf(e, 0, 0).Strength, printed, "read as its base strength while Ancient Feud is in play");
        Eq(ProvinceOf(e, 0, 0).MaxStrength, printed, "and the view shows the limit");
        Eq(e.State.Players[0].Provinces[0].Strength, printed + 4, "the raise is kept in the current strength");
        // Below the maximum: the current strength.
        var lowered = Edit(e, st => st.Players[0].Provinces[0].Strength = Math.Max(0, printed - 2));
        Eq(ProvinceOf(lowered, 0, 0).Strength, Math.Max(0, printed - 2), "below the maximum, what is read is the current strength");
        // Another province of the Defender's, and the Attacker's own province at the same index, are not the battlefield's province.
        var other = Edit(e, st => { st.Players[0].Provinces[1].Strength = st.Players[0].Provinces[1].PrintedStrength!.Value + 3; st.Players[1].Provinces[0].Strength = st.Players[1].Provinces[0].PrintedStrength!.Value + 3; });
        Eq(ProvinceOf(other, 0, 1).Strength, other.State.Players[0].Provinces[1].PrintedStrength!.Value + 3, "another province of the Defender's is not capped");
        Eq(ProvinceOf(other, 1, 0).Strength, other.State.Players[1].Provinces[0].PrintedStrength!.Value + 3, "nor is the Attacker's own province at the same number");
        Check(ProvinceOf(other, 0, 1).MaxStrength is null, "and no limit is shown for it");
        // The Terrain leaves play: the province is back at its current strength.
        var gone = Edit(e, st => st.Cards[terrain!.Id].Zone = Zone.FateDiscard);
        Eq(ProvinceOf(gone, 0, 0).Strength, printed + 4, "when the Terrain leaves play the raise reads again");
        Check(ProvinceOf(gone, 0, 0).MaxStrength is null, "with no limit shown");
        // Not during another battle: at another battlefield the Terrain says nothing of this province.
        var elsewhere = Edit(e, st => { st.Cards[terrain!.Id].ProvinceIndex = 2; });
        Eq(ProvinceOf(elsewhere, 0, 0).Strength, printed + 4, "a Terrain at another battlefield does not limit this province");
        // Times of Strife still caps as before (its own test suite covers it); with both the lower of the two applies, which here is the same number.
    }

    private static void ResolutionReadsTheMaximum()
    {
        // The Attacker's Force beats the base strength (plus the defender's Force) but not the raised current strength.
        MatchEngine Fight(bool feud)
        {
            var (s, province, _) = Battle(feud ? AncientFeud : null);
            province.Strength = province.PrintedStrength!.Value + 6;
            var a = Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0);
            a.Modifiers.Add(new("test", "test", "Force", province.PrintedStrength!.Value + 1 - Def(a).Force));
            return MatchEngine.FromTestState(s);
        }
        foreach (var feud in new[] { true, false })
        {
            var e = Fight(feud);
            for (var i = 0; i < 40 && e.State.Players[0].Provinces[0].Destroyed == false && e.State.Phase == Phase.Battle; i++)
                Accept(e, e.QueryActions(e.State.PriorityPlayerId).First(x => x.Enabled && x.Command is not null && x.Type is "pass" or "declineReaction").Command!);
            Eq(e.State.Players[0].Provinces[0].Destroyed, feud, feud ? "with Ancient Feud the province reads as its base strength and falls" : "without it the raised strength holds");
        }
    }

    private static void PlayingTheTerrains()
    {
        // A Terrain is played as a Battle action from a hand by a player with a unit at the battlefield.
        MatchEngine Play(string played, string? inPlay, out CardInstance card, out CardInstance? existing)
        {
            var s = Table(Phase.Battle, 1); s.PriorityPlayerId = 1;
            Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0);
            existing = inPlay is null ? null : Add(s, inPlay, 0, Zone.Battlefield, province: 0);
            card = Add(s, played, 1, Zone.Hand);
            return MatchEngine.FromTestState(s);
        }
        var e = Play(AncientFeud, "oracle-l5r-10742", out var feud, out var looting);
        Accept(e, new GameCommand("playStrategy", 1, e.Version, feud.Id));
        Eq(e.State.Cards[feud.Id].Zone, Zone.Battlefield, "Ancient Feud is in play");
        Eq(e.State.Cards[looting!.Id].Zone, Zone.FateDiscard, "and the other Terrain was destroyed");
        var two = Table(Phase.Battle, 1); two.PriorityPlayerId = 1; Add(two, "training-crane-samurai", 1, Zone.Battlefield, province: 0);
        var pair = new[] { Add(two, Hasty, 0, Zone.Battlefield, province: 0), Add(two, Shiotome, 1, Zone.Battlefield, province: 0) }; var sweeper = Add(two, AncientFeud, 1, Zone.Hand); // The Marshalling Fields allows a second one
        var sweep = MatchEngine.FromTestState(two); Accept(sweep, new GameCommand("playStrategy", 1, sweep.Version, sweeper.Id));
        Check(pair.All(t => sweep.State.Cards[t.Id].Zone == Zone.FateDiscard) && sweep.State.Cards[sweeper.Id].Zone == Zone.Battlefield, "Ancient Feud destroys all other Terrains there");
        var f = Play(Hasty, "oracle-l5r-10742", out var hasty, out _);
        Reject(f, new GameCommand("playStrategy", 1, f.Version, hasty.Id));
        var g = Play(Shiotome, AncientFeud, out var plains, out _);
        Reject(g, new GameCommand("playStrategy", 1, g.Version, plains.Id));
        var h = Play(Hasty, null, out var free, out _);
        Accept(h, new GameCommand("playStrategy", 1, h.Version, free.Id));
        Eq(h.State.Cards[free.Id].Zone, Zone.Battlefield, "Hasty Fortifications goes into play where there is no Terrain");
    }

    // Issue #1802: the player must be OFFERED the play, not only have the command accepted. The cards are found by their own text, so a Terrain added later is covered.
    private static void TerrainsThatClearTheWay()
    {
        var clearing = 0; var ordinary = 0;
        foreach (var def in CardCatalog.PlayableFromDecks.Where(d => d.Type == CardType.Strategy && (d.Keywords ?? []).Contains("Terrain")).DistinctBy(d => d.Name))
        {
            var clears = def.Text.Contains("Destroy a Terrain (if able)", StringComparison.Ordinal) || def.Text.Contains("Destroy all other Terrains", StringComparison.Ordinal);
            if (!clears && !def.Text.Contains("Battle: If ", StringComparison.Ordinal) && !def.Text.Contains("Battle: Even if", StringComparison.Ordinal)) continue; // Deep Snows (a Reaction), Plain of Gold (created)
            var s = Table(Phase.Battle, 1); s.PriorityPlayerId = 1;
            foreach (var player in new[] { 0, 1 }) Add(s, "training-crane-samurai", player, Zone.Battlefield, province: 0);
            var old = Add(s, Shiotome, 0, Zone.Battlefield, province: 0);
            var card = Add(s, def.Id, 1, Zone.Hand);
            var e = MatchEngine.FromTestState(s);
            var offers = e.QueryActions(1).Where(o => o.CardId == card.Id && o.Enabled).ToArray();
            if (!clears) { ordinary++; Check(offers.Length == 0, $"{def.Name} is not offered while a Terrain is in play"); continue; }
            clearing++;
            Check(offers.Length > 0, $"{def.Name} is offered while a Terrain is in play");
            if (offers.FirstOrDefault(o => o.Type == "playStrategy") is not { } play) continue; // one with an ability of its own: its own suite plays it
            Accept(e, play.Command!);
            Eq(e.State.Cards[old.Id].Zone, Zone.FateDiscard, $"{def.Name} destroyed the Terrain in play");
            Eq(e.State.Cards[card.Id].Zone, Zone.Battlefield, $"{def.Name} took its place");
        }
        Check(clearing >= 11 && ordinary >= 15, $"the published Terrains were looked at ({clearing} clear the way, {ordinary} do not)");
    }

    // R-130: every published "Destroy a Terrain" Terrain enters play with none there, and beside one that will not be destroyed (Map of the Northern Colonies).
    private static void ProtectedTerrainStays()
    {
        var map = CardCatalog.PlayableFromDecks.First(d => d.Name == "Map of the Northern Colonies").Id;
        var seen = 0;
        foreach (var def in CardCatalog.PlayableFromDecks.Where(d => d.Type == CardType.Strategy && (d.Keywords ?? []).Contains("Terrain")
            && (d.Text.Contains("Destroy a Terrain (if able)", StringComparison.Ordinal) || d.Text.Contains("Destroy all other Terrains", StringComparison.Ordinal))).DistinctBy(d => d.Name))
        {
            seen++;
            var (e, card, _, _) = Play(def, protect: false, terrains: 0);
            Eq(e.State.Cards[card].Zone, Zone.Battlefield, $"{def.Name} enters play with no Terrain there");
            (e, card, var theirs, _) = Play(def, protect: true, terrains: 1);
            Eq(e.State.Cards[theirs!].Zone, Zone.Battlefield, $"{def.Name} does not destroy a protected Terrain");
            Eq(e.State.Cards[card].Zone, Zone.Battlefield, $"{def.Name} enters play beside it");
            Check(!e.State.Players[1].TerrainDestroyedThisBattle, $"{def.Name} destroyed nothing");
            // With an unprotected Terrain there too, that one is destroyed.
            (e, card, theirs, var own) = Play(def, protect: true, terrains: 2);
            Eq(e.State.Cards[theirs!].Zone, Zone.Battlefield, $"{def.Name}: the protected one of two stays");
            Eq(e.State.Cards[own!].Zone, Zone.FateDiscard, $"{def.Name}: the other of the two is destroyed");
            // A game recorded before revision 29 resolves as it did.
            if (def.Effect == "ancient-feud")
            {
                (e, _, theirs, _) = Play(def, protect: true, terrains: 1, revision: 28);
                Eq(e.State.Cards[theirs!].Zone, Zone.FateDiscard, "revision 28 keeps its result");
            }
        }
        Check(seen >= 11, $"the published Terrains were looked at ({seen})");

        // Afterwards a Terrain that prints "if there is no Terrain in play" (Wide Valley) is not offered.
        (MatchEngine Engine, string Card, string? Theirs, string? Own) Play(CardDefinition def, bool protect, int terrains, int? revision = null)
        {
            var s = Table(Phase.Battle, 1); s.PriorityPlayerId = 1;
            if (revision is int old) s.RulesRevision = old;
            var host = Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0);
            Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0);
            var theirs = terrains > 0 ? Add(s, Shiotome, 0, Zone.Battlefield, province: 0).Id : null;
            var own = terrains > 1 ? Add(s, Shiotome, 1, Zone.Battlefield, province: 0).Id : null;
            if (protect) Add(s, map, 0, Zone.Attached, parent: host.Id);
            var card = Add(s, def.Id, 1, Zone.Hand);
            var ordinary = Add(s, CardCatalog.PlayableFromDecks.First(d => d.Name == "Wide Valley").Id, 1, Zone.Hand);
            var e = MatchEngine.FromTestState(s);
            var offer = e.QueryActions(1).First(o => o.CardId == card.Id && o.Enabled);
            Accept(e, offer.Command!.TargetId is null && offer.Type != "playStrategy" && def.Name == "The Eternal Rainbows" ? offer.Command with { TargetId = offer.TargetIds![0] } : offer.Command!);
            Check(!e.QueryActions(1).Any(o => o.CardId == ordinary.Id && o.Enabled), "a Terrain that needs none in play is not offered");
            return (e, card.Id, theirs, own);
        }
    }

    private static void PlayerChoosesTheTerrain()
    {
        var map = CardCatalog.PlayableFromDecks.First(d => d.Name == "Map of the Northern Colonies").Id;
        var asked = 0;
        foreach (var def in CardCatalog.PlayableFromDecks.Where(d => d.Type == CardType.Strategy && (d.Keywords ?? []).Contains("Terrain")
            && (d.Text.Contains("Destroy a Terrain (if able)", StringComparison.Ordinal) || d.Text.Contains("Destroy all other Terrains", StringComparison.Ordinal))).DistinctBy(d => d.Name))
        {
            if (def.Effect == "ancient-feud")
            {
                var (all, _, one, two) = Play(def);
                Check(all.State.PendingChoice is null, "Ancient Feud destroys them all and asks nothing");
                Check(all.State.Cards[one].Zone == Zone.FateDiscard && all.State.Cards[two].Zone == Zone.FateDiscard, "Ancient Feud destroyed both");
                continue;
            }
            asked++;
            // The same play with one Terrain there never asks: what follows a choice must leave the game as that does.
            var (plain, plainCard, _, _) = Play(def, second: false);
            Check(plain.State.PendingChoice is null, $"{def.Name}: one Terrain, no question");
            foreach (var takeOwn in new[] { false, true })
            {
                var (e, card, theirs, own) = Play(def);
                Eq(e.State.PendingChoice?.Type, "effectChoice", $"{def.Name} asks which Terrain");
                Eq(e.State.PendingChoice!.PlayerId, 1, "its player chooses");
                Check(e.State.Cards[theirs].Zone == Zone.Battlefield && e.State.Cards[own].Zone == Zone.Battlefield, "nothing is destroyed before the choice");
                Eq(e.State.Cards[card].Zone, Zone.Resolving, "the Terrain being played waits in the resolution area");
                Check(!e.QueryActions(0).Any(o => o.Type == "chooseEffect"), "the other player is not asked");
                var options = e.QueryActions(1).Where(o => o.Type == "chooseEffect").ToArray();
                Eq(string.Join(",", options.Select(o => o.DecisionCandidateIds![0]).Order(StringComparer.Ordinal)), string.Join(",", new[] { theirs, own }.Order(StringComparer.Ordinal)), "one answer for each Terrain");
                var (taken, kept) = takeOwn ? (own, theirs) : (theirs, own);
                Accept(e, options.First(o => o.DecisionCandidateIds![0] == taken).Command!);
                Eq(e.State.Cards[taken].Zone, Zone.FateDiscard, $"{def.Name}: the chosen Terrain is destroyed");
                Eq(e.State.Cards[kept].Zone, Zone.Battlefield, $"{def.Name}: the other stays");
                Eq(e.State.Cards[card].Zone, Zone.Battlefield, $"{def.Name} enters play");
                Check(e.State.PendingChoice is null && e.State.ResolutionArea.Count == 0 && !e.State.Players[1].Hand.Contains(card), "the action is over");
                Eq(e.State.PriorityPlayerId, plain.State.PriorityPlayerId, $"{def.Name}: the same player acts next as without a choice");
                Eq(e.State.Events.Count(x => x.Type == "terrainPlayed"), 1, "it entered play once");
                Eq(e.State.TfStrategiesBRainbows.Count, plain.State.TfStrategiesBRainbows.Count, "The Eternal Rainbows' bonus is set once");
                Eq(e.State.WlStratAC.NoWayOut.Count, plain.State.WlStratAC.NoWayOut.Count, "No Way Out's watch is set once");
            }
            // A Terrain that will not be destroyed is not a choice, so one other is simply destroyed.
            var (held, _, protectedOne, other) = Play(def, protect: true);
            Check(held.State.PendingChoice is null && held.State.Cards[protectedOne].Zone == Zone.Battlefield && held.State.Cards[other].Zone == Zone.FateDiscard, $"{def.Name}: no question when only one can be destroyed");
            var (before, _, _, _) = Play(def, revision: 29);
            Check(before.State.PendingChoice is null, "a game recorded at revision 29 is not asked");
            _ = plainCard;
        }
        Check(asked >= 10, $"the published Terrains were looked at ({asked})");

        (MatchEngine Engine, string Card, string Theirs, string Own) Play(CardDefinition def, bool second = true, bool protect = false, int? revision = null)
        {
            var s = Table(Phase.Battle, 1); s.PriorityPlayerId = 1;
            if (revision is int old) s.RulesRevision = old;
            var host = Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0);
            Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0);
            var theirs = Add(s, Shiotome, 0, Zone.Battlefield, province: 0).Id;
            var own = second ? Add(s, Shiotome, 1, Zone.Battlefield, province: 0).Id : "";
            if (protect) Add(s, map, 0, Zone.Attached, parent: host.Id);
            var card = Add(s, def.Id, 1, Zone.Hand);
            var e = MatchEngine.FromTestState(s);
            var offer = e.QueryActions(1).First(o => o.CardId == card.Id && o.Enabled);
            Accept(e, offer.Command!.TargetId is null && def.Name == "The Eternal Rainbows" ? offer.Command with { TargetId = offer.TargetIds![0] } : offer.Command!);
            return (e, card.Id, theirs, own);
        }
    }

    private static void HastyFortifications()
    {
        var s = Table(Phase.Battle, 1); s.PriorityPlayerId = 1;
        var ownUnit = Add(s, "training-battle-bower", 1, Zone.Battlefield, province: 0);
        var enemy = Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0);
        var hasty = Add(s, Hasty, 1, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        var printed = e.State.Players[0].Provinces[0].PrintedStrength; var start = e.State.Players[0].Provinces[0].Strength;
        Accept(e, new GameCommand("playStrategy", 1, e.Version, hasty.Id));
        Eq(ProvinceOf(e, 0, 0).Strength, start + 1, "+1 as it enters play: putting it into play is one of its controller's Battle actions");
        // A Battle action of its controller's (after the other player has had the opportunity to pass): another +1.
        Accept(e, e.QueryActions(0).First(x => x.Type == "pass" && x.Enabled).Command!);
        Accept(e, Offer(e, 1, "training-bow-at-battle", ownUnit.Id, enemy.Id));
        Eq(ProvinceOf(e, 0, 0).Strength, start + 2, "+1 after each resolution of its controller's Battle actions (they stack)");
        Eq(e.State.Players[0].Provinces[0].SourceBonuses.Count, 2, "recorded as bonuses of the Terrain");
        // The other player's Battle action does not count.
        var (s2, _, _) = Battle();
        var own2 = Add(s2, "training-battle-bower", 0, Zone.Battlefield, province: 0); var target2 = Add(s2, "training-crane-samurai", 1, Zone.Battlefield, province: 0);
        var terrain2 = Add(s2, Hasty, 1, Zone.Battlefield, province: 0);
        s2.PriorityPlayerId = 0;
        var f = MatchEngine.FromTestState(s2);
        var before = ProvinceOf(f, 0, 0).Strength;
        Accept(f, Offer(f, 0, "training-bow-at-battle", own2.Id, target2.Id));
        Eq(ProvinceOf(f, 0, 0).Strength, before, "a Battle action of the OTHER player does not add");
        // A Reaction of its controller's is not a Battle action: Know No Fear, played from a hand against the other player's bow, adds nothing.
        var r = Table(Phase.Battle, 0);
        var samurai = Add(r, "training-crane-samurai", 1, Zone.Battlefield, province: 0); GiveKeyword(samurai, "Samurai");
        var terrain3 = Add(r, Hasty, 1, Zone.Battlefield, province: 0);
        var reactor = Add(r, "oracle-l5r-4481", 1, Zone.Hand);
        var bower3 = Add(r, "training-battle-bower", 0, Zone.Battlefield, province: 0);
        var k = MatchEngine.FromTestState(r);
        Accept(k, Offer(k, 0, "training-bow-at-battle", bower3.Id, samurai.Id));
        Eq(k.State.PendingChoice?.Type, "beforeActionReaction", "the window opens for the reactor holding Know No Fear");
        var reaction = k.QueryActions(1).Single(x => x.Type == "useAbility" && x.Enabled && x.Command?.AbilityId == "know-no-fear-negate-move").Command!;
        Accept(k, reaction);
        Eq(k.State.Cards[reactor.Id].Zone, Zone.FateDiscard, "the Reaction was played");
        Eq(k.State.Players[1].Provinces[0].SourceBonuses.Count, 0, "and it added no strength: a Reaction is not one of its controller's Battle actions");

        // Gone with the Terrain: destroyed, the bonuses are no longer counted.
        var g = Edit(e, st => st.Cards[hasty.Id].Zone = Zone.FateDiscard);
        Eq(ProvinceOf(g, 0, 0).Strength, start, "when it leaves play the province is as it was");
        // Discarded with the battle: the resolution removes the Terrain and its bonuses.
        var h = e;
        for (var i = 0; i < 40 && h.State.Cards[hasty.Id].Zone == Zone.Battlefield; i++)
            Accept(h, h.QueryActions(h.State.PriorityPlayerId).First(x => x.Enabled && x.Command is not null && x.Type is "pass" or "declineReaction").Command!);
        Check(h.State.Cards[hasty.Id].Zone != Zone.Battlefield, "the battle resolved and the Terrain was discarded");
        Check(h.State.Players[0].Provinces[0].SourceBonuses.Count == 0, "with its bonuses");
        Check(h.State.Players[0].Provinces[0].Destroyed || ProvinceOf(h, 0, 0).Strength == start, "the province is back to its own strength (or fell in the battle)");
    }

    private static void ShiotomePlains()
    {
        var s = Table(Phase.Battle, 1);
        var cavalry = Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0); GiveKeyword(cavalry, "Cavalry");
        var infantry = Add(s, "training-lion-samurai", 0, Zone.Battlefield, province: 0);
        var elsewhere = Add(s, "training-crane-veteran", 1, Zone.Battlefield, province: 2);
        var home = Add(s, "training-water-personality", 0, Zone.Home);
        var follower = Add(s, "training-follower", 0, Zone.Attached, province: 0, parent: infantry.Id);
        var cavalryFollower = Add(s, "training-follower", 1, Zone.Attached, province: 0, parent: cavalry.Id); GiveKeyword(cavalryFollower, "Cavalry");
        var terrain = Add(s, Shiotome, 0, Zone.Battlefield, province: 0);
        var e = MatchEngine.FromTestState(s);
        var bare = Edit(e, st => st.Cards[terrain.Id].Zone = Zone.FateDiscard);
        Eq(Force(e, cavalry.Id), Force(bare, cavalry.Id) + 1, "a Cavalry Personality has +1F at its battlefield");
        Eq(Force(e, infantry.Id), Force(bare, infantry.Id) - 1, "an Infantry Personality -1F");
        Eq(Force(e, elsewhere.Id), Force(bare, elsewhere.Id), "nobody at another battlefield");
        Eq(Force(e, home.Id), Force(bare, home.Id), "nor at home");
        // Followers: at their host's battlefield, by their own keyword.
        Eq(e.CardForceForTest(follower.Id), bare.CardForceForTest(follower.Id) - 1, "an Infantry Follower -1F");
        Eq(e.CardForceForTest(cavalryFollower.Id), bare.CardForceForTest(cavalryFollower.Id) + 1, "a Cavalry Follower +1F");
        // Force is never below 0.
        var weak = Edit(e, st => st.Cards[infantry.Id].Modifiers.Add(new("test", "test", "Force", -Def(infantry).Force)));
        Eq(Force(weak, infantry.Id), 0, "and never below 0");
    }
}
