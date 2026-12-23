using Godot;
using L5R.Core;
using System.Reflection;

namespace L5R.Client;

public partial class Main
{
    // Issue #1666: the four Strategy Attacks the audit found the screens could not show, on the real table: Unseen Assailant compared against Chi (aimed with its Ranged tab and destruction
    // symbol), Deliberations (the symbol follows the Gold paid), Engulfing Flames' second target (the Attack target screen) and Power of Strength (the tab and symbol once its targets are chosen).
    private sealed record StrategyAttackTable(MatchEngine Engine, string Card, string Performer, string Weak, string Strong);

    private static StrategyAttackTable StrategyAttackFixture(int strategy, string? performerDefinition = null, Action<MatchState, CardInstance>? extra = null)
    {
        var state = MatchEngine.CreatePublishedTestMatch(42).State;
        state.Phase = Phase.Battle; state.ActivePlayerId = state.PriorityPlayerId = 0; state.PendingChoice = null;
        state.CurrentBattleProvince = 0; state.UnresolvedBattlefields = [0];
        var card = SupportFixtureCard(state, strategy, 0, Zone.Hand);
        var performer = SupportFixtureCard(state, performerDefinition ?? "training-lion-samurai", 0, Zone.Battlefield, 0);
        foreach (var keyword in new[] { "Ninja", "Monk" }) performer.GrantedKeywords.Add(new(keyword, "attack-capture", GrantDuration.Permanent));
        CardInstance Enemy(int force, int chi)
        {
            var enemy = SupportFixtureCard(state, "training-crane-samurai", 1, Zone.Battlefield, 0);
            enemy.Modifiers.Add(new("attack-capture", "attack-capture", "Force", force - CardCatalog.Get(enemy.DefinitionId).Force));
            enemy.Modifiers.Add(new("attack-capture", "attack-capture", "Chi", chi - CardCatalog.Get(enemy.DefinitionId).Chi));
            return enemy;
        }
        var weak = Enemy(2, 1); var strong = Enemy(9, 9);
        for (var i = 0; i < 8; i++) SupportFixtureCard(state, "training-farm", 0, Zone.Home);
        extra?.Invoke(state, performer);
        var engine = (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [state])!;
        return new(engine, card.Id, performer.Id, weak.Id, strong.Id);
    }

    private async Task CaptureStrategyAttacks()
    {
        // Unseen Assailant compared against Chi: no "no target" choice, still the Attack target screen and its Ranged tab; Ranged 3 against the 2 Force / 1 Chi and the 9/9 enemies.
        var unseen = StrategyAttackFixture(9011);
        await LoadSupportFixture(unseen.Engine, 0);
        var chi = Actions.First(a => a.Enabled && a.CardId == unseen.Card && a.Command?.Choice == "chi");
        Choose(chi); await EventFrames(30);
        SupportRequire(AttackTargetActive, "Unseen Assailant compared against Chi did not open the Attack target screen");
        await SupportClick(AttackCardFace(unseen.Strong)); await EventFrames(30);
        CheckAttackTab("Ranged", unseen.Performer);
        SupportRequire(!_attackTab.ShowsDestruction, "Ranged 3 against Chi 9 shows the destruction symbol");
        await SupportClick(AttackCardFace(unseen.Weak)); await EventFrames(30);
        CheckAttackTab("Ranged", unseen.Performer);
        SupportRequire(_attackTab.ShowsDestruction, "Ranged 3 against Chi 1 does not show the destruction symbol");
        await SupportCapture("-unseen-chi"); await AttackCloseCaptureOf(unseen.Performer, "-unseen-chi-close");
        GD.Print("ATTACK_STRATEGY: Unseen Assailant compared against Chi shows its Ranged tab and destruction symbol");

        // Deliberations: strength is the Gold paid minus two; against 2 Force the symbol appears at 4 Gold, not at 3. It names no performer, so its tab sits on the target (Mendon: "on the target").
        var deliberations = StrategyAttackFixture(10548);
        await LoadSupportFixture(deliberations.Engine, 0);
        Choose(Actions.First(a => a.Enabled && a.CardId == deliberations.Card && a.Attack is not null)); await EventFrames(30);
        SupportRequire(AttackTargetActive, "Deliberations did not open the Attack target screen");
        SupportRequire(!_attackTab.Visible, "Deliberations shows a tab before its target is chosen");
        await SupportClick(AttackCardFace(deliberations.Weak)); await EventFrames(20);
        // The amount is the Gold of the Holdings the player bows (Main.PaymentMethods.cs): bow farms until it is 3, then one more.
        var farms = _tiles.Where(t => t.Card.OwnerId == 0 && t.Card.Definition?.Id == "training-farm").Select(t => t.Card.Id).ToArray();
        async Task PayUpTo(int amount)
        {
            foreach (var farm in farms)
            {
                if ((_chosen?.Command?.GoldAmount ?? 0) >= amount && _sources.Count > 0) break;
                if (_sources.Contains(farm)) continue;
                CycleCardPayment(FindCard(farm)!); await EventFrames(10); // the farms sit at home, off the battle's framing: the payment click itself (Main.GoldPaymentCapture.cs covers the pointer)
            }
            SupportRequire(_chosen?.Command?.GoldAmount == amount, $"bowing farms paid {_chosen?.Command?.GoldAmount}, not {amount}");
        }
        await PayUpTo(3); await EventFrames(30);
        CheckAttackTab("Ranged", deliberations.Card);
        var targetCenter = ScreenCenter(_tiles.Single(t => t.Card.Id == deliberations.Weak)); var tab = _attackTab.GetGlobalRect();
        SupportRequire(_attackTab.Inbound && tab.End.X < targetCenter.X && targetCenter.X - tab.End.X < tab.Size.X * 3 && Math.Abs(tab.GetCenter().Y - targetCenter.Y) < tab.Size.Y * 4,
            $"Deliberations' tab is not against its target's left edge: tab {tab}, target centre {targetCenter}");
        SupportRequire(!_attackTab.ShowsDestruction, "Deliberations paying 3 (Ranged 1) shows the destruction symbol against 2 Force");
        await SupportCapture("-deliberations-3");
        await PayUpTo(4); await EventFrames(30);
        SupportRequire(_attackTab.ShowsDestruction, "Deliberations paying 4 (Ranged 2) does not show the destruction symbol against 2 Force");
        await SupportCapture("-deliberations-4"); await AttackCloseCaptureOf(deliberations.Weak, "-deliberations-4-close");
        GD.Print("ATTACK_STRATEGY: Deliberations' destruction symbol follows the Gold paid");

        // Engulfing Flames: its Ranged 4 Attack's target is chosen after the first effect, on the Attack target screen; nothing happens until it is confirmed.
        var flames = StrategyAttackFixture(2342, extra: (_, monk) => monk.Tokens.Add(new("attack-capture-fire", "Fire", "attack-capture")));
        await LoadSupportFixture(flames.Engine, 0);
        var play = Actions.First(a => a.Enabled && a.CardId == flames.Card && a.Command?.AbilityId == "engulfing-flames-destroy");
        await _session.Submit(play.Command! with { Selections = play.Slots?.Where(s => s.Min > 0).Select(s => new SlotSelection(s.Slot, s.CardIds.Take(s.Min).ToArray())).ToArray() });
        await WaitDecisionPresentation(); await EventFrames(20);
        await OtherSeatDeclinesUntil(() => View.PendingChoice?.Type == "sequencedTarget");
        SupportRequire(SequencedAttackActive, "Engulfing Flames did not reach its second target: " + View.PendingChoice?.Type);
        await EventFrames(30);
        var commit = StabilizationButtons(_decisionActions).Single(b => b.Name == "CommitAction");
        SupportRequire(commit.Disabled, "Confirm attack is enabled before a target is chosen");
        CheckAttackTab("Ranged", flames.Performer);
        SupportRequire(!_attackTab.ShowsDestruction, "the tab shows the destruction symbol before a target is chosen");
        await SupportClick(_tiles.Single(t => t.Card.Id == flames.Weak), reachable: true); await EventFrames(30);
        SupportRequire(_sequencedPick == flames.Weak, "clicking the 2 Force Personality on the table did not select him");
        CheckAttackTab("Ranged", flames.Performer);
        SupportRequire(_attackTab.ShowsDestruction, "Ranged 4 against 2 Force does not show the destruction symbol");
        await SupportCapture("-engulfing-flames"); await AttackCloseCaptureOf(flames.Performer, "-engulfing-flames-close");
        commit = StabilizationButtons(_decisionActions).Single(b => b.Name == "CommitAction");
        await SupportClick(commit); await WaitDecisionPresentation(); await EventFrames(30);
        await OtherSeatDeclinesUntil(() => FindCard(flames.Weak)?.Zone is not (Zone.Battlefield or Zone.Home));
        SupportRequire(FindCard(flames.Weak)?.Zone is not (Zone.Battlefield or Zone.Home), "Confirm attack did not destroy the chosen target");
        GD.Print("ATTACK_STRATEGY: Engulfing Flames' second target is chosen on the Attack target screen");

        // Power of Strength: once its two Personalities are chosen, the bow choice shows the Ranged tab with the first one's Force against the other.
        var strongman = CardCatalog.PlayableFromDecks.Where(c => c.Type == CardType.Personality && c.Force >= 7 && c.GoldCost >= 9).OrderBy(c => (c.Abilities ?? []).Length).ThenBy(c => c.Id, StringComparer.Ordinal).First();
        var power = StrategyAttackFixture(6034, strongman.Id);
        await LoadSupportFixture(power.Engine, 0);
        var option = Actions.First(a => a.Enabled && a.CardId == power.Card && a.Command?.PerformerId == power.Performer);
        Choose(option); await EventFrames(30);
        SupportRequire(_attackTab.Current is { Kind: "Ranged" } drafted && drafted.SourceId == power.Performer && !_attackTab.ShowsDestruction, "Power of Strength shows no Ranged tab while its targets are chosen: " + _attackTab.Current);
        await SupportCapture("-power-of-strength-choosing");
        // First: the 9 Force Personality (the strength); other: the 2 Force one.
        await _session.Submit(option.Command! with { TargetId = power.Strong, Selections = [new("first", [power.Strong]), new("other", [power.Weak])] });
        await WaitDecisionPresentation(); await EventFrames(40);
        SupportRequire(View.PendingAttack is { TargetId: { } aimed } && aimed == power.Weak, "Power of Strength's bow choice does not name the Attack's target: " + View.PendingAttack);
        CheckAttackTab("Ranged", power.Performer);
        SupportRequire(_attackTab.ShowsDestruction, "Ranged 9 against 2 Force does not show the destruction symbol at the bow choice");
        await SupportCapture("-power-of-strength"); await AttackCloseCaptureOf(power.Performer, "-power-of-strength-close");
        GD.Print("ATTACK_STRATEGY: Power of Strength shows its tab while chosen and its symbol at the bow choice");
    }

    private async Task AttackCloseCaptureOf(string cardId, string suffix)
    {
        var savedZoom = _cameraZoom; var savedCenter = _cameraCenter;
        ZoomTable(2.6f, _tableViewport.GetGlobalTransform().AffineInverse() * ScreenCenter(_tiles.Single(t => t.Card.Id == cardId)));
        await EventFrames(30); await SupportCapture(suffix);
        _cameraZoom = savedZoom; _cameraCenter = savedCenter; ApplyTableCamera(); await EventFrames(12);
    }
}
