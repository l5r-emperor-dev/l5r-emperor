using static RegressionAssertions;
using System.Text.RegularExpressions;
using L5R.Core;

// "Actions that move Personalities to a battle may be played as Absent Battle actions by either player" (rules lead, 2026-09-19;
// docs/decisions/2026-09-19-battle-rulings-round-2.md, ruling 1). The flag is AbilityDefinition.MovesToBattle; every test reaches the
// abilities through QueryActions and the commands it offers.
internal static class BattleAbsentMovesTests
{
    private const string MoveStrategy = "training-move-battle-strategy", HomeStrategy = "training-move-home-strategy", MoveAbility = "training-move-to-battle", HomeAbility = "training-move-home";

    public static void Run(TestRunner runner)
    {
        (string Name, Action Test)[] tests = [
            ("Move-to-battle: every effect case that moves a Personality to a battlefield is on an ability marked MovesToBattle, and every marked ability has such a case (the flag is derived from the effect, not a hand-kept id list)", FlagMatchesEffectCases),
            ("Move-to-battle: the marked abilities are exactly the enumerated wired set", MarkedInventoryPinned),
            ("Empty battle: it is still fought -- passing is always offered to both players, and two passes resolve it", EmptyBattleIsStillFoughtAndPassable),
            ("Move-to-battle: with no unit anywhere, EITHER player may play a move-to-battle action from hand (Attacker and Defender), then the other may too; pass stays available", EitherPlayerWithoutPresence),
            ("Move-to-battle: an action that moves a Personality HOME is not one -- it keeps the ordinary presence rule, and only a unit at the battlefield enables it", HomeMoveNeedsPresence),
            ("Move-to-battle: every marked real card is offered, enabled, to a player with no unit at the battlefield (the ones the old id list missed included)", RealCardsOfferedWithoutPresence),
            ("Conditional moves (Michi, Takasho, Rikyou): with no enemy unit at the battlefield when they resolve they do nothing instead of being refused, so closing a reaction window never fails (issue #967)", ConditionalMoveFizzles),
            ("Issue #1378: Michi and Rikyou straighten only if they moved -- already at the battle the action is not offered, and if it resolves there (or the move is negated) nothing straightens", StraightenOnlyIfMoved),
            ("The Earth Flows: Defender only; the Attacker is shown disabled and rejected, and the attachment's wielder need not be at the battlefield", EarthFlowsDefenderOnly),
        ];
        runner.Run("battle-absent-moves", tests);
    }

    private static void Check(bool ok, string message = "Assertion failed") { if (!ok) throw new Exception(message); }
    private static void Eq<T>(T actual, T expected, string message = "Values differ") => Check(EqualityComparer<T>.Default.Equals(actual, expected), $"{message}: expected {expected}; got {actual}");

    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null, string? parent = null)
    {
        var c = new CardInstance { Id = $"am-{s.Cards.Count}", DefinitionId = def, OwnerId = owner, Zone = zone, FaceUp = zone != Zone.Hand, Bowed = bowed, ProvinceIndex = province, AttachedTo = parent };
        s.Cards.Add(c.Id, c);
        if (zone == Zone.Hand) s.Players[owner].Hand.Add(c.Id);
        return c;
    }

    // A battle at province 0 in its Combat Segment; attacker is ActivePlayerId; nobody has a unit there unless the test adds one.
    private static MatchState Battle(int attacker, int priority)
    {
        var s = MatchEngine.CreateEconomyScenario().State;
        s.Phase = Phase.Battle; s.ActivePlayerId = attacker; s.PriorityPlayerId = priority;
        s.CurrentBattleProvince = 0; s.UnresolvedBattlefields = [0];
        foreach (var p in s.Players) { foreach (var id in p.Hand.ToArray()) s.Cards.Remove(id); p.Hand.Clear(); }
        return s;
    }

    private static ActionOption? Offer(MatchEngine e, int player, string ability, string? card = null) =>
        e.QueryActions(player).FirstOrDefault(o => o.Type == "useAbility" && o.Command?.AbilityId == ability && (card is null || o.CardId == card));
    private static bool PassOffered(MatchEngine e, int player) => e.QueryActions(player).Any(o => o.Type == "pass" && o.Enabled);
    private static GameCommand Pass(MatchEngine e) => new("pass", e.State.PriorityPlayerId, e.Version);

    // ---- the flag is the effect ---------------------------------------------------------------------------------
    private static string[] IdsOfCase(string line) => Regex.Matches(line, "case \"([^\"]+)\"").Select(m => m.Groups[1].Value).ToArray();

    // The ability ids whose effect case (in RunAbilityEffects) moves a Personality to a battlefield.
    private static SortedSet<string> IdsMovingToABattlefield(out List<string[]> groups)
    {
        var path = Path.Combine(Support337.RepoRoot(), "src/L5R.Core/CardAbilities.cs");
        var lines = File.ReadAllLines(path);
        var start = Array.FindIndex(lines, l => l.Contains("private void RunAbilityEffects("));
        var end = Array.FindIndex(lines, start, l => l.Contains("private void CompleteAbilityResolution("));
        Check(start > 0 && end > start, "RunAbilityEffects located");
        groups = [];
        var found = new SortedSet<string>(StringComparer.Ordinal);
        for (var i = start; i < end; i++)
        {
            var moves = Regex.IsMatch(lines[i], @"\b(Try)?MoveToBattlefield\(") || Regex.IsMatch(lines[i], @"BringProvincePersonalityIntoPlay\([^;]*CurrentBattleProvince");
            if (!moves) continue;
            var caseLine = i;
            while (caseLine > start && !Regex.IsMatch(lines[caseLine], "^ {12}case \"")) caseLine--;
            var group = new List<string>();
            for (var j = caseLine; j >= start && Regex.IsMatch(lines[j], "^ {12}case \""); j--) group.AddRange(IdsOfCase(lines[j]));
            groups.Add(group.ToArray());
            foreach (var id in group) found.Add(id);
        }
        return found;
    }

    private static void FlagMatchesEffectCases()
    {
        var found = IdsMovingToABattlefield(out var groups);
        Check(groups.Count >= 12, "the scan found the effect cases (" + groups.Count + ")");
        // A move whose destination rule is "the current battlefield" (MoveDestinations.cs, issue #336) brings Personalities to the battle just as a direct
        // MoveToBattlefield case does, through ExecuteMove -- so it is scanned by its MoveSpec. (Predator's adjacent-battlefield move is not one: it takes units OUT
        // of the current battle, and its text requires him to be at it; see MoveDestinationTests.PredatorIsNotAbsent.)
        foreach (var (id, ability) in AbilityCatalog.All.Where(p => p.Value.Move?.Destination == MoveSpec.CurrentBattlefield)) { found.Add(id); groups.Add([id]); }
        foreach (var group in groups)
            Check(group.Any(id => AbilityCatalog.All[id].MovesToBattle), $"an effect that moves a Personality to a battlefield ({string.Join(",", group)}) is not on an ability marked MovesToBattle");
        // Strategy wave 117 (issue #674): Moments of Destiny and The Way of the World move their target in a feature file (WlStratACEffects.cs, TryMoveToBattlefield), not in RunAbilityEffects.
        found.UnionWith(["wlsac-moments-of-destiny", "wlsac-way-of-the-world", "w737-natsu-move"]); // + Natsu-Togumara's Guidance (issue #737, Wave737.cs): its Battle action moves a Personality of yours to the current battlefield.
        foreach (var flagged in AbilityCatalog.All.Where(p => p.Value.MovesToBattle).Select(p => p.Key))
            Check(found.Contains(flagged), $"{flagged} is marked MovesToBattle but no effect case moves a Personality to a battlefield");
    }

    private static void MarkedInventoryPinned()
    {
        // + shinoda-move (Emperor Edition Personality pass, issue #477 batch 2: Kuni Shinoda moves himself and an optional Crab Clan Personality to the current battlefield).
        var marked = string.Join(",", AbilityCatalog.All.Where(p => p.Value.MovesToBattle && !WlPersTornTests.MovesToBattleIds.Contains(p.Key)).Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal)); // issue #674: wlpt-ibara-oppose is asserted in WlPersTornTests
        // Issue #477 (Emperor Edition Personality pass, batch 3): tetsuo-move-attack -- Moto Tetsuo moves himself to the current battlefield.
        // + guided-by-honor-move (Emperor Edition remaining-cards pass, issue #492 group B: Guided by Honor moves its performing Paragon to the current battlefield).
        // + keep-of-dead-move (Emperor Edition Stronghold pass, issue #486 batch 1: Keep of the Dead moves its performing Commander to the current battlefield).
        // + rumors-travel-move (Emperor Edition remaining-cards pass, issue #492 group C: Rumors Travel's Battle half is Broken Alliance's text).
        // + light-of-justice-move (Emperor Edition remaining-cards pass, issue #492, group D: The Light of Justice moves its performing Magistrate to the current battlefield).
        // + blighted-region-move (Emperor Edition remaining-cards pass, issue #492 group F: Blighted Region's Defender-only move of a performing Personality to the current battlefield).
        // + moto-house-guard-attack (Emperor Edition remaining-cards pass, issue #492 group G: Moto House Guard moves its host Personality to the current battlefield).
        // + courage-mantis-move (Emperor Edition ruling pass R2, issue #492: The Courage of the Mantis moves its performing Mantis Clan Personality to the current battlefield).
        // + indecision-move (issue #501 mechanics group D -- tracked with issue #492's inventory: Indecision's Battle half moves its performing Personality to the current battlefield).
        // + promo-b-brave-new-world-move (Promotional-Celestial group B, strategy-wave-9201: A Brave New World moves its performing Personality to the current battlefield).
        // + pf-wyrmbone-move, pf-sled-move (issue #667, item-wave-46): Wyrmbone Katana moves its wielder back to the battlefield he was assigned to this phase (offered only with that record); Winter Sled's Reaction moves its wearer there after engaging (a Reaction, with enemy units at the battlefield). Neither can be offered by the no-presence rig below.
        // + w735-gensai-move, w735-gensai-attack (issue #735, Wave735.cs: Daidoji Gensai's Home Battle moves him from home to the current battlefield if he would be opposed; the attack variant then discards a card and attacks).
        // + w737-natsu-move (issue #737, Wave737.cs: Natsu-Togumara's Guidance, discard the Celestial: move your Personality to the current battlefield, straighten his unit if he moved).
        // + ancestors-steed-move, kinto-exp-move-battle (issue #672, primitive P16, TirelessHome.cs: My Ancestor's Steed moves its target Spirit, Shinjo Kinto - exp himself, to the current battlefield).

        Eq(marked, "ancestors-steed-move,blighted-region-move,broken-alliance-move,charge-into-danger-move,chukage-move,courage-mantis-move,determined-challenge-move,dislodge-the-foe,earth-flows-move,falling-leaf-strike,guided-by-honor-move,hawado-move-battlefield,heijin-move,help-shadows-move,houken-exp-straighten,indecision-move,intervening-spirit-move,intimidation-move,irezu-move,keep-of-dead-move,kinto-exp-move-battle,lesson-of-earth-move,light-of-justice-move,mai-move-force-penalty,michi-move,moto-house-guard-attack,moving-unmoving-approach,natsumi-move,natures-wrath-move,pe-closing-the-gap-to-battle,pe-suitengus-blessing-move,pf-sled-move,pf-wyrmbone-move,promo-b-brave-new-world-move,pronouncement-guilt-move,requesting-reinforcements-recruit,return-to-action-move,rikyou-move,rumors-travel-move,sanctuary-of-the-waves-move,shinoda-move,skipping-the-puddle-move,sound-of-thunder-move,sudden-movement-switch,takasho-move,tetsuo-move-attack,tf-camel-mounts-move,tf-typhoon-surge-move,tf-versatile-move,training-move-current,training-move-to-battle,trusting-instinct-move,w735-gensai-attack,w735-gensai-move,w737-natsu-move,wlsac-moments-of-destiny,wlsac-way-of-the-world,your-clan-needs-you");
        foreach (var (id, ability) in AbilityCatalog.All.Where(p => p.Value.MovesToBattle))
            Check(ability.Timing is "Battle" or "BattleOrOpen" || id is "pe-closing-the-gap-to-battle" or "pf-sled-move", $"{id}: a move to the battle is a Battle action");
    }

    // ---- an empty battle ---------------------------------------------------------------------------------------
    private static void EmptyBattleIsStillFoughtAndPassable()
    {
        var s = Battle(attacker: 1, priority: 0);
        var e = MatchEngine.FromTestState(s);
        Check(PassOffered(e, 0), "the Defender can pass in a battle with no unit at all");
        Accept(e, Pass(e));
        Check(PassOffered(e, 1), "and the Attacker can");
        Accept(e, Pass(e));
        Check(e.GetView(0).Events.Any(ev => ev.Type == "battleResolved"), "two passes resolved it: an empty battle is fought, not skipped");
        Eq(e.State.UnresolvedBattlefields.Contains(0), false);
    }

    // ---- either player, no presence ---------------------------------------------------------------------------
    private static void ConditionalMoveFizzles()
    {
        foreach (var ability in new[] { "michi-move", "takasho-move", "rikyou-move" })
        {
            var definition = CardCatalog.Cards.Values.First(c => !c.ScenarioOnly && c.Abilities?.Contains(ability) == true).Id;
            // Announced with nobody opposing: still refused (the rule is unchanged).
            var s = Battle(0, priority: 0);
            var mover = Add(s, definition, 0, Zone.Home);
            var e = MatchEngine.FromTestState(s);
            Reject(e, new GameCommand("useAbility", 0, e.Version, CardId: mover.Id, AbilityId: ability));
            // Announced while opposed, and the opposition has gone by the time it resolves (what a reaction window that closes later allows): resolution must do nothing and not throw,
            // because a refused command there would leave the player's only offered action, passing the window, refused for good.
            s = Battle(0, priority: 0);
            mover = Add(s, definition, 0, Zone.Home);
            e = MatchEngine.FromTestState(s); // no enemy unit at the battlefield any more
            var resolve = typeof(MatchEngine).GetMethod("ExecuteAbilityEffects", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            resolve.Invoke(e, [new GameCommand("useAbility", 0, e.Version, CardId: mover.Id, AbilityId: ability), false]);
            Eq(e.State.Cards[mover.Id].Zone, Zone.Home, $"{ability}: nothing moved");
            Check(e.State.Events.Any(ev => ev.Type == "abilityFizzled" && ev.CardId == mover.Id), $"{ability}: the fizzle is in the log");
        }
    }

    // "If he would be opposed, move him to the current battlefield. If he moved, straighten his unit." (Mirumoto Michi; Togashi Rikyou reads the same.) The bot used Michi's action bowed
    // at the battle he was already in, and he straightened without moving.
    private static void StraightenOnlyIfMoved()
    {
        foreach (var ability in new[] { "michi-move", "rikyou-move" })
        {
            var definition = CardCatalog.Cards.Values.First(c => !c.ScenarioOnly && c.Abilities?.Contains(ability) == true).Id;
            var s = Battle(0, priority: 0);
            var mover = Add(s, definition, 0, Zone.Battlefield, bowed: true, province: 0);
            Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
            var e = MatchEngine.FromTestState(s);
            Check(Offer(e, 0, ability, mover.Id) is not { Enabled: true }, $"{ability}: not offered while he is already at the current battlefield");
            Reject(e, new GameCommand("useAbility", 0, e.Version, CardId: mover.Id, AbilityId: ability));
            Check(e.State.Cards[mover.Id].Bowed, $"{ability}: the refused command straightened nobody");
            // Resolving there anyway (announced from elsewhere, then something else moved him in first) moves nothing, so nothing straightens.
            var resolve = typeof(MatchEngine).GetMethod("ExecuteAbilityEffects", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            resolve.Invoke(e, [new GameCommand("useAbility", 0, e.Version, CardId: mover.Id, AbilityId: ability), false]);
            Check(e.State.Cards[mover.Id] is { Bowed: true, Zone: Zone.Battlefield }, $"{ability}: he did not move, so he stays bowed");
            // From home he moves in and straightens (the printed case).
            s = Battle(0, priority: 0);
            mover = Add(s, definition, 0, Zone.Home, bowed: true);
            Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
            e = MatchEngine.FromTestState(s);
            Accept(e, Offer(e, 0, ability, mover.Id)!.Command!);
            Check(e.State.Cards[mover.Id] is { Bowed: false, Zone: Zone.Battlefield, ProvinceIndex: 0 }, $"{ability}: from home he moves in and straightens");
        }
    }

    private static void EitherPlayerWithoutPresence()
    {
        foreach (var attacker in new[] { 0, 1 })
        {
            var s = Battle(attacker, priority: attacker);
            var first = Add(s, "training-crane-samurai", attacker, Zone.Home); var second = Add(s, "training-lion-samurai", 1 - attacker, Zone.Home);
            var strategyA = Add(s, MoveStrategy, attacker, Zone.Hand); var strategyB = Add(s, MoveStrategy, 1 - attacker, Zone.Hand);
            Eq(s.Cards.Values.Count(c => c.Zone == Zone.Battlefield), 0, "precondition: no unit anywhere");
            var e = MatchEngine.FromTestState(s);
            foreach (var (player, strategy, mover) in new[] { (attacker, strategyA, first), (1 - attacker, strategyB, second) })
            {
                Eq(e.State.PriorityPlayerId, player);
                var offer = Offer(e, player, MoveAbility, strategy.Id);
                Check(offer is not null && offer.Enabled, $"player {player} (attacker {attacker}) is offered the move: {offer?.Reason}");
                Check(offer!.TargetIds!.Contains(mover.Id), "his own Personality at home is a target");
                Check(PassOffered(e, player), "and passing is still offered");
                Accept(e, offer.Command! with { TargetId = mover.Id });
                Eq(e.State.Cards[mover.Id].Zone, Zone.Battlefield); Eq(e.State.Cards[mover.Id].ProvinceIndex, (int?)0);
                Eq(e.State.Cards[strategy.Id].Zone, Zone.FateDiscard, "the Strategy was played");
            }
            Check(PassOffered(e, e.State.PriorityPlayerId), "both units are in; passing is offered");
        }
    }

    private static void HomeMoveNeedsPresence()
    {
        var s = Battle(attacker: 1, priority: 0);
        var mover = Add(s, "training-crane-samurai", 0, Zone.Home); var strategy = Add(s, HomeStrategy, 0, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        var offer = Offer(e, 0, HomeAbility, strategy.Id);
        Check(offer is null || !offer.Enabled, "a move HOME is not a move to the battle: without a unit at the battlefield it is not playable");
        if (offer is not null) Check((offer.Reason ?? "").Contains("unit"), "and the reason is the missing unit: " + offer.Reason);
        Reject(e, new("useAbility", 0, e.Version, CardId: strategy.Id, AbilityId: HomeAbility, TargetId: mover.Id));
        // With a unit at the battlefield the same action is legal, so it is the presence rule that stopped it above.
        var s2 = Battle(attacker: 1, priority: 0);
        var mover2 = Add(s2, "training-crane-samurai", 0, Zone.Home); var strategy2 = Add(s2, HomeStrategy, 0, Zone.Hand); Add(s2, "training-crane-veteran", 0, Zone.Battlefield, province: 0);
        var e2 = MatchEngine.FromTestState(s2);
        var offer2 = Offer(e2, 0, HomeAbility, strategy2.Id);
        Check(offer2 is { Enabled: true }, "with a unit there it is playable: " + offer2?.Reason);
        Accept(e2, offer2!.Command! with { TargetId = mover2.Id });
    }

    // ---- the real cards -------------------------------------------------------------------------------------------
    private static string DefinitionWith(string ability) =>
        CardCatalog.Cards.Values.Where(c => !c.ScenarioOnly && c.Abilities?.Contains(ability) == true).Select(c => c.Id).First();

    // The acting player has a Personality (and a Water Shugenja, for Sanctuary of the Waves) at home and NO unit at the battlefield, where the enemy has a unit.
    private static (MatchState S, CardInstance Card) RigFor(string ability, int actor, bool actorAttacks = false)
    {
        var attacker = actorAttacks ? actor : 1 - actor;
        var s = Battle(attacker, priority: actor);
        var definition = CardCatalog.Get(DefinitionWith(ability));
        Add(s, "training-lion-veteran", 1 - actor, Zone.Battlefield, province: 0);
        var water = CardCatalog.Cards.Values.First(c => c.Type == CardType.Personality && !c.ScenarioOnly && c.Keywords?.Contains("Water") == true && c.Keywords.Contains("Shugenja"));
        var host = Add(s, water.Id, actor, Zone.Home);
        var maiden = Add(s, "training-crane-veteran", actor, Zone.Home); if (ability == "sound-of-thunder-move") maiden.GrantedKeywords.Add(new("Battle Maiden", "test-fixture", GrantDuration.Permanent));
        if (ability == "natures-wrath-move") Add(s, "training-nonhuman-personality", actor, Zone.Home); // Nature's Wrath (issue #453 batch 5) targets "your Nonhuman Personality"
        // Yogo Heijin (issue #453, batch 3): his own second slot needs a Courtier -- the same Personality already sitting at home for every other rig.
        if (ability == "heijin-move") maiden.GrantedKeywords.Add(new("Courtier", "test-fixture", GrantDuration.Permanent));
        // Bayushi Irezu (issue #458): his own target is "another target Scorpion Clan Personality you control" -- neither fixture already at home carries the keyword.
        if (ability == "irezu-move") Add(s, "training-scorpion-veteran", actor, Zone.Home);
        // Embers of War pass, batch 3 (issue #460): these three move-to-battle abilities each name a keyword-gated Performer (Ninja/Kensai/Magistrate) --
        // neither fixture already at home carries it, so the "maiden" fixture is granted whichever one the ability needs.
        if (ability == "help-shadows-move") maiden.GrantedKeywords.Add(new("Ninja", "test-fixture", GrantDuration.Permanent));
        if (ability == "moving-unmoving-approach") maiden.GrantedKeywords.Add(new("Kensai", "test-fixture", GrantDuration.Permanent));
        if (ability == "pronouncement-guilt-move") maiden.GrantedKeywords.Add(new("Magistrate", "test-fixture", GrantDuration.Permanent));
        // Forgotten Legacy pass, batch 4 (issue #467): Intimidation's Berserker performer, and its target -- another player's Personality NOT at the current battlefield.
        if (ability == "intimidation-move") { maiden.GrantedKeywords.Add(new("Berserker", "test-fixture", GrantDuration.Permanent)); Add(s, "training-lion-samurai", 1 - actor, Zone.Home); }
        // The Shadow's Embrace pass, batch 4 (issue #476): The Lesson of Earth's Monk performer (from home: an Absent move-to-battle action), and Sudden Movement's
        // two Personalities of one player at different locations -- the enemy's at the battlefield and another of his at home.
        // Emperor Edition remaining-cards pass, group A (issue #492): Falling Leaf Strike's performing Monk moves himself to the battle, from home.
        if (ability is "lesson-of-earth-move" or "falling-leaf-strike") maiden.GrantedKeywords.Add(new("Monk", "test-fixture", GrantDuration.Permanent));
        if (ability == "sudden-movement-switch") Add(s, "training-lion-samurai", 1 - actor, Zone.Home);
        // Emperor Edition Stronghold pass (issue #486, batch 1): Keep of the Dead's performing Commander (from home: an Absent move-to-battle action).
        if (ability == "keep-of-dead-move") maiden.GrantedKeywords.Add(new("Commander", "test-fixture", GrantDuration.Permanent));
        // Emperor Edition remaining-cards pass (issue #492, group B): Guided by Honor's performing unbowed Paragon (from home: an Absent move-to-battle action).
        if (ability == "guided-by-honor-move") maiden.GrantedKeywords.Add(new("Paragon", "test-fixture", GrantDuration.Permanent));
        // Emperor Edition remaining-cards pass (issue #492, group D): The Light of Justice's performing Magistrate (from home: an Absent move-to-battle action).
        if (ability == "light-of-justice-move") maiden.GrantedKeywords.Add(new("Magistrate", "test-fixture", GrantDuration.Permanent));
        // The Courage of the Mantis (issue #492, ruling pass R2): "your performing unbowed Mantis Clan Personality" moves to the battle from home (an Absent move-to-battle action).
        if (ability == "courage-mantis-move") Add(s, "training-moshi-ikako", actor, Zone.Home);
        // My Ancestor's Steed (issue #672, primitive P16): "your target Spirit Personality at any location" -- the Personality at home is a Spirit.
        if (ability == "ancestors-steed-move") maiden.GrantedKeywords.Add(new("Spirit", "test-fixture", GrantDuration.Permanent));
        CardInstance card;
        // A Stronghold is the player's own from the start of the match: the card is the actor's Stronghold, made this definition.
        if (definition.Type == CardType.Stronghold) { card = s.Cards[s.Players[actor].StrongholdId]; card.DefinitionId = definition.Id; }
        else if (definition.Type == CardType.Personality) card = Add(s, definition.Id, actor, Zone.Home, bowed: ability is "hawado-move-battlefield" or "houken-exp-straighten");
        else if (definition.Type == CardType.Spell) card = Add(s, definition.Id, actor, Zone.Attached, parent: host.Id);
        // A Celestial acts from play (issue #653: Suitengu's Blessing).
        else if (definition.Type == CardType.Celestial) card = Add(s, definition.Id, actor, Zone.Celestial);
        // A Kata's action is taken from play, where it sits at the right of home.
        else if (ability == "skipping-the-puddle-move") card = Add(s, definition.Id, actor, Zone.Home);
        else card = Add(s, definition.Id, actor, Zone.Hand);
        Add(s, "training-lion-samurai", actor, Zone.DynastyDiscard);
        // A Brave New World (Promotional-Celestial group B): "discard a card" is a cost -- another card of the hand than the Strategy.
        if (ability == "promo-b-brave-new-world-move") Add(s, "training-lion-samurai", actor, Zone.Hand);
        // Kuni Shinoda (Emperor Edition Personality pass, issue #477 batch 2): "If any enemy units are at the current battlefield and Shinoda is at another battlefield" -- he stands at
        // battlefield 1 (the actor still has no unit at the current one) and an enemy unit stands at the current one.
        if (ability == "shinoda-move") { s.UnresolvedBattlefields = [0, 1]; card.Zone = Zone.Battlefield; card.ProvinceIndex = 1; Add(s, "training-lion-samurai", 1 - actor, Zone.Battlefield, province: 0); }
        // Dislodge the Foe (issue #264): the performing Tacticians stand at ANOTHER battlefield, with the Personality who opposes them there.
        if (ability == "dislodge-the-foe") { s.UnresolvedBattlefields = [0, 1]; Add(s, "training-tactician", actor, Zone.Battlefield, province: 1); Add(s, "training-lion-samurai", 1 - actor, Zone.Battlefield, province: 1); }
        return (s, card);
    }

    private static void RealCardsOfferedWithoutPresence()
    {
        var failures = new List<string>();
        // Requesting Reinforcements (Seeds of Decay pass, issue #453) is performed by "your performing Scout" AT the battlefield (bowed as its cost), so its acting player always
        // has a unit there: the no-presence position this test rigs cannot arise for it. It is still marked (its effect brings a Personality to the battle).
        // Moto Tetsuo (issue #477, Emperor Edition Personality pass, batch 3) prints "If you control any Cavalry units at the current battlefield:" before its colon, so its acting player always
        // has a unit there (a Cavalry one): the no-presence position this test rigs cannot arise for it. It is still marked (its effect moves Tetsuo, who is at home, to the battle).
        // Blighted Region (issue #492, group F) is a Region's action that names a performing Personality and is the Defender's alone (taken with no unit at the battlefield, Absent); it needs its own
        // rig (a Region attached to a province and a performer), and emperor-remaining-F's BlightedRegionMove proves it is offered to the Defender with no unit there.
        // Moto House Guard (issue #492 group G) prints "If any enemy units are at the current battlefield:" before its colon: its actor needs the enemy there (the rig has none), not a unit of his own -- still marked.
        // Determined Challenge (issue #622) is performed by "your performing unbowed attacking Personality" AT the battlefield, so its acting player always has a unit there (IvoryMovementTests proves it is offered with a target at home). Still marked.
        // Daidoji Gensai's attack variant (issue #735) discards a card from the hand as a cost, and needs the enemy at the battlefield (the rig has neither): Wave735Tests proves it is offered from home with no unit of his own there, and w735-gensai-move (the same move, no discard) is proven here. Still marked.
        // Closing the Gap (issue #653) is a Reaction after an action that moved a Personality, so a battle with no unit of the actor's is not the position it arises in (PromoEmperorFate tests prove it); still marked.
        // Camel Mounts and Versatile Blade (issue #622, TfGear.cs): "if it would be opposed there" -- their actor needs the enemy at the battlefield (the rig has none) and the unit away from it; both are still marked.
        foreach (var ability in AbilityCatalog.All.Where(p => p.Value.MovesToBattle && !p.Key.StartsWith("training-") && p.Key != "requesting-reinforcements-recruit" && p.Key != "pe-closing-the-gap-to-battle" && p.Key != "tetsuo-move-attack" && p.Key != "moto-house-guard-attack" && p.Key != "blighted-region-move" && p.Key != "determined-challenge-move" && p.Key != "tf-camel-mounts-move" && p.Key != "tf-versatile-move" && p.Key != "pf-wyrmbone-move" && p.Key != "pf-sled-move" && p.Key != "w735-gensai-attack").Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal))
        {
            var offeredTo = new List<int>();
            var reasons = new List<string>();
            foreach (var actor in new[] { 0, 1 })
            {
                var (s, card) = RigFor(ability, actor);
                var e = MatchEngine.FromTestState(s);
                Eq(s.Cards.Values.Count(c => c.OwnerId == actor && c.Zone == Zone.Battlefield && c.ProvinceIndex == 0), 0, "precondition: the actor has no unit at the battlefield");
                var offer = Offer(e, actor, ability, card.Id);
                if (offer is { Enabled: true }) offeredTo.Add(actor); else reasons.Add($"player {actor}: {(offer is null ? "not offered" : offer.Reason)}");
            }
            if (offeredTo.Count == 0) failures.Add($"{ability} ({string.Join("; ", reasons)})");
        }
        Check(failures.Count == 0, "not offered to a player with no unit at the battlefield: " + string.Join(" | ", failures));
    }

    private static void EarthFlowsDefenderOnly()
    {
        var earthFlows = DefinitionWith("earth-flows-move");
        foreach (var (actor, allowed) in new[] { (0, true), (1, true), (0, false), (1, false) })
        {
            var (s, card) = RigFor("earth-flows-move", actor, actorAttacks: !allowed);
            var mover = s.Cards.Values.First(c => c.OwnerId == actor && c.Zone == Zone.Home && CardCatalog.Get(c.DefinitionId).Type == CardType.Personality && c.Id != card.AttachedTo);
            Eq(card.DefinitionId, earthFlows);
            var e = MatchEngine.FromTestState(s);
            var offer = Offer(e, actor, "earth-flows-move", card.Id);
            Eq(offer is { Enabled: true }, allowed, $"player {actor} is the {(allowed ? "Defender" : "Attacker")}: " + offer?.Reason);
            if (allowed)
            {
                Check(offer!.TargetIds!.Contains(mover.Id), "any Personality is a target, home ones included");
                Accept(e, offer.Command! with { TargetId = mover.Id });
                Eq(e.State.Cards[mover.Id].Zone, Zone.Battlefield);
            }
            else Reject(e, new("useAbility", actor, e.Version, CardId: card.Id, AbilityId: "earth-flows-move", TargetId: mover.Id));
        }
    }
}
