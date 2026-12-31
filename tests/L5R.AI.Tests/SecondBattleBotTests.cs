using L5R.AI;
using L5R.Core;

// Issue #1796 (Mendon): no bot spends an action on moving a unit the Second-Battle Rule keeps where it is, and with another unit to move it moves that one. The engine names such units on the option.
internal static class SecondBattleBotTests
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private const string Samurai = "training-crane-samurai";

    // A battle the bot is losing, 3 Force against 6. Its 20-Force hero is at home and an ability would bring him, or a second unit of 9 Force when `other`, to it.
    private static GameCommand? Choice(BotLevel level, bool fought, bool other)
    {
        var (game, seat, hero) = NoAttackUnitTests.Position(shieldman: false);
        var view = game.GetView(seat); var me = view.Players[seat]; var them = view.Players[1 - seat]; var def = CardCatalog.Get(Samurai);
        CardView Unit(string id, int owner, Zone zone, int force) => new(id, def, owner, zone, true, false, zone == Zone.Battlefield ? 0 : null, null, force, UnitForce: force);
        view = view with
        {
            Phase = Phase.Battle,
            CurrentBattleProvince = 0,
            PendingChoice = null,
            PriorityPlayerId = seat,
            Players = view.Players.Select(p => p.Id == seat ? me with { Army = [.. me.Army, Unit("fx-attacker", seat, Zone.Battlefield, 3)], Home = other ? [.. me.Home, Unit("fx-other", seat, Zone.Home, 9)] : me.Home }
                : them with { Army = [.. them.Army, Unit("fx-enemy", 1 - seat, Zone.Battlefield, 6)] }).ToArray()
        };
        string[] targets = other ? [hero, "fx-other"] : [hero];
        ActionOption[] offered =
        [
            new("useAbility", "Training: move your Personality at home to the current battlefield", true, null, new GameCommand("useAbility", seat, view.Version, CardId: "fx-attacker", TargetId: hero, AbilityId: "training-move-to-battle"), "fx-attacker",
                TargetIds: targets, ControlRefusals: fought ? new() { [hero] = $"Because of the {SecondBattle.RuleName}, he cannot move to another battle." } : null),
            new("pass", "Pass", true, null, new GameCommand("pass", seat, view.Version)),
        ];
        return TrainingOpponent.Choose(view, offered, level.NewMemory()).Command;
    }

    private static void NoActionWasted()
    {
        foreach (var level in new[] { BotLevel.Easy, BotLevel.Moderate, BotLevel.Hard })
        {
            Check(Choice(level, fought: true, other: false)?.Type == "pass", $"{level.Label()}: spent an action on a unit that will not move");
            Check(Choice(level, fought: false, other: false)?.Type == "useAbility", $"{level.Label()}: the control does not move him, so the test above proves nothing");
            Check(Choice(level, fought: true, other: true) is { Type: "useAbility", TargetId: "fx-other" }, $"{level.Label()}: did not move the unit that can still come");
        }
    }

    public static readonly (string, Action)[] Tests = [("no bot spends an action moving a unit that already fought this Attack Phase; it moves another instead", NoActionWasted)];
}
