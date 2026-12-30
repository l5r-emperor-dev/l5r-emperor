using L5R.AI;
using L5R.Core;

// Issue #1644 (Mendon): every bot knows a unit that may not be assigned to attack -- a Shieldman in it ("Its unit may not be assigned to attack"), a "may not attack"
// restriction, an assign lock -- is not an attacker: it never counts him towards an attack, never assigns him, and an attack he alone could make is not declared.
internal static class NoAttackUnitTests
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private const string Shieldman = "oracle-l5r-9873", Samurai = "training-crane-samurai";

    // The starter match at its first Attack Phase declaration, the active player's home emptied but for one Personality of 20 Force (with a Shieldman when `shieldman`) and the
    // other player's Personalities bowed: nothing defends, so the 20-Force unit alone would take any Province.
    internal static (MatchEngine Game, int Seat, string Hero) Position(bool shieldman)
    {
        var game = MatchEngine.CreateStarterMatch();
        for (var i = 0; i < 40 && game.GetView(0).Phase != Phase.AttackDeclaration; i++)
        {
            var mover = game.GetView(0).PriorityPlayerId;
            var step = TrainingOpponent.Choose(game.GetView(mover), game.QueryActions(mover));
            Check(step.Command is not null && game.Execute(step.Command).Accepted, "fixture: the bots could not reach the Declaration Segment");
        }
        Check(game.GetView(0).Phase == Phase.AttackDeclaration, "fixture: no Declaration Segment");
        var s = game.State; var seat = s.ActivePlayerId;
        foreach (var c in s.Cards.Values.Where(c => c.Zone is Zone.Home && CardCatalog.Get(c.DefinitionId).Type == CardType.Personality)) c.Bowed = true;
        var hero = new CardInstance { Id = "fx-hero", DefinitionId = Samurai, OwnerId = seat, Zone = Zone.Home, FaceUp = true };
        hero.Modifiers.Add(new("test-fixture", "test-fixture", "Force", 18));
        s.Cards.Add(hero.Id, hero);
        if (shieldman) s.Cards.Add("fx-shieldman", new CardInstance { Id = "fx-shieldman", DefinitionId = Shieldman, OwnerId = seat, Zone = Zone.Attached, AttachedTo = hero.Id, FaceUp = true });
        return (MatchEngine.FromTestState(s), seat, hero.Id);
    }

    internal static BotContext Bot(BotLevel level, MatchEngine game, int seat)
    {
        var bot = level.NewMemory();
        if (level.NeedsSampler()) bot.Sampler = sample => game.Sample(seat, sample);
        return bot;
    }

    // Plays the bot's Attack Phase decisions (declaration, Infantry and Cavalry assignment), the other seat passing; returns what the bot declared and every unit it assigned.
    internal static (bool Declared, HashSet<string> Assigned, List<string> Refused) PlayAttack(BotLevel level, MatchEngine game, int seat)
    {
        var declared = false; var assigned = new HashSet<string>(StringComparer.Ordinal); var refused = new List<string>();
        for (var guard = 0; guard < 30 && game.State.Phase is Phase.AttackDeclaration or Phase.InfantryDeclaration or Phase.DefenseAssignment or Phase.CavalryDeclaration; guard++)
        {
            var mover = game.GetView(0).PriorityPlayerId;
            var actions = game.QueryActions(mover);
            GameCommand? command;
            if (mover == seat)
            {
                var bot = Bot(level, game, seat);
                command = TrainingOpponent.Choose(game.GetView(seat), actions, bot).Command;
            }
            else command = actions.FirstOrDefault(a => a.Enabled && a.Type is "pass" or "declineReaction")?.Command;
            Check(command is not null, $"{level.Label()}: no decision in {game.State.Phase}");
            var result = game.Execute(command!);
            if (!result.Accepted) { refused.Add($"{command!.Type}: {result.Error}"); continue; }
            if (mover == seat && command!.Type == "declareAttack") declared = true;
            if (mover == seat) foreach (var id in command!.Assignments?.Keys ?? Enumerable.Empty<string>()) assigned.Add(id);
        }
        return (declared, assigned, refused);
    }

    private static void ShieldmanUnitIsNoAttacker()
    {
        foreach (var level in new[] { BotLevel.Easy, BotLevel.Moderate, BotLevel.Hard })
        {
            var (game, seat, hero) = Position(shieldman: true);
            Check(game.GetView(seat).Players[seat].Home.Single(c => c.Id == hero).MayNotAttack, "the view marks the Shieldman's unit as one that may not attack");
            var (declared, assigned, refused) = PlayAttack(level, game, seat);
            Check(!assigned.Contains(hero), $"{level.Label()}: assigned the Shieldman's unit to attack");
            Check(!declared, $"{level.Label()}: declared an attack that only the Shieldman's unit could make");
            Check(refused.Count == 0, $"{level.Label()}: the engine refused {string.Join("; ", refused)}");
        }
    }

    // The control: without the Shieldman the same unit attacks, so the test above proves the bots read the bar and not that this position never attacks.
    private static void SameUnitAttacksWithoutShieldman()
    {
        foreach (var level in new[] { BotLevel.Easy, BotLevel.Moderate, BotLevel.Hard })
        {
            var (game, seat, hero) = Position(shieldman: false);
            Check(!game.GetView(seat).Players[seat].Home.Single(c => c.Id == hero).MayNotAttack, "an ordinary unit may attack");
            var (declared, assigned, _) = PlayAttack(level, game, seat);
            Check(declared && assigned.Contains(hero), $"{level.Label()}: the 20-Force unit facing no defender did not attack (declared {declared})");
        }
    }

    // The engine offers only the units it would accept: the Shieldman's unit is not among an attack's units, though he may still defend.
    private static void OfferedAttackersLeaveHimOut()
    {
        var (game, seat, hero) = Position(shieldman: true);
        var declare = game.QueryActions(seat).First(a => a.Enabled && a.Type == "declareAttack").Command!;
        Check(game.Execute(declare).Accepted, "fixture: the declaration is refused");
        var attacks = game.QueryActions(seat).Where(a => a.Type == "attack").ToArray();
        Check(attacks.All(a => !(a.TargetIds ?? []).Contains(hero) && !(a.Command?.Assignments?.ContainsKey(hero) ?? false)), "the Shieldman's unit is offered as an attacker");
    }

    // In a battle the bot attacks, against a defender: a Battle ability offers to move its Personality at home to the battlefield. With a Shieldman in his unit the engine would
    // negate the move, so no level spends the action; the control (no Shieldman) shows the move is otherwise worth taking.
    private static string? MoveChoice(BotLevel level, bool barred)
    {
        var (game, seat, hero) = Position(shieldman: barred);
        var view = game.GetView(seat);
        var me = view.Players[seat]; var them = view.Players[1 - seat];
        var samurai = CardCatalog.Get(Samurai);
        var enemy = new CardView("fx-enemy", samurai, 1 - seat, Zone.Battlefield, true, false, 0, null, 6, UnitForce: 6);
        var mine = new CardView("fx-attacker", samurai, seat, Zone.Battlefield, true, false, 0, null, 3, UnitForce: 3);
        view = view with
        {
            Phase = Phase.Battle,
            CurrentBattleProvince = 0,
            PendingChoice = null,
            PriorityPlayerId = seat,
            Players = view.Players.Select(p => p.Id == seat ? me with { Army = [.. me.Army, mine] } : them with { Army = [.. them.Army, enemy] }).ToArray()
        };
        ActionOption[] offered =
        [
            new("useAbility", "Training: move your Personality at home to the current battlefield", true, null, new GameCommand("useAbility", seat, view.Version, CardId: hero, TargetId: hero, AbilityId: "training-move-to-battle"), hero, TargetIds: [hero]),
            new("pass", "Pass", true, null, new GameCommand("pass", seat, view.Version)),
        ];
        return TrainingOpponent.Choose(view, offered, level.NewMemory()).Command?.Type;
    }

    private static void NoMoveIntoAttackingArmy()
    {
        foreach (var level in new[] { BotLevel.Easy, BotLevel.Moderate, BotLevel.Hard })
        {
            Check(MoveChoice(level, barred: true) == "pass", $"{level.Label()}: spent an action moving the Shieldman's unit into its attacking army");
            Check(MoveChoice(level, barred: false) == "useAbility", $"{level.Label()}: the control does not move the unit in, so the test above proves nothing");
        }
    }

    public static readonly (string, Action)[] Tests =
    [
        ("no bot spends an action moving a Shieldman's unit into its attacking army (the engine negates the move)", NoMoveIntoAttackingArmy),
        ("every bot leaves a Shieldman's unit out of an attack: it is not assigned, not counted, and its Force alone declares no attack", ShieldmanUnitIsNoAttacker),
        ("the control: the same unit without the Shieldman attacks an undefended board at every level", SameUnitAttacksWithoutShieldman),
        ("the engine's offered attack units leave the Shieldman's unit out", OfferedAttackersLeaveHimOut),
    ];
}
