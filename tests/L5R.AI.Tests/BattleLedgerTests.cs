using System.Text.Json;
using L5R.AI;
using L5R.Core;

// Issue #1576 (Highlander stage 1, the battle ledger): Mendon's interview position Q18 (replay 20261209-092756-152, command 67, turn 7). Ahead on paper, he passed and kept his
// answers; Hard spends a bow there. With hlLedger the search finds that the bows end the attack exactly as passing does, so it passes.
internal static class BattleLedgerTests
{
    public static readonly (string Name, Action Test)[] Tests =
    [
        ("hlLedger: at interview position Q18 Hard spends a bow that changes nothing; Highlander with the battle ledger finds the bows end the attack as passing does, and passes", PassesWhenNothingChanges),
    ];

    private const int Q18 = 67;

    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static void PassesWhenNothingChanges()
    {
        var replay = JsonSerializer.Deserialize<ReplayRecord>(File.ReadAllText("replays/games/practice-20261209-092756-152.json"), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var game = MatchEngine.Setup(replay with { ContentVersion = MatchEngine.ContentVersion });
        foreach (var command in replay.Commands.Take(Q18)) Check(game.Execute(command).Accepted, $"the replay is refused before command {Q18}: {command.Type}");
        Check(game.Phase == Phase.Battle && replay.Commands[Q18].Type == "pass", $"the position moved: {game.Phase} / {replay.Commands[Q18].Type}");
        GameCommand? Ask(BotContext bot) { bot.Sampler = sample => game.Sample(0, sample); return HumanReplayCompare.Ask(game.Clone(), 0, bot, roundTrip: false); }
        var hard = BotContext.Hard();
        Check(Ask(hard)?.Type is not ("pass" or "passAllBattles"), $"without the ledger Hard should spend a card here; if it now passes, this test no longer proves the ledger ({string.Join(" / ", hard.LookLog)})");
        // The search's limit is wall-clock (16 s): on a busy machine it ran out (16.1 s) and the unsearched choice stood. This tests the decision, not the speed.
        var ledger = BotContext.Highlander(["hlLedger", "-lkT", "lkT=180"]);
        var answer = Ask(ledger);
        Check(answer?.Type == "pass", $"with hlLedger the bot should pass, chose {answer?.Type ?? "nothing"} ({string.Join(" / ", ledger.LookLog)})");
        Check(ledger.LookLog.Any(l => l.Contains("ends the attack as passing does")), $"the pass should come from the ledger ({string.Join(" / ", ledger.LookLog)})");
    }
}
