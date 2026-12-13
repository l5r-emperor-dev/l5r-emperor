using L5R.Core;
using static Batch336Support;

// Issue #1533 (card validation sweep, #1530): an action that targets "a card in a province" offered the face-down cards by their real ids. No view holds those ids (a
// face-down province card is "hidden-p{owner}-province{n}" in every view), so the client could not draw the target row, and the offer told the opponent the identity of a
// hidden card. Every offered target that is a face-down province card is now named by its place, and a command naming the place is the card there.
internal static class HiddenProvinceTargetTests
{
    private const string MerchantOutpost = "oracle-l5r-10267", Hawado = "oracle-l5r-10226";

    public static void Run(TestRunner runner) => runner.Run("hidden-province-targets", [
        ("Merchant Outpost: the face-down cards in another player's provinces are offered by their place, never their ids, and naming the place turns that card face-up", OutpostNamesPlaces),
        ("Shosuro Hawado: a face-up province card keeps its id, a face-down one is offered by its place, and discarding by the place discards the card there", HawadoMixedTargets),
    ]);

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone) => Batch336Support.Add(s, def, owner, zone);
    private static void Accept(MatchEngine e, GameCommand command) { var r = e.Execute(command); Check(r.Accepted, $"{command.AbilityId ?? command.Type} refused: {r.Error}"); }

    private static (MatchEngine E, CardInstance Source, CardInstance[] FaceDown) Rig(string source)
    {
        var s = Table(Phase.Action, 0);
        var card = Add(s, source, 0, Zone.Home);
        for (var i = 0; i < 5; i++) Add(s, "training-farm", 0, Zone.Home);
        var e = MatchEngine.FromTestState(s);
        var faceDown = e.State.Players[1].Provinces.Where(p => !p.Destroyed && p.CardId is not null).Select(p => e.State.Cards[p.CardId!]).Where(c => !c.FaceUp).ToArray();
        Check(faceDown.Length > 0, "the rig has face-down province cards");
        return (e, card, faceDown);
    }

    private static string Place(CardInstance card) => $"hidden-p{card.OwnerId}-province{card.ProvinceIndex}";

    private static void NoHiddenIds(ActionOption option, CardInstance[] faceDown)
    {
        var named = (option.TargetIds ?? []).Append(option.Command?.TargetId).Concat(option.TargetGold?.Keys.ToArray() ?? []).OfType<string>().ToHashSet(StringComparer.Ordinal);
        Check(faceDown.All(c => !named.Contains(c.Id)), $"{option.Label}: no face-down province card is named by its own id");
        Check(faceDown.All(c => (option.TargetIds ?? []).Contains(Place(c))), $"{option.Label}: each face-down province card is offered by its place");
    }

    private static void OutpostNamesPlaces()
    {
        var (e, outpost, faceDown) = Rig(MerchantOutpost);
        foreach (var player in new[] { 0, 1 })
            foreach (var option in e.QueryActions(player).Where(o => o.TargetIds is not null)) NoHiddenIds(option, faceDown.Where(c => option.TargetIds!.Contains(Place(c)) || option.TargetIds!.Contains(c.Id)).ToArray());
        var offer = e.QueryActions(0).First(o => o.Enabled && o.Command?.AbilityId == "wl-merchant-outpost-enemy" && o.Command.CardId == outpost.Id);
        NoHiddenIds(offer, faceDown);
        var chosen = faceDown[^1];
        Accept(e, offer.Command! with { TargetId = Place(chosen) });
        Check(e.State.Cards[chosen.Id].FaceUp, "the card at the named place was turned face-up");
    }

    private static void HawadoMixedTargets()
    {
        var (e, hawado, faceDown) = Rig(Hawado);
        var offer = e.QueryActions(0).First(o => o.Enabled && o.Command?.AbilityId == "hawado-exp2-discard" && o.Command.CardId == hawado.Id);
        NoHiddenIds(offer, faceDown);
        var faceUp = e.State.Players[0].Provinces.Where(p => !p.Destroyed && p.CardId is not null).Select(p => e.State.Cards[p.CardId!]).Where(c => c.FaceUp).ToArray();
        Check(faceUp.All(c => offer.TargetIds!.Contains(c.Id)), "a face-up province card keeps its own id");
        var chosen = faceDown[0];
        Accept(e, offer.Command! with { TargetId = Place(chosen) });
        Check(e.State.Cards[chosen.Id].Zone != Zone.Province, "the card at the named place was discarded");
    }
}
