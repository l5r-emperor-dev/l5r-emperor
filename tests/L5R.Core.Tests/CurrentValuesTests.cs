using L5R.Core;

// Issue #1505: the engine's current values for the hover (CardView.CurrentValues) and the hand cards a Focus-Value Gold source (Asahina Keigo) may discard (PaymentSource.Discards).
internal static class CurrentValuesTests
{
    private const string CrabSword = "oracle-l5r-9876", Tanimura = "oracle-l5r-9464", ShelteredPort = "oracle-l5r-9799", Bazaar = "oracle-l5r-6529", RemoteVillage = "oracle-l5r-6258", Keigo = "oracle-l5r-497";

    public static void Run(TestRunner runner) => runner.Run("current-values", [
        ("A Celestial Sword's Force and Sheltered Port's Gold are sent as they are now, a bonus or a penalty, to both players; a card whose value does not vary sends none", ValuesFollowTheGame),
        ("Keigo's payment source lists each card of his player's hand with its Focus Value, and the payment naming one of them is accepted", KeigoListsHisDiscards),
    ]);

    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, string? parent = null)
    {
        var c = new CardInstance { Id = $"cv-{s.Cards.Count}", DefinitionId = def, OwnerId = owner, Zone = zone, FaceUp = zone != Zone.Hand, AttachedTo = parent };
        s.Cards.Add(c.Id, c);
        if (zone == Zone.Hand) s.Players[owner].Hand.Add(c.Id);
        return c;
    }
    private static CardView Seen(MatchEngine e, int viewer, string id) => e.GetView(viewer).Players.SelectMany(p => p.Home.Concat(p.Army).Concat(p.Hand)).Single(c => c.Id == id);
    private static string Shown(CardView card) => string.Join(" | ", (card.CurrentValues ?? []).Select(v => $"{v.Label} {v.Amount} {v.Stat} {v.Total}"));

    private static void ValuesFollowTheGame()
    {
        var s = Batch336Support.Table(Phase.Action, 0);
        var tanimura = Add(s, Tanimura, 0, Zone.Home);
        var sword = Add(s, CrabSword, 0, Zone.Attached, tanimura.Id);
        var port = Add(s, ShelteredPort, 0, Zone.Home);
        var village = Add(s, RemoteVillage, 0, Zone.Home);
        var printed = CardCatalog.Get(CrabSword).Force;
        var e = MatchEngine.FromTestState(s);
        foreach (var viewer in new[] { 0, 1 })
        {
            Check(Shown(Seen(e, viewer, sword.Id)) == $"Current Bonus 1 Force {printed + 1}", $"one Crab Personality: +1F, seen by player {viewer}: {Shown(Seen(e, viewer, sword.Id))}");
            Check(Shown(Seen(e, viewer, port.Id)) == "Current Bonus 0 Gold 2", "no other Market or Port: its text varies, so it says it adds nothing now: " + Shown(Seen(e, viewer, port.Id)));
        }
        Check(Seen(e, 0, village.Id).CurrentValues is null, "Remote Village's production does not vary: no current value");

        e = Batch336Support.Edit(e, st =>
        {
            Add(st, Tanimura, 0, Zone.Home); // another Crab Personality
            Add(st, Bazaar, 0, Zone.Home); // a Market and Port
            st.Cards[village.Id].Modifiers.Add(new AppliedModifier("test", "moon", "GoldProduction", -1));
        });
        Check(Shown(Seen(e, 1, sword.Id)) == $"Current Bonus 2 Force {printed + 2}", "two Crab Personalities: +2F: " + Shown(Seen(e, 1, sword.Id)));
        Check(Shown(Seen(e, 1, port.Id)) == "Current Bonus 1 Gold 3", "Seaside Bazaar is a Market and Port: +1 Gold: " + Shown(Seen(e, 1, port.Id)));
        Check(Shown(Seen(e, 0, village.Id)) == "Current Penalty -1 Gold 2", "a production penalty reads as a penalty: " + Shown(Seen(e, 0, village.Id)));
    }

    private static void KeigoListsHisDiscards()
    {
        var s = Batch336Support.Table(Phase.Action, 0);
        var keigo = Add(s, Keigo, 0, Zone.Home);
        var host = Add(s, "training-crane-samurai", 0, Zone.Home);
        var follower = Add(s, "training-invest-follower", 0, Zone.Hand); // Gold Cost 2
        var focus = Add(s, "training-focus-strategy", 0, Zone.Hand); // Focus Value 3
        var blank = Add(s, "training-crane-samurai", 0, Zone.Hand); // Focus Value 0
        var e = MatchEngine.FromTestState(s);
        var equip = e.QueryActions(0).First(a => a.Type == "equip" && a.CardId == follower.Id && a.Enabled);
        var source = (equip.Gold ?? throw new Exception("the Equip has no Gold quote")).Sources!.Single(m => m.CardId == keigo.Id);
        var listed = string.Join(",", (source.Discards ?? []).Select(d => $"{d.CardId}={d.Produced}"));
        Check(listed == $"{follower.Id}=0,{focus.Id}=3,{blank.Id}=0", "Keigo lists each hand card with its Focus Value: " + listed);
        var paid = e.Execute(equip.Command! with { TargetId = host.Id, SourceIds = [keigo.Id], PaymentDiscards = new() { [keigo.Id] = focus.Id } });
        Check(paid.Accepted, "paying with Keigo and the listed card was refused: " + paid.Error);
        Check(e.State.Cards[follower.Id].Zone == Zone.Attached && e.State.Cards[focus.Id].Zone == Zone.FateDiscard && e.State.Cards[keigo.Id].Bowed, "the Follower was equipped, the card discarded and Keigo bowed");
    }
}
