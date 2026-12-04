using L5R.Core;

namespace L5R.Client;

// Issue #1455 (Mendon): a card the player selected in one of his provinces before his Dynasty Phase began -- passively, since nothing could be bought then -- opens its purchase the moment the
// Dynasty Phase begins, exactly as a click on it in the Dynasty Phase does (the same option, the same Gold payment step). Once per turn's Dynasty Phase, and only while nothing else is being drafted.
public partial class Main
{
    private (string Match, int Viewer, int Turn)? _dynastyPreselectChecked;

    private void OpenPreselectedPurchase()
    {
        if (_session.Snapshot is null || View.Phase != Phase.Dynasty) { _dynastyPreselectChecked = null; return; }
        if (PresentationBusy || View.ActivePlayerId != View.ViewerId || View.PriorityPlayerId != View.ViewerId || View.PendingChoice is not null) return; // retried once the table is free
        var key = (_session.MatchKey, View.ViewerId, View.TurnNumber);
        if (_dynastyPreselectChecked == key) return;
        _dynastyPreselectChecked = key;
        if (_chosen is not null || _playPrompt is not null || _selected is not { Zone: Zone.Province, ProvinceIndex: int index } card || card.OwnerId != View.ViewerId) return;
        var purchase = Actions.FirstOrDefault(a => a.Type == "purchase" && a.CardId == card.Id && a.Enabled);
        var multiSlot = ProvincePresentation.Slots(View.Players.Single(p => p.Id == card.OwnerId).Provinces.Single(p => p.Index == index)).Length > 1;
        if (purchase is not null && !multiSlot) Choose(purchase); // a province with several cards is a choice the player makes there, as with the click
    }
}
