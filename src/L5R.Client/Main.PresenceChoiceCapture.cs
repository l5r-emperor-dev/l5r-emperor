using L5R.Core;

namespace L5R.Client;

public partial class Main
{
    // Native checks for issue #1428 (Mendon's game of 2026-12-02), run by the direct-play check.

    /// <summary>
    /// Ring of Water: "choose your performing Personality: Move him ... to a battlefield with one or more enemy units." A Personality at home may perform it to come to the current battlefield
    /// (Rule of Location, EXCEPTION). The draft asks who performs before the destination, and a click on the Personality at home on the table chooses him.
    /// </summary>
    private async Task CheckRingOfWaterPerformer()
    {
        CardInstance ring = null!, atHome = null!;
        await LoadDirectPlay(s =>
        {
            BattleSetup(s);                                                   // Akodo Kisho at the battle, an enemy unit there
            ring = SupportFixtureCard(s, 6339, 0, Zone.Hand);                 // Ring of Water
            atHome = SupportFixtureCard(s, 8521, 0, Zone.Home);               // Togashi Hizumi, at home
        });
        SelectCard(FindCard(ring.Id)!); await EventFrames(4);
        var block = ActionTextBlocks().FirstOrDefault(b => b.Text.Contains("to a battlefield", StringComparison.Ordinal));
        SupportRequire(block is not null, "Ring of Water should offer its battlefield move as action text: " + string.Join(" | ", ActionTextBlocks().Select(b => b.Text)));
        await SupportClick(block!); await EventFrames(4);
        SupportRequire(PerformerStepActive && !MovementActive && PerformerClicks().ContainsKey(atHome.Id) && StabilizationText(_sidebarHeader).Contains("CHOOSE A PERFORMER"),
            $"The battlefield move should ask for the performer first, the Personality at home among them: step={PerformerStepActive} movement={MovementActive} performers={string.Join(",", PerformerClicks().Keys)} header={StabilizationText(_sidebarHeader)}");
        SupportRequire(StabilizationButtons(_decisionActions).Any(b => b.Text == "Cancel action"), "The performer question offers Cancel action");
        await SupportCapture("-ring-of-water-performer");
        await SupportClick(_tiles.Single(t => t.Card.Id == atHome.Id)); await EventFrames(6);
        SupportRequire(MovementActive && _chosen?.Command?.PerformerId == atHome.Id && StabilizationText(_sidebarHeader).Contains("CHOOSE A DESTINATION"),
            "Clicking the Personality at home should choose him and move on to the destination: " + _chosen?.Command?.PerformerId);
        SupportRequire(StabilizationButtons(_decisionActions).Any(b => b.Name == "FlowBack"), "The destination offers Back to the performer");
        await SupportClick(MovementButton(0)); await EventFrames(4);
        await SupportCapture("-ring-of-water-destination");
        await SupportClick(_paymentConfirm!); await WaitDecisionPresentation(); await EventFrames(10);
        SupportRequire(FindCard(atHome.Id) is { Zone: Zone.Battlefield, ProvinceIndex: 0 } && FindCard(ring.Id)?.Zone == Zone.FateDiscard,
            $"Hizumi should have moved from home to the battle and the Ring been discarded: {FindCard(atHome.Id)?.Zone}/{FindCard(atHome.Id)?.ProvinceIndex}, ring {FindCard(ring.Id)?.Zone}");
    }

    /// <summary>Pillar Tattoo (R-104): an enemy Item at the battlefield is offered with its face, and a click on it on the table chooses it.</summary>
    private async Task CheckPillarTattooAttachment()
    {
        CardInstance tattoo = null!, monk = null!, sword = null!, host = null!;
        await LoadDirectPlay(s =>
        {
            s.Phase = Phase.Battle; s.CurrentBattleProvince = 0; s.UnresolvedBattlefields = [0]; s.BattleNumber = 1;
            monk = SupportFixtureCard(s, 8521, 0, Zone.Battlefield, 0);       // Togashi Hizumi, an Earth Tattooed Monk
            tattoo = SupportFixtureCard(s, 5956, 0, Zone.Hand);               // Pillar Tattoo
            host = SupportFixtureCard(s, 226, 1, Zone.Battlefield, 0);        // Akodo Kano
            sword = SupportFixtureCard(s, 1268, 1, Zone.Attached, 0); sword.AttachedTo = host.Id; // Celestial Sword of the Lion
        });
        var play = Actions.First(a => a.Enabled && a.CardId == tattoo.Id && a.Command?.PerformerId == monk.Id);
        await _session.Submit(play.Command!); await WaitDecisionPresentation(); await EventFrames(8);
        SupportRequire(Actions.Any(a => a.Type == "chooseEffect" && a.DecisionCandidateIds?.Contains(sword.Id) == true),
            "Pillar Tattoo should offer the enemy's attached Item: " + string.Join(" | ", Actions.Where(a => a.Type == "chooseEffect").Select(a => a.Label)));
        await SupportClick(_tiles.Single(t => t.Card.Id == sword.Id), reachable: true); await EventFrames(4); // its visible edge: the Sword lies under Kano in his stack
        SupportRequire(_decisionSelection?.DecisionCandidateIds?.Contains(sword.Id) == true, "Clicking the Celestial Sword on the table should choose it: " + _decisionSelection?.Label);
        await SupportCapture("-pillar-tattoo-attachment");
        await SupportClick(StabilizationButtons(_decisionActions).Single(b => b.Text == "Confirm choice")); await WaitDecisionPresentation(); await EventFrames(8);
        SupportRequire(FindCard(sword.Id)?.Bowed == true && FindCard(host.Id)?.Bowed == false, "Confirming should bow the Sword and leave Kano unbowed");
    }
}
