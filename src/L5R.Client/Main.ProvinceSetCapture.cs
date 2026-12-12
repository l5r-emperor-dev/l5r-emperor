using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1520: mouse-only native check (tools/check-reaction-flow-ui.sh "<res> provinceset-seat0") that bowing Consecration asks which one or two provinces.
//   1. Consecration is clicked: the sidebar reads "Consecration: choose one or two of your provinces." and the confirm waits. Province 1 is clicked on the table and province 3 in the list; a third
//      click is refused (at most two); confirming sets the watch on exactly provinces 1 and 3.
//   2. With only one province left, clicking Consecration asks nothing about provinces: confirming sets the watch on that province.
public partial class Main
{
    private async Task CaptureProvinceSet(int seat)
    {
        var engine = ProvinceSetFixture(seat, provincesLeft: 4, out var consecration);
        await LoadSupportFixture(engine, seat); await WaitReactionCapture();
        await SupportClick(_tiles.Single(t => t.Card.Id == consecration), reachable: true); await EventFrames(20); // the visible edge of the attached Spell
        var prompt = _inspector.FindChildren("ProvinceSetPrompt", "", true, false).OfType<Label>().FirstOrDefault()
            ?? throw new Exception("Clicking Consecration did not ask for provinces: " + string.Join(" | ", SidebarButtonTexts()));
        GD.Print("PROVINCE_SET: " + prompt.Text);
        SupportRequire(prompt.Text == "Consecration: choose one or two of your provinces.", "The prompt reads: " + prompt.Text);
        SupportRequire(ProvinceSetConfirm() is null, "The action could be confirmed before any province was chosen");
        await SupportCapture("-provinceset-prompt");

        var provinceCard = _tiles.First(t => t.Card.Zone == Zone.Province && t.Card.OwnerId == seat && t.Card.ProvinceIndex == 0);
        await SupportClick(provinceCard, reachable: true); await EventFrames(20); // the card in province 1, on the table
        SupportRequire(ProvinceSetConfirm() is not null && _chosen?.Command?.Provinces is [0], $"Clicking province 1 on the table did not choose it: chosen [{string.Join(",", ChosenProvinceSet())}] command [{string.Join(",", _chosen?.Command?.Provinces ?? [])}] notice '{_notice.Text}' buttons " + string.Join(" | ", StabilizationButtons(_decisionActions).Select(b => $"{b.Text}/{b.Disabled}/{b.IsVisibleInTree()}")));
        await SupportClick(ProvinceSetRow(2)); await EventFrames(20); // in the list
        SupportRequire(_chosen?.Command?.Provinces is { Length: 2 } two && two.Order().SequenceEqual([0, 2]), "Clicking province 3 in the list did not add it: " + _chosen?.Label);
        await SupportClick(ProvinceSetRow(1)); await EventFrames(20);
        SupportRequire(ChosenProvinceSet().Order().SequenceEqual([0, 2]), "A third province was accepted: " + string.Join(",", ChosenProvinceSet()));
        GD.Print("PROVINCE_SET: a third province was refused: " + _notice.Text);
        await SupportCapture("-provinceset-two");
        await SupportClick(ProvinceSetConfirm()!); await WaitReactionCapture(); await EventFrames(20);
        var watch = engine.State.ConsecrationWatches.SingleOrDefault(w => w.PlayerId == seat) ?? throw new Exception("Confirming did not set Consecration's watch");
        SupportRequire(watch.Provinces.Order().SequenceEqual([0, 2]), "The watch is on provinces " + string.Join(",", watch.Provinces.Select(p => p + 1)));
        GD.Print("PROVINCE_SET: provinces 1 and 3 were chosen and confirmed");

        // ---- one province left: chosen without asking ----
        engine = ProvinceSetFixture(seat, provincesLeft: 1, out consecration);
        await LoadSupportFixture(engine, seat); await WaitReactionCapture();
        await SupportClick(_tiles.Single(t => t.Card.Id == consecration), reachable: true); await EventFrames(20); // the visible edge of the attached Spell
        SupportRequire(!ProvinceSetActive && !_inspector.FindChildren("ProvinceSetPrompt", "", true, false).Any(), "With one province left, provinces were still asked for");
        var confirm = StabilizationButtons(_root).FirstOrDefault(b => b.IsVisibleInTree() && !b.Disabled && (b.Text.StartsWith("Use ", StringComparison.Ordinal) || b.Text == "Confirm play"))
            ?? throw new Exception("No confirm with one province left: " + string.Join(" | ", SidebarButtonTexts()));
        await SupportCapture("-provinceset-one");
        await SupportClick(confirm); await WaitReactionCapture(); await EventFrames(20);
        if (engine.State.ConsecrationWatches.Count == 0 && StabilizationButtons(_root).FirstOrDefault(b => b.IsVisibleInTree() && !b.Disabled && b.Text.StartsWith("Use ", StringComparison.Ordinal)) is { } use)
        { await SupportClick(use); await WaitReactionCapture(); await EventFrames(20); } // "Confirm play" first opens the draft
        var only = engine.State.Players[seat].Provinces.Single(p => !p.Destroyed).Index;
        SupportRequire(engine.State.ConsecrationWatches.SingleOrDefault(w => w.PlayerId == seat)?.Provinces is [var single] && single == only, "With one province left the watch is not on it");
        GD.Print($"REACTION_FLOW_PASS: Consecration asked for one or two provinces, took provinces 1 and 3 from the table and the list, refused a third, and chose the last province alone; seat={seat}");
        GetTree().Quit();
    }

    private Button? ProvinceSetConfirm() => StabilizationButtons(_decisionActions).FirstOrDefault(b => b.IsVisibleInTree() && !b.Disabled && b.Text.StartsWith("Use ", StringComparison.Ordinal));
    private Button ProvinceSetRow(int index) => StabilizationButtons(_inspector).Single(b => b.IsVisibleInTree() && b.HasMeta("province_set_row") && b.GetMeta("province_set_row").AsInt32() == index);

    // The seat's Action phase with Consecration on a Shugenja at home; `provincesLeft` of the seat's provinces are not destroyed (the first ones stay).
    private static MatchEngine ProvinceSetFixture(int seat, int provincesLeft, out string consecration)
    {
        var state = ReactionCaptureTable(seat, Phase.Action);
        state.CurrentBattleProvince = null; state.UnresolvedBattlefields = [];
        var shugenja = SupportFixtureCard(state, "training-lion-samurai", seat, Zone.Home);
        shugenja.GrantedKeywords.Add(new("Shugenja", "test-fixture", GrantDuration.Permanent));
        var spell = SupportFixtureCard(state, 1458, seat, Zone.Attached); spell.AttachedTo = shugenja.Id;
        foreach (var province in state.Players[seat].Provinces.Skip(provincesLeft)) province.Destroyed = true;
        consecration = spell.Id;
        return ReactionCaptureEngine(state);
    }
}
