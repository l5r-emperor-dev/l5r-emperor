using System.Text.Json;
using L5R.AI;
using L5R.Core;

// Issue #1649 (Highlander stage 4): interview position Q4. The opponent holds 42 Honor and two Provinces and wins when their turn begins; the bot kept four of eight unbowed Personalities home
// and attacked one Province. hlFinal decides before any search, so the test is quick. (hlRace needs the Honor history of a whole game: the opt-in decision test Q6, HighlanderDecisions.cs.)
internal static class FinalTurnTests
{
    public static readonly (string, Action)[] Tests =
    [
        ("hlFinal: at interview position Q4, on the turn before the opponent wins, every standing Province is attacked with more than its Strength", EveryProvinceIsAttacked),
    ];

    private const int Declare = 193;

    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static void EveryProvinceIsAttacked()
    {
        var replay = JsonSerializer.Deserialize<ReplayRecord>(File.ReadAllText("replays/games/practice-20261203-143600-080.json"), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var game = MatchEngine.Setup(replay with { ContentVersion = MatchEngine.ContentVersion });
        foreach (var command in replay.Commands.Take(Declare)) Check(game.Execute(command).Accepted, $"the replay is refused before command {Declare}: {command.Type}");
        Check(replay.Commands[Declare] is { Type: "declareAttack", PlayerId: 1 }, $"the position moved: {game.Phase} / {replay.Commands[Declare].Type}");
        var bot = BotContext.Highlander(["hlFinal"]); bot.Sampler = sample => game.Sample(1, sample);
        GameCommand? Ask() => HumanReplayCompare.Ask(game.Clone(), 1, bot, roundTrip: false);
        Check(Ask()?.Type == "declareAttack", "with hlFinal the bot should attack");
        Check(game.Execute(replay.Commands[Declare]).Accepted, "the attack declaration is refused");
        var attack = Ask();
        var view = game.GetView(1);
        var me = view.Players.Single(p => p.Id == 1); var them = view.Players.Single(p => p.Id != 1);
        foreach (var province in them.Provinces.Where(p => !p.Destroyed))
        {
            var sent = attack?.Assignments?.Where(a => a.Value == province.Index).Select(a => a.Key).ToHashSet() ?? [];
            var force = me.Home.Where(c => sent.Contains(c.Id) || c.AttachedTo is { } on && sent.Contains(on)).Sum(c => c.Force);
            Check(force > province.Strength, $"Province {province.Index} (Strength {province.Strength}) is sent {force} Force");
        }
    }
}
