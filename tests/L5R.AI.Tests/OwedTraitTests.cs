using L5R.AI;
using L5R.Core;

// Issue #1741: Thick Marsh must bow an enemy card at the battlefield as it enters play. With only bowed cards there every bot kept the bow for later, had nothing else to do, and the game stopped.
internal static class OwedTraitTests
{
    private const string Marsh = "oracle-l5r-8445", Samurai = "training-crane-samurai";
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static void ThickMarshIsAnswered()
    {
        foreach (var level in new[] { BotLevel.Easy, BotLevel.Moderate, BotLevel.Hard })
            foreach (var standing in new[] { false, true })
            {
                var s = NoAttackUnitTests.Position(shieldman: false).Game.State; var seat = s.PriorityPlayerId;
                CardInstance Unit(string id, int owner, bool bowed) => s.Cards[id] = new() { Id = id, DefinitionId = Samurai, OwnerId = owner, Zone = Zone.Battlefield, ProvinceIndex = 0, FaceUp = true, Bowed = bowed };
                Unit("fx-mine", seat, false); Unit("fx-bowed", 1 - seat, true); if (standing) Unit("fx-standing", 1 - seat, false);
                s.Cards["fx-marsh"] = new() { Id = "fx-marsh", DefinitionId = Marsh, OwnerId = seat, Zone = Zone.Hand, FaceUp = true }; s.Players[seat].Hand.Add("fx-marsh");
                s.Phase = Phase.Battle; s.CurrentBattleProvince = 0; s.UnresolvedBattlefields = [0];
                var game = MatchEngine.FromTestState(s);
                Check(game.Execute(new GameCommand("playStrategy", seat, game.Version, CardId: "fx-marsh")) is { Accepted: true }, "fixture: Thick Marsh is not played");
                Check(game.State.PendingChoice?.Type == "entryReaction", "fixture: no entry window");
                var command = TrainingOpponent.Choose(game.GetView(seat), game.QueryActions(seat), NoAttackUnitTests.Bot(level, game, seat)).Command;
                Check(command?.AbilityId == "thick-marsh-entry" && command.TargetId == (standing ? "fx-standing" : "fx-bowed"), $"{level.Label()}: chose {command?.Type} {command?.TargetId}");
                Check(game.Execute(command!) is { Accepted: true }, $"{level.Label()}: the bow is refused");
            }
    }

    public static readonly (string, Action)[] Tests = [("every bot bows a card for Thick Marsh: an unbowed one when there is one, else a bowed one, since it may not pass", ThickMarshIsAnswered)];
}
