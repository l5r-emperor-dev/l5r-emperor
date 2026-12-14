using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1549 (design trial): native screenshots of the "Show available actions" drawer in each phase, for Mendon's approval. Positions are prepared from the published
// test match; the drawer is opened by clicking its sidebar toggle.
public partial class Main
{
    private async Task CaptureAvailableActions(int seat)
    {
        // 1. Battle: Daigotsu Yutaka is dead and the enemy opposes; the real hand and army.
        var battle = PublishedPhaseTable(seat, Phase.Battle);
        SupportFixtureCard(battle, 10086, seat, Zone.Dead); // Daigotsu Yutaka
        await ShowAvailable(ReactionCaptureEngine(battle), seat, "-battle");
        SupportRequire(AvailableRows().Any(r => r.Group == "Your dead pile" && r.Title == "Daigotsu Yutaka" && r.Cost == "7 Gold"), "Daigotsu Yutaka's return from the dead pile is not in the menu"); // the case that started issue #1549
        await ClickAvailable("If Yutaka is dead", "-battle-yutaka");


        // 2. Engage window: Torch's Flame Flickers and Advanced Intelligence in hand.
        var engage = ReactionCaptureTable(seat, Phase.BattleSelection);
        SupportFixtureCard(engage, "training-scout-samurai", seat, Zone.Battlefield, 0);
        SupportFixtureCard(engage, "training-lion-samurai", 1 - seat, Zone.Battlefield, 0);
        SupportFixtureCard(engage, 8639, seat, Zone.Hand); SupportFixtureCard(engage, 10135, seat, Zone.Hand);
        var engageEngine = ReactionCaptureEngine(engage);
        ReactionCaptureAccept(engageEngine, new GameCommand("selectBattle", seat, engageEngine.Version, Province: 0));
        await ShowAvailable(engageEngine, seat, "-engage");
        await ClickAvailable("After engaging", "-engage-torch");

        // 3. Action phase and 4. Dynasty phase, from the same real decks.
        await ShowAvailable(ReactionCaptureEngine(PublishedPhaseTable(seat, Phase.Action)), seat, "-action");
        await ClickAvailable("Equip", "-action-equip");
        await ShowAvailable(ReactionCaptureEngine(PublishedPhaseTable(seat, Phase.Action)), seat, "-action-again");
        await ClickAvailable("Perform", "-action-strategy");
        await ShowAvailable(ReactionCaptureEngine(PublishedPhaseTable(seat, Phase.Action)), seat, "-action-again");
        await ClickAvailable("Once-per-game", "-action-keep");
        await ShowAvailable(ReactionCaptureEngine(PublishedPhaseTable(seat, Phase.Dynasty)), seat, "-dynasty");
        await ClickAvailable("Buy", "-dynasty-buy");

        // 5. The opponent holds priority.
        var waiting = PublishedPhaseTable(seat, Phase.Action); waiting.PriorityPlayerId = 1 - seat;
        await ShowAvailable(ReactionCaptureEngine(waiting), seat, "-waiting");
        SupportRequire(AvailableRows().Length == 0 && !MenuLines().Any(), "The menu offers actions while the opponent holds priority");

        // 6. Closed: the toggle alone, with its count.
        var closed = PublishedPhaseTable(seat, Phase.Battle); SupportFixtureCard(closed, 10086, seat, Zone.Dead);
        await LoadSupportFixture(ReactionCaptureEngine(closed), seat); _availableOpen = false; RenderAvailableActions(); await EventFrames(10);
        await SupportCapture("-closed");
        // The usual sidebar (menu closed) with a card selected, in each phase.
        await SelectedSidebar(ReactionCaptureEngine(PublishedPhaseTable(seat, Phase.Battle)), seat, c => c.Zone == Zone.Battlefield && c.OwnerId == seat && c.Definition?.Type == CardType.Personality, "-selected-battle");
        var engage2 = ReactionCaptureTable(seat, Phase.BattleSelection);
        SupportFixtureCard(engage2, "training-scout-samurai", seat, Zone.Battlefield, 0); SupportFixtureCard(engage2, "training-lion-samurai", 1 - seat, Zone.Battlefield, 0);
        SupportFixtureCard(engage2, 8639, seat, Zone.Hand); SupportFixtureCard(engage2, 10135, seat, Zone.Hand);
        var engage2Engine = ReactionCaptureEngine(engage2); ReactionCaptureAccept(engage2Engine, new GameCommand("selectBattle", seat, engage2Engine.Version, Province: 0));
        await SelectedSidebar(engage2Engine, seat, c => c.Zone == Zone.Battlefield && c.OwnerId == seat, "-selected-engage");
        await SelectedSidebar(ReactionCaptureEngine(PublishedPhaseTable(seat, Phase.Action)), seat, c => c.Zone == Zone.Home && c.OwnerId == seat && c.Definition?.Type == CardType.Personality, "-selected-action");
        await SelectedSidebar(ReactionCaptureEngine(PublishedPhaseTable(seat, Phase.Dynasty)), seat, c => c.Zone == Zone.Home && c.OwnerId == seat && c.Definition?.Type == CardType.Holding, "-selected-dynasty-holding");
        await SelectedSidebar(ReactionCaptureEngine(PublishedPhaseTable(seat, Phase.Dynasty)), seat, c => c.Zone == Zone.Province && c.OwnerId == seat && c.FaceUp, "-selected-dynasty-province");
        GD.Print("AVAILABLE_ACTIONS_PASS: the menu replaced the sidebar and began its actions in battle (Yutaka from the dead pile), the Engage window, the Action and Dynasty phases; empty while the opponent decides");
        GetTree().Quit();
    }

    private async Task ShowAvailable(MatchEngine engine, int seat, string suffix)
    {
        _availableOpen = false;
        await LoadSupportFixture(engine, seat);
        await SupportClick(_availableToggle); await EventFrames(12);
        SupportRequire(_availableMenu.Visible && !_sidebarNormal.Visible, "The Action menu did not replace the sidebar");
        await SupportCapture(suffix);
        GD.Print($"AVAILABLE {suffix}: {string.Join(" | ", AvailableRows().Select(r => $"{r.Group}: {r.Title} — {r.Detail} {r.Cost}"))}");
    }

    // Loads the position with the menu closed and clicks the first of the player's cards that matches, as a player selecting it.
    private async Task SelectedSidebar(MatchEngine engine, int seat, Func<CardView, bool> pick, string suffix)
    {
        _availableOpen = false;
        await LoadSupportFixture(engine, seat);
        var tile = _tiles.First(t => pick(t.Card));
        await SupportClick(tile); await EventFrames(16);
        await SupportCapture(suffix);
        GD.Print($"AVAILABLE {suffix}: selected {tile.Card.Definition?.Name}; chosen {_chosen?.Type}");
    }

    // Clicks the first menu line whose words begin so: the menu gives way to the usual sidebar, with that action drafted.
    private async Task ClickAvailable(string words, string suffix)
    {
        var line = AllDescendants(_availableList).OfType<PanelContainer>().First(p => p.TooltipText.Length > 0 && AllDescendants(p).OfType<Label>().Any(l => l.Text.StartsWith(words, StringComparison.Ordinal)));
        await SupportClick(line); await EventFrames(16);
        SupportRequire(!_availableMenu.Visible && _sidebarNormal.Visible && _chosen is not null, $"Clicking '{words}' did not begin its action in the sidebar");
        await SupportCapture(suffix);
        GD.Print($"AVAILABLE {suffix}: drafted {_chosen!.Type} {_chosen.Label}");
    }

    private static IEnumerable<Node> AllDescendants(Node node) { foreach (var child in node.GetChildren()) { yield return child; foreach (var d in AllDescendants(child)) yield return d; } }

    // The published test match with its real decks, hands and holdings, in the given phase; in Battle, both armies stand at the first province.
    private static MatchState PublishedPhaseTable(int seat, Phase phase)
    {
        var state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var player in state.Players) player.TurnsTaken = 2;
        state.Phase = phase; state.ActivePlayerId = state.PriorityPlayerId = seat; state.PendingChoice = null;
        state.CurrentBattleProvince = phase == Phase.Battle ? 0 : null;
        state.UnresolvedBattlefields = phase == Phase.Battle ? [0] : [];
        foreach (var player in state.Players)
        {
            // A mid-game table from each player's own decks: Gold holdings and Personalities in play, Strategies and Items in hand.
            CardInstance[] Deck(Zone zone, Func<CardDefinition, bool> pick, int count) =>
                state.Cards.Values.Where(c => c.OwnerId == player.Id && c.Zone == zone && pick(CardCatalog.Get(c.DefinitionId))).Take(count).ToArray();
            foreach (var holding in Deck(Zone.DynastyDeck, d => d.Type == CardType.Holding && d.GoldProduction > 0, 5)) { holding.Zone = Zone.Home; holding.FaceUp = true; }
            foreach (var personality in Deck(Zone.DynastyDeck, d => d.Type == CardType.Personality, 3))
            { personality.FaceUp = true; personality.Zone = phase == Phase.Battle ? Zone.Battlefield : Zone.Home; personality.ProvinceIndex = phase == Phase.Battle ? 0 : null; }
            if (player.Id == seat)
                foreach (var fate in Deck(Zone.FateDeck, d => d.Type is CardType.Strategy or CardType.Item or CardType.Follower, 6).Where(c => !player.Hand.Contains(c.Id)))
                { fate.Zone = Zone.Hand; fate.FaceUp = true; player.Hand.Add(fate.Id); }
        }
        foreach (var card in state.Cards.Values.Where(c => c.Zone is Zone.Home or Zone.Stronghold or Zone.Battlefield)) card.Bowed = false;
        if (phase == Phase.Dynasty) foreach (var card in state.Cards.Values.Where(c => c.Zone == Zone.Province)) card.FaceUp = true;
        foreach (var player in state.Players) player.DynastyDeck.RemoveAll(id => state.Cards[id].Zone != Zone.DynastyDeck);
        foreach (var player in state.Players) player.FateDeck.RemoveAll(id => state.Cards[id].Zone != Zone.FateDeck);
        return state;
    }
}
