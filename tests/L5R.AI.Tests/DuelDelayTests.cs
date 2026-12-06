using L5R.AI;
using L5R.Core;
using System.Text.Json;

// Issue #1475 (Mendon): a bot that loses a duel and is offered "delay the effects of losing this duel" always takes it. Each of the seven optional delay Focus Effects is put in a real lost duel,
// and the answer is asked of both bot paths: the duel screen's DuelOpponent and TrainingOpponent at every level (the arena's path).
internal static class DuelDelayTests
{
    private const string Ichizo = "oracle-l5r-5104"; // Mirumoto Ichizo, Experienced: "duel him. Destroy the duel's loser"
    private static readonly string[] DelayCards = ["oracle-l5r-7991", "oracle-l5r-7995", "oracle-l5r-8137", "oracle-l5r-8138", "oracle-l5r-8207", "oracle-l5r-8362", Wave829Abilities.Duty];

    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    public static void Run()
    {
        var choosers = new (string Name, Func<MatchView, ActionOption[], GameCommand?> Choose)[]
        {
            ("duel screen", DuelOpponent.Choose),
            ("Easy", (v, a) => TrainingOpponent.Choose(v, a, BotLevel.Easy.NewMemory()).Command),
            ("Moderate", (v, a) => TrainingOpponent.Choose(v, a, BotLevel.Moderate.NewMemory()).Command),
            ("Hard", (v, a) => TrainingOpponent.Choose(v, a, BotLevel.Hard.NewMemory()).Command),
        };
        Check(DelayCards.Length == EmperorRulingR2Abilities.DelayFocusEffects.Length + 1, "a delay Focus Effect was added: add its card here");
        var failures = new List<string>();
        foreach (var card in DelayCards)
            foreach (var (who, choose) in choosers)
            {
                var name = CardCatalog.Get(card).Name;
                var (e, target) = LostDuel(card);
                Check(e.State.PendingChoice is { Type: "focusEffectChoice", PlayerId: 0 }, $"{name}: the engine did not offer the loser the delay");
                var view = JsonSerializer.Deserialize<MatchView>(JsonSerializer.Serialize(e.GetView(0)))!;
                var actions = JsonSerializer.Deserialize<ActionOption[]>(JsonSerializer.Serialize(e.QueryActions(0)))!;
                var command = choose(view, actions);
                if (command is not { Type: "chooseFocusEffect", TargetId: MatchEngine.DuelLossDelayKey }) { failures.Add($"{name} / {who}: chose {command?.Type} {command?.TargetId}{command?.Choice}"); continue; }
                Check(e.Execute(command).Accepted, $"{name} / {who}: the engine refused the delay");
                Check(e.State.Events.Any(x => x.Type == "duelLossDelayed") && e.State.Cards[target].Zone == Zone.Battlefield, $"{name} / {who}: the loser was not spared by the delay");
                Check(e.State.DelayedEffects.Any(d => d.CardId == target && d.Until == DelayUntil.NextDynastyPhase), $"{name} / {who}: no effect is waiting for the next Dynasty Phase");
            }
        Check(failures.Count == 0, "bots that did not delay: " + string.Join("; ", failures));

        // Any other Focus Effect choice is answered as before: the duel screen's bot declines it.
        var (other, _) = LostDuel(DelayCards[0]);
        var v = other.GetView(0);
        ActionOption[] plain = [new("chooseFocusEffect", "Take a card", true, null, new("chooseFocusEffect", 0, v.Version, CardId: "focus", TargetId: "some-card")),
            new("chooseFocusEffect", "Take nothing", true, null, new("chooseFocusEffect", 0, v.Version, CardId: "focus", Choice: "decline"))];
        Check(DuelOpponent.Choose(v, plain)?.Choice == "decline", "a Focus Effect choice that is not the delay is still declined");
    }

    // Player 1's Ichizo challenges player 0's Personality and wins on Chi; player 0 focused `focusDef`. Stops at the delay decision.
    private static (MatchEngine E, string TargetId) LostDuel(string focusDef)
    {
        var s = MatchEngine.CreateEconomyScenario().State;
        foreach (var p in s.Players) { foreach (var id in p.Hand.ToArray()) s.Cards.Remove(id); p.Hand.Clear(); }
        s.Phase = Phase.Battle; s.ActivePlayerId = 1; s.PriorityPlayerId = 1; s.CurrentBattleProvince = 0; s.UnresolvedBattlefields = [0];
        CardInstance Add(string def, int owner, Zone zone)
        {
            var c = new CardInstance { Id = $"fx-{s.Cards.Count}", DefinitionId = def, OwnerId = owner, Zone = zone, FaceUp = zone != Zone.Hand, ProvinceIndex = zone == Zone.Battlefield ? 0 : null };
            s.Cards.Add(c.Id, c);
            if (zone == Zone.Hand) s.Players[owner].Hand.Add(c.Id);
            return c;
        }
        var ichizo = Add(Ichizo, 1, Zone.Battlefield);
        var target = Add("training-crane-samurai", 0, Zone.Battlefield);
        ichizo.Modifiers.Add(new("test-fixture", "test-fixture", "Chi", 20));
        target.Modifiers.Add(new("test-source", "test", "Force", 10)); // his army wins the battle, so only the duel would destroy him
        var focus = Add(focusDef, 0, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        void Accept(GameCommand c) { var r = e.Execute(c); Check(r.Accepted, $"fixture: {c.Type} refused: {r.Error}"); }
        var challenge = e.QueryActions(1).First(a => a.Enabled && a.Command?.AbilityId == "ichizo-exp-duel" && (a.TargetIds?.Contains(target.Id) ?? false)).Command! with { TargetId = target.Id };
        Accept(challenge);
        for (var guard = 0; e.State.PendingChoice is { Type: "beforeActionReaction" or "attackReaction" or "duelReaction" } && guard < 12; guard++)
            Accept(new GameCommand(e.State.PendingChoice.Type == "duelReaction" ? "declineDuelReaction" : "declineReaction", e.State.PriorityPlayerId, e.Version));
        Accept(new GameCommand("focus", 0, e.Version, CardId: focus.Id));
        for (var guard = 0; e.State.PendingDuel is { Stage: "Focusing" or "DuelistRefocus" } duel && guard < 6; guard++)
            Accept(duel.Stage == "Focusing" ? new GameCommand("strike", duel.TurnPlayerId, e.Version) : new GameCommand("duelistRefocus", e.State.PriorityPlayerId, e.Version));
        return (e, target.Id);
    }
}
