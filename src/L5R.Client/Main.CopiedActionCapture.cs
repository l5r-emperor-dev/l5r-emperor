using Godot;
using L5R.Core;
using System.Reflection;

namespace L5R.Client;

// Mendon: Isawa Ikariya cast Extending Influence to copy Isawa Mina's Battle ability, and "the ability was not listed in the sidebar when selecting Ikariya". It was listed, below the tall
// "Currently copied" summary, out of view. Native check (tools/check-copy-ui.sh "<res> copied"): the copy is made by the real engine, and in the battle the copied ability's button is
// in view in the sidebar when Ikariya is selected, above that summary, and starts the play.
public partial class Main
{
    private static MatchEngine CopiedActionEngine(MatchState s) => (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [s])!;

    private async Task CaptureCopiedActionInView()
    {
        var state = ReactionCaptureTable(0, Phase.Action);
        var ikariya = SupportFixtureCard(state, 10862, 0, Zone.Home);
        var spell = SupportFixtureCard(state, 2420, 0, Zone.Attached); spell.AttachedTo = ikariya.Id;
        var mina = SupportFixtureCard(state, 3861, 0, Zone.Home);
        var engine = CopiedActionEngine(state);
        var copy = engine.QueryActions(0).First(a => a.Enabled && a.Command?.AbilityId == "extending-influence-copy");
        SupportRequire(engine.Execute(copy.Command! with { TargetId = mina.Id }).Accepted, "Extending Influence's copy was refused");
        SupportRequire(engine.State.Cards[ikariya.Id].GrantedAbilities.Any(g => g.AbilityId == "p2-mina-destroy"), "Ikariya did not copy Mina's ability");
        // The battle at province 0, with an enemy Follower there for Mina's ability to destroy.
        var battleState = engine.State; battleState.Phase = Phase.Battle; battleState.CurrentBattleProvince = 0; battleState.UnresolvedBattlefields = [0];
        battleState.ActivePlayerId = battleState.PriorityPlayerId = 0; battleState.PendingChoice = null;
        battleState.Cards[ikariya.Id].Zone = Zone.Battlefield; battleState.Cards[ikariya.Id].ProvinceIndex = 0;
        var enemy = SupportFixtureCard(battleState, "training-crane-samurai", 1, Zone.Battlefield, 0);
        var follower = SupportFixtureCard(battleState, "training-follower", 1, Zone.Attached, 0); follower.AttachedTo = enemy.Id;
        await LoadSupportFixture(CopiedActionEngine(battleState), 0);
        await SupportClick(_tiles.Single(t => t.Card.Id == ikariya.Id)); await EventFrames(12);
        var button = StabilizationButtons(_inspector).FirstOrDefault(b => b.IsVisibleInTree() && b.Text.Contains("copied from Isawa Mina", StringComparison.Ordinal))
            ?? throw new Exception("The copied ability is not listed when Ikariya is selected");
        var visible = _inspectorPanel.GetGlobalRect();
        SupportRequire(visible.Encloses(button.GetGlobalRect()), $"The copied ability's button is out of view in the sidebar ({button.GetGlobalRect()} outside {visible})");
        await SupportCapture("-copied-in-view");
        await SupportClick(button); await EventFrames(8);
        SupportRequire(_chosen?.Command?.AbilityId == "p2-mina-destroy", "The copied ability's button did not start its play");
    }
}
