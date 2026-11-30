using L5R.Core;
using static RegressionAssertions;
using static Batch336Support;

// Issue #1380: a Reaction that answers what an action did to particular cards names those cards (ActionOption.Focus, src/L5R.Core/ReactionFocus.cs). Each case opens the real window with the
// real card through ordinary play, on a table crowded with decoys the action did not touch (other Personalities of both players, home and battlefield, some bowed; Rings, Followers and dead
// Personalities where the printed target reaches them), then reads the reacting player's enabled options: the pane's words, the affected card pre-selected first, no decoy marked affected, and
// the first choice's ready command accepted with its printed effect on the affected card.
internal static class ReactionFocusTests
{
    public static void Run(TestRunner runner) => runner.Run("reaction-focus", [
        ("Moving Personality (Request Authorization, the reported game): the opponent moves ONE Personality to the battle (Broken Alliance) among eight others in play; the mover is the pre-selected choice, the others are listed after, and the first choice keeps him home", RequestAuthorizationOneMover),
        ("Moving Personality, two movers (Pearl-Encrusted Staff vs an action that moves its source and its target home): both movers are affected and listed first, decoys after; the first choice keeps the source at the battle", PearlStaffTwoMovers),
        ("Straightening Personality (Tamori Tamoko vs a Battle action straightening a bowed Personality): 'Select a straightening Personality', the one being straightened; he stays bowed", TamokoStraightening),
        ("Moved Personality (Erosion): after an action moved one Personality to the battle, he is the pre-selected choice and takes -4F", ErosionMoved),
        ("Destroyed Personality (The Empress' Address, after an action and after a battle): the Personality just destroyed is pre-selected ahead of the other dead Personalities, and comes back home", EmpressAddressDestroyed),
        ("Destroyed Follower (The Tachikaze): the Follower the action destroyed is pre-selected ahead of another Follower already in the discard pile, and goes under the Holding", TachikazeDestroyedFollower),
        ("Bowed Personality (Togashi Hizumi): the Personality the action bowed is pre-selected ahead of the Personalities that were already bowed; his next straightening is negated", HizumiBowed),
        ("Bowed Ring (Centering the Soul): 'Select your bowed Ring', the Ring the action bowed first; an already-bowed Ring and the opponent's are not affected; it straightens", CenteringBowedRing),
        ("Targeted Follower (Hida Mochitoko): 'Select your targeted Follower', the one the action targets; the other Followers are not affected; the bow is negated", MochitokoTargetedFollower),
        ("Targeted card (Champion of Thunder): the unit's card the action targets is pre-selected; the bow on it is negated", ChampionTargetedCard),
        ("Dueling Personality (He's Mine!): 'Select your dueling Personality', the challenged Personality; a Samurai takes his place", HesMineDueling),
        ("Performing Personality (An Insult Answered): 'Select a performing Personality', the action's performer; the Duelist challenges him", InsultAnsweredPerformer),
        ("Every Focus ability is a wired Reaction used by at least one deck-playable card", FocusAbilitiesAreWiredReactions),
        ("Moving Personality, every move-to-battle ability: Request Authorization marks as moving exactly the Personalities the action really moves to the current battlefield (the engine resolves a copy to find them; Michi, The Earth Flows, Charge into Danger name their movers only in their effects)", EveryMoveToBattleAbility),
    ]);

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);
    private static void Eq<T>(T actual, T expected, string message = "Values differ") => Batch336Support.Eq(actual, expected, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null, string? parent = null) => Batch336Support.Add(s, def, owner, zone, bowed, province, parent);
    private static CardInstance Kw(CardInstance card, params string[] keywords) { foreach (var k in keywords) card.GrantedKeywords.Add(new(k, "test-fixture", GrantDuration.Permanent)); return card; }

    // The deck-playable card that prints the ability (the real card, not a training fixture).
    private static string Def(string ability, string? name = null) =>
        CardCatalog.PlayableFromDecks.Where(c => (name is null || c.Name == name) && (c.Abilities ?? []).Contains(ability)).Select(c => c.Id).OrderBy(i => i, StringComparer.Ordinal).First();

    // Six Personalities nobody's action touches: both players, home and the battlefield (province 0), some bowed.
    private static string[] Crowd(MatchState s, bool battlefield = true)
    {
        var ids = new List<string>
        {
            Add(s, "training-crane-veteran", 0, Zone.Home).Id,
            Add(s, "training-crane-samurai", 0, Zone.Home, bowed: true).Id,
            Add(s, "training-lion-veteran", 1, Zone.Home).Id,
            Add(s, "training-lion-samurai", 1, Zone.Home, bowed: true).Id,
        };
        if (battlefield)
        {
            ids.Add(Add(s, "training-crane-veteran", 0, Zone.Battlefield, province: 0).Id);
            ids.Add(Add(s, "training-lion-veteran", 1, Zone.Battlefield, bowed: true, province: 0).Id);
        }
        else
        {
            ids.Add(Add(s, "training-crane-veteran", 0, Zone.Home, bowed: true).Id);
            ids.Add(Add(s, "training-lion-veteran", 1, Zone.Home).Id);
        }
        return [.. ids];
    }

    private static void Decline(MatchEngine e) => Accept(e, new GameCommand("declineReaction", e.State.PriorityPlayerId, e.Version));
    private static void GiveFirst(MatchEngine e, int player) { if (e.State.PendingChoice is not null && e.State.PriorityPlayerId != player) Decline(e); }
    private static void Settle(MatchEngine e) { for (var i = 0; i < 20 && e.State.PendingChoice is not null; i++) Decline(e); }

    private static string Describe(ReactionFocusView? f) => f is null ? "Focus=null" : $"Focus '{f.Prompt}' [{string.Join(", ", f.Choices.Select(c => c.CardId + (c.Affected ? "*" : "") + "->" + c.Command.TargetId))}]";
    private static string Dump(IEnumerable<ActionOption> options) =>
        string.Join(" | ", options.Select(o => $"{o.Type}:{o.Label}[{(o.Enabled ? "on" : "off")}] card={o.CardId} ability={o.Command?.AbilityId} target={o.Command?.TargetId} performer={o.Command?.PerformerId} targets=[{string.Join(",", o.TargetIds ?? [])}] {Describe(o.Focus)}"));

    // The Focus every enabled option of the ability carries (one view per card and ability), or a failure printing the whole listing.
    private static ReactionFocusView FocusOf(MatchEngine e, int player, string ability, string cardId)
    {
        var all = e.QueryActions(player);
        var mine = all.Where(o => o.Enabled && o.CardId == cardId && o.Command?.AbilityId == ability).ToArray();
        Check(mine.Length > 0, $"{ability} on {cardId} is not offered enabled to player {player} (window {e.State.PendingChoice?.Type}, priority {e.State.PriorityPlayerId}): {Dump(all)}");
        Check(mine.All(o => o.Focus is not null), $"{ability}: an enabled option carries no Focus: {Dump(mine)}");
        Check(mine.All(o => ReferenceEquals(o.Focus, mine[0].Focus)), $"{ability}: the options of one card disagree on the Focus: {Dump(mine)}");
        Check(all.Where(o => o.Command?.AbilityId != ability).All(o => o.Focus is null || o.Command?.AbilityId is { } other && MatchEngine.ReactionFocusAbilityIds.Contains(other)), "only a Focus ability's option carries a Focus");
        return mine[0].Focus!;
    }

    // The pane's words; the affected choices are exactly `affected`, listed before every other choice, `first` pre-selected; no decoy is affected; every choice's command is the reacting
    // player's play of that ability on that card. `wider`: the printed target reaches more than the affected cards, so other legal choices follow.
    private static void Expect(ReactionFocusView f, int player, string ability, string cardId, string prompt, string first, string[] affected, string[] decoys, bool wider)
    {
        var shown = Describe(f);
        Eq(f.Prompt, prompt, "the pane's words; " + shown);
        Eq(f.Choices[0].CardId, first, "the pre-selected (first) choice; " + shown);
        Check(f.Choices[0].Affected, "the pre-selected choice is an affected card; " + shown);
        var marked = f.Choices.Where(c => c.Affected).Select(c => c.CardId).ToArray();
        Check(marked.Order(StringComparer.Ordinal).SequenceEqual(affected.Order(StringComparer.Ordinal)), $"the affected choices are exactly {string.Join(",", affected)}; " + shown);
        Check(f.Choices.Take(marked.Length).All(c => c.Affected), "every affected choice comes before every other one; " + shown);
        Check(!f.Choices.Any(c => c.Affected && decoys.Contains(c.CardId)), "no decoy is marked affected; " + shown);
        Check(f.Choices.Select(c => c.CardId).Distinct().Count() == f.Choices.Length, "a card is one choice; " + shown);
        Check(f.Choices.All(c => c.Command.AbilityId == ability && c.Command.PlayerId == player && c.Command.CardId == cardId), "each choice is a ready play of the ability; " + shown);
        if (wider) Check(f.Choices.Any(c => !c.Affected && decoys.Contains(c.CardId)), "the printed target reaches the decoys too, listed after the affected cards; " + shown);
    }

    // ---- moving Personality ---------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private const string RequestAuthorization = "oracle-l5r-6265";

    private static void RequestAuthorizationOneMover()
    {
        // Player 1 attacks province 0; player 0 defends and holds Request Authorization. Player 1 moves ONE Personality from home to the battle; six other Personalities are in play.
        var s = Table(Phase.Battle, 1); s.PriorityPlayerId = 1;
        var card = Add(s, RequestAuthorization, 0, Zone.Hand);
        var defender = Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0);
        var attacker = Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        var decoys = Crowd(s).Concat([defender.Id, attacker.Id]).ToArray();
        var mover = Add(s, "training-lion-samurai", 1, Zone.Home);
        var strategy = Add(s, Def("broken-alliance-move"), 1, Zone.Hand); // Broken Alliance: "choose your performing Personality: Move him there"
        var e = MatchEngine.FromTestState(s);
        Accept(e, Enabled(e, 1, "broken-alliance-move", strategy.Id, mover.Id).Command!);
        Eq(e.State.PendingChoice?.Type, "beforeActionReaction", "the move to the battle is held");
        GiveFirst(e, 0);
        var raw = Options(e, 0, EmperorP3Abilities.RequestNegate, card.Id).Where(o => o.Enabled).SelectMany(o => o.TargetIds ?? (o.Command?.TargetId is { } t ? [t] : [])).Distinct().ToArray();
        Check(raw.Length >= 9 && raw[0] != mover.Id, "the printed target lists every Personality in play, the mover not first (the reported game): " + string.Join(",", raw));
        var f = FocusOf(e, 0, EmperorP3Abilities.RequestNegate, card.Id);
        Expect(f, 0, EmperorP3Abilities.RequestNegate, card.Id, "Select a moving Personality", mover.Id, [mover.Id], decoys, wider: true);
        Accept(e, f.Choices[0].Command);
        Settle(e);
        Eq(e.State.Cards[mover.Id].Zone, Zone.Home, "his movement to the battle was negated");
        Eq(e.State.Cards[card.Id].Zone, Zone.FateDiscard, "Request Authorization is spent");
    }

    private static void PearlStaffTwoMovers()
    {
        const string ability = "pe-pearl-negate-movement";
        var s = Table(Phase.Battle, 1); s.PriorityPlayerId = 1;
        var holder = Kw(Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0), "Spider Clan");
        var staff = Add(s, Def(ability), 0, Zone.Attached, province: 0, parent: holder.Id);
        var decoys = Crowd(s).Append(holder.Id).ToArray();
        var victim = Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0);
        var mover = Add(s, "training-move-source", 1, Zone.Battlefield, province: 0);
        var e = MatchEngine.FromTestState(s);
        Accept(e, Offer(e, 1, "training-move-both-home", mover.Id, victim.Id));
        Eq(e.State.PendingChoice?.Type, "beforeActionReaction", "the move of both is held");
        GiveFirst(e, 0);
        var f = FocusOf(e, 0, ability, staff.Id);
        Expect(f, 0, ability, staff.Id, "Select a moving Personality", mover.Id, [mover.Id, victim.Id], decoys, wider: true);
        Eq(f.Choices[1].CardId, victim.Id, "the second mover is the second choice; " + Describe(f));
        Accept(e, f.Choices[0].Command);
        Settle(e);
        Eq(e.State.Cards[mover.Id].Zone, Zone.Battlefield, "the first choice negated the source's own movement");
        Eq(e.State.Cards[victim.Id].Zone, Zone.Home, "the other mover still went home");
    }

    // ---- straightening Personality --------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void TamokoStraightening()
    {
        const string ability = "tamoko-negate";
        var s = Table(Phase.Battle, 1); s.PriorityPlayerId = 1;
        var tamoko = Add(s, Def(ability), 0, Zone.Battlefield, province: 0); // a Reaction in a battle needs its Personality at the battlefield (#1133)
        var decoys = Crowd(s);
        var straightener = Add(s, "training-battle-straightener", 1, Zone.Battlefield, province: 0);
        var target = Add(s, "training-lion-samurai", 1, Zone.Battlefield, bowed: true, province: 0);
        var e = MatchEngine.FromTestState(s);
        Accept(e, Offer(e, 1, "training-straighten-at-battle", straightener.Id, target.Id));
        Eq(e.State.PendingChoice?.Type, "beforeActionReaction", "the straightening is held");
        GiveFirst(e, 0);
        var f = FocusOf(e, 0, ability, tamoko.Id);
        Expect(f, 0, ability, tamoko.Id, "Select a straightening Personality", target.Id, [target.Id], decoys.Append(straightener.Id).ToArray(), wider: false);
        Eq(f.Role, "straightening");
        Accept(e, f.Choices[0].Command);
        Settle(e);
        Check(e.State.Cards[target.Id].Bowed, "his straightening was negated: he is still bowed");
    }

    // ---- moved Personality ----------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void ErosionMoved()
    {
        var ability = EmperorP3Abilities.ErosionWeaken;
        var s = Table(Phase.Battle, 1);
        var shugenja = Kw(Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0), "Shugenja", "Water");
        var erosion = Add(s, Def(ability), 0, Zone.Attached, province: 0, parent: shugenja.Id);
        var attacker = Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        var decoys = Crowd(s).Concat([shugenja.Id, attacker.Id]).ToArray();
        var mover = Add(s, "training-lion-samurai", 1, Zone.Home);
        var strategy = Add(s, "training-move-battle-strategy", 1, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        Accept(e, Offer(e, 1, "training-move-to-battle", strategy.Id, mover.Id));
        for (var i = 0; i < 10 && e.State.PendingChoice is { Type: not "afterActionResolvedReaction" }; i++) Decline(e);
        Eq(e.State.PendingChoice?.Type, "afterActionResolvedReaction", "the move resolved and the after-action window opened");
        GiveFirst(e, 0);
        var f = FocusOf(e, 0, ability, erosion.Id);
        Expect(f, 0, ability, erosion.Id, "Select a moved Personality", mover.Id, [mover.Id], decoys, wider: false);
        Accept(e, f.Choices[0].Command);
        Eq(e.State.Cards[mover.Id].Modifiers.Where(m => m.Stat == "Force").Sum(m => m.Amount), -4, "the moved Personality has -4F");
    }

    // ---- destroyed Personality ------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private const string EmpressAddress = "oracle-l5r-8059";

    private static void EmpressAddressDestroyed()
    {
        // After an action: another player's Ranged Attack destroys a defending Personality; two other dead Crane Personalities are in the discard pile.
        var s = Table(Phase.Battle, 1); s.PriorityPlayerId = 1;
        var card = Add(s, EmpressAddress, 0, Zone.Hand);
        var courtier = Kw(Add(s, "training-crane-courtier", 0, Zone.Home), "Courtier");
        var decoys = Crowd(s).ToList();
        var deadBefore = Add(s, "training-crane-veteran", 0, Zone.Dead); decoys.Add(deadBefore.Id);
        decoys.Add(Add(s, "training-crane-veteran", 0, Zone.Dead).Id);
        var archer = Add(s, "training-followed-attacker", 1, Zone.Battlefield, province: 0);
        var lost = Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0); // Force 3: a Ranged 3 Attack destroys him
        var e = MatchEngine.FromTestState(s);
        Accept(e, Offer(e, 1, "training-followed-recon-attack", archer.Id, lost.Id));
        Eq(e.State.Cards[lost.Id].Zone, Zone.Dead, "the Ranged Attack destroyed him");
        for (var i = 0; i < 10 && e.State.PendingChoice is not null && !CanUse(e, 0, "empress-address-action", card.Id); i++) Decline(e);
        var f = FocusOf(e, 0, "empress-address-action", card.Id);
        Expect(f, 0, "empress-address-action", card.Id, "Select your destroyed Personality", lost.Id, [lost.Id], [.. decoys], wider: true);
        Accept(e, f.Choices[0].Command);
        Eq(e.State.Cards[lost.Id].Zone, Zone.Home, "the Personality just destroyed is brought back home");
        Check(e.State.Cards[courtier.Id].Bowed && e.State.Cards[deadBefore.Id].Zone == Zone.Dead, "the Courtier bowed; the other dead Personality stays dead");

        // After a battle: the Attacker wins and destroys the defender; a Personality destroyed earlier is in the discard pile.
        var b = Table(Phase.Battle, 1); b.PriorityPlayerId = 0;
        var card2 = Add(b, EmpressAddress, 0, Zone.Hand);
        var empress = Kw(Add(b, "training-crane-courtier", 0, Zone.Home), "Empress");
        var bDecoys = Crowd(b, battlefield: false).ToList();
        var defender = Add(b, "training-crane-samurai", 0, Zone.Battlefield, province: 0);
        Add(b, "training-lion-veteran", 1, Zone.Battlefield, province: 0);
        bDecoys.Add(Add(b, "training-crane-veteran", 0, Zone.Dead).Id);
        var e2 = MatchEngine.FromTestState(b);
        for (var i = 0; i < 60 && !CanUse(e2, 0, "empress-address-battle", card2.Id); i++)
        {
            var actor = e2.State.PendingChoice?.PlayerId is { } p && e2.State.PendingChoice.Type != "afterResolutionReaction" ? p : e2.State.PriorityPlayerId;
            var pass = new[] { e2.State.PriorityPlayerId, actor }.SelectMany(x => e2.QueryActions(x)).FirstOrDefault(a => a.Enabled && a.Command is not null && a.Type is "pass" or "declineReaction");
            Check(pass is not null, $"nothing to pass with in {e2.State.Phase} ({e2.State.PendingChoice?.Type})");
            Accept(e2, pass!.Command!);
        }
        Eq(e2.State.Cards[defender.Id].Zone, Zone.Dead, "the defender died in the resolution");
        var f2 = FocusOf(e2, 0, "empress-address-battle", card2.Id);
        Expect(f2, 0, "empress-address-battle", card2.Id, "Select your destroyed Personality", defender.Id, [defender.Id], [.. bDecoys], wider: true);
        Accept(e2, f2.Choices[0].Command);
        Check(e2.State.Cards[defender.Id].Zone == Zone.Home && e2.State.Cards[empress.Id].Bowed, "the defender destroyed in the battle is back home; the Empress bowed");
    }

    // ---- destroyed Follower ---------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void TachikazeDestroyedFollower()
    {
        const string ability = "w739-tachikaze-collect";
        var s = Table(Phase.Action, 0);
        var tachikaze = Add(s, Def(ability), 0, Zone.Home);
        var decoys = Crowd(s, battlefield: false).ToList();
        var fudo = Kw(Add(s, "training-crane-samurai", 0, Zone.Home), "Fudo");
        var furugaro = Add(s, Def("furugaro-charge"), 0, Zone.Attached, parent: fudo.Id);
        decoys.Add(Add(s, "training-follower", 0, Zone.FateDiscard).Id); // a Follower already in the discard pile
        var host = Add(s, "training-crane-veteran", 0, Zone.Home);
        decoys.Add(Add(s, "training-follower", 0, Zone.Attached, parent: host.Id).Id); // a Follower in play
        var e = MatchEngine.FromTestState(s);
        Accept(e, Offer(e, 0, "furugaro-charge", furugaro.Id, fudo.Id));
        Eq(e.State.PendingChoice?.Type, "afterActionResolvedReaction", "the action resolved and the after-action window opened");
        GiveFirst(e, 0);
        var f = FocusOf(e, 0, ability, tachikaze.Id);
        Expect(f, 0, ability, tachikaze.Id, "Select your destroyed Follower", furugaro.Id, [furugaro.Id], [.. decoys], wider: false);
        Accept(e, f.Choices[0].Command);
        Eq(e.State.Cards[furugaro.Id].Zone, Zone.Underneath, "the destroyed Follower is under the Tachikaze");
    }

    // ---- bowed Personality ----------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void HizumiBowed()
    {
        const string ability = "hizumi-negate-straighten";
        var s = Table(Phase.Battle, 0); s.PriorityPlayerId = 0;
        var bower = Add(s, "training-battle-bower", 0, Zone.Battlefield, province: 0);
        var hizumi = Add(s, Def(ability), 1, Zone.Battlefield, province: 0);
        var decoys = Crowd(s).Concat([bower.Id, hizumi.Id]).ToArray();
        var bowed = Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0);
        var e = MatchEngine.FromTestState(s);
        Accept(e, Offer(e, 0, "training-bow-at-battle", bower.Id, bowed.Id));
        Eq(e.State.PendingChoice?.Type, "bowReaction", "the bow opened its window");
        GiveFirst(e, 1);
        var f = FocusOf(e, 1, ability, hizumi.Id);
        Expect(f, 1, ability, hizumi.Id, "Select your bowed Personality", bowed.Id, [bowed.Id], decoys, wider: false);
        Accept(e, f.Choices[0].Command);
        Eq(e.State.Cards[bowed.Id].StraightenBlockedTurn, e.State.TurnNumber, "his next straightening this turn is negated");
    }

    // ---- bowed Ring -----------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void CenteringBowedRing()
    {
        var ability = EmperorP3Abilities.CenteringStraighten;
        var s = Table(Phase.Action, 0);
        var shugenja = Kw(Add(s, "training-crane-samurai", 0, Zone.Home), "Shugenja");
        var centering = Add(s, Def(ability), 0, Zone.Attached, parent: shugenja.Id);
        var chukage = Add(s, "oracle-l5r-10072", 0, Zone.Home); // Asako Chukage: "Bow your target Ring: Draw a card"
        var decoys = Crowd(s, battlefield: false).ToList();
        decoys.Add(Add(s, "training-ring-of-air", 0, Zone.Home, bowed: true).Id); // already bowed
        decoys.Add(Add(s, "training-ring-of-water", 1, Zone.Home, bowed: true).Id); // the opponent's
        var ring = Add(s, "training-ring-of-void", 0, Zone.Home);
        for (var i = 0; i < 6; i++) { var c = Add(s, "training-focus-strategy", 0, Zone.FateDeck); s.Players[0].FateDeck.Insert(0, c.Id); }
        var e = MatchEngine.FromTestState(s);
        Accept(e, Offer(e, 0, "chukage-draw", chukage.Id, ring.Id));
        Eq(e.State.PendingChoice?.Type, "afterActionResolvedReaction", "an action bowed a Ring");
        GiveFirst(e, 0);
        var f = FocusOf(e, 0, ability, centering.Id);
        Expect(f, 0, ability, centering.Id, "Select your bowed Ring", ring.Id, [ring.Id], [.. decoys], wider: false);
        Accept(e, f.Choices[0].Command);
        Check(!e.State.Cards[ring.Id].Bowed, "the Ring was straightened");
    }

    // ---- targeted Follower ----------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void MochitokoTargetedFollower()
    {
        const string ability = "mochitoko-negate";
        var s = Table(Phase.Battle, 1); s.PriorityPlayerId = 1;
        var mochitoko = Add(s, Def(ability), 0, Zone.Battlefield, province: 0);
        var decoys = Crowd(s).Append(mochitoko.Id).ToList();
        var host = Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0);
        decoys.Add(Add(s, "training-follower", 0, Zone.Attached, province: 0, parent: host.Id).Id); // another Follower of hers at the battle
        var target = Add(s, "training-follower", 0, Zone.Attached, province: 0, parent: host.Id);
        var bower = Add(s, "training-card-bower", 1, Zone.Battlefield, province: 0);
        var e = MatchEngine.FromTestState(s);
        Accept(e, Offer(e, 1, "training-bow-enemy-card-at-battle", bower.Id, target.Id));
        Eq(e.State.PendingChoice?.Type, "beforeActionReaction", "the bow of the Follower is held");
        GiveFirst(e, 0);
        var f = FocusOf(e, 0, ability, mochitoko.Id);
        Expect(f, 0, ability, mochitoko.Id, "Select your targeted Follower", target.Id, [target.Id], [.. decoys], wider: false);
        Accept(e, f.Choices[0].Command);
        Settle(e);
        Check(!e.State.Cards[target.Id].Bowed, "the bow on the targeted Follower was negated");
    }

    // ---- targeted card --------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void ChampionTargetedCard()
    {
        const string ability = "champion-of-thunder-negate";
        var s = Table(Phase.Battle, 1); s.PriorityPlayerId = 1;
        var host = Add(s, "training-lion-samurai", 0, Zone.Battlefield, province: 0);
        var champion = Add(s, Def(ability, "Champion of Thunder"), 0, Zone.Attached, province: 0, parent: host.Id);
        var decoys = Crowd(s).ToList();
        var bower = Add(s, "training-battle-bower", 1, Zone.Battlefield, province: 0);
        decoys.Add(bower.Id);
        var e = MatchEngine.FromTestState(s);
        Accept(e, Offer(e, 1, "training-bow-at-battle", bower.Id, host.Id));
        Eq(e.State.PendingChoice?.Type, "beforeActionReaction", "the bow on the unit's card is held");
        GiveFirst(e, 0);
        var f = FocusOf(e, 0, ability, champion.Id);
        Expect(f, 0, ability, champion.Id, "Select your targeted card", host.Id, [host.Id], [.. decoys], wider: false);
        Accept(e, f.Choices[0].Command);
        Settle(e);
        Check(!e.State.Cards[host.Id].Bowed, "the action's effects on the unit's card were negated");
    }

    // ---- dueling Personality --------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private const string HesMine = "oracle-l5r-3008";

    private static void HesMineDueling()
    {
        const string ability = "hes-mine-substitute";
        var s = Table(Phase.Battle, 1);
        var victim = Add(s, "training-crane-veteran", 0, Zone.Battlefield, province: 0);
        var samurai = Kw(Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0), "Samurai");
        var duelist = Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        var decoys = Crowd(s).Concat([samurai.Id, duelist.Id]).ToArray();
        var challenge = Add(s, "training-duel-force", 1, Zone.Hand);
        var card = Add(s, HesMine, 0, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        Accept(e, Use(e, 1, "training-duel-force", challenge.Id, victim.Id, performerId: duelist.Id));
        Eq(e.State.PendingChoice?.Type, "duelReaction", "the before-the-duel window is open");
        GiveFirst(e, 0);
        var f = FocusOf(e, 0, ability, card.Id);
        Expect(f, 0, ability, card.Id, "Select your dueling Personality", victim.Id, [victim.Id], decoys, wider: false);
        Accept(e, f.Choices[0].Command);
        Check(e.State.Cards[victim.Id].Bowed, "the challenged Personality bowed as the cost");
        Check(e.State.PendingDuel is { } duel && duel.ChallengedId != victim.Id && duel.ChallengerId == duelist.Id, "a Samurai fights the duel in his place");
    }

    // ---- performing Personality -----------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void InsultAnsweredPerformer()
    {
        const string ability = "insult-answered-duel";
        var s = Table(Phase.Action, 1);
        s.FavorPlayerId = 1;
        var baiko = Add(s, "oracle-l5r-10044", 1, Zone.Home); // Baiko: his Limited action costs player 0 1 Honor
        var shamed = Add(s, "training-crane-samurai", 0, Zone.Home); shamed.Dishonorable = true;
        var duelist = Add(s, "training-duelist-personality", 0, Zone.Home);
        var decoys = Crowd(s, battlefield: false).Concat([shamed.Id, duelist.Id]).ToArray();
        var card = Add(s, Def(ability), 0, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        Accept(e, Offer(e, 1, "baiko-shame", baiko.Id, shamed.Id));
        Eq(e.State.PendingChoice?.Type, "afterActionResolvedReaction", "the after-action window opened");
        GiveFirst(e, 0);
        var f = FocusOf(e, 0, ability, card.Id);
        Expect(f, 0, ability, card.Id, "Select a performing Personality", baiko.Id, [baiko.Id], decoys, wider: false);
        Accept(e, f.Choices[0].Command);
        Check(e.State.PendingDuel is { } duel && duel.ChallengerId == duelist.Id && duel.ChallengedId == baiko.Id, "the Duelist duels the performer");
    }

    // ---- audit ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void FocusAbilitiesAreWiredReactions()
    {
        var ids = MatchEngine.ReactionFocusAbilityIds.ToArray();
        Check(ids.Length >= 11, "the eleven scenarios are keyed");
        var notReaction = ids.Where(id => !AbilityCatalog.All.TryGetValue(id, out var a) || a.Timing != "Reaction").ToArray();
        Check(notReaction.Length == 0, "not a wired Reaction: " + string.Join(",", notReaction));
        var unused = ids.Where(id => !CardCatalog.PlayableFromDecks.Any(c => (c.Abilities ?? []).Contains(id))).ToArray();
        Check(unused.Length == 0, "on no deck-playable card: " + string.Join(",", unused));
    }

    private const string RequestAuthorizationCard = "oracle-l5r-6265";

    private static void EveryMoveToBattleAbility()
    {
        var rig = typeof(BattleAbsentMovesTests).GetMethod("RigFor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var bad = new List<string>(); var checkedCount = 0;
        foreach (var ability in AbilityCatalog.All.Where(p => p.Value.MovesToBattle).Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal))
        {
            const int actor = 1;
            MatchState s; CardInstance card;
            try { (s, card) = ((MatchState, CardInstance))rig.Invoke(null, [ability, actor, false])!; }
            catch (System.Reflection.TargetInvocationException) { continue; } // no rig for this one (BattleAbsentMovesTests lists the rigged abilities)
            Add(s, RequestAuthorizationCard, 0, Zone.Hand);
            var e = MatchEngine.FromTestState(s);
            var offer = e.QueryActions(actor).FirstOrDefault(o => o.Type == "useAbility" && o.Enabled && o.Command?.AbilityId == ability && o.CardId == card.Id);
            if (offer is null) continue; // the rig cannot offer it (BattleAbsentMovesTests covers which)
            if (!e.Execute(offer.TargetIds is { Length: > 0 } t ? offer.Command! with { TargetId = t[0] } : offer.Command!).Accepted || e.State.PendingChoice?.Type != "beforeActionReaction") continue;
            var battle = e.State.CurrentBattleProvince;
            var before = e.State.Cards.Values.ToDictionary(c => c.Id, c => (c.Zone, c.ProvinceIndex));
            var settled = e.Clone(); Settle(settled);
            var moved = before.Where(kv => settled.State.Cards.TryGetValue(kv.Key, out var c) && (c.Zone, c.ProvinceIndex) != kv.Value && c.Zone == Zone.Battlefield && c.ProvinceIndex == battle
                && CardCatalog.Get(c.DefinitionId).Type == CardType.Personality).Select(kv => kv.Key).Order(StringComparer.Ordinal).ToArray();
            GiveFirst(e, 0);
            var options = e.QueryActions(0).Where(o => o.Enabled && o.Command?.AbilityId == EmperorP3Abilities.RequestNegate).ToArray();
            if (options.Length == 0) continue;
            checkedCount++;
            var focus = options[0].Focus;
            var marked = focus?.Choices.Where(c => c.Affected).Select(c => c.CardId).Order(StringComparer.Ordinal).ToArray() ?? [];
            if (moved.Length == 0 ? focus is not null : !marked.SequenceEqual(moved)) bad.Add($"{ability}: moved [{string.Join(",", moved)}], {Describe(focus)}");
            if (focus is not null && options.Any(o => o.Focus != focus && !o.Focus!.Choices.SequenceEqual(focus.Choices))) bad.Add($"{ability}: the options disagree on the Focus");
        }
        Check(checkedCount >= 30, $"expected most move-to-battle abilities to reach a Request Authorization window, reached {checkedCount}");
        Console.WriteLine($"  Request Authorization checked against {checkedCount} move-to-battle abilities");
        Check(bad.Count == 0, "Request Authorization's moving Personalities differ from who moves: " + string.Join(" | ", bad));
    }
}
