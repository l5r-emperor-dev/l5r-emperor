using L5R.AI;
using L5R.Core;

// Issue #1388 (Mendon): the bots choose themselves for "choose a player who gains Honor" and the opponent for "... who loses Honor". Real engine windows; each level picks among the
// play's per-player options (the Reaction is offered as one option per player; the bot is asked which).
internal static class PlayerChoiceDefaultTests
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private static CardInstance Put(MatchState s, string def, int owner, Zone zone, int? province = null)
    {
        var c = new CardInstance { Id = "pc-" + s.Cards.Count, DefinitionId = def, OwnerId = owner, Zone = zone, FaceUp = zone != Zone.Hand, ProvinceIndex = province };
        s.Cards[c.Id] = c; if (zone == Zone.Hand) s.Players[owner].Hand.Add(c.Id);
        return c;
    }

    // The entering-play window of the training choose-a-player Personality (gain and lose Reactions, each offered once per player).
    private static MatchEngine EntryWindow()
    {
        var s = MatchEngine.CreateEconomyScenario().State;
        for (var i = 0; i < 10; i++) Put(s, "training-marketplace", 0, Zone.Home);
        s.Players[0].Honor = 20;
        var id = s.Players[0].Provinces[0].CardId!; s.Cards[id].DefinitionId = "training-choose-player-personality"; s.Cards[id].FaceUp = true;
        var e = MatchEngine.FromTestState(s);
        Check(e.Execute(new GameCommand("purchase", 0, e.Version, CardId: id, SourceIds: e.PaymentOptions(0, e.QuotePurchase(0, id).Cost).First().SourceIds)).Accepted, "recruit refused");
        Check(e.State.PendingChoice?.Type == "entryReaction", "the entering-play window is open");
        return e;
    }

    // Words Have Strength after the other player's Battle action destroyed this player's Courtier.
    private static MatchEngine WordsWindow()
    {
        var s = MatchEngine.CreateEconomyScenario().State;
        foreach (var p in s.Players) { foreach (var id in p.Hand.ToArray()) s.Cards.Remove(id); p.Hand.Clear(); }
        s.Phase = Phase.Battle; s.ActivePlayerId = 1; s.PriorityPlayerId = 1; s.CurrentBattleProvince = 0; s.UnresolvedBattlefields = [0];
        var assault = Put(s, "oracle-l5r-9934", 1, Zone.Hand);
        var tactician = Put(s, "training-lion-samurai", 1, Zone.Battlefield, 0); tactician.GrantedKeywords.Add(new("Tactician", "test", GrantDuration.Permanent));
        var victim = Put(s, "training-crane-samurai", 0, Zone.Battlefield, 0); victim.GrantedKeywords.Add(new("Courtier", "test", GrantDuration.Permanent));
        Put(s, "oracle-l5r-9377", 0, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        var play = e.QueryActions(1).First(a => a.Enabled && a.Command?.AbilityId == "tactical-assault-destroy" && a.CardId == assault.Id);
        Check(e.Execute(play.Command! with { TargetId = victim.Id, PerformerId = tactician.Id }).Accepted, "Tactical Assault refused");
        while (e.State.PendingChoice?.Type is "beforeActionReaction" or "attackReaction") e.Execute(new GameCommand("declineReaction", e.State.PriorityPlayerId, e.Version));
        Check(e.State.PendingChoice?.Type == "afterActionResolvedReaction", "Words Have Strength's window is open: " + e.State.PendingChoice?.Type);
        return e;
    }

    private static void Expect(Func<MatchEngine> window, string ability, bool self)
    {
        foreach (var level in new[] { BotLevel.Easy, BotLevel.Moderate, BotLevel.Hard })
        {
            var e = window();
            var offered = e.QueryActions(0).Where(a => a.Enabled && a.Command?.AbilityId == ability).ToArray();
            Check(offered.Select(a => a.Command!.TargetPlayerId).Distinct().Count() == 2, $"{ability} is offered for both players");
            var chosen = TrainingOpponent.Choose(e.GetView(0), offered, level.NewMemory()).Command;
            Check(chosen?.AbilityId == ability, $"{level.Label()}: played {ability} ({chosen?.Type} {chosen?.AbilityId})");
            Check(chosen!.TargetPlayerId == (self ? 0 : 1), $"{level.Label()}: {ability} chose player {chosen.TargetPlayerId}, expected {(self ? "itself" : "the opponent")}");
        }
    }

    public static readonly (string, Action)[] Tests =
    [
        ("choose a player who gains Honor: every level chooses itself", () => Expect(EntryWindow, "training-choose-player-gain", self: true)),
        ("choose a player who loses Honor: every level chooses the opponent", () => Expect(EntryWindow, "training-choose-player-lose", self: false)),
        ("Words Have Strength ('choose a player, who loses 3 Honor'): every level chooses the opponent", () => Expect(WordsWindow, "words-strength-action", self: false)),
    ];
}
