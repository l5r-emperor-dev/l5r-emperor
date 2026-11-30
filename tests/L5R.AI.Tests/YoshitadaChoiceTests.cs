using L5R.AI;
using L5R.Core;

// Issue #1386 (Mendon): with R-103's "targeted" half, Doji Yoshitada's "choose a player who gains or loses 2 Honor" that picks the other player to GAIN rehonors that player's dishonorable
// target instead. The bots must never choose it. The real engine opens the choice; each level answers it.
internal static class YoshitadaChoiceTests
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static MatchEngine Prompted(out string enemyId)
    {
        var s = MatchEngine.CreateEconomyScenario().State;
        foreach (var p in s.Players) { foreach (var id in p.Hand.ToArray()) s.Cards.Remove(id); p.Hand.Clear(); }
        s.Phase = Phase.Battle; s.ActivePlayerId = 0; s.PriorityPlayerId = 0; s.CurrentBattleProvince = 0; s.UnresolvedBattlefields = [0];
        var yoshitada = new CardInstance { Id = "yoshitada", DefinitionId = "oracle-l5r-2179", OwnerId = 0, Zone = Zone.Battlefield, FaceUp = true, ProvinceIndex = 0 };
        var enemy = new CardInstance { Id = "enemy", DefinitionId = "training-lion-samurai", OwnerId = 1, Zone = Zone.Battlefield, FaceUp = true, ProvinceIndex = 0, Dishonorable = true };
        s.Cards[yoshitada.Id] = yoshitada; s.Cards[enemy.Id] = enemy;
        var e = MatchEngine.FromTestState(s);
        var result = e.Execute(new GameCommand("useAbility", 0, e.Version, CardId: yoshitada.Id, AbilityId: "yoshitada-bow", Selections: [new SlotSelection("target", [enemy.Id])]));
        Check(result.Accepted, "Yoshitada's action refused: " + result.Error);
        Check(e.QueryActions(0).Any(a => a.Type == "chooseEffect" && a.Enabled && a.Command?.Choice == "opponent-gain"), "the four answers are offered, opponent-gain among them");
        enemyId = enemy.Id;
        return e;
    }

    public static readonly (string, Action)[] Tests =
    [
        ("Doji Yoshitada's choice: no level chooses to have the other player gain Honor (it would only rehonor his dishonorable target)", () =>
        {
            foreach (var level in new[] { BotLevel.Easy, BotLevel.Moderate, BotLevel.Hard })
            {
                var e = Prompted(out _);
                var choice = TrainingOpponent.Choose(e.GetView(0), e.QueryActions(0), level.NewMemory()).Command;
                Check(choice is { Type: "chooseEffect" }, $"{level.Label()}: answered the choice ({choice?.Type})");
                Check(choice!.Choice != "opponent-gain", $"{level.Label()}: chose opponent-gain");
            }
        }),
        ("the rule the bots avoid: choosing opponent-gain rehonors the opponent's dishonorable target and gives him no Honor", () =>
        {
            var e = Prompted(out var enemy);
            var honor = e.State.Players[1].Honor;
            var gain = e.QueryActions(0).First(a => a.Type == "chooseEffect" && a.Command?.Choice == "opponent-gain").Command!;
            Check(e.Execute(gain).Accepted, "opponent-gain refused");
            Check(!e.State.Cards[enemy].Dishonorable && e.State.Players[1].Honor == honor, "the target is rehonored and his controller gains nothing");
        }),
    ];
}
