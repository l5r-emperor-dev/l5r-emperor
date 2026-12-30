using L5R.AI;
using L5R.Core;

// Issue #1739 (Mendon): in an overnight arena 17 games ended on an assignment the engine refuses, sent again and again. Every bot level sends the Personality Hunger compels and keeps apart those who may
// not share a battlefield, attacking and defending, and the engine never has to refuse it.
internal static class AssignmentRuleTests
{
    private const string Hunger = "oracle-l5r-3514", Samurai = "training-crane-samurai", Rider = "oracle-l5r-6906" /* Shinjo Kinto, printed Cavalry */, First = "fx-first", Second = "fx-second";
    private static readonly BotLevel[] Levels = [BotLevel.Easy, BotLevel.Moderate, BotLevel.Hard];
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static CardInstance Unit(string id, int seat, int force, Zone zone = Zone.Home, int? province = null, string definition = Samurai)
    {
        var card = new CardInstance { Id = id, DefinitionId = definition, OwnerId = seat, Zone = zone, ProvinceIndex = province, FaceUp = true };
        card.Modifiers.Add(new("test-fixture", "test-fixture", "Force", force));
        return card;
    }

    private static void Bar(MatchState s, bool lovers)
    {
        if (lovers) s.StarCrossedPairs.Add([First, Second]);
        else s.Restrictions.Items.Add(new("fx-pair", RestrictionKind.NoPair, First, OtherCardId: Second, Until: RestrictionUntil.Permanent));
    }

    // A weak Personality faces a strong unbowed defender: no level attacks with him by choice (the control), and every level sends him when Hunger says so.
    private static void HungerGoes()
    {
        foreach (var level in Levels)
            foreach (var (hungry, cavalry) in new[] { (false, false), (true, false), (true, true) })
            {
                var (start, seat, hero) = NoAttackUnitTests.Position(shieldman: false);
                var s = start.State;
                s.Cards.Remove(hero); s.Cards.Add(First, Unit(First, seat, 0, definition: cavalry ? Rider : Samurai)); s.Cards.Add("fx-guard", Unit("fx-guard", 1 - seat, 30));
                if (hungry) s.Cards.Add("fx-hunger", new CardInstance { Id = "fx-hunger", DefinitionId = Hunger, OwnerId = seat, Zone = Zone.Attached, AttachedTo = First, FaceUp = true });
                var (declared, assigned, refused) = NoAttackUnitTests.PlayAttack(level, MatchEngine.FromTestState(s), seat);
                Check(refused.Count == 0, $"{level.Label()}: the engine refused {string.Join("; ", refused)}");
                Check(declared == hungry && assigned.Contains(First) == hungry, $"{level.Label()}: hungry {hungry}, declared {declared}, sent {string.Join(",", assigned)}");
            }
    }

    // The arena's case: a strong Personality makes the attack and the plan holds Hunger's Cavalry rider back for the Cavalry segment. He may wait for it (R-124), and goes then at the latest.
    private static void HungerGoesBesideAnother()
    {
        foreach (var level in Levels)
        {
            var (start, seat, hero) = NoAttackUnitTests.Position(shieldman: false);
            var s = start.State;
            s.Cards.Add(First, Unit(First, seat, 0, definition: Rider));
            s.Cards.Add("fx-hunger", new CardInstance { Id = "fx-hunger", DefinitionId = Hunger, OwnerId = seat, Zone = Zone.Attached, AttachedTo = First, FaceUp = true });
            var (_, assigned, refused) = NoAttackUnitTests.PlayAttack(level, MatchEngine.FromTestState(s), seat);
            Check(refused.Count == 0, $"{level.Label()}: the engine refused {string.Join("; ", refused)}");
            Check(assigned.SetEquals([hero, First]), $"{level.Label()}: sent {string.Join(",", assigned)}");
        }
    }

    private static void PairAttacksApart()
    {
        foreach (var level in Levels)
            foreach (var lovers in new[] { true, false })
            {
                var (start, seat, hero) = NoAttackUnitTests.Position(shieldman: false);
                var s = start.State;
                s.Cards.Remove(hero); s.Cards.Add(First, Unit(First, seat, 5)); s.Cards.Add(Second, Unit(Second, seat, 4)); s.Cards.Add("fx-third", Unit("fx-third", seat, 3));
                foreach (var p in s.Players[1 - seat].Provinces.Where(p => p.Index > 0)) p.Destroyed = true; // one battlefield, so every plan would send them together
                Bar(s, lovers);
                var (declared, assigned, refused) = NoAttackUnitTests.PlayAttack(level, MatchEngine.FromTestState(s), seat);
                Check(refused.Count == 0, $"{level.Label()}: the engine refused {string.Join("; ", refused)}");
                Check(declared && assigned.Count > 0 && !(assigned.Contains(First) && assigned.Contains(Second)), $"{level.Label()}: declared {declared}, sent {string.Join(",", assigned)}");
            }
    }

    private static void PairDefendsApart()
    {
        foreach (var level in Levels)
            foreach (var lovers in new[] { true, false })
            {
                var (start, attacker, hero) = NoAttackUnitTests.Position(shieldman: false);
                var s = start.State; var seat = 1 - attacker;
                s.Cards.Remove(hero); s.Cards.Add("fx-attacker", Unit("fx-attacker", attacker, 9, Zone.Battlefield, 0));
                s.Cards.Add(First, Unit(First, seat, 12)); s.Cards.Add(Second, Unit(Second, seat, 11));
                foreach (var p in s.Players[seat].Provinces.Where(p => p.Index > 0)) p.Destroyed = true; // its last Province: every level defends with all it has
                s.UnresolvedBattlefields = [0]; s.Phase = Phase.DefenseAssignment; s.PriorityPlayerId = seat;
                Bar(s, lovers);
                var game = MatchEngine.FromTestState(s);
                var command = TrainingOpponent.Choose(game.GetView(seat), game.QueryActions(seat), NoAttackUnitTests.Bot(level, game, seat)).Command;
                Check(command is { Type: "assignDefense", Assignments.Count: 1 }, $"{level.Label()}: one of the two defends, not {command?.Type} {command?.Assignments?.Count}");
                Check(game.Execute(command!) is { Accepted: true }, $"{level.Label()}: the defence is refused");
            }
    }

    public static readonly (string, Action)[] Tests =
    [
        ("every bot sends the Personality Hunger compels, Infantry or Cavalry, even into an attack it would not make", HungerGoes),
        ("every bot sends him beside the attack it planned without him", HungerGoesBesideAnother),
        ("every bot keeps Star-Crossed Lovers, and two who may not be assigned to the same battlefield, apart when it attacks", PairAttacksApart),
        ("and when it defends", PairDefendsApart),
    ];
}
