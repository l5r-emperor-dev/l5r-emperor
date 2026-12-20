using Godot;
using L5R.Core;
using System.Reflection;

namespace L5R.Client;

public partial class Main
{
    private bool _multiCaptureStarted, _multiReviewBusy;
    private MatchEngine _multiFixture = null!;
    private Button[] _multiReviewButtons = [];
    private string _multiSource = "", _multiEnemy = "";
    private void ProcessMultiCapture(double delta)
    {
        _captureClock += delta; if (_multiCaptureStarted || _captureClock < 1.5) return;
        _multiCaptureStarted = true; _ = CaptureMulti();
    }
    private async Task PrepareMultiReview(string mode = "bonds")
    {
        var state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var p in state.Players) { foreach (var id in p.Hand) state.Cards.Remove(id); p.Hand.Clear(); }
        var battle = mode is "yoshitada" or "honorable" or "reactions" or "fear" or "brothers";
        state.Phase = battle ? Phase.Battle : Phase.Action; state.ActivePlayerId = state.PriorityPlayerId = 0; state.PendingChoice = null;
        state.CurrentBattleProvince = battle ? 0 : null; state.UnresolvedBattlefields = battle ? [0] : [];
        var zone = battle ? Zone.Battlefield : Zone.Home; int? province = battle ? 0 : null;
        var own = mode == "brothers" ? SupportFixtureCard(state, "training-samurai", 0, zone, province) : SupportFixtureCard(state, mode is "yoshitada" or "honorable" or "fear" ? 2179 : 3636, 0, zone, province);
        if (mode == "brothers") SupportFixtureCard(state, "training-samurai", 0, zone, province);
        var enemy = SupportFixtureCard(state, mode == "reactions" ? 223 : 2060, 1, zone, province); _multiEnemy = enemy.Id;
        var source = mode == "brothers" ? SupportFixtureCard(state, 1164, 0, Zone.Hand) : mode is "yoshitada" or "honorable" ? own : mode == "bonds" ? SupportFixtureCard(state, 1092, 0, Zone.Hand) :
            mode == "fear" ? SupportFixtureCard(state, 2493, 0, Zone.Hand) : SupportFixtureCard(state, "training-slots-source", 0, zone, province);
        _multiSource = source.Id;
        var ability = mode switch { "brothers" => "p2-brothers-in-battle", "bonds" => "bonds-of-coin-destroy", "yoshitada" or "honorable" => "yoshitada-bow", "fear" => "fear-me-move", "mixed" => "training-slots-mixed", "hand" => "training-slots-discard", "reactions" => "training-slots-two-personalities", _ => "training-slots-up-to-three" };
        if (mode == "yoshitada") enemy.Dishonorable = true;
        if (mode is "bonds" or "optional")
        {
            for (var i = 0; i < 4; i++) { var host = i < 2 ? own : enemy; SupportFixtureCard(state, 615, host.OwnerId, Zone.Attached).AttachedTo = host.Id; }
            SupportFixtureCard(state, "training-item", 0, Zone.Attached).AttachedTo = own.Id;
        }
        if (mode == "mixed") { SupportFixtureCard(state, 2867, 0, Zone.Home); SupportFixtureCard(state, 4664, 1, Zone.Home); }
        if (mode == "hand") { SupportFixtureCard(state, 1092, 0, Zone.Hand); SupportFixtureCard(state, 2493, 0, Zone.Hand); SupportFixtureCard(state, 690, 1, Zone.Hand); }
        if (mode == "reactions") SupportFixtureCard(state, "training-merchant-free-guard", 1, Zone.Battlefield, 0);
        _multiFixture = (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [state])!;
        await LoadSupportFixture(_multiFixture, 0);
        var action = Actions.FirstOrDefault(a => a.Enabled && a.CardId == source.Id && a.Command?.AbilityId == ability);
        SupportRequire(action is not null, "Fixture action not offered: " + ability + "; " + string.Join("; ", Actions.Where(a => a.CardId == source.Id).Select(a => a.Label + ": " + a.Reason)));
        Choose(action!); await EventFrames(20);
        if (_captureMode.Contains("review")) BuildMultiReviewControls();
    }
    private void BuildMultiReviewControls()
    {
        if (_root.GetNodeOrNull<Control>("MultiReviewControls") is { } old) { _root.RemoveChild(old); old.QueueFree(); }
        var row = new HBoxContainer { Name = "MultiReviewControls", ZIndex = 91 }; row.AddThemeConstantOverride("separation", 4);
        var buttons = new List<Button>();
        foreach (var (label, mode) in new[] { ("Bonds of Coin", "bonds"), ("Yoshitada", "yoshitada"), ("Honorable", "honorable"), ("Fear Me!", "fear"), ("Groups*", "mixed"), ("Optional*", "optional"), ("Hand*", "hand"), ("Reactions*", "reactions") })
        { var button = SidebarSkin.Button(label, () => _ = RunMultiReview(() => PrepareMultiReview(mode))); if (label.EndsWith('*')) button.TooltipText = "Training fixture for the generic engine contract; not a published card."; buttons.Add(button); }
        buttons.Add(SidebarSkin.Button("Other seat", () => _session.SwitchPracticeSeat())); _multiReviewButtons = buttons.ToArray();
        foreach (var b in buttons) { b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; b.CustomMinimumSize = new(0, 44); b.AddThemeFontSizeOverride("font_size", 13); row.AddChild(b); }
        Place(_root, row, 350, 114, 1160, 46); FitMultiReviewControls();
    }
    private void FitMultiReviewControls()
    { if (_root.GetNodeOrNull<Control>("MultiReviewControls") is { } row) row.Size = new(Math.Min(1160, _layoutWidth - SidebarWidth - 22 - 350 - 18), 46); }
    private async Task RunMultiReview(Func<Task> action)
    {
        if (_multiReviewBusy) return; _multiReviewBusy = true; foreach (var b in _multiReviewButtons) b.Disabled = true;
        try { await action(); }
        catch (Exception e) { SetNotice("Restart a target scenario to prepare it again."); GD.PushWarning(e.ToString()); }
        finally { _multiReviewBusy = false; foreach (var b in _multiReviewButtons) if (IsInstanceValid(b)) b.Disabled = false; }
    }
    private MultiTargetFace MultiFace(string slot, string id) => StabilizationButtons(_inspector).OfType<MultiTargetFace>().Single(b => b.Card.Id == id && b.GetMeta("slot").AsString() == slot);
    private async Task OpenMultiGroup(string slot)
    { if (!_multiExpanded.Contains(slot)) await SupportClick((Button)_inspector.FindChild("MultiGroup_" + slot, true, false)!); }
    private async Task ConfirmMulti()
    { await SupportClick(_paymentConfirm!); await WaitDecisionPresentation(); await EventFrames(25); }
    private async Task ClickMultiBoard(string id)
    {
        await ReactionCaptureFocus();
        var point = MultiTargetPoint(_tiles.Single(t => t.Card.Id == id));
        PushCaptureMouse(new InputEventMouseMotion { Position = point, GlobalPosition = point }); await EventFrames(5);
        GD.Print($"MULTI_TARGETS_BOARD_CLICK: {id} at {point}; focus={GetWindow().HasFocus()}, blocked={CameraBlocked}, hovered={(TableHovered as CardTile)?.Card.Id}, busy={PresentationBusy}");
        PushCaptureMouse(new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left, Pressed = true });
        PushCaptureMouse(new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Left, Pressed = false }); await EventFrames(12);
    }
    // Issue #1327: Running Battle (an enemy target plus an optional attachment) that two Scouts could perform. Who performs is asked first, on the table or in the list, and Back returns to it;
    // the engine must receive the Scout the player picked, not the first one offered.
    private async Task CaptureMultiPerformer()
    {
        var state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var p in state.Players) { foreach (var id in p.Hand) state.Cards.Remove(id); p.Hand.Clear(); }
        state.Phase = Phase.Battle; state.ActivePlayerId = state.PriorityPlayerId = 0; state.PendingChoice = null; state.CurrentBattleProvince = 0; state.UnresolvedBattlefields = [0];
        var madoka = SupportFixtureCard(state, 5271, 0, Zone.Battlefield, 0); var yashiro = SupportFixtureCard(state, 8896, 0, Zone.Battlefield, 0, bowed: true);
        var enemy = SupportFixtureCard(state, 2060, 1, Zone.Battlefield, 0); var card = SupportFixtureCard(state, 9924, 0, Zone.Hand);
        _multiFixture = (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [state])!;
        await LoadSupportFixture(_multiFixture, 0);
        var offered = Actions.Where(a => a.Enabled && a.CardId == card.Id && a.Command?.AbilityId == "running-battle").Select(a => a.Command!.PerformerId).ToHashSet();
        SupportRequire(offered.SetEquals(new[] { madoka.Id, yashiro.Id }), "Running Battle fixture: both Scouts should be offered: " + string.Join(",", offered));
        Choose(Actions.First(a => a.Enabled && a.CardId == card.Id && a.Command?.AbilityId == "running-battle")); await EventFrames(20);
        bool Rows(params string[] ids) => ids.All(id => StabilizationButtons(_inspector).Any(b => b.HasMeta("performer_row") && b.GetMeta("performer_row").AsString() == id));
        SupportRequire(PerformerStepActive && !MultiTargetActive && Rows(madoka.Id, yashiro.Id), "The performer was not asked first: step=" + PerformerStepActive + " multi=" + MultiTargetActive);
        SupportRequire(_tiles.Where(t => t.Card.Id == yashiro.Id).All(t => t.LegalTarget), "Yashiro is not highlighted as a performer");
        await SupportCapture("-performer");
        await ClickMultiBoard(yashiro.Id);
        SupportRequire(MultiTargetActive && _chosen?.Command?.PerformerId == yashiro.Id, "Clicking Yashiro on the table did not make him the performer: " + _chosen?.Command?.PerformerId + " notice=" + _notice.Text);
        await SupportClick(StabilizationButtons(_decisionActions).Single(b => b.Name == "FlowBack"));
        SupportRequire(PerformerStepActive && !MultiTargetActive, "Back did not return to choosing the performer");
        await SupportClick(StabilizationButtons(_inspector).Single(b => b.HasMeta("performer_row") && b.GetMeta("performer_row").AsString() == yashiro.Id));
        SupportRequire(MultiTargetActive && _chosen?.Command?.PerformerId == yashiro.Id, "Choosing Yashiro in the list did not make him the performer");
        await SupportClick(MultiFace(MultiUpFront.First().Slot, enemy.Id)); await SupportCapture("-performer-targets"); await ConfirmMulti();
        var played = _multiFixture.ExportReplay().Commands.Last(c => c.AbilityId == "running-battle");
        SupportRequire(played.PerformerId == yashiro.Id && played.Selections?.Any(sel => sel.CardIds?.Contains(enemy.Id) == true) == true, "The engine did not receive Yashiro as the performer: " + played.PerformerId);
    }
    // Issue #1502: Kyuden Hida - exp made only one Scout, because the Engage Reaction could only be pointed at one Personality with a click. Everything the player does here is a
    // mouse click on the real client: the Reaction in the Engage window, three Personalities on the table, Confirm; the engine must then hold three Scouts, one on each.
    private async Task CaptureKyudenHidaScouts()
    {
        var state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var p in state.Players) { foreach (var id in p.Hand) state.Cards.Remove(id); p.Hand.Clear(); }
        state.Cards[state.Players[0].StrongholdId].DefinitionId = "oracle-l5r-4638";
        state.Phase = Phase.BattleSelection; state.ActivePlayerId = state.PriorityPlayerId = 0; state.PendingChoice = null; state.CurrentBattleProvince = null; state.UnresolvedBattlefields = [0];
        var army = new[] { 2179, 3636, 2179, 3636 }.Select(n => SupportFixtureCard(state, n, 0, Zone.Battlefield, 0)).ToArray();
        SupportFixtureCard(state, 2060, 1, Zone.Battlefield, 0);
        _multiFixture = (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [state])!;
        await LoadSupportFixture(_multiFixture, 0);
        await _session.Submit(Actions.First(a => a.Enabled && a.Type == "selectBattle").Command!); await WaitDecisionPresentation(); await EventFrames(25); // setup: the battle is chosen
        SupportRequire(View.PendingChoice?.Type == "engageReaction", "Kyuden Hida: the Engage window did not open: " + View.PendingChoice?.Type);
        var reaction = StabilizationButtons(_inspector).Concat(StabilizationButtons(_decisionActions))
            .FirstOrDefault(b => b.HasMeta("reaction_ability") && b.GetMeta("reaction_ability").AsString() == "kyuden-hida-exp-scouts" || b.Text.Contains("Scout Follower", StringComparison.Ordinal));
        SupportRequire(reaction is not null, "Kyuden Hida: no button for the Reaction: " + string.Join(" | ", StabilizationButtons(_inspector).Select(b => b.Text)));
        await SupportClick(reaction!); await EventFrames(20);
        SupportRequire(MultiTargetActive && MultiUpFront.Single() is { Min: 1, Max: 3 }, "Kyuden Hida: clicking the Reaction did not open a one-to-three Personality choice: multi=" + MultiTargetActive);
        await SupportCapture("-kyuden-open");
        foreach (var unit in army.Take(3)) await ClickMultiBoard(unit.Id);
        SupportRequire(MultiSelectedIds.OrderBy(x => x).SequenceEqual(army.Take(3).Select(u => u.Id).OrderBy(x => x)), "Kyuden Hida: the three clicked Personalities are not the selection: " + string.Join(",", MultiSelectedIds));
        await ClickMultiBoard(army[3].Id);
        SupportRequire(MultiSelectedIds.Count() == 3, "Kyuden Hida: a fourth Personality was accepted");
        await SupportCapture("-kyuden-selected");
        await ConfirmMulti();
        var scouts = _multiFixture.State.Cards.Values.Where(c => c.Zone == Zone.Attached && CardCatalog.Get(c.DefinitionId).Name == "Kyuden Hida Survivor").ToArray();
        SupportRequire(scouts.Length == 3 && scouts.Select(s => s.AttachedTo).OrderBy(x => x).SequenceEqual(army.Take(3).Select(u => u.Id).OrderBy(x => x)),
            "Kyuden Hida: expected a Scout on each of the three clicked Personalities, found " + scouts.Length + " on " + string.Join(",", scouts.Select(s => s.AttachedTo)));
        GD.Print("KYUDEN_HIDA_SCOUTS: 3 Scouts from mouse clicks");
    }

    // Issue #1572 (Mendon): The Tachikaze's Followers could not be chosen, neither in the sidebar nor on the table, and could not be looked at. Every step here is a click on the real client.
    private async Task<(CardInstance Tachikaze, CardInstance Samurai, CardInstance[] Followers)> LoadTachikazeFixture(int followers)
    {
        var state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var p in state.Players) { foreach (var id in p.Hand) state.Cards.Remove(id); p.Hand.Clear(); }
        state.Phase = Phase.Action; state.ActivePlayerId = state.PriorityPlayerId = 0; state.PendingChoice = null;
        var tachikaze = SupportFixtureCard(state, 10270, 0, Zone.Home);
        var samurai = SupportFixtureCard(state, 2179, 0, Zone.Home);
        for (var i = 0; i < 3; i++) SupportFixtureCard(state, "training-marketplace", 0, Zone.Home);
        var under = Enumerable.Range(0, followers).Select(_ => SupportFixtureCard(state, "training-follower", 0, Zone.Underneath)).ToArray();
        foreach (var f in under) { f.HostCardId = tachikaze.Id; f.FaceUp = true; }
        _multiFixture = (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [state])!;
        await LoadSupportFixture(_multiFixture, 0); await EventFrames(10);
        return (tachikaze, samurai, under);
    }

    private async Task PayUnderAndConfirm(CardInstance follower, CardInstance samurai, string what)
    {
        SupportRequire(MultiSelectedIds.Contains(follower.Id) && MultiSelectedIds.Contains(samurai.Id), what + ": the Follower and the Personality are not both chosen: " + string.Join(",", MultiSelectedIds) + " notice=" + _notice.Text);
        if (QuoteFor(_chosen!) is { Cost: > 0 } quote)
            foreach (var id in quote.Payments[0].SourceIds) await ClickMultiBoard(PaymentMethods(quote).First(m => m.Id == id).CardId);
        SupportRequire(_paymentConfirm is { Disabled: false, Visible: true }, what + ": clicking Holdings did not cover the cost: " + _paymentConfirm?.Text + " notice=" + _notice.Text);
        await ConfirmMulti();
        var attached = _multiFixture.State.Cards[follower.Id];
        SupportRequire(attached.Zone == Zone.Attached && attached.AttachedTo == samurai.Id, what + ": the Follower was not attached to the Personality (zone " + attached.Zone + ", on " + attached.AttachedTo + ")");
    }

    private CardTile TileOf(string id) => _tiles.Single(t => IsInstanceValid(t) && t.Card.Id == id);

    private async Task CaptureTachikazeUnder()
    {
        // 1. Inside the attach: the sidebar lists the Follower under The Tachikaze, and a click on The Tachikaze on the table chooses it.
        var (tachikaze, samurai, followers) = await LoadTachikazeFixture(1); var follower = followers[0];
        var attach = Actions.FirstOrDefault(a => a.Enabled && a.CardId == tachikaze.Id && a.Command?.AbilityId == "w739-tachikaze-limited");
        SupportRequire(attach is not null, "Tachikaze: the Limited attach is not offered");
        Choose(attach!); await EventFrames(20);
        SupportRequire(MultiTargetActive, "Tachikaze: choosing the attach did not open its target groups");
        var slot = MultiUpFront.Single(s => s.CardIds.Contains(follower.Id)).Slot;
        await OpenMultiGroup(slot);
        await SupportClick(MultiFace(slot, follower.Id));
        SupportRequire(MultiSelectedIds.Contains(follower.Id), "Tachikaze: the Follower's face in the sidebar did not choose it");
        await OpenMultiGroup(slot); // choosing the Follower moved the sidebar on to the Personality
        await SupportClick(MultiFace(slot, follower.Id));
        SupportRequire(!MultiSelectedIds.Contains(follower.Id), "Tachikaze: a second click on the Follower's face did not take it back");
        OpenMultiSlot(slot); RefreshMultiTargets();
        SupportRequire(TileOf(tachikaze.Id).LegalTarget, "Tachikaze: The Tachikaze is not marked as a choice for the Follower under it");
        await ClickMultiBoard(tachikaze.Id);
        SupportRequire(MultiSelectedIds.Contains(follower.Id) && TileOf(tachikaze.Id).ChosenTarget, "Tachikaze: clicking The Tachikaze on the table did not choose the Follower under it: " + _notice.Text);
        await SupportCapture("-tachikaze-follower");
        await ClickMultiBoard(samurai.Id);
        await PayUnderAndConfirm(follower, samurai, "Tachikaze (in the attach)");

        // 2. Browsing: with The Tachikaze selected, each click shows the next Follower's face on its tile, then its own; the sidebar lists them. A Personality clicked while one is shown
        //    opens the attach with both chosen, then the payment.
        (tachikaze, samurai, followers) = await LoadTachikazeFixture(2);
        var shownOrder = UnderCards(tachikaze.Id).Select(c => _multiFixture.State.Cards[c.Id]).ToArray(); // the order the table shows them in
        await ClickMultiBoard(tachikaze.Id);
        SupportRequire(_selected?.Id == tachikaze.Id && _chosen is null && TileOf(tachikaze.Id).ShownFace is null, "Tachikaze browse: the first click did not just select The Tachikaze (chosen=" + _chosen?.Command?.AbilityId + ")");
        SupportRequire(StabilizationButtons(_inspector).Count(b => b.HasMeta("under_card")) == 2, "Tachikaze browse: the sidebar does not list the two Followers under it");
        await ClickMultiBoard(tachikaze.Id);
        SupportRequire(TileOf(tachikaze.Id).ShownFace?.Id == shownOrder[0].Id, "Tachikaze browse: the second click did not show the first Follower");
        await SupportCapture("-tachikaze-browse");
        await ClickMultiBoard(tachikaze.Id);
        SupportRequire(TileOf(tachikaze.Id).ShownFace?.Id == shownOrder[1].Id, "Tachikaze browse: the third click did not show the second Follower");
        await ClickMultiBoard(tachikaze.Id);
        SupportRequire(TileOf(tachikaze.Id).ShownFace is null && _selected?.Id == tachikaze.Id, "Tachikaze browse: the click after the last did not return to The Tachikaze");
        await ClickMultiBoard(tachikaze.Id);
        SupportRequire(TileOf(tachikaze.Id).ShownFace?.Id == shownOrder[0].Id, "Tachikaze browse: browsing did not start again");
        await RequireUnderSteps(tachikaze.Id, shownOrder.Select(c => c.Id).ToArray(), "Tachikaze steps"); // issue #1581
        var marketplace = _multiFixture.State.Cards.Values.First(c => c.DefinitionId == "training-marketplace" && c.OwnerId == 0);
        await ClickMultiBoard(marketplace.Id);
        SupportRequire(TileOf(tachikaze.Id).ShownFace is null, "Tachikaze browse: selecting another card did not return The Tachikaze's own face");
        await ClickMultiBoard(tachikaze.Id); await ClickMultiBoard(tachikaze.Id); await ClickMultiBoard(tachikaze.Id);
        SupportRequire(TileOf(tachikaze.Id).ShownFace?.Id == shownOrder[1].Id, "Tachikaze browse: could not show the second Follower again");
        SupportRequire(TileOf(samurai.Id).LegalTarget, "Tachikaze browse: the Personality is not marked while a Follower is shown");
        await ClickMultiBoard(samurai.Id);
        SupportRequire(MultiTargetActive, "Tachikaze browse: clicking the Personality with a Follower shown did not open the attach: " + _notice.Text);
        await PayUnderAndConfirm(shownOrder[1], samurai, "Tachikaze (browsed, Personality clicked)");

        // 3. The sidebar: a Follower's attach button opens the attach with it chosen; the Personality is then clicked on the table.
        (tachikaze, samurai, followers) = await LoadTachikazeFixture(2);
        await ClickMultiBoard(tachikaze.Id);
        var button = StabilizationButtons(_inspector).FirstOrDefault(b => b.HasMeta("under_attach") && b.GetMeta("under_attach").AsString() == followers[1].Id);
        SupportRequire(button is not null, "Tachikaze sidebar: no attach button for the second Follower: " + string.Join(" | ", StabilizationButtons(_inspector).Select(b => b.Text)));
        await SupportClick(button!);
        SupportRequire(MultiTargetActive && MultiSelectedIds.Contains(followers[1].Id), "Tachikaze sidebar: the attach button did not open the attach with the Follower chosen");
        await ClickMultiBoard(samurai.Id);
        await PayUnderAndConfirm(followers[1], samurai, "Tachikaze (sidebar attach)");
        GD.Print("TACHIKAZE_UNDER: chosen in the sidebar and by clicking The Tachikaze, browsed face by face, attached by a Personality click and from the sidebar");
    }

    // Issue #1578 (Mendon): Hidden Weapons' face-down Weapons work as The Tachikaze's Followers do. Every step is a click on the real client.
    private async Task<(CardInstance Holding, CardInstance Samurai, CardInstance[] Weapons)> LoadHiddenWeaponsFixture()
    {
        var state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var p in state.Players) { foreach (var id in p.Hand) state.Cards.Remove(id); p.Hand.Clear(); }
        state.Phase = Phase.Action; state.ActivePlayerId = state.PriorityPlayerId = 0; state.PendingChoice = null;
        var holding = SupportFixtureCard(state, 10574, 0, Zone.Home);
        var samurai = SupportFixtureCard(state, 2179, 0, Zone.Home);
        for (var i = 0; i < 3; i++) SupportFixtureCard(state, "training-marketplace", 0, Zone.Home);
        var weapons = Enumerable.Range(0, 2).Select(_ => SupportFixtureCard(state, "training-weapon", 0, Zone.Underneath)).ToArray();
        foreach (var w in weapons) { w.HostCardId = holding.Id; w.FaceUp = false; }
        _multiFixture = (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [state])!;
        await LoadSupportFixture(_multiFixture, 0); await EventFrames(10);
        return (holding, samurai, weapons);
    }

    private async Task CaptureHiddenWeaponsUnder()
    {
        // 1. Inside the Equip: a click on Hidden Weapons on the table chooses a Weapon under it.
        var (holding, samurai, weapons) = await LoadHiddenWeaponsFixture();
        var equip = Actions.FirstOrDefault(a => a.Enabled && a.CardId == holding.Id && a.Command?.AbilityId == Wave739Abilities.HiddenLimited);
        SupportRequire(equip is not null, "Hidden Weapons: the Limited Equip is not offered");
        Choose(equip!); await EventFrames(20);
        SupportRequire(MultiTargetActive && TileOf(holding.Id).LegalTarget, "Hidden Weapons: the Equip did not open with the Holding marked for the Weapons under it");
        await ClickMultiBoard(holding.Id);
        var chosen = weapons.FirstOrDefault(w => MultiSelectedIds.Contains(w.Id));
        SupportRequire(chosen is not null, "Hidden Weapons: clicking the Holding did not choose a Weapon under it: " + _notice.Text);
        await ClickMultiBoard(samurai.Id);
        await PayUnderAndConfirm(chosen!, samurai, "Hidden Weapons (in the Equip)");

        // 2. Browsing: its owner sees each face-down Weapon's face in turn; a Personality clicked while one is shown opens the Equip with both chosen.
        (holding, samurai, weapons) = await LoadHiddenWeaponsFixture();
        await ClickMultiBoard(holding.Id);
        SupportRequire(_selected?.Id == holding.Id && _chosen is null, "Hidden Weapons browse: the first click did not just select the Holding");
        SupportRequire(StabilizationButtons(_inspector).Count(b => b.HasMeta("under_card")) == 2, "Hidden Weapons browse: the sidebar does not list the two Weapons");
        await ClickMultiBoard(holding.Id);
        var shown = TileOf(holding.Id).ShownFace;
        SupportRequire(shown?.Definition is not null && weapons.Any(w => w.Id == shown.Id), "Hidden Weapons browse: the second click did not show a Weapon's face to its owner");
        await SupportCapture("-hidden-weapons-browse");
        await RequireUnderSteps(holding.Id, UnderCards(holding.Id).Select(c => c.Id).ToArray(), "Hidden Weapons steps"); // issue #1581
        shown = TileOf(holding.Id).ShownFace;
        SupportRequire(shown is not null, "Hidden Weapons steps: no Weapon shown after stepping");
        SupportRequire(TileOf(samurai.Id).LegalTarget, "Hidden Weapons browse: the Personality is not marked while a Weapon is shown");
        await ClickMultiBoard(samurai.Id);
        await PayUnderAndConfirm(weapons.Single(w => w.Id == shown!.Id), samurai, "Hidden Weapons (browsed, Personality clicked)");

        // 3. The sidebar: the Weapon's Equip button opens it with the Weapon chosen.
        (holding, samurai, weapons) = await LoadHiddenWeaponsFixture();
        await ClickMultiBoard(holding.Id);
        var button = StabilizationButtons(_inspector).FirstOrDefault(b => b.HasMeta("under_attach") && b.GetMeta("under_attach").AsString() == weapons[1].Id);
        SupportRequire(button is not null && button.Text.StartsWith("Equip ", StringComparison.Ordinal), "Hidden Weapons sidebar: no Equip button for the second Weapon: " + string.Join(" | ", StabilizationButtons(_inspector).Select(b => b.Text)));
        await SupportClick(button!);
        SupportRequire(MultiTargetActive && MultiSelectedIds.Contains(weapons[1].Id), "Hidden Weapons sidebar: the Equip button did not open the Equip with the Weapon chosen");
        await ClickMultiBoard(samurai.Id);
        await PayUnderAndConfirm(weapons[1], samurai, "Hidden Weapons (sidebar)");
        GD.Print("HIDDEN_WEAPONS_UNDER: chosen by clicking the Holding, browsed face by face, equipped by a Personality click and from the sidebar");
    }

    // Issue #1578 (Mendon): The New Foundries' Spells (under the Stronghold, no host id) are shown, inspected and spent by clicks: a Shugenja for an Air Spell, the Attack's target for an Earth one,
    // and the sidebar for each branch (a Void Spell's draw).
    private async Task<(string Stronghold, CardInstance Air, CardInstance Earth, CardInstance Void, CardInstance Shugenja, CardInstance Enemy)> LoadFoundriesFixture()
    {
        var state = MatchEngine.CreatePublishedTestMatch(42).State;
        foreach (var p in state.Players) { foreach (var id in p.Hand) state.Cards.Remove(id); p.Hand.Clear(); }
        state.Phase = Phase.Battle; state.ActivePlayerId = state.PriorityPlayerId = 0; state.PendingChoice = null;
        state.CurrentBattleProvince = 0; state.UnresolvedBattlefields = [0];
        var stronghold = state.Players[0].StrongholdId; state.Cards[stronghold].DefinitionId = "oracle-l5r-9947";
        var air = SupportFixtureCard(state, 10131, 0, Zone.Underneath); var earth = SupportFixtureCard(state, 6141, 0, Zone.Underneath); var voidSpell = SupportFixtureCard(state, 1489, 0, Zone.Underneath);
        var shugenja = SupportFixtureCard(state, "training-shugenja", 0, Zone.Battlefield, 0, bowed: true);
        var enemy = SupportFixtureCard(state, "training-lion-samurai", 1, Zone.Battlefield, 0);
        _multiFixture = (MatchEngine)typeof(MatchEngine).GetMethod("FromTestState", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [state])!;
        await LoadSupportFixture(_multiFixture, 0); await EventFrames(10);
        return (stronghold, air, earth, voidSpell, shugenja, enemy);
    }

    // In a battle the Stronghold sits partly behind the battle summaries at the table's left edge: the click goes where the pointer really reaches it, as a player's would.
    private async Task ClickStronghold(string id)
    {
        await ReactionCaptureFocus();
        var tile = TileOf(id); var rect = tile.GetGlobalRect();
        foreach (var fx in new[] { .5f, .7f, .85f, .95f })
        {
            var point = _tableSurface.ProjectCanvas(rect.Position + new Vector2(rect.Size.X * fx, rect.Size.Y * .5f));
            PushCaptureMouse(new InputEventMouseMotion { Position = point, GlobalPosition = point }); await EventFrames(5);
            if ((TableHovered as CardTile)?.Card.Id != id) continue;
            PushCaptureMouse(new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left, Pressed = true });
            PushCaptureMouse(new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Left, Pressed = false }); await EventFrames(12);
            return;
        }
        SupportRequire(false, "Foundries: no visible part of the Stronghold can be clicked");
    }

    // Issue #1581: the wheel over a host and the arrow keys step through the cards under it both ways, without zooming or moving the table.
    private async Task StepUnderInput(string hostId, string how)
    {
        await ReactionCaptureFocus();
        if (how is "wheel-down" or "wheel-up")
        {
            var rect = TileOf(hostId).GetGlobalRect(); Vector2? at = null;
            foreach (var fx in new[] { .5f, .7f, .85f, .95f })
            {
                var point = _tableSurface.ProjectCanvas(rect.Position + new Vector2(rect.Size.X * fx, rect.Size.Y * .5f));
                PushCaptureMouse(new InputEventMouseMotion { Position = point, GlobalPosition = point }); await EventFrames(5);
                if ((TableHovered as CardTile)?.Card.Id == hostId) { at = point; break; }
            }
            SupportRequire(at is not null, "Under step: the pointer cannot reach the host to scroll over it");
            var button = how == "wheel-down" ? MouseButton.WheelDown : MouseButton.WheelUp;
            PushCaptureMouse(new InputEventMouseButton { Position = at!.Value, GlobalPosition = at.Value, ButtonIndex = button, Pressed = true, Factor = 1 });
            PushCaptureMouse(new InputEventMouseButton { Position = at.Value, GlobalPosition = at.Value, ButtonIndex = button, Pressed = false, Factor = 1 });
        }
        else { var key = how == "right" ? Key.Right : Key.Left; CameraKey(key, true); await EventFrames(2); CameraKey(key, false); }
        await EventFrames(8);
    }

    private async Task RequireUnderSteps(string hostId, string[] order, string what)
    {
        var zoom = _cameraZoom; var centre = _cameraCenter; var start = TileOf(hostId).ShownFace?.Id;
        var states = new string?[] { null }.Concat(order).ToArray(); var at = Array.IndexOf(states, start);
        foreach (var (how, step) in new[] { ("wheel-up", -1), ("wheel-up", -1), ("wheel-down", 1), ("wheel-down", 1), ("left", -1), ("left", -1), ("right", 1), ("right", 1) }) // ends where it began
        {
            await StepUnderInput(hostId, how);
            at = ((at + step) % states.Length + states.Length) % states.Length;
            SupportRequire(TileOf(hostId).ShownFace?.Id == states[at] && _selected?.Id == hostId && _chosen is null,
                $"{what}: {how} did not show {states[at] ?? "the host"} (shows {TileOf(hostId).ShownFace?.Id ?? "the host"})");
        }
        SupportRequire(Mathf.IsEqualApprox(_cameraZoom, zoom) && _cameraCenter.IsEqualApprox(centre), $"{what}: stepping moved the table (zoom {zoom}->{_cameraZoom}, centre {centre}->{_cameraCenter})");
        GD.Print($"UNDER_STEPS: {what} stepped both ways by wheel and arrows");
    }

    private async Task ShowFoundriesSpell(string stronghold, string spell)
    {
        if (_selected?.Id != stronghold) await ClickStronghold(stronghold);
        for (var i = 0; i < 4 && TileOf(stronghold).ShownFace?.Id != spell; i++) await ClickStronghold(stronghold);
        SupportRequire(TileOf(stronghold).ShownFace?.Id == spell, "Foundries browse: clicking the Stronghold never showed " + spell);
    }

    private void RequireSpent(CardInstance spell, string what) =>
        SupportRequire(_multiFixture.State.Cards[spell.Id].Zone == Zone.FateDiscard, what + ": the Spell was not discarded from under the Stronghold (zone " + _multiFixture.State.Cards[spell.Id].Zone + ") notice=" + _notice.Text);

    private async Task CaptureFoundriesUnder()
    {
        // 1. Browsing and the stand-in: the sidebar lists the three Spells; inside the straightening, a click on the Stronghold chooses the Air Spell.
        var (stronghold, air, earth, voidSpell, shugenja, enemy) = await LoadFoundriesFixture();
        await ClickStronghold(stronghold);
        SupportRequire(_selected?.Id == stronghold && StabilizationButtons(_inspector).Count(b => b.HasMeta("under_card")) == 3, "Foundries: selecting the Stronghold did not list its three Spells: " + string.Join(" | ", StabilizationButtons(_inspector).Select(b => b.Text)));
        await ClickStronghold(stronghold);
        SupportRequire(TileOf(stronghold).ShownFace is { } first && new[] { air.Id, earth.Id, voidSpell.Id }.Contains(first.Id), "Foundries: the second click did not show a Spell's face");
        await SupportCapture("-foundries-browse");
        await RequireUnderSteps(stronghold, UnderCards(stronghold).Select(c => c.Id).ToArray(), "Foundries steps"); // issue #1581: over the visible strip of the Stronghold
        DeselectCard(); await EventFrames(5);
        SupportRequire(TileOf(stronghold).ShownFace is null, "Foundries: deselecting did not return the Stronghold's own face");
        var straighten = Actions.FirstOrDefault(a => a.Enabled && a.CardId == stronghold && a.Command?.AbilityId == EmperorP5ZoneAbilities.FoundriesStraighten);
        SupportRequire(straighten is not null, "Foundries: the straightening is not offered");
        Choose(straighten!); await EventFrames(20);
        SupportRequire(MultiTargetActive && TileOf(stronghold).LegalTarget, "Foundries: the straightening did not mark the Stronghold for the Spell under it");
        GD.Print("FOUNDRIES_PRECHOSEN: " + string.Join(",", MultiSelectedIds));
        if (MultiSelectedIds.Contains(air.Id)) // the only Air or Water Spell may already be chosen: a click on the Stronghold takes it back, the next chooses it again
        {
            await ClickStronghold(stronghold);
            SupportRequire(!MultiSelectedIds.Contains(air.Id), "Foundries: clicking the Stronghold did not take back the Air Spell: " + _notice.Text);
        }
        await ClickStronghold(stronghold);
        SupportRequire(MultiSelectedIds.Contains(air.Id), "Foundries: clicking the Stronghold did not choose the Air Spell: " + string.Join(",", MultiSelectedIds) + " notice=" + _notice.Text);
        await ClickMultiBoard(shugenja.Id);
        SupportRequire(MultiSelectedIds.Contains(shugenja.Id) && _paymentConfirm is { Disabled: false, Visible: true }, "Foundries (in the action): the Shugenja is not chosen or Confirm is off: " + _notice.Text);
        await ConfirmMulti();
        RequireSpent(air, "Foundries (in the action)");
        SupportRequire(!_multiFixture.State.Cards[shugenja.Id].Bowed, "Foundries (in the action): the Shugenja was not straightened");

        // 2. Air shown, a Shugenja clicked: the straightening opens with both chosen.
        (stronghold, air, earth, voidSpell, shugenja, enemy) = await LoadFoundriesFixture();
        await ShowFoundriesSpell(stronghold, air.Id);
        SupportRequire(TileOf(shugenja.Id).LegalTarget && !TileOf(enemy.Id).LegalTarget, "Foundries (Air shown): the Shugenja is not marked, or the enemy is");
        await ClickMultiBoard(shugenja.Id);
        SupportRequire(MultiTargetActive && MultiSelectedIds.Contains(air.Id) && MultiSelectedIds.Contains(shugenja.Id), "Foundries (Air shown): clicking the Shugenja did not open the straightening with both chosen: " + _notice.Text);
        await ConfirmMulti();
        RequireSpent(air, "Foundries (Air shown)");
        SupportRequire(!_multiFixture.State.Cards[shugenja.Id].Bowed, "Foundries (Air shown): the Shugenja was not straightened");

        // 3. Earth shown, the enemy clicked: the Ranged 4 Attack opens with the Earth Spell paying and the enemy its target.
        (stronghold, air, earth, voidSpell, shugenja, enemy) = await LoadFoundriesFixture();
        await ShowFoundriesSpell(stronghold, earth.Id);
        SupportRequire(TileOf(enemy.Id).LegalTarget && !TileOf(shugenja.Id).LegalTarget, "Foundries (Earth shown): the enemy is not marked, or the Shugenja is");
        await ClickMultiBoard(enemy.Id);
        SupportRequire(_chosen?.Command is { AbilityId: EmperorP5ZoneAbilities.FoundriesAttack, CardIds: [var paid], TargetId: var target } && paid == earth.Id && target == enemy.Id,
            "Foundries (Earth shown): clicking the enemy did not open the Attack with the Earth Spell and that target: " + _chosen?.Command?.AbilityId + " " + _chosen?.Command?.TargetId + " notice=" + _notice.Text);
        await SupportCapture("-foundries-attack");
        await ConfirmMulti();
        RequireSpent(earth, "Foundries (Earth shown)");

        // 4. The sidebar: the Void Spell's button draws a card; the Air Spell's opens the straightening with it chosen.
        (stronghold, air, earth, voidSpell, shugenja, enemy) = await LoadFoundriesFixture();
        await ClickStronghold(stronghold);
        Button? Row(CardInstance spell) => StabilizationButtons(_inspector).FirstOrDefault(b => b.HasMeta("under_attach") && b.GetMeta("under_attach").AsString() == spell.Id);
        var draw = Row(voidSpell);
        SupportRequire(draw is not null && draw.Text.Contains("Draw a card", StringComparison.Ordinal), "Foundries sidebar: no draw button for the Void Spell: " + string.Join(" | ", StabilizationButtons(_inspector).Select(b => b.Text)));
        var hand = _multiFixture.State.Players[0].Hand.Count;
        await SupportClick(draw!);
        SupportRequire(_chosen?.Command is { AbilityId: EmperorP5ZoneAbilities.FoundriesDraw, CardIds: [var drawPaid] } && drawPaid == voidSpell.Id, "Foundries sidebar: the draw button did not start the draw paid with the Void Spell");
        SupportRequire(_paymentConfirm is { Disabled: false }, "Foundries sidebar: the draw has no enabled Confirm: " + string.Join(" | ", StabilizationButtons(_inspector).Concat(StabilizationButtons(_decisionActions)).Select(b => b.Text + (b.Disabled ? "(off)" : ""))) + " notice=" + _notice.Text);
        await ConfirmMulti();
        RequireSpent(voidSpell, "Foundries sidebar (draw)");
        SupportRequire(_multiFixture.State.Players[0].Hand.Count == hand + 1, "Foundries sidebar: no card was drawn");
        (stronghold, air, earth, voidSpell, shugenja, enemy) = await LoadFoundriesFixture(); // the draw gave the opponent the next battle action
        await ClickStronghold(stronghold);
        var airButton = Row(air);
        SupportRequire(airButton is not null, "Foundries sidebar: no button for the Air Spell after the draw: " + string.Join(" | ", StabilizationButtons(_inspector).Select(b => b.Text)));
        await SupportClick(airButton!);
        SupportRequire(MultiTargetActive && MultiSelectedIds.Contains(air.Id), "Foundries sidebar: the Air Spell's button did not open the straightening with it chosen");
        await ClickMultiBoard(shugenja.Id);
        await ConfirmMulti();
        RequireSpent(air, "Foundries sidebar (straighten)");
        GD.Print("FOUNDRIES_UNDER: browsed, chosen by clicking the Stronghold, spent by a Shugenja click (Air), an enemy click (Earth) and from the sidebar (Void, Air)");
    }

    private async Task CaptureMulti()
    {
        try
        {
            _preferences.ReducedMotion = _captureMode.Contains("reduced"); ApplyPreferences(false);
            if (_captureMode.Contains("payclicks")) { await CapturePaymentClicks(); GD.Print("MULTI_TARGETS_PASS"); GetTree().Quit(); return; } // issue #1505 (Main.PaymentClicksCapture.cs)
            if (_captureMode.Contains("finalconfrontation")) { await CaptureFinalConfrontation(); GD.Print("MULTI_TARGETS_PASS"); GetTree().Quit(); return; } // issue #1600
            if (_captureMode.Contains("kyuden")) { await CaptureKyudenHidaScouts(); GD.Print("MULTI_TARGETS_PASS"); GetTree().Quit(); return; }
            if (_captureMode.Contains("tachikaze")) { await CaptureTachikazeUnder(); GD.Print("MULTI_TARGETS_PASS"); GetTree().Quit(); return; } // issue #1572
            if (_captureMode.Contains("hiddenweapons")) { await CaptureHiddenWeaponsUnder(); GD.Print("MULTI_TARGETS_PASS"); GetTree().Quit(); return; } // issue #1578
            if (_captureMode.Contains("foundries")) { await CaptureFoundriesUnder(); GD.Print("MULTI_TARGETS_PASS"); GetTree().Quit(); return; } // issue #1578
            if (_captureMode.Contains("brothers"))
            {
                await PrepareMultiReview("brothers"); var brothers = MultiUpFront.Single(); var samurai = brothers.CardIds.Take(2).ToArray();
                foreach (var id in samurai) await SupportClick(MultiFace(brothers.Slot, id));
                SupportRequire(MultiReady && _paymentConfirm is { Disabled: false }, "Brothers in Battle: Confirm disabled with two Samurai chosen: " + _paymentConfirm?.Text);
                await ConfirmMulti(); SupportRequire(_multiFixture.State.Cards[samurai[0]].Zone == Zone.Battlefield && _multiFixture.State.P2.BrothersGroups.Count == 1, "Brothers in Battle did not resolve: groups=" + _multiFixture.State.P2.BrothersGroups.Count + " pending=" + View.PendingChoice?.Type + " notice=" + _notice.Text + " events=" + string.Join("|", _multiFixture.State.Events.TakeLast(4).Select(e => e.Type)));
                GD.Print("MULTI_TARGETS_PASS"); GetTree().Quit(); return;
            }
            await PrepareMultiReview();
            if (_captureMode.EndsWith("-review", StringComparison.Ordinal)) { GD.Print("MULTI_TARGETS_REVIEW_READY: published actions and clearly marked training fixtures."); return; }
            var slot = MultiUpFront.Single(); var ids = slot.CardIds; var version = View.Version;
            SupportRequire(ids.Length == 4 && _paymentConfirm!.Disabled && !MultiSelectedIds.Any(), "Required targets defaulted or fixture candidates wrong");
            await ClickMultiBoard(ids[2]); SupportRequire(MultiSelectedIds.SequenceEqual(new[] { ids[2] }), "Board attachment selection failed");
            await SupportClick(MultiFace(slot.Slot, ids[0])); await SupportClick(MultiFace(slot.Slot, ids[1]));
            SupportRequire(MultiFace(slot.Slot, ids[3]).Disabled && View.Version == version && IntentArrows().Count(a => a.Label is not null) == 3, "Max bound or arrow count wrong");
            SupportRequire(!StabilizationButtons(_inspector).Any(b => b.HasMeta("move") || b.Text is "‹" or "›"), "Redundant target arrows remain");
            MultiFace(slot.Slot, ids[2]).GrabFocus(); await LookKey(Key.Enter);
            await SupportClick(MultiFace(slot.Slot, ids[2]));
            SupportRequire(MultiSelectedIds.SequenceEqual(new[] { ids[0], ids[1], ids[2] }), "Deselect/reselect did not preserve chosen order");
            SupportRequire(GetViewport().GetVisibleRect().Encloses(_paymentConfirm!.GetGlobalRect()), "Target confirmation is offscreen");
            await SupportCapture("-selected");
            await SupportClick(StabilizationButtons(_inspector).Single(b => b.HasMeta("inspect_card") && b.GetMeta("inspect_card").AsString() == ids[2]));
            SupportRequire(_multiInspection?.Visible == true, "Inspection did not open");
            _session.SwitchPracticeSeat(); await EventFrames(15); SupportRequire(!MultiTargetActive && _multiInspection is null && _multiCards.Count == 0, "Private draft survived seat change");
            await SupportCapture("-waiting");
            await PrepareMultiReview(); slot = MultiUpFront.Single(); ids = slot.CardIds;
            foreach (var id in ids.Take(3)) await SupportClick(MultiFace(slot.Slot, id));
            await ConfirmMulti(); SupportRequire(ids.Take(3).All(id => _multiFixture.State.Cards[id].Zone != Zone.Attached) && _multiFixture.State.Cards[ids[3]].Zone == Zone.Attached, "Engine destroyed the wrong set");
            foreach (var mode in new[] { "yoshitada", "honorable", "fear" })
            {
                await PrepareMultiReview(mode); slot = MultiUpFront.Single();
                SupportRequire(!StabilizationButtons(_inspector).Any(b => b.HasMeta("player")), "Conditional player choice appeared up front");
                await SupportClick(MultiFace(slot.Slot, _multiEnemy)); await SupportCapture("-" + mode);
                await ConfirmMulti();
                if (mode == "honorable") { SupportRequire(View.PendingChoice is null, "Honorable target prompted a follow-up"); continue; }
                SupportRequire(View.PendingChoice?.Type == "effectChoice" && GenericDecisionActive && DecisionButton("Confirm choice").Disabled, "Real follow-up not presented explicitly");
                SupportRequire(mode == "fear" ? _multiFixture.State.Cards[_multiEnemy].Zone == Zone.Home : _multiFixture.State.Cards[_multiEnemy].Bowed, "First effect did not resolve before follow-up");
                var honor = _multiFixture.State.Players[0].Honor;
                var choice = Actions.Single(a => a.Command?.Choice == "self-gain");
                await SupportClick(StabilizationButtons(_inspector).Single(b => b.Text.Contains(choice.Label)));
                await SupportClick(DecisionButton("Confirm choice")); await WaitDecisionPresentation(); await EventFrames(20);
                SupportRequire(_multiFixture.State.Players[0].Honor == honor + 2 && View.PendingChoice is null, "Honor follow-up result wrong");
            }
            await PrepareMultiReview("mixed"); var selections = MultiUpFront.ToArray();
            // Issue #969: a card that only another open group accepts switches to that group when it is clicked on the table, and a second click removes it again.
            var cardSlots = selections.Where(s => s.Kind == TargetSlotKinds.Card).ToArray();
            var firstGroup = cardSlots[0]; var secondGroup = cardSlots[1];
            var onlySecond = secondGroup.CardIds.Except(firstGroup.CardIds).First();
            SupportRequire(_multiActiveSlot == firstGroup.Slot && _tiles.Where(t => t.Card.Id == onlySecond).All(t => t.LegalTarget), "Every open group's candidates should be highlighted on the table");
            SelectCard(FindCard(onlySecond)!); await EventFrames(4);
            SupportRequire(_multiCards[secondGroup.Slot].Contains(onlySecond), "Clicking a card for another group did not select it there"); // issue #1004: a full group then hands over to the next one, so the open group is not asserted
            SelectCard(FindCard(onlySecond)!); await EventFrames(4);
            SupportRequire(!_multiCards[secondGroup.Slot].Contains(onlySecond), "Clicking the chosen card again did not remove it");
            foreach (var s in selections.Where(s => s.Kind == TargetSlotKinds.Card)) { await OpenMultiGroup(s.Slot); await SupportClick(MultiFace(s.Slot, s.CardIds.Last())); }
            SupportRequire(_paymentConfirm!.Disabled, "Required player defaulted"); await OpenMultiGroup("player");
            await SupportClick(StabilizationButtons(_inspector).Single(b => b.HasMeta("player") && b.GetMeta("player").AsInt32() == 1));
            SupportRequire(MultiReady && MultiCommand().Selections!.Length == 3, "Independent groups missing"); await SupportCapture("-groups");
            // Issue #1004: with every group answered the summary lists each answer, and Back reopens the last one with its answer cleared.
            SupportRequire(StabilizationText(_inspector).Contains("SUMMARY") && StabilizationButtons(_decisionActions).Any(b => b.Text.Contains("Back")), "The answered groups should show a summary and a Back button");
            var answered = MultiUpFront.Count(s => MultiCount(s) > 0); MultiBack(); await EventFrames(4);
            SupportRequire(MultiUpFront.Count(s => MultiCount(s) > 0) == answered - 1 && _multiExpanded.Count == 1 && !MultiReady && !StabilizationText(_inspector).Contains("SUMMARY"), "Back should clear the last answer and reopen that group");
            await OpenMultiGroup("player");
            await SupportClick(StabilizationButtons(_inspector).Single(b => b.HasMeta("player") && b.GetMeta("player").AsInt32() == 1));
            SupportRequire(MultiReady, "The group answered again after Back");
            var targets = MultiSelectedIds.ToArray(); var opponentHonor = _multiFixture.State.Players[1].Honor; await ConfirmMulti();
            SupportRequire(targets.All(id => _multiFixture.State.Cards[id].Bowed) && _multiFixture.State.Players[1].Honor == opponentHonor + 1, "Mixed group engine result wrong");
            await PrepareMultiReview("optional"); SupportRequire(!_paymentConfirm!.Disabled && !MultiSelectedIds.Any(), "Optional zero refused"); await ConfirmMulti();
            SupportRequire(_multiFixture.State.Cards.Values.Count(c => c.Zone == Zone.Attached) == 5, "Optional zero destroyed cards");
            await PrepareMultiReview("hand"); slot = MultiUpFront.Single(); SupportRequire(slot.CardIds.All(id => _multiFixture.State.Players[0].Hand.Contains(id)), "Private candidates expose opponent hand");
            var hand = slot.CardIds[0]; MultiFace(slot.Slot, hand).GrabFocus(); await LookKey(Key.Enter); await SupportCapture("-hand");
            typeof(MatchSession).GetProperty(nameof(MatchSession.Busy))!.SetValue(_session, true); Render(); await EventFrames(10);
            SupportRequire(_paymentConfirm!.Disabled && !MultiSelectedIds.Any(), "Busy connection retained/submitted draft");
            typeof(MatchSession).GetProperty(nameof(MatchSession.Busy))!.SetValue(_session, false); Render(); await EventFrames(10);
            await SupportClick(MultiFace(slot.Slot, hand)); await ConfirmMulti(); SupportRequire(_multiFixture.State.Cards[hand].Zone == Zone.FateDiscard, "Private selection did not discard");
            await PrepareMultiReview("reactions"); var guard = MultiUpFront.First().CardIds.Single(id => _multiFixture.State.Cards[id].DefinitionId == "training-merchant-free-guard");
            await SupportClick(MultiFace("first", guard)); await OpenMultiGroup("second"); await SupportClick(MultiFace("second", _multiEnemy)); await ConfirmMulti();
            var seen = new List<string>();
            for (var n = 0; n < 8 && View.PendingChoice?.Type == "beforeActionReaction"; n++)
            {
                var current = View.PendingChoice.CardId!; seen.Add(current);
                SupportRequire(_tiles.Single(t => t.Card.Id == current).LegalTarget, "Current reaction target not highlighted");
                if (View.ViewerId != View.PriorityPlayerId) { _session.SwitchPracticeSeat(); await EventFrames(10); }
                SupportRequire(_tableViewport.GetGlobalRect().HasPoint(ScreenCenter(_tiles.Single(t => t.Card.Id == current))), "Reaction target is outside the visible table");
                if (n == 0) await SupportCapture("-reaction");
                await _session.Submit(Actions.Single(a => a.Enabled && a.Type == "declineReaction").Command!); await WaitDecisionPresentation(); await EventFrames(15);
            }
            SupportRequire(seen.Distinct().SequenceEqual(new[] { guard, _multiEnemy }) && View.PendingChoice is null, "Reaction windows did not preserve target order");
            await CaptureMultiPerformer();
            if (_captureMode.Contains("review")) { await SupportClick(_multiReviewButtons.Single(b => b.Text == "Bonds of Coin")); await EventFrames(90); SupportRequire(MultiTargetActive && _chosen?.Command?.AbilityId == "bonds-of-coin-destroy", "Prepared navigation failed"); }
            GD.Print("MULTI_TARGETS_PASS: native board/keyboard selection, count bounds, ordered arrows, exact engine effects, conditional follow-ups, independent slots, optional zero, hand privacy, seat/busy reset and per-target reactions"); GetTree().Quit();
        }
        catch (Exception e) { await SupportCapture("-failure"); GD.PushError(e.ToString()); GetTree().Quit(1); }
    }
}
