using L5R.AI;
using L5R.Core;

// Issue #1816 (Mendon): no bot takes an ability or Strategy that would change nothing. Found in his game: Hard played The Power of One ("Choose your performing Commander: Straighten his unit") in the Open
// phase with its only Personality already straight, a move its rules had ruled out and its look-ahead then chose.
internal static class UselessActionTests
{
    public static readonly (string Name, Action Test)[] Tests =
    [
        ("no bot straightens a unit that is already straight, on any of several deals; with him bowed the card is still weighed", PowerOfOne),
        ("the engine's answer: what an action spends is not an effect; a straightening, a draw, a decision or a Reaction that alters the outcome is", ChangesNothing),
    ];

    private const string PowerOfOneCard = "oracle-l5r-8265", Commander = "oracle-l5r-1765";
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static (MatchEngine Game, int Seat, CardInstance Card, CardInstance Hero) Position(bool bowed, int version = 0)
    {
        // As in his game: the other player's Action Phase, and that player has just passed, so a pass ends the phase.
        var s = MatchEngine.CreateStarterMatch().State; var seat = 1 - s.ActivePlayerId;
        s.Phase = Phase.Action; s.PriorityPlayerId = seat; s.PendingChoice = null; s.ConsecutivePasses = 1; s.Version += version;
        foreach (var id in s.Players[seat].Hand) s.Cards.Remove(id);
        s.Players[seat].Hand.Clear();
        var hero = new CardInstance { Id = "fx-hero", DefinitionId = Commander, OwnerId = seat, Zone = Zone.Home, FaceUp = true, Bowed = bowed }; s.Cards.Add(hero.Id, hero);
        var card = new CardInstance { Id = "fx-one", DefinitionId = PowerOfOneCard, OwnerId = seat, Zone = Zone.Hand }; s.Cards.Add(card.Id, card); s.Players[seat].Hand.Add(card.Id);
        return (MatchEngine.FromTestState(s), seat, card, hero);
    }

    private static (GameCommand? Command, string Searched) Choice(BotLevel level, bool bowed, int version = 0)
    {
        var (game, seat, _, _) = Position(bowed, version);
        var bot = level.NewMemory(); bot.Sampler = seed => game.Sample(seat, seed);
        var command = TrainingOpponent.Choose(game.GetView(seat), game.QueryActions(seat), bot).Command;
        return (command, string.Join("\n", bot.LookLog));
    }

    private static void PowerOfOne()
    {
        foreach (var level in Enum.GetValues<BotLevel>())
        {
            for (var version = 0; version < (level == BotLevel.Hard ? 4 : 1); version++)
            {
                var (command, searched) = Choice(level, bowed: false, version);
                Check(command is not null && command.CardId != "fx-one", $"{level.Label()}, deal {version}: played on a straight unit");
                Check(!searched.Contains("power-one"), $"{level.Label()}, deal {version}: the look-ahead weighed it: {searched}");
            }
            // The control: with him bowed it is played, or (Hard, which may prefer to let the phase end) weighed by the look-ahead.
            var (straightened, weighed) = Choice(level, bowed: true);
            Check(straightened?.CardId == "fx-one" || weighed.Contains("power-one"), $"{level.Label()}: a bowed Commander is not straightened");
        }
    }

    private static void ChangesNothing()
    {
        GameCommand Use(MatchEngine e, int seat) => e.QueryActions(seat).First(a => a is { Enabled: true, Command.CardId: "fx-one" }).Command!;
        var (straight, seat, card, _) = Position(bowed: false);
        Check(straight.ChangesNothing(Use(straight, seat)), "nothing to straighten: " + string.Join(", ", straight.ActionChanges(Use(straight, seat))));
        Check(straight.State.Cards[card.Id].Zone == Zone.Hand && straight.State.PriorityPlayerId == seat, "asking plays nothing");
        var (bowed, _, _, hero) = Position(bowed: true);
        Check(bowed.ActionChanges(Use(bowed, seat)).SequenceEqual([$"/Cards/{hero.Id}/Bowed"]), "the straightening is the one change");
        Check(!straight.ChangesNothing(Use(straight, seat) with { PerformerId = "no-such-card" }), "a refused action is not called useless");
    }
}
