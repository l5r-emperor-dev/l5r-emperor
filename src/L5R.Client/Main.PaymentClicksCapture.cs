using Godot;
using L5R.Core;
using System.Reflection;

namespace L5R.Client;

// Issue #1505: mouse-only native check of the payment clicks and the Current Bonus hover (tools/check-multi-targets-ui.sh "<res> payclicks").
//   1. Buying Remote Village (3 Gold) with Seaside Bazaar: one click is the Reaction's 1 Gold, two the Reaction and the bow (3), three the bow alone (2), four clears it.
//      Asahina Keigo is clicked, then a hand card: he produces its Focus Value. The purchase is paid with Bazaar's two clicks.
//   2. Equipping Celestial Sword of the Crab (8 Gold) on Yasuki Tanimura: Tanimura is clicked for his 3 Gold, Luxurious Silk twice (2 + 2), Seaside Bazaar once (1).
//      Hovering the Sword and Sheltered Port then shows each one's Current Bonus.
public partial class Main
{
    private MatchEngine _payFixture = null!;

    private int PayClicksPaid() => _chosen is { } chosen && QuoteFor(chosen) is { } quote ? PaidGold(quote) : -1;

    private async Task PayClickCard(string cardId, int expected, string what)
    {
        await EventFrames(40); // the previous click's bow turn settles first, as it has for a player
        await SupportClick(_tiles.Single(t => t.Card.Id == cardId), reachable: true);
        SupportRequire(PayClicksPaid() == expected, $"{what}: expected {expected} Gold chosen, found {PayClicksPaid()} (sources: {string.Join(",", _sources)}; notice: {_notice.Text})");
    }

    private async Task CapturePaymentClicks()
    {
        // ---- 1. a purchase: Seaside Bazaar's four clicks and Keigo's discard ----
        var state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var p in state.Players) { foreach (var id in p.Hand) state.Cards.Remove(id); p.Hand.Clear(); }
        state.Phase = Phase.Dynasty; state.ActivePlayerId = state.PriorityPlayerId = 0; state.PendingChoice = null; state.CurrentBattleProvince = null; state.UnresolvedBattlefields = [];
        var bazaar = SupportFixtureCard(state, 6529, 0, Zone.Home);
        var keigo = SupportFixtureCard(state, 497, 0, Zone.Home);
        var village = SupportFixtureCard(state, 6258, 0, Zone.Province, 0); village.FaceUp = true;
        var fate = SupportFixtureCard(state, 6481, 0, Zone.Hand);
        _payFixture = (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [state])!;
        await LoadSupportFixture(_payFixture, 0);
        await SupportClick(_tiles.Single(t => t.Card.Id == village.Id), reachable: true);
        SupportRequire(_chosen is { Type: "purchase" }, "Clicking Remote Village did not open its purchase: " + _chosen?.Type);
        await PayClickCard(bazaar.Id, 1, "Seaside Bazaar, first click (its Reaction)");
        await PayClickCard(bazaar.Id, 3, "Seaside Bazaar, second click (Reaction and bow)");
        await PayClickCard(bazaar.Id, 2, "Seaside Bazaar, third click (bow alone)");
        await PayClickCard(bazaar.Id, 0, "Seaside Bazaar, fourth click (cleared)");
        await PayClickCard(keigo.Id, 0, "Asahina Keigo, before a discard is picked");
        SupportRequire(_paymentConfirm is not { Disabled: false, Visible: true }, "Keigo with no discard picked enabled Confirm");
        var focus = CardCatalog.Get(fate.DefinitionId).Focus;
        await SupportClick(_tiles.Single(t => t.Card.Id == fate.Id)); // a hand card
        SupportRequire(PayClicksPaid() == focus, $"Clicking the hand card did not give Keigo its Focus Value {focus}: {PayClicksPaid()}");
        await SupportCapture("-keigo");
        await PayClickCard(keigo.Id, 0, "Asahina Keigo, cleared");
        await PayClickCard(bazaar.Id, 1, "Seaside Bazaar again, first click");
        await PayClickCard(bazaar.Id, 3, "Seaside Bazaar again, second click");
        await SupportCapture("-bazaar");
        SupportRequire(_paymentConfirm is { Disabled: false, Visible: true }, "Bazaar's 3 Gold did not cover Remote Village");
        await SupportClick(_paymentConfirm!); await WaitDecisionPresentation(); await EventFrames(20);
        SupportRequire(_payFixture.State.Cards[village.Id].Zone == Zone.Home && _payFixture.State.Cards[bazaar.Id].Bowed && !_payFixture.State.Cards[keigo.Id].Bowed && _payFixture.State.Cards[fate.Id].Zone == Zone.Hand,
            $"The purchase did not resolve as paid: village={_payFixture.State.Cards[village.Id].Zone} bazaar bowed={_payFixture.State.Cards[bazaar.Id].Bowed}");
        GD.Print("PAYMENT_CLICKS: Seaside Bazaar 1, 3, 2, 0 Gold; Keigo " + focus + " Gold from a clicked hand card; purchase paid");

        // ---- 2. an Equip paid with Tanimura, Luxurious Silk and Seaside Bazaar; then the Current Bonus hover ----
        state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var p in state.Players) { foreach (var id in p.Hand) state.Cards.Remove(id); p.Hand.Clear(); }
        state.Phase = Phase.Action; state.ActivePlayerId = state.PriorityPlayerId = 0; state.PendingChoice = null; state.CurrentBattleProvince = null; state.UnresolvedBattlefields = [];
        var tanimura = SupportFixtureCard(state, 9464, 0, Zone.Home);
        var silk = SupportFixtureCard(state, 4787, 0, Zone.Home);
        bazaar = SupportFixtureCard(state, 6529, 0, Zone.Home);
        var port = SupportFixtureCard(state, 9799, 0, Zone.Home);
        var sword = SupportFixtureCard(state, 9876, 0, Zone.Hand);
        _payFixture = (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [state])!;
        await LoadSupportFixture(_payFixture, 0);
        await SupportClick(_tiles.Single(t => t.Card.Id == sword.Id)); // a hand card
        SupportRequire(_chosen is { Type: "equip" }, "Clicking the Sword did not open its Equip: " + _chosen?.Type + " / " + _notice.Text);
        await SupportClick(_tiles.Single(t => t.Card.Id == tanimura.Id), reachable: true);
        SupportRequire(_chosen?.Command?.TargetId == tanimura.Id, "Clicking Tanimura did not make him the Sword's target: " + _chosen?.Command?.TargetId);
        await PayClickCard(tanimura.Id, 3, "Yasuki Tanimura, clicked to pay");
        await PayClickCard(silk.Id, 5, "Luxurious Silk, first click (its Reaction)");
        await PayClickCard(silk.Id, 7, "Luxurious Silk, second click (Reaction and bow)");
        await PayClickCard(bazaar.Id, 8, "Seaside Bazaar, first click (its Reaction)");
        await SupportCapture("-equip");
        SupportRequire(_paymentConfirm is { Disabled: false, Visible: true }, "8 Gold did not cover the Sword");
        await SupportClick(_paymentConfirm!); await WaitDecisionPresentation(); await EventFrames(20);
        var paid = _payFixture.State.Cards;
        SupportRequire(paid[sword.Id].Zone == Zone.Attached && paid[sword.Id].AttachedTo == tanimura.Id && paid[silk.Id].Bowed && !paid[bazaar.Id].Bowed && !paid[tanimura.Id].Bowed,
            $"The Equip did not resolve as paid: sword={paid[sword.Id].Zone} silk bowed={paid[silk.Id].Bowed} bazaar bowed={paid[bazaar.Id].Bowed}");
        GD.Print("PAYMENT_CLICKS: Tanimura 3 + Silk 2 + 2 + Bazaar 1 paid the Sword");
        while (View.PendingChoice is not null && Actions.FirstOrDefault(a => a.Enabled && a.Type is "declineReaction" or "pass") is { Command: { } decline })
        { await _session.Submit(decline); await WaitDecisionPresentation(); await EventFrames(10); }

        foreach (var (cardId, expected, suffix) in new[] { (sword.Id, "Current Bonus: +1F", "-sword-hover"), (port.Id, "Current Bonus: +1 Gold", "-port-hover") })
        {
            var view = FindCard(cardId)!;
            SupportRequire(view.CurrentValues is { Length: 1 } values && CardPreview.CurrentValueText(values[0]).StartsWith(expected, StringComparison.Ordinal),
                $"{view.Definition?.Name}: expected \"{expected}\", the engine sent {string.Join(" | ", (view.CurrentValues ?? []).Select(CardPreview.CurrentValueText))}");
            ClearCardPlays(); CloseCardShow(); DeselectCard(); HideTableTooltip();
            // The Sword is under Tanimura: a player opens the unit (its expand control) and hovers the Sword in the panel, which holds the live table tiles.
            _expandedUnits.Clear(); if (cardId == sword.Id) _expandedUnits.Add(tanimura.Id);
            RenderBoard(); await EventFrames(20);
            var tile = cardId == sword.Id
                ? _unitDetail.FindChildren("*", "", true, false).OfType<CardTile>().FirstOrDefault(t => t.Card.Id == cardId) ?? throw new Exception("The opened unit does not show the Sword")
                : _tiles.Single(t => t.Card.Id == cardId);
            var pointer = cardId == sword.Id ? ScreenCenter(tile) : _tableSurface.ProjectCanvas(tile.FaceCornersInCanvas().Aggregate(Vector2.Zero, (sum, p) => sum + p) / 4); // the card face's centre, as a player points at it
            CardTile.LastPreviewControl = null;
            PushCaptureMouse(new InputEventMouseMotion { Position = pointer, GlobalPosition = pointer }); await EventFrames(60);
            var shown = _world.IsAncestorOf(tile) ? _tableTooltip : CardTile.LastPreviewControl; // the opened unit's cards use their own tooltip
            SupportRequire(shown is not null && StabilizationText(shown).Contains(expected), $"{view.Definition?.Name}'s hover does not show \"{expected}\": {(shown is null ? "no tooltip" : StabilizationText(shown))}");
            await SaveShownCapture(suffix); HideTableTooltip();
        }
        GD.Print("PAYMENT_CLICKS: Current Bonus shown on the Sword's and Sheltered Port's hover");
    }
}
