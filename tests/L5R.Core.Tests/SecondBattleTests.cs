using System.Text.RegularExpressions;
using L5R.Core;
using static Batch336Support;
using static RegressionAssertions;

// Issue #1796, the Second-Battle Rule (src/L5R.Core/SecondBattle.cs): a unit that attacked in a battle that resolved moves and assigns to no other battlefield until that Attack Phase ends.
internal static class SecondBattleTests
{
    private const string Samurai = "training-crane-samurai", Ambush = "oracle-l5r-344", BackToTheFront = "oracle-l5r-662", FallBack = "oracle-l5r-2445", Retribution = "oracle-l5r-6290",
        Aramasu = "oracle-l5r-10184", Sanctuary = "sanctuary-of-the-waves-move";
    private const string Guard = "moto-house-guard-attack";

    private static void Check(bool ok, string message) => Batch336Support.Check(ok, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null, string? parent = null) => Batch336Support.Add(s, def, owner, zone, bowed, province, parent);

    public static void Run(TestRunner runner) => runner.Run("second-battle", [
        ("Moto Taigo's case: his battle resolved, Conquest straightened him, and Moto House Guard no longer takes him to a second battle: the action is legal, asked about first, and makes no Ranged Attack", ConquerorStaysHome),
        ("a game recorded before the rule (revision 25) still replays the second battle", OldGamesKeepTheirMove),
        ("only attackers of a battle that resolved are marked: not a defender who won, a unit that stayed home, nor one that went home before the resolution", OnlyResolvedAttackers),
        ("the status is public to both players, ends with the Attack Phase, and an additional Attack Phase (Retribution) begins without it", StatusEndsWithThePhase),
        ("Aramasu's Legacy: its Attack Phase marks its own attackers, and the turn's Attack Phase begins with them free", AramasuFreesThem),
        ("a battle fought in the Action Phase (Ambush) marks nobody", AmbushMarksNobody),
        ("neither Back to the Front, a switch of locations nor \"straighten him if he moved\" gets round it", NoWayRound),
        ("every ability that moves a card to a battlefield says which card, so the player is warned and the bots know", EveryMoverIsNamed),
    ]);

    // Player 0 attacks provinces 0 and 1. The hero, a Conqueror with Moto House Guard, is at 0 with nobody against him; an ally at 1 faces two enemies.
    private sealed record Rig(MatchEngine E, string Hero, string Guard, string Ally, string Enemy, string Spare);
    private static Rig Build(int? revision = null, Action<MatchState>? more = null)
    {
        var s = Table(Phase.Battle, 0); s.UnresolvedBattlefields = [0, 1];
        if (revision is int old) s.RulesRevision = old;
        var hero = Add(s, Samurai, 0, Zone.Battlefield, province: 0); hero.GrantedKeywords.Add(new("Conqueror", "test-fixture", GrantDuration.Permanent));
        var guard = Add(s, GuardCard(), 0, Zone.Attached, province: 0, parent: hero.Id);
        var ally = Add(s, Samurai, 0, Zone.Battlefield, province: 1);
        var enemy = Add(s, Samurai, 1, Zone.Battlefield, province: 1); Add(s, "training-lion-veteran", 1, Zone.Battlefield, province: 1);
        var spare = Add(s, Samurai, 0, Zone.Home);
        more?.Invoke(s);
        return new(MatchEngine.FromTestState(s), hero.Id, guard.Id, ally.Id, enemy.Id, spare.Id);
    }
    private static string GuardCard() => CardCatalog.Cards.Values.Single(c => c.Name == "Moto House Guard" && c.Abilities?.Contains(Guard) == true).Id;

    // The first battle resolves and the second is joined, with the Attacker to act.
    private static MatchEngine SecondBattle(Rig rig)
    {
        RunUntil(rig.E, () => rig.E.State.Phase == Phase.Battle && rig.E.State.CurrentBattleProvince == 1);
        return Edit(rig.E, s => { s.PriorityPlayerId = 0; s.ConsecutivePasses = 0; });
    }
    private static bool Marked(MatchEngine e, string id, int viewer = 0) =>
        e.GetView(viewer).Players.SelectMany(p => p.Home.Concat(p.Army)).Single(c => c.Id == id).Restrictions?.Any(r => r.Kind == L5R.Core.SecondBattle.StatusKind) == true;
    private static CardInstance C(MatchEngine e, string id) => e.State.Cards[id];

    private static void ConquerorStaysHome()
    {
        var rig = Build(); var e = SecondBattle(rig);
        Check(C(e, rig.Hero) is { Zone: Zone.Home, Bowed: false } && Marked(e, rig.Hero), "he is home, unbowed and marked");
        var offer = Offer(e, 0, Guard, rig.Guard, rig.Enemy);
        Check(ControlWarnings.For(offer, e.QueryActions(0)) is { } asked && L5R.Core.SecondBattle.IsRefusal(asked) && asked.Contains("cannot move to another battle"), "the player is told before he acts");
        Accept(e, offer);
        Check(C(e, rig.Hero).Zone == Zone.Home && C(e, rig.Guard).ProvinceIndex is null, "he stays home");
        Check(C(e, rig.Enemy).Zone == Zone.Battlefield && !e.State.Cards[rig.Enemy].Bowed, "and makes no Ranged Attack");
        Check(!e.MoveToBattlefieldForTest(rig.Hero, 1) && e.MoveToBattlefieldForTest(rig.Spare, 1), "no other effect moves him; a unit that has not fought may still come");
    }

    private static void OldGamesKeepTheirMove()
    {
        var rig = Build(25); var e = SecondBattle(rig);
        Check(!Marked(e, rig.Hero), "no status");
        Accept(e, Offer(e, 0, Guard, rig.Guard, rig.Enemy));
        Check(C(e, rig.Hero) is { Zone: Zone.Battlefield, ProvinceIndex: 1 }, "he moved, as the recording says");
    }

    private static void OnlyResolvedAttackers()
    {
        // Player 0's hero wins at 0; at 1 player 1 defends and wins. A second attacker leaves 0 (Fall Back!) before it resolves.
        string leaver = "", card = "";
        var rig = Build(more: s => { leaver = Add(s, Samurai, 0, Zone.Battlefield, province: 0).Id; card = Add(s, FallBack, 0, Zone.Hand).Id; s.UnresolvedBattlefields = [0, 1, 2]; });
        var e = rig.E;
        Accept(e, new GameCommand("useAbility", 0, e.Version, card, AbilityId: "fall-back-move", PerformerId: leaver));
        RunUntil(e, () => e.State.Phase == Phase.Battle && e.State.CurrentBattleProvince == 2);
        Check(C(e, rig.Hero).FoughtThisAttackPhase, "the attacker who won");
        Check(!C(e, leaver).FoughtThisAttackPhase && !C(e, rig.Spare).FoughtThisAttackPhase, "not the one who went home before the resolution, nor the one who never went");
        Check(e.State.Cards.Values.Where(c => c.OwnerId == 1).All(c => !c.FoughtThisAttackPhase) && C(e, rig.Enemy).Zone != Zone.Dead, "not the defenders, who won");
        Check(!C(e, rig.Ally).FoughtThisAttackPhase, "a destroyed attacker keeps no mark");
    }

    private static void StatusEndsWithThePhase()
    {
        var rig = Build(more: s => { Add(s, Retribution, 1, Zone.Hand); Force(Add(s, "training-lion-veteran", 1, Zone.Home), 20); }); var e = rig.E;
        RunUntil(e, () => e.State.Phase == Phase.BattleSelection);
        Check(Marked(e, rig.Hero) && Marked(e, rig.Hero, 1), "both players see it");
        // Mendon, issue #1800: the banner only says what he cannot do. It is no game token, so nothing that targets, counts, moves or removes tokens finds it.
        Check(C(e, rig.Hero).Tokens.Count == 0 && e.GetView(0).Players.SelectMany(p => p.Home.Concat(p.Army)).Single(c => c.Id == rig.Hero).Tokens is null or { Length: 0 }, "it is not a token on the card");
        Reject(e, new GameCommand("attack", 0, e.Version, Assignments: new() { [rig.Hero] = 1 }));
        RunUntil(e, () => e.State.PendingChoice?.Type == "attackPhaseEndReaction");
        Check(!Marked(e, rig.Hero), "gone when the Attack Phase has ended");
        Accept(e, e.QueryActions(1).Single(o => o.Command?.AbilityId == "retribution-declare").Command!);
        Check(e.State.Phase == Phase.InfantryDeclaration && e.State.Cards.Values.All(c => !c.FoughtThisAttackPhase), "the additional Attack Phase begins with nobody marked");
        var seen = false;
        RunUntil(e, () => e.State.Phase == Phase.Dynasty, () => seen |= e.State.Cards.Values.Any(c => c.FoughtThisAttackPhase && c.OwnerId == 1));
        Check(seen && e.State.Cards.Values.All(c => !c.FoughtThisAttackPhase), "it marks its own attackers, and they are free when it ends");
    }

    private static void AramasuFreesThem()
    {
        var s = Table(Phase.Action, 0);
        foreach (var c in s.Cards.Values.Where(c => c.Zone == Zone.Home && CardCatalog.Get(c.DefinitionId).Type == CardType.Personality).ToArray()) s.Cards.Remove(c.Id);
        var stronghold = s.Cards.Values.Single(c => c.OwnerId == 0 && c.Zone == Zone.Stronghold); s.Cards.Remove(stronghold.Id);
        var legacy = Add(s, Aramasu, 0, Zone.Stronghold); s.Players[0].StrongholdId = legacy.Id;
        var hero = Add(s, "training-lion-samurai", 0, Zone.Home); foreach (var k in new[] { "Mantis Clan", "Magistrate" }) hero.GrantedKeywords.Add(new(k, "test-fixture", GrantDuration.Permanent));
        var e = MatchEngine.FromTestState(s);
        Accept(e, Enabled(e, 0, "aramasus-legacy-attack-phase", legacy.Id).Command!);
        var seen = false;
        RunUntil(e, () => e.State.Phase == Phase.Action, () => seen |= C(e, hero.Id).FoughtThisAttackPhase);
        Check(seen && C(e, hero.Id) is { FoughtThisAttackPhase: false, Bowed: false }, "marked during that phase, free after it");
    }

    private static void AmbushMarksNobody()
    {
        var s = Table(Phase.Action, 0);
        var card = Add(s, Ambush, 0, Zone.Hand);
        var hero = Add(s, Samurai, 0, Zone.Home); Force(hero, 6);
        var target = Add(s, "training-lion-samurai", 1, Zone.Home);
        var e = MatchEngine.FromTestState(s);
        Accept(e, Options(e, 0, "ambush-battle", card.Id, hero.Id).Single(o => o.Enabled).Command! with { TargetId = target.Id });
        RunUntil(e, () => e.State.Phase == Phase.Action, () => Check(!C(e, hero.Id).FoughtThisAttackPhase, "marked in the Action Phase"));
        Check(C(e, target.Id).Zone == Zone.Dead && C(e, hero.Id).Zone == Zone.Home, "the battle was fought and he is home, free to attack");
    }

    private static void NoWayRound()
    {
        string back = "", spell = "";
        var rig = Build(more: s =>
        {
            back = Add(s, BackToTheFront, 0, Zone.Hand).Id;
            var priest = Add(s, "training-crane-courtier", 0, Zone.Battlefield, province: 1); foreach (var k in new[] { "Shugenja", "Water" }) priest.GrantedKeywords.Add(new(k, "test-fixture", GrantDuration.Permanent));
            spell = Add(s, CardCatalog.Cards.Values.First(c => c.Abilities?.Contains(Sanctuary) == true).Id, 0, Zone.Attached, province: 1, parent: priest.Id).Id;
            s.IvoryMovement = new() { Key = $"{s.TurnNumber}|{s.ActivePlayerId}" };
        });
        var e = SecondBattle(rig);
        e = Edit(e, s => { s.Cards[rig.Hero].Bowed = true; s.IvoryMovement = new() { Key = $"{s.TurnNumber}|0", Assigned = new() { [rig.Hero] = [0, 1] } }; });
        var front = MatchEngine.FromTestState(e.State);
        Accept(front, Options(front, 0, "back-to-the-front-move", back, rig.Hero).First(o => o.Enabled).Command! with { Province = 1 });
        Check(C(front, rig.Hero) is { Zone: Zone.Home, Bowed: true }, "Back to the Front: he does not return and is not straightened");
        var waves = MatchEngine.FromTestState(e.State);
        Accept(waves, Offer(waves, 0, Sanctuary, spell, rig.Hero));
        Check(C(waves, rig.Hero) is { Zone: Zone.Home, Bowed: true }, "Sanctuary of the Waves: straightened only if he moved");
        var swap = Edit(e, s => s.Cards[rig.Hero].Bowed = false);
        Check(!swap.SwitchLocationsForTest(rig.Hero, rig.Ally), "a switch needs both movements");
        Check(C(swap, rig.Hero).Zone == Zone.Home && C(swap, rig.Ally) is { Zone: Zone.Battlefield, ProvinceIndex: 1 }, "so neither unit moves");
    }

    private static void EveryMoverIsNamed()
    {
        // By the ability's own flag, and by its words: "move ... to a/the battlefield | there | location", "switch their locations", "assign ... to the current battlefield".
        var words = new Regex(@"\b(move|moves|assign)\b[^.;:]*\b(to (the|a|an|another|this)( current| different| adjacent)? (battlefield|location)|there\b)|\bmove [^.;:]*'s location|switch their locations", RegexOptions.IgnoreCase);
        // Not a move of a card in play that the player starts: recruits, watches, negations, an enemy's own choice, a battle that is not in the Attack Phase, a later choice of its own.
        string[] none = ["requesting-reinforcements-recruit", "your-clan-needs-you", "consecration-watch", "accidental-confession-dishonor", "ambush-battle", "shinobi-assault-battle", "chikushudo-trickery-battle",
            "preserving-honor", "aroru-exp2-redirect", "w737-jungle-interrupt", "p2-spirit-shadows", "scandalous-rumors-move", "encircled-before-battle", "fury-of-sea-move"];
        var missing = AbilityCatalog.All.Where(a => a.Value.Move is null && (a.Value.MovesToBattle || words.IsMatch(a.Value.Label ?? "")) && !L5R.Core.SecondBattle.Inline.ContainsKey(a.Key) && !none.Contains(a.Key)).Select(a => $"{a.Key}: {a.Value.Label}").ToArray();
        Check(missing.Length == 0, "not in SecondBattle.Inline:\n" + string.Join("\n", missing));
        var unknown = L5R.Core.SecondBattle.Inline.Keys.Where(k => !AbilityCatalog.All.ContainsKey(k)).ToArray();
        Check(unknown.Length == 0, "no such ability: " + string.Join(", ", unknown));
    }
}
