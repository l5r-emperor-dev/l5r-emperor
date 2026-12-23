using Godot;
using L5R.Core;
using System.Reflection;

namespace L5R.Client;

// Issue #1672 (tools/check-province-target-ui.sh "<res> clicks"): every kind of province choice is answered by a native click on the card sitting in that province on the table.
//   1. Koan's Whisper (a province target slot): the enemy province's card, clicked, is the slot's province; Confirm lowers it to 0.
//   2. Benediction with its Holding group still open: the province's card, clicked, goes to the province slot; the Holding is then chosen and Confirm gives the province +3.
//   3. Two Fronts ("an enemy province"): the province picker opens, the province's card is clicked, Confirm marks it.
//   4. Scavenging Party (a target put into one of your provinces): the discarded Personality, then one of your other provinces by clicking its card; he is refilled there.
//   5. Tested Land (a pending answer naming a province): the enemy province's card, clicked, selects that answer; Confirm choice attaches the Region there.
public partial class Main
{
    private static MatchEngine ProvinceClickEngine(MatchState state) =>
        (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [state])!;

    private static MatchState ProvinceClickTable(Phase phase)
    {
        var state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var player in state.Players) player.Hand.Clear();
        foreach (var card in state.Cards.Values.Where(c => c.Zone is Zone.Hand or Zone.Home or Zone.Attached or Zone.Battlefield).ToArray()) state.Cards.Remove(card.Id);
        state.Phase = phase; state.ActivePlayerId = state.PriorityPlayerId = 0; state.PendingChoice = null;
        foreach (var province in state.Players.SelectMany(p => p.Provinces).Where(p => p.CardId is not null)) state.Cards[province.CardId!].FaceUp = true;
        return state;
    }

    // The native click: the tile of the card in that province, as a player clicks it.
    private async Task ClickProvinceCard(int owner, int index)
    {
        var province = View.Players.Single(p => p.Id == owner).Provinces.Single(p => p.Index == index);
        var cards = ProvincePresentation.Cards(province).Select(c => c.Id).Where(id => id.Length > 0).ToHashSet();
        var tile = _tiles.First(t => IsInstanceValid(t) && cards.Contains(t.Card.Id));
        await SupportClick(tile); await EventFrames(6);
    }

    private async Task CaptureProvinceClicks()
    {
        var opponent = 1;
        // ---- 1. Koan's Whisper ----
        {
            var state = ProvinceClickTable(Phase.Action);
            var shugenja = SupportFixtureCard(state, "training-lion-samurai", 0, Zone.Home);
            shugenja.GrantedKeywords.Add(new("Shugenja", "test-fixture", GrantDuration.Permanent));
            var whisper = SupportFixtureCard(state, 10540, 0, Zone.Attached); whisper.AttachedTo = shugenja.Id;
            var target = state.Players[opponent].Provinces.First(p => !p.Destroyed && p.CardId is not null).Index;
            var engine = ProvinceClickEngine(state); await LoadSupportFixture(engine, 0);
            var offered = Actions.FirstOrDefault(a => a.Enabled && a.Command?.AbilityId == "w741-whisper-reduce") ?? throw new Exception("Koan's Whisper is not offered: " + string.Join(" | ", Actions.Where(a => a.CardId == whisper.Id).Select(a => a.Label + " " + a.Reason)));
            Choose(offered); await EventFrames(4);
            SupportRequire(MultiProvinceActive, "Koan's Whisper did not open its province slot");
            await ClickProvinceCard(opponent, target);
            SupportRequire(MultiCommand().Selections!.Single(s => s.Slot == "province") is { ProvinceOwner: { } o, Province: { } p } && o == opponent && p == target,
                $"Clicking the province's card did not choose it for Koan's Whisper (notice '{_notice.Text}', selections {string.Join(",", MultiCommand().Selections?.Select(s => $"{s.Slot}:{s.ProvinceOwner}/{s.Province}/{string.Join("+", s.CardIds ?? [])}") ?? [])}, slot {MultiProvinceSlotFor(opponent, target)}, selected {_selected?.Id}, chosen {_chosen?.Command?.AbilityId})");
            await SupportCapture("-whisper-picked");
            _paymentConfirm!.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFor(() => View.Players.Single(p => p.Id == opponent).Provinces.Single(p => p.Index == target).Strength == 0, "Koan's Whisper did not reduce the clicked province to 0");
            GD.Print("PROVINCE_CLICKS: Koan's Whisper took the province from a click on its card");
        }
        // ---- 2. Benediction, the Holding group still open ----
        {
            var state = ProvinceClickTable(Phase.Action);
            SupportFixtureCard(state, 10930, 0, Zone.Hand);
            var holding = SupportFixtureCard(state, 430, 0, Zone.Home);
            var target = state.Players[opponent].Provinces.First(p => !p.Destroyed && p.CardId is not null).Index;
            var engine = ProvinceClickEngine(state); await LoadSupportFixture(engine, 0);
            Choose(Actions.First(a => a.Enabled && a.Command?.AbilityId == "wlben-benediction")); await EventFrames(4);
            SupportRequire(MultiTargetActive && !MultiProvinceActive, "Benediction did not open on its Holding group");
            await ClickProvinceCard(opponent, target);
            SupportRequire(MultiCommand().Selections!.SingleOrDefault(s => s.Slot == "province") is { ProvinceOwner: { } o, Province: { } p } && o == opponent && p == target, "With the Holding group open, clicking the province's card did not choose it");
            ToggleMultiCard("holding", holding.Id); await EventFrames(4);
            var before = View.Players.Single(p => p.Id == opponent).Provinces.Single(p => p.Index == target).Strength;
            SupportRequire(_paymentConfirm is { Disabled: false }, "Benediction is not ready after the province click and the Holding");
            await SupportCapture("-benediction-clicked");
            _paymentConfirm!.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFor(() => View.Players.Single(p => p.Id == opponent).Provinces.Single(p => p.Index == target).Strength == before + 3, "Benediction did not give the clicked province +3");
            GD.Print("PROVINCE_CLICKS: Benediction took the province from a click while its Holding group was open");
        }
        // ---- 3. Two Fronts, an enemy province ----
        {
            var state = ProvinceClickTable(Phase.Action);
            var twoFronts = SupportFixtureCard(state, 8922, 0, Zone.Hand);
            var provinces = state.Players[opponent].Provinces.Where(p => !p.Destroyed && p.CardId is not null).Select(p => p.Index).ToArray();
            var target = provinces[^1];
            var engine = ProvinceClickEngine(state); await LoadSupportFixture(engine, 0);
            var offered = Actions.FirstOrDefault(a => a.Enabled && a.Command?.AbilityId == "two-fronts-mark") ?? throw new Exception("Two Fronts is not offered");
            Choose(offered); await EventFrames(4);
            SupportRequire(ProvinceTargetActive && _chosen!.Command!.Province is null && _paymentConfirm is { Disabled: true }, "Two Fronts did not ask for a province");
            SupportRequire(ProvinceRows().Count() == provinces.Length, "Two Fronts does not list the enemy provinces");
            await ClickProvinceCard(opponent, target);
            SupportRequire(_chosen?.Command?.Province == target && _paymentConfirm is { Disabled: false }, "Clicking the province's card did not choose it for Two Fronts");
            await SupportCapture("-twofronts-picked");
            var version = View.Version;
            _paymentConfirm!.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFor(() => View.Version > version && engine.State.Cards[twoFronts.Id].Zone != Zone.Hand, "Two Fronts was not played on the clicked province");
            GD.Print("PROVINCE_CLICKS: Two Fronts took the enemy province from a click on its card");
        }
        // ---- 4. Scavenging Party, one of your provinces ----
        {
            var state = ProvinceClickTable(Phase.Action);
            SupportFixtureCard(state, 6491, 0, Zone.Hand);
            var discarded = SupportFixtureCard(state, "training-lion-samurai", 0, Zone.DynastyDiscard);
            var own = state.Players[0].Provinces.Where(p => !p.Destroyed && p.CardId is not null).Select(p => p.Index).ToArray();
            var engine = ProvinceClickEngine(state); await LoadSupportFixture(engine, 0);
            var offered = Actions.FirstOrDefault(a => a.Enabled && a.Command?.AbilityId == "scavenging-party-refill") ?? throw new Exception("Scavenging Party is not offered");
            Choose(offered); await EventFrames(4);
            if (_chosen?.Command?.TargetId != discarded.Id) { ChooseTarget(discarded.Id); await EventFrames(4); }
            SupportRequire(OwnDestinationActive && ProvinceRows().Count() == own.Length, "Scavenging Party does not ask which of your provinces");
            var target = own.First(i => i != _chosen!.Command!.Province);
            await ClickProvinceCard(0, target);
            SupportRequire(_chosen?.Command?.Province == target, "Clicking your province's card did not choose it for Scavenging Party");
            await SupportCapture("-scavenging-picked");
            ReviewedCommitButton().EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFor(() => engine.State.Players[0].Provinces.Single(p => p.Index == target).CardId == discarded.Id, "Scavenging Party did not refill the clicked province with the Personality");
            GD.Print("PROVINCE_CLICKS: Scavenging Party refilled the province clicked on the table");
        }
        // ---- 5. Tested Land, a pending answer naming a province ----
        {
            // A Region enters play as it is revealed in the Events phase (the RegionAuditTests shape): Tested Land face down in province 1, every other province of the player face up.
            var state = ProvinceClickTable(Phase.Straighten);
            var slot = state.Players[0].Provinces.First(p => !p.Destroyed && p.CardId is not null);
            var tested = state.Cards[slot.CardId!]; tested.DefinitionId = "oracle-l5r-10104"; tested.FaceUp = false;
            var engine = ProvinceClickEngine(state);
            typeof(MatchEngine).GetMethod("EventsPhaseForTest", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(engine, [0]);
            SupportRequire(engine.State.PendingChoice?.Type == "testedLandProvince", "Tested Land did not ask for an enemy province: " + engine.State.PendingChoice?.Type);
            var target = engine.QueryActions(0).Where(a => a.Type == "testedLandProvince").Select(a => a.Command!.Province!.Value).Last();
            await LoadSupportFixture(engine, 0);
            await ClickProvinceCard(opponent, target);
            SupportRequire(_decisionSelection?.Command?.Province == target, "Clicking the enemy province's card did not select Tested Land's answer");
            await SupportCapture("-testedland-picked");
            await SupportClick(DecisionButton("Confirm choice")); await EventFrames(10);
            await WaitFor(() => engine.State.Players[opponent].Provinces.Single(p => p.Index == target).RegionId == tested.Id, "Tested Land was not attached to the clicked province");
            GD.Print("PROVINCE_CLICKS: Tested Land attached to the province clicked on the table");
        }
    }
}
