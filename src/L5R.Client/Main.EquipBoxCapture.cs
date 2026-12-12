using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1517: mouse-only native check (tools/check-reaction-flow-ui.sh "<res> equipbox-seat0") of the Equip (Battle) box on a clicked Personality.
// A Kensai Shugenja at the battle, opposed, with a Spell in the hand and a Weapon in the discard pile that a Holding may attach to his performing Kensai: clicking him shows
// "Equip (Battle): Attach a Weapon or Spell to them as an action."; a plain Personality beside him shows no box. Clicking the box lists the two cards; the Weapon is chosen and
// attached, and the box then names only the Spell, which is chosen and attached in turn.
public partial class Main
{
    private async Task CaptureEquipBattleBox(int seat)
    {
        SupportRequire(EquipBattleText(["Spell", "Follower", "Item"]) == "Equip (Battle): Attach an Item, Follower, or Spell to them as an action."
            && EquipBattleText(["Armor"]) == "Equip (Battle): Attach an Armor to them as an action.", "The box's list of kinds is not worded as specified");
        var state = ReactionCaptureTable(seat, Phase.Battle);
        var kensai = SupportFixtureCard(state, "training-lion-samurai", seat, Zone.Battlefield, 0);
        foreach (var keyword in new[] { "Shugenja", "Kensai" }) kensai.GrantedKeywords.Add(new(keyword, "test-fixture", GrantDuration.Permanent));
        var plain = SupportFixtureCard(state, "training-crane-samurai", seat, Zone.Battlefield, 0);
        SupportFixtureCard(state, "training-lion-samurai", 1 - seat, Zone.Battlefield, 0); // he is opposed
        var spell = SupportFixtureCard(state, "training-spell", seat, Zone.Hand);
        var weapon = SupportFixtureCard(state, "training-costly-weapon", seat, Zone.FateDiscard);
        SupportFixtureCard(state, "training-discard-armory", seat, Zone.Home);
        for (var i = 0; i < 4; i++) SupportFixtureCard(state, "training-farm", seat, Zone.Home);
        var engine = ReactionCaptureEngine(state);
        await LoadSupportFixture(engine, seat); await WaitReactionCapture();

        await SupportClick(_tiles.Single(t => t.Card.Id == plain.Id)); await EventFrames(20);
        SupportRequire(EquipBox() is null, "A Personality that may take no attachment as a Battle action shows the Equip (Battle) box");

        await SupportClick(_tiles.Single(t => t.Card.Id == kensai.Id)); await EventFrames(20);
        var box = EquipBox() ?? throw new Exception("Clicking the Kensai Shugenja showed no Equip (Battle) box: " + string.Join(" | ", SidebarButtonTexts()));
        GD.Print("EQUIP_BOX: " + box.Text);
        SupportRequire(box.Text == "Equip (Battle): Attach a Weapon or Spell to them as an action.", "The box reads: " + box.Text);
        SupportRequire(_inspector.GetParent<Control>().GetGlobalRect().Encloses(box.GetGlobalRect()), "The box is not in view without scrolling");
        await SupportCapture("-equipbox-box");

        await EquipThrough(box, weapon.Id, kensai.Id, engine, "the Weapon from the discard pile");
        await OtherSeatDeclinesUntil(() => View.PriorityPlayerId == seat && View.PendingChoice is null);
        if (Actions.Any(a => a.Enabled && a.Type == "declineAdditionalAction")) GD.Print("EQUIP_BOX: an additional action is offered after the attach");
        await SupportClick(_tiles.Single(t => t.Card.Id == kensai.Id)); await EventFrames(20);
        if (EquipBox() is null) { await SupportClick(_tiles.Single(t => t.Card.Id == kensai.Id)); await EventFrames(20); } // a second click re-selects him after the refresh
        box = EquipBox() ?? throw new Exception("After the Weapon, the Kensai showed no box for the Spell: " + string.Join(" | ", SidebarButtonTexts()));
        GD.Print("EQUIP_BOX: " + box.Text);
        SupportRequire(box.Text == "Equip (Battle): Attach a Spell to them as an action.", "After the Weapon the box reads: " + box.Text);
        await EquipThrough(box, spell.Id, kensai.Id, engine, "the Spell from the hand");
        await SupportCapture("-equipbox-done");
        GD.Print($"REACTION_FLOW_PASS: the Equip (Battle) box named a Weapon and a Spell for the Kensai Shugenja, none for a plain Personality, and attached each; seat={seat}");
        GetTree().Quit();
    }

    private Button? EquipBox() => StabilizationButtons(_inspector).FirstOrDefault(b => b.IsVisibleInTree() && b.Name == "EquipBattleBox");
    private IEnumerable<string> SidebarButtonTexts() => StabilizationButtons(_inspector).Concat(StabilizationButtons(_decisionActions)).Where(b => b.IsVisibleInTree()).Select(b => b.Text);

    // Clicks the box, the card in its list, then the draft's confirming button; the card must end up attached to the wielder.
    private async Task EquipThrough(Button box, string cardId, string wielderId, MatchEngine engine, string what)
    {
        GD.Print("EQUIP_BOX: routes " + string.Join(" | ", EquipBattleRoutes(FindCard(wielderId)!).Select(r => $"{r.Kind}:{r.CardId}:{r.Option.Type}/{r.Option.Command?.AbilityId}")));
        await SupportClick(box); await EventFrames(20);
        var listed = StabilizationButtons(_inspector).Where(b => b.IsVisibleInTree() && b.HasMeta("equip_card")).ToArray();
        GD.Print("EQUIP_BOX: listed " + string.Join(" | ", listed.Select(b => b.Text)));
        SupportRequire(listed.Length == EquipBattleRoutes(FindCard(wielderId)!).Length, $"The box listed {listed.Length} card(s), not one per route");
        var pick = listed.SingleOrDefault(b => b.GetMeta("equip_card").AsString() == cardId) ?? throw new Exception($"The box did not list {what}");
        await SupportClick(pick); await EventFrames(30);
        SupportRequire(_chosen?.Command is { } drafted && (drafted.TargetId == cardId && drafted.PerformerId == wielderId || drafted.TargetId == wielderId && drafted.CardId == cardId),
            $"Choosing {what} did not draft it for the wielder: {_chosen?.Command}");
        await SupportCapture("-equipbox-draft");
        bool Ready() => StabilizationButtons(_root).Any(b => b.IsVisibleInTree() && !b.Disabled && b.Text.StartsWith("Use ", StringComparison.Ordinal));
        for (var next = 0; next < 6 && !Ready(); next++) // the Gold sources, each clicked once in turn, as a player pays (the sidebar is redrawn after each)
        {
            var sources = StabilizationButtons(_root).Where(b => b.IsVisibleInTree() && b.Text.StartsWith("Bow this card:", StringComparison.Ordinal)).ToArray();
            if (next >= sources.Length) break;
            await SupportClick(sources[next]); await EventFrames(15);
        }
        GD.Print("EQUIP_BOX: after paying: " + string.Join(" | ", SidebarButtonTexts().Where(t => t.Length > 0)));
        var confirm = StabilizationButtons(_root).Where(b => b.IsVisibleInTree() && !b.Disabled)
            .FirstOrDefault(b => b.Text.StartsWith("Use ", StringComparison.Ordinal) || b.Text is "Attach" or "Confirm" or "Equip" || b.Text.StartsWith("Equip ", StringComparison.Ordinal) && b.Name != "EquipBattleBox")
            ?? throw new Exception("No confirming button: " + string.Join(" | ", SidebarButtonTexts()));
        GD.Print("EQUIP_BOX: confirming with '" + confirm.Text + "'");
        await SupportClick(confirm); await WaitReactionCapture(); await EventFrames(30);
        SupportRequire(engine.State.Cards[cardId] is { Zone: Zone.Attached } attached && attached.AttachedTo == wielderId, $"{what} was not attached: {engine.State.Cards[cardId].Zone} / {_notice.Text}");
    }
}
