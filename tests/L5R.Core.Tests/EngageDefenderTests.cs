using L5R.Core;

// Issue #1513 (audit of the Engage window for the Defender): a Recon Strategy played by the Defender after engaging opens the after-action window when a Reaction answers it
// (Advanced Intelligence). That window replaced the Engage window, which never closed: the Attacker resumed and the Defender lost the first opportunity (fixed by issue #1511).
// Every Recon Strategy of the Engage window, played by the Defender with Advanced Intelligence in hand: the Engage window comes back and closes, and the Defender still has
// the first opportunity, with no pass made for them.
internal static class EngageDefenderTests
{
    private const string AdvancedIntelligence = "oracle-l5r-10135";

    public static void Run(TestRunner runner) => runner.Run("engage-defender", [
        ("The Defender's Recon Strategies after engaging (Seeking the Truth, Torch's Flame Flickers, Watchers in the Dark, Burn the Towers, Surrounded!, Forest Cover's two): with Advanced Intelligence answering, the Engage window returns and the Defender keeps the first opportunity", ReconStrategiesKeepTheFirstOpportunity),
    ]);

    private static readonly (string Card, string Ability)[] ReconStrategies =
    [
        ("oracle-l5r-6566", "seeking-truth-recon"), ("oracle-l5r-8639", "torch-flame-recon"), ("oracle-l5r-9944", "watchers-dark-recon"), ("oracle-l5r-1180", "burn-towers-recon"),
        ("oracle-l5r-7668", "p2-surrounded-recon"), ("oracle-l5r-10372", "wl-forest-cover-recon"), ("oracle-l5r-10372", "wl-forest-cover-attach"),
    ];

    private static void ReconStrategiesKeepTheFirstOpportunity()
    {
        foreach (var (cardId, ability) in ReconStrategies)
        {
            var name = CardCatalog.Get(cardId).Name + " (" + ability + ")";
            // Player 0 attacks player 1's province; the Defender's three Scouts face two enemy units, one carrying a Weapon.
            var s = MatchEngine.CreateEconomyScenario().State;
            foreach (var p in s.Players) { foreach (var id in p.Hand.ToArray()) s.Cards.Remove(id); p.Hand.Clear(); }
            s.Phase = Phase.BattleSelection; s.ActivePlayerId = 0; s.PriorityPlayerId = 0; s.CurrentBattleProvince = null; s.UnresolvedBattlefields = [0];
            for (var i = 0; i < 3; i++)
            {
                var scout = Batch336Support.Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
                scout.GrantedKeywords.Add(new("Scout", "test-fixture", GrantDuration.Permanent));
            }
            var enemy = Batch336Support.Add(s, "training-lion-veteran", 0, Zone.Battlefield, province: 0);
            Batch336Support.Add(s, "training-costly-weapon", 0, Zone.Attached, province: 0, parent: enemy.Id);
            Batch336Support.Add(s, cardId, 1, Zone.Hand);
            Batch336Support.Add(s, AdvancedIntelligence, 1, Zone.Hand);
            Batch336Support.Add(s, "training-unique-follower", 1, Zone.Hand); // Forest Cover's Follower to attach
            var e = MatchEngine.FromTestState(s);
            Accept(e, new GameCommand("selectBattle", 0, e.Version, Province: 0));
            Batch336Support.Eq(e.State.PendingChoice?.Type, "engageReaction", name + ": the Engage window opens");
            Accept(e, new GameCommand("declineReaction", 0, e.Version)); // the Attacker passes first
            var option = e.QueryActions(1).FirstOrDefault(a => a.Enabled && a.Command?.AbilityId == ability) ?? throw new Exception(name + " is not offered to the Defender");
            var events = e.State.Events.Count;
            Accept(e, option.TargetIds is { Length: > 0 } targets && option.Command!.TargetId is null ? option.Command with { TargetId = targets[0] } : option.Command!);
            Batch336Support.Eq(e.State.PendingChoice?.Type, "afterActionResolvedReaction", name + ": its resolution opens the after-action window for Advanced Intelligence");
            Accept(e, new GameCommand("declineReaction", e.State.PriorityPlayerId, e.Version));
            Batch336Support.Eq(e.State.PendingChoice?.Type, "engageReaction", name + ": the Engage window is given back");
            while (e.State.PendingChoice?.Type == "engageReaction") Accept(e, new GameCommand("declineReaction", e.State.PriorityPlayerId, e.Version));
            var st = e.State;
            Batch336Support.Check(st.Phase == Phase.Battle && st.PendingChoice is null && st.PendingEngage is null, name + ": the Engage window closed and nothing is left open");
            Batch336Support.Check(st.FirstActionPlayerId == 1 && st.PriorityPlayerId == 1 && st.ConsecutivePasses == 0, $"{name}: the Defender has the first opportunity (first {st.FirstActionPlayerId}, priority {st.PriorityPlayerId}, passes {st.ConsecutivePasses})");
            Batch336Support.Check(!st.Events.Skip(events).Any(x => x.Type == "passed"), name + ": no Battle pass was made for anyone");
        }
    }

    private static void Accept(MatchEngine e, GameCommand command)
    {
        var result = e.Execute(command);
        if (!result.Accepted) throw new Exception($"{command.Type}/{command.AbilityId} refused: {result.Error}");
    }
}
