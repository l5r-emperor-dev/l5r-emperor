using Godot;
using L5R.Core;

namespace L5R.Client;

public partial class Main
{
    // Native check for issue #1424: the Ring entry dialogs. False Ring of Fire (own text: "If your maximum hand size is 10 or more, put this Ring into play") is asked about when it becomes
    // playable, No leaves it playable and selecting it asks again, Yes plays it. Starting on the Path (another card's text) is shown first with Proceed / Cancel, and Cancel backs out; a Ring
    // put into play by another card's text without that question is shown afterwards with Proceed alone.
    private bool _ringEntryStarted;

    private void ProcessRingEntryCapture(double delta)
    {
        _captureClock += delta; if (_ringEntryStarted || _captureClock < 1.5) return;
        _ringEntryStarted = true; _ = CheckRingEntry();
    }

    private async Task<AcceptDialog> WaitRingDialog(string what)
    {
        for (var i = 0; i < 120 && !RingDialogOpen; i++) await EventFrames(1);
        SupportRequire(RingDialogOpen, what + ": no Ring dialog was shown");
        await EventFrames(4);
        return _ringDialog!;
    }

    private static string RingQuestion(AcceptDialog dialog) => dialog.FindChildren("*", "", true, false).OfType<Label>().FirstOrDefault(l => l.HasMeta("ring_question"))?.Text ?? "";
    private Button? RingCancel(AcceptDialog dialog) => ReferenceEquals(dialog, _ringDialog) && _ringCancel is not null && IsInstanceValid(_ringCancel) ? _ringCancel : null;

    private async Task CheckRingEntry()
    {
        try
        {
            // 1. Own text: the question appears by itself once the Ring can enter play.
            CardInstance fire = null!;
            await LoadDirectPlay(s => { s.Phase = Phase.Action; s.Players[0].MaxHandBonus = 2; fire = SupportFixtureCard(s, "oracle-l5r-10533", 0, Zone.Hand); });
            var asked = await WaitRingDialog("False Ring of Fire playable by its own text");
            SupportRequire(RingQuestion(asked) == "Place 'False Ring of Fire' into play using its own text?" && asked.GetOkButton().Text == "Yes" && RingCancel(asked)?.Text == "No",
                $"The question and Yes / No: '{RingQuestion(asked)}' {asked.GetOkButton().Text} / {RingCancel(asked)?.Text}");
            await SupportCapture("-1-own-text");
            RingCancel(asked)!.EmitSignal(BaseButton.SignalName.Pressed); await EventFrames(6);
            Render(); await EventFrames(8);
            SupportRequire(!RingDialogOpen && FindCard(fire.Id)?.Zone == Zone.Hand, "No closes the question, leaves the Ring in the hand and does not ask again by itself");
            SupportRequire(Actions.Any(a => a.Enabled && a.CardId == fire.Id), "The Ring is still playable by its own text");
            SelectCard(FindCard(fire.Id)!); await EventFrames(4);
            asked = await WaitRingDialog("Selecting the Ring");
            asked.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed); await WaitDecisionPresentation(); await EventFrames(8);
            SupportRequire(FindCard(fire.Id) is { Zone: Zone.Home, RingByOwnText: true } && !RingDialogOpen, "Yes put the Ring into play by its own text, with nothing more to say");

            // 2. Another card's text, backed out of: Starting on the Path's Ring.
            CardInstance air = null!;
            void PathTable(MatchState s)
            {
                s.Phase = Phase.Action;
                var path = SupportFixtureCard(s, "oracle-l5r-10032", 0, Zone.EventInPlay); path.ExpiresAtTurnsTaken = s.Players[0].TurnsTaken + 2; // Starting on the Path
                air = SupportFixtureCard(s, "oracle-l5r-6333", 0, Zone.Hand);                                                                  // Ring of Air
            }
            async Task DraftPath()
            {
                var option = Actions.First(a => a.Enabled && a.Command?.AbilityId == EmperorP5Abilities.StartingPathRing);
                Choose(option); await EventFrames(3);
                if (_chosen?.Command?.TargetId is null) ChooseTarget(air.Id); await EventFrames(3);
                await SupportClick(StabilizationButtons(_decisionActions).Single(b => b.Name == "CommitAction")); await EventFrames(4);
            }
            await LoadDirectPlay(PathTable);
            await DraftPath();
            var warned = await WaitRingDialog("Starting on the Path");
            SupportRequire(RingQuestion(warned) == "This ring is entering play other than through its own text and will not contribute to an Enlightenment victory" && warned.GetOkButton().Text == "Proceed" && RingCancel(warned)?.Text == "Cancel",
                $"The warning with Proceed / Cancel: '{RingQuestion(warned)}'");
            SupportRequire(FindCard(air.Id)?.Zone == Zone.Hand, "Nothing happens before Proceed");
            await SupportCapture("-2-other-text");
            RingCancel(warned)!.EmitSignal(BaseButton.SignalName.Pressed); await EventFrames(6);
            SupportRequire(!RingDialogOpen && _chosen is null && FindCard(air.Id)?.Zone == Zone.Hand, "Cancel backs out: the action is cancelled and the Ring stays in the hand");
            await DraftPath();
            warned = await WaitRingDialog("Starting on the Path again");
            warned.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed); await WaitDecisionPresentation(); await EventFrames(10);
            SupportRequire(FindCard(air.Id) is { Zone: Zone.Home, RingByOwnText: false } && !RingDialogOpen, "Proceed puts the Ring into play, not counting for Enlightenment, and does not tell again");

            // 3. Another card's text with no question first (nothing to back out of): shown afterwards, Proceed alone.
            await LoadDirectPlay(PathTable);
            var entry = Actions.First(a => a.Enabled && a.Command?.AbilityId == EmperorP5Abilities.StartingPathRing && a.TargetIds?.Contains(air.Id) == true);
            await _session.Submit(entry.Command! with { TargetId = air.Id }); await EventFrames(6);
            var told = await WaitRingDialog("A Ring put into play by another card's text, unasked");
            SupportRequire(RingQuestion(told) == "This ring is entering play other than through its own text and will not contribute to an Enlightenment victory" && told.GetOkButton().Text == "Proceed" && RingCancel(told) is null,
                $"Shown afterwards with Proceed alone: '{RingQuestion(told)}' cancel={RingCancel(told)?.Text}");
            await SupportCapture("-3-told");
            told.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed); await EventFrames(6);
            SupportRequire(!RingDialogOpen, "Proceed closes it");

            // 4. Issue #1434 (Mendon's game hung here): Celestial Sword of the Dragon's search finds Ring of Water; its destination is a choice on screen. Into play warns first (Cancel keeps the
            //    choice open), then into the hand finishes the search.
            CardInstance sword = null!, kasuru = null!, water = null!;
            await LoadDirectPlay(s =>
            {
                s.Phase = Phase.Action;
                sword = SupportFixtureCard(s, 10112, 0, Zone.Hand);                // Celestial Sword of the Dragon
                kasuru = SupportFixtureCard(s, 9821, 0, Zone.Home);                // Togashi Kasuru: "Dragon Clan" printed, held as his Clan
                water = SupportFixtureCard(s, 6339, 0, Zone.FateDiscard);          // Ring of Water
                for (var i = 0; i < 3; i++) SupportFixtureCard(s, 2867, 0, Zone.Home); // Gold Mines to pay for the Sword
            });
            var equip = Actions.FirstOrDefault(a => a.Enabled && a.Type == "equip" && a.CardId == sword.Id && a.TargetIds?.Contains(kasuru.Id) == true);
            SupportRequire(equip is not null, "The Sword should be equippable on Kasuru: " + string.Join(" | ", Actions.Where(a => a.CardId == sword.Id).Select(a => $"{a.Type}/{a.Enabled}/{a.Reason}/[{string.Join(",", a.TargetIds ?? [])}]")));
            await _session.Submit(equip!.Command! with { TargetId = kasuru.Id }); await WaitDecisionPresentation(); await EventFrames(6);
            for (var i = 0; i < 6 && View.PendingChoice?.Type != "searchDestination"; i++)
            {
                var step = Actions.FirstOrDefault(a => a.Enabled && a.Type == "selectSearchCard" && a.Command?.Choice == "oracle-l5r-6339") ?? Actions.FirstOrDefault(a => a.Enabled && a.Type is "declineReaction" or "passSearch");
                if (step is null) break;
                await _session.Submit(step.Command!); await WaitDecisionPresentation(); await EventFrames(6);
            }
            Render(); await EventFrames(6);
            SupportRequire(View.PendingChoice?.Type == "searchDestination" && GenericDecisionActive, "The Sword's search should wait for the Ring's destination: " + View.PendingChoice?.Type);
            var destinations = StabilizationButtons(_candidateTray!).Where(b => b.HasMeta("candidate_key")).ToArray();
            SupportRequire(destinations.Length == 2 && StabilizationButtons(_decisionActions).Any(b => b.Text == "Confirm choice"), "Into play and into the hand should be on screen with Confirm choice: " + string.Join(" | ", destinations.Select(b => b.Text)));
            await SupportCapture("-4-destination");
            await SupportClick(destinations.Single(b => b.GetMeta("candidate_key").AsString() == "play")); await EventFrames(3);
            await SupportClick(StabilizationButtons(_decisionActions).Single(b => b.Text == "Confirm choice")); await EventFrames(4);
            var playWarned = await WaitRingDialog("Ring of Water into play from the Sword's search");
            SupportRequire(RingQuestion(playWarned) == OtherTextNotice && RingCancel(playWarned)?.Text == "Cancel", "Into play warns with Proceed / Cancel");
            RingCancel(playWarned)!.EmitSignal(BaseButton.SignalName.Pressed); await EventFrames(6); Render(); await EventFrames(6);
            SupportRequire(View.PendingChoice?.Type == "searchDestination" && FindCard(water.Id)?.Zone != Zone.Home, "Cancel keeps the destination open");
            destinations = StabilizationButtons(_candidateTray!).Where(b => b.HasMeta("candidate_key")).ToArray();
            await SupportClick(destinations.Single(b => b.GetMeta("candidate_key").AsString() == "hand")); await EventFrames(3);
            await SupportClick(StabilizationButtons(_decisionActions).Single(b => b.Text == "Confirm choice")); await WaitDecisionPresentation(); await EventFrames(8);
            SupportRequire(FindCard(water.Id)?.Zone == Zone.Hand && View.PendingChoice is null && !RingDialogOpen, "Into the hand finishes the search: " + FindCard(water.Id)?.Zone + " / " + View.PendingChoice?.Type);

            GD.Print("RING_ENTRY_PASS: a Ring found by a search is put into play or the hand from its own screen (Mendon's hang, #1434); own text asked when playable (Yes / No; No keeps it playable and selecting asks again; Yes plays it); another card's text warned first (Proceed / Cancel; Cancel backs out) or shown afterwards with Proceed alone.");
            GetTree().Quit(0);
        }
        catch (Exception e) { GD.PushError(e.ToString()); GetTree().Quit(1); }
    }
}
