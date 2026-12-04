using Godot;
using L5R.Core;

namespace L5R.Client;

public partial class Main
{
    // Native check for the variant steps (issue #1202): Governor's Court asks "which Courtier", then "bow him or the Court", then confirms; Stolen Merchandise asks "which Holding", then "which of its
    // abilities", then confirms. Each question is one thing, Back undoes the latest answer, and the card's list shows one entry per play, not one per combination Core lists.
    private bool _variantStepsStarted;

    private void ProcessVariantStepsCapture(double delta)
    {
        _captureClock += delta; if (_variantStepsStarted || _captureClock < 1.5) return;
        _variantStepsStarted = true; _ = CheckVariantSteps();
    }

    private Button[] RowsWith(string meta) => StabilizationButtons(_inspector).Where(b => b.HasMeta(meta)).ToArray();

    private async Task CheckVariantSteps()
    {
        try
        {
            // 1. Governor's Court with two Courtiers: selecting the card begins its one play; the performer, then how to pay, then confirm -- each on its own, nothing pre-selected.
            await LoadDirectPlay(s =>
            {
                s.Phase = Phase.Action;
                SupportFixtureCard(s, 2878, 0, Zone.Home);                  // Governor's Court
                SupportFixtureCard(s, 142, 0, Zone.Home);                   // Agasha Kodo, a Courtier
                SupportFixtureCard(s, 790, 0, Zone.Home);                   // Bayushi Hurunayi, a Courtier
                SupportFixtureCard(s, 3636, 1, Zone.Home);                  // an enemy Personality, unbowed, so the other player can answer
            });
            var court = FindCardByName("Governor's Court");
            SupportRequire(court is not null, "Governor's Court was not on the table");
            SelectCard(court!); await EventFrames(4);
            SupportRequire(_chosen?.Command?.AbilityId == "governors-court-open" && PerformerStepActive, "Selecting the Court begins its one play at the performer question");
            SupportRequire(StabilizationText(_inspector).Contains("CHOOSE A PERFORMER") && !StabilizationText(_inspector).Contains("Review the performer and target"), "The first question is the performer: " + StabilizationText(_inspector));
            var performerRows = RowsWith("performer_row");
            SupportRequire(performerRows.Length == 2 && performerRows.All(b => !b.Text.StartsWith("✓", StringComparison.Ordinal)), $"Both Courtiers are offered and none is pre-selected, found {performerRows.Length}");
            SupportRequire(StabilizationButtons(_decisionActions).All(b => b.Text != "Review cost choices"), "No separate review button");
            await SupportCapture("-1-performer");
            var firstPerformer = performerRows[0].GetMeta("performer_row").AsString();
            await SupportClick(performerRows[0]); await EventFrames(4);
            SupportRequire(!PerformerStepActive && StabilizationText(_sidebarHeader).Contains("HOW DO YOU PAY?") && _chosen?.AlternativeCost is not null, "Then how to pay: " + StabilizationText(_inspector));
            var costs = StabilizationButtons(_inspector).Where(b => b.Text is "Bow the Courtier" or "Bow this card").ToArray();
            SupportRequire(costs.Length == 2, "Each way to pay is listed once: " + string.Join(" | ", StabilizationButtons(_inspector).Select(b => b.Text)));
            SupportRequire(DecisionButton("Confirm choice").Disabled, "Nothing is chosen for the player");
            SupportRequire(StabilizationButtons(_decisionActions).Any(b => b.IsVisibleInTree() && b.Text == "Cancel action"), "Issue #1422: the cost question offers Cancel action: " + string.Join(" | ", StabilizationButtons(_decisionActions).Select(b => b.Text)));
            await SupportCapture("-2-cost");
            // Back returns to the performer question; a different performer and the other way to pay.
            await SupportClick(DecisionButton("Back to performer")); await EventFrames(4);
            SupportRequire(PerformerStepActive, "Back returns to the performer question");
            await SupportClick(RowsWith("performer_row")[1]); await EventFrames(4);
            var performerCard = FindCard(_chosen!.Command!.PerformerId!)!;
            SupportRequire(performerCard.Id != firstPerformer, "The other Courtier is the performer");
            await SupportClick(StabilizationButtons(_inspector).Single(b => b.Text == "Bow this card")); await EventFrames(3);
            SupportRequire(!DecisionButton("Confirm choice").Disabled, "A chosen way to pay can be confirmed");
            await SupportCapture("-3-confirm");
            var courtCard = court!;
            await SupportClick(DecisionButton("Confirm choice")); await WaitDecisionPresentation(); await EventFrames(6);
            SupportRequire(_chosen is null && FindCard(courtCard.Id)!.Bowed && !FindCard(performerCard.Id)!.Bowed, "Confirming bowed the Court and not the Courtier");

            // 2. Stolen Merchandise: two plays (copy an ability / copy a Gold trait); Holding, then which ability, then confirm.
            await LoadDirectPlay(s =>
            {
                s.Phase = Phase.Action;
                s.Players[0].Clan = "Crane";
                SupportFixtureCard(s, 7494, 0, Zone.Home);                  // Stolen Merchandise
                SupportFixtureCard(s, 7898, 1, Zone.Home);                  // Temples of Gisei Toshi: three abilities
                SupportFixtureCard(s, 10760, 1, Zone.Home);                 // The Turquoise Court: two
                SupportFixtureCard(s, 10265, 1, Zone.Home);                 // Green Lake Dojo: two
                SupportFixtureCard(s, "training-farm", 1, Zone.Home);       // Gold-producing traits (issue #1356): the Farm makes 2,
                SupportFixtureCard(s, "training-marketplace", 1, Zone.Home); // the Marketplace 3 for a Crane copier (the other three make 2)
            });
            var stolen = FindCardByName("Stolen Merchandise");
            SupportRequire(stolen is not null, "Stolen Merchandise was not on the table");
            SelectCard(stolen!); await EventFrames(4);
            var plays = RowsWith("play_group");
            SupportRequire(plays.Length == 2, $"Stolen Merchandise should list two plays (an ability, a Gold trait), found {plays.Length}: " + string.Join(" | ", StabilizationButtons(_inspector).Select(b => b.Text)));
            var copyAbility = plays.Single(b => !b.Text.Contains("gold production", StringComparison.Ordinal));
            await SupportCapture("-4-stolen-list");
            // Issue #1356: the Gold play lists each Holding with the Gold the copy produces, highest first.
            await SupportClick(plays.Single(b => b.Text.Contains("gold production", StringComparison.Ordinal))); await EventFrames(3);
            var goldRows = RowsWith("choice_card").Select(b => b.Text[3..]).ToArray();
            SupportRequire(goldRows.Length == 5 && goldRows[0].EndsWith("produces 3 Gold", StringComparison.Ordinal) && goldRows.Skip(1).All(r => r.EndsWith("produces 2 Gold", StringComparison.Ordinal)),
                "The Gold rows name the production, highest first: " + string.Join(" | ", goldRows));
            await SupportCapture("-4b-stolen-gold");
            CancelChoice(); await EventFrames(3);
            SelectCard(FindCard(stolen!.Id)!); await EventFrames(4);
            copyAbility = RowsWith("play_group").Single(b => !b.Text.Contains("gold production", StringComparison.Ordinal));
            await SupportClick(copyAbility); await EventFrames(3);
            // Issue #1356: the ability play lists each Holding by the text of the abilities it may copy, without its name.
            var abilityRows = RowsWith("choice_card").Select(b => b.Text[3..]).ToArray();
            SupportRequire(abilityRows.Length == 3 && abilityRows.All(r => r.StartsWith("• ", StringComparison.Ordinal) && !r.Contains("Temples of Gisei Toshi", StringComparison.Ordinal) && !r.Contains("Turquoise Court", StringComparison.Ordinal))
                && abilityRows.Count(r => r.Split("\n• ").Length == 3) == 1, "The ability rows list each ability's text, not the Holding: " + string.Join(" | ", abilityRows));
            await SupportCapture("-4c-stolen-abilities");
            SupportRequire(StabilizationText(_inspector).Contains("CHOOSE A TARGET") && !StabilizationText(_inspector).Contains("CHOOSE ONE"), "The Holding is chosen first: " + StabilizationText(_inspector));
            var temples = FindCardByName("Temples of Gisei Toshi")!;
            SupportRequire(_chosen?.TargetIds is { Length: 3 } all && all.Contains(temples.Id), $"All three Holdings are legal targets of the one play, found {_chosen?.TargetIds?.Length}");
            ChooseTarget(temples.Id); await EventFrames(3);
            SupportRequire(StabilizationText(_inspector).Contains("CHOOSE ONE"), "Then which ability to copy: " + StabilizationText(_inspector));
            await SupportCapture("-5-stolen-choice");
            var choices = RowsWith("choice_row");
            SupportRequire(choices.Length == 3, $"Temples of Gisei Toshi has three abilities to copy, found {choices.Length}");
            SupportRequire(StabilizationButtons(_decisionActions).All(b => b.Name != "CommitAction" || b.Disabled), "Confirm waits for the choice");
            // Switching Holding offers that Holding's own abilities.
            ChooseTarget(FindCardByName("The Turquoise Court")!.Id); await EventFrames(3);
            SupportRequire(RowsWith("choice_row").Length == 2, "The Turquoise Court has two abilities to copy");
            await SupportClick(RowsWith("choice_row")[1]); await EventFrames(3);
            SupportRequire(_choicePicked && StabilizationText(_inspector).Contains("SUMMARY") && StabilizationText(_inspector).Contains("Use: "), "The choice is in the summary: " + StabilizationText(_inspector));
            SupportRequire(_chosen?.Command is { } carried && carried.TargetId == FindCardByName("The Turquoise Court")!.Id && carried.Choice is { } picked && picked.StartsWith("pe-turquoise-court", StringComparison.Ordinal), "The command carries the Holding and the ability picked");
            await SupportClick(StabilizationButtons(_decisionActions).Single(b => b.Name == "FlowBack")); await EventFrames(3);
            SupportRequire(StabilizationText(_inspector).Contains("CHOOSE ONE") && !_choicePicked, "Back returns to the ability question");
            await SupportClick(RowsWith("choice_row")[0]); await EventFrames(3);
            await SupportClick(StabilizationButtons(_decisionActions).Single(b => b.Name == "CommitAction")); await WaitDecisionPresentation(); await EventFrames(6);
            SupportRequire(_chosen is null && View.Events.TakeLast(6).Any(e => e.Message.Contains("Stolen Merchandise", StringComparison.Ordinal)), "Confirming used Stolen Merchandise: " + string.Join(" | ", View.Events.TakeLast(6).Select(e => e.Message)));

            // 3. Issue #1230: At Any Cost asks the dead Samurai, then how to pay -- full cost, Clan discount, Clan allegiance, or both -- each with its price; the discount recruits him for 2 less.
            CardInstance genshin = null!;
            await LoadDirectPlay(s =>
            {
                BattleSetup(s);
                s.Players[0].Clan = "Crane";
                for (var i = 0; i < 3; i++) SupportFixtureCard(s, "training-marketplace", 0, Zone.Home); // enough Gold for every way to pay (9 with allegiance)
                genshin = SupportFixtureCard(s, 2078, 0, Zone.Dead);         // Doji Genshin: Crane Samurai, 7 Gold, Honor Requirement 6
                SupportFixtureCard(s, 639, 0, Zone.Hand);                    // At Any Cost
            });
            var atAnyCost = View.Players[0].Hand.Single();
            SelectCard(atAnyCost); await EventFrames(4);
            SupportRequire(ActionTextBlocks().Count() == 0 && PlayChoices(atAnyCost).Length == 1, "At Any Cost's ways to pay are one play, not four actions: " + string.Join(" | ", Actions.Where(a => a.CardId == atAnyCost.Id).Select(a => a.Label)));
            SupportRequire(_chosen is not null && _chosen.TargetIds?.Contains(genshin.Id) == true && StabilizationText(_inspector).Contains("CHOOSE A TARGET"), "The dead Samurai is asked first: " + StabilizationText(_inspector));
            ChooseTarget(genshin.Id); await EventFrames(3);
            var ways = RowsWith("choice_row");
            SupportRequire(StabilizationText(_inspector).Contains("Choose how to pay") && ways.Length == 4, $"Then how to pay, four ways, found {ways.Length}: " + string.Join(" | ", ways.Select(b => b.Text)) + $" ;; choiceLabel={_chosen?.ChoiceLabel} target={_chosen?.Command?.TargetId} variants={ChoiceVariants(_chosen!).Length} picked={_choicePicked} offered=" + string.Join(" | ", Actions.Where(a => a.CardId == atAnyCost.Id).Select(a => $"{a.Enabled}/{a.ChoiceLabel}/{string.Join(",", a.TargetIds ?? [])}/{a.Reason}")) + " ;; " + StabilizationText(_inspector));
            SupportRequire(ways.Any(b => b.Text == "Full cost · 7 Gold") && ways.Any(b => b.Text == "Clan discount: 2 less Gold · 5 Gold") && ways.Any(b => b.Text.StartsWith("Clan allegiance", StringComparison.Ordinal) && b.Text.EndsWith("· 9 Gold", StringComparison.Ordinal)),
                "Each way shows its price: " + string.Join(" | ", ways.Select(b => b.Text)));
            SupportRequire(StabilizationButtons(_decisionActions).All(b => b.Name != "CommitAction" || b.Disabled), "Confirm waits for the way to pay");
            await SupportClick(ways.Single(b => b.Text.StartsWith("Clan discount: 2 less", StringComparison.Ordinal))); await EventFrames(3);
            SupportRequire(_chosen?.Command is { ClanDiscount: true, ClanAllegiance: false } discounted && discounted.TargetId == genshin.Id, "The discount is carried with the Samurai");
            foreach (var source in _chosen!.TargetGold![genshin.Id].Payments[0].SourceIds) await SupportClick(_tiles.Single(t => t.Card.Id == source)); // the player bows the suggested holdings on the table
            await EventFrames(3);
            await SupportClick(StabilizationButtons(_decisionActions).Single(b => b.Name == "CommitAction")); await WaitDecisionPresentation(); await EventFrames(6);
            SupportRequire(FindCard(genshin.Id)?.Zone == Zone.Battlefield && View.Events.TakeLast(8).Any(e => e.Message.Contains("paid 5 Gold", StringComparison.Ordinal)),
                "At Any Cost recruited Genshin for 5 Gold: " + string.Join(" | ", View.Events.TakeLast(8).Select(e => e.Message)));

            // 4. Issue #1420, #1448: in a battle, Tactical Advantage is one box per Tactician, "Tactical Advantage - <title>", with no generic entry beside them; hovering shows its text. A click starts it
            // with that Tactician as the performer (no performer question) and asks the card to discard; a Tactician who has taken his Tactical action this turn has no box, while the other still does.
            CardInstance first = null!, second = null!, focus = null!;
            void Tacticians(MatchState s)
            {
                BattleSetup(s);
                first = SupportFixtureCard(s, "training-tactician", 0, Zone.Battlefield, 0);
                second = SupportFixtureCard(s, "training-tactician", 0, Zone.Battlefield, 0);
                focus = SupportFixtureCard(s, "training-focus-strategy", 0, Zone.Hand);
                SupportFixtureCard(s, "training-focus-strategy", 0, Zone.Hand);
            }
            Button[] Advantage(string id) => RowsWith("tactical_advantage").Where(b => b.GetMeta("tactical_advantage").AsString() == id).ToArray();
            await LoadDirectPlay(Tacticians);
            var force = FindCard(first.Id)!.Force;
            SelectCard(FindCard(first.Id)!); await EventFrames(4);
            SupportRequire(Advantage(first.Id).Length == 1 && Advantage(second.Id).Length == 1 && RowsWith("tactical_advantage").All(b => b.Text == "Tactical Advantage - Training tactician"
                && b.TooltipText.Contains("Focus Value", StringComparison.Ordinal)) && StabilizationButtons(_inspector).All(b => b.Text != "Tactical Advantage"),
                "Each Tactician has one \"Tactical Advantage - <title>\" box, its text on hover, and there is no generic entry: " + string.Join(" | ", StabilizationButtons(_inspector).Select(b => b.Text + " [" + b.TooltipText + "]")));
            await SupportCapture("-6-tactician");
            await SupportClick(Advantage(first.Id)[0]); await EventFrames(4);
            SupportRequire(_chosen?.Command is { AbilityId: "tactical-advantage" } drafted && drafted.PerformerId == first.Id && !PerformerStepActive, $"The click starts Tactical Advantage with the selected Tactician performing, performer={_chosen?.Command?.PerformerId}");
            SupportRequire(StabilizationText(_inspector).Contains("CHOOSE A TARGET") && _chosen!.TargetIds?.Contains(focus.Id) == true, "Then the card to discard: " + StabilizationText(_inspector));
            await SupportCapture("-7-tactical-advantage");
            ChooseTarget(focus.Id); await EventFrames(3);
            await SupportClick(StabilizationButtons(_decisionActions).Single(b => b.Name == "CommitAction")); await WaitDecisionPresentation(); await EventFrames(6);
            SupportRequire(_chosen is null && FindCard(first.Id)!.Force == force + 3 && FindCard(focus.Id)?.Zone != Zone.Hand, $"Tactical Advantage gave the Tactician +3 Force (Focus 3): {force} -> {FindCard(first.Id)!.Force}");

            await LoadDirectPlay(Tacticians, play: engine =>
            {
                ReactionCaptureAccept(engine, new("useAbility", 0, engine.Version, TargetId: focus.Id, AbilityId: "tactical-advantage", PerformerId: first.Id));
                ReactionCaptureAccept(engine, new("pass", 1, engine.Version));
            });
            SupportRequire(View.PriorityPlayerId == 0, "The battle is back to the Tacticians' player");
            SelectCard(FindCard(first.Id)!); await EventFrames(4);
            SupportRequire(Advantage(first.Id).Length == 0, "A Tactician who has taken his Tactical action has no Tactical Advantage box: " + string.Join(" | ", StabilizationButtons(_inspector).Select(b => b.Text)));
            SupportRequire(Advantage(second.Id).Length == 1, "The other Tactician still has his");

            // 5. Issue #1448: Dislodge the Foe is three numbered steps. The Tacticians first (every own Tactician away from the current battlefield); then the Personality opposing them, only those
            // where the chosen Tacticians stand (and a Tactician elsewhere is no longer offered); then the province they move to, the current battlefield, before Confirm is enabled.
            CardInstance near = null!, nearToo = null!, far = null!, foe = null!, farFoe = null!, dislodge = null!;
            await LoadDirectPlay(s =>
            {
                BattleSetup(s); s.UnresolvedBattlefields = [0, 1, 2];
                near = SupportFixtureCard(s, "training-tactician", 0, Zone.Battlefield, 1); nearToo = SupportFixtureCard(s, "training-tactician", 0, Zone.Battlefield, 1);
                far = SupportFixtureCard(s, "training-tactician", 0, Zone.Battlefield, 2);
                foe = SupportFixtureCard(s, "training-lion-samurai", 1, Zone.Battlefield, 1); farFoe = SupportFixtureCard(s, "training-lion-samurai", 1, Zone.Battlefield, 2);
                dislodge = SupportFixtureCard(s, 2024, 0, Zone.Hand);
            });
            Button[] Faces() => RowsWith("card").Where(b => b is MultiTargetFace).ToArray();
            bool Offers(string id) => Faces().Any(b => b.GetMeta("card").AsString() == id);
            Button Header(string name) => StabilizationButtons(_inspector).Single(b => b.Name == name);
            Choose(Actions.Single(a => a.Enabled && a.CardId == dislodge.Id && a.Command?.AbilityId == "dislodge-the-foe")); await EventFrames(4);
            SupportRequire(MultiTargetActive && MultiStepped && Header("MultiGroup_tacticians").Text.Contains("Step 1 of 3", StringComparison.Ordinal) && Header("MultiGroup_opposing").Disabled
                && Header("MultiGroup_destination").Disabled && Offers(near.Id) && Offers(far.Id) && !Offers(foe.Id), "Step 1 asks the Tacticians, the later steps wait: " + StabilizationText(_inspector));
            await SupportCapture("-8-dislodge-tacticians");
            await SupportClick(Faces().Single(b => b.GetMeta("card").AsString() == near.Id)); await EventFrames(3);
            SupportRequire(Offers(nearToo.Id) && !Offers(far.Id), "Once a Tactician is chosen, only those at his battlefield are offered: " + string.Join(", ", Faces().Select(b => b.GetMeta("card").AsString())));
            await SupportClick(StabilizationButtons(_inspector).Single(b => b.Name == "MultiNextGroup")); await EventFrames(3);
            SupportRequire(_multiActiveSlot == "opposing" && Offers(foe.Id) && !Offers(farFoe.Id), "Step 2 offers only the Personality opposing them: " + string.Join(", ", Faces().Select(b => b.GetMeta("card").AsString())));
            await SupportCapture("-9-dislodge-opposing");
            await SupportClick(Faces().Single(b => b.GetMeta("card").AsString() == foe.Id)); await EventFrames(3);
            SupportRequire(MultiDestinationActive && !MultiReady && StabilizationButtons(_decisionActions).Single(b => b.Name == "CommitAction").Disabled, "Step 3 asks the province, Confirm waits for it");
            SupportRequire(ProvinceTargetLegal(MultiDestinationOwner, 0) && !ProvinceTargetLegal(MultiDestinationOwner, 1), "Only the current battlefield is offered as the destination");
            await SupportCapture("-10-dislodge-destination");
            await SupportClick(StabilizationButtons(_inspector).Single(b => b.Name == "MultiDestinationRow")); await EventFrames(3);
            SupportRequire(MultiReady && StabilizationText(_inspector).Contains("They move to", StringComparison.Ordinal), "The summary names where they move: " + StabilizationText(_inspector));
            await SupportCapture("-11-dislodge-ready");
            await SupportClick(StabilizationButtons(_decisionActions).Single(b => b.Name == "CommitAction")); await WaitDecisionPresentation(); await EventFrames(6);
            SupportRequire(FindCard(near.Id)?.ProvinceIndex == 0 && FindCard(foe.Id)?.ProvinceIndex == 0 && FindCard(nearToo.Id)?.ProvinceIndex == 1, "The chosen Tactician and the Personality opposing him moved to the current battlefield (R-105); the Tactician not chosen did not");

            // 6. Issue #1453: in Infantry Maneuvers the defender's province placard carries the destruction symbol exactly while the attackers drawn to it would destroy it, and loses it when
            // an assignment moves away; in Cavalry Maneuvers the defending army already there is added to the province strength.
            CardInstance first4 = null!, second4 = null!, defender4 = null!;
            void Maneuvers(MatchState s, Phase phase)
            {
                s.Phase = phase; s.ActivePlayerId = 0; s.PriorityPlayerId = 0; s.CurrentBattleProvince = null; s.BattleNumber = 0;
                s.UnresolvedBattlefields = s.Players[1].Provinces.Where(p => !p.Destroyed).Select(p => p.Index).ToList();
                first4 = SupportFixtureCard(s, "training-lion-samurai", 0, Zone.Home); second4 = SupportFixtureCard(s, "training-lion-samurai", 0, Zone.Home);
                if (phase == Phase.CavalryDeclaration) { first4.GrantedKeywords.Add(new("Cavalry", "test-fixture", GrantDuration.Permanent)); second4.GrantedKeywords.Add(new("Cavalry", "test-fixture", GrantDuration.Permanent)); defender4 = SupportFixtureCard(s, "training-crane-samurai", 1, Zone.Battlefield, 0); }
            }
            bool Katana(int province) => _provincePlacards.TryGetValue((1, province), out var placard) && IsInstanceValid(placard) && placard.GetNodeOrNull("ProvinceDestroyedIcon") is not null;
            async Task Assign(CardInstance unit, int province) { _assignmentUnit = unit.Id; SelectProvince(1, province); await EventFrames(3); }
            await LoadDirectPlay(s => Maneuvers(s, Phase.InfantryDeclaration));
            var strength = View.Players[1].Provinces.Single(p => p.Index == 0).Strength; var unitForce = FindCard(first4.Id)!.UnitForce ?? FindCard(first4.Id)!.Force;
            SupportRequire(unitForce < strength + 1 && 2 * unitForce > strength, $"fixture: one unit ({unitForce}F) must not destroy Strength {strength}, two must");
            Choose(Actions.First(a => a.Enabled && a.Type == "attack" && a.Provinces?.Contains(0) == true)); await EventFrames(3);
            SupportRequire(!Katana(0), "No arrows yet: no destruction symbol");
            await Assign(first4, 0); SupportRequire(!Katana(0), "One unit is not enough: no symbol");
            await Assign(second4, 0); SupportRequire(Katana(0), "Two units drawn to the province would destroy it: the symbol appears");
            await SupportCapture("-12-maneuver-destroys");
            await Assign(second4, 1); SupportRequire(!Katana(0) && !Katana(1), "Moving one away: the symbol is gone from both provinces");
            await LoadDirectPlay(s => Maneuvers(s, Phase.CavalryDeclaration));
            Choose(Actions.First(a => a.Enabled && a.Type == "attack" && a.Provinces?.Contains(0) == true)); await EventFrames(3);
            await Assign(first4, 0); await Assign(second4, 0);
            var defence = View.Battlefields!.Single(b => b.Index == 0).Maneuver!.DefenderForce;
            SupportRequire(defence > 0 && Katana(0) == 2 * unitForce > defence + strength, $"Cavalry Maneuvers add the defending army ({defence}F) to Strength {strength}: symbol={Katana(0)}");

            GD.Print("VARIANT_STEPS_PASS:Governor's Court asks the performer, then how to pay (each way once, nothing pre-selected, Back); Stolen Merchandise lists two plays (Gold rows by production, highest first; ability rows by their text) and asks the Holding, then which ability; At Any Cost asks the dead Samurai, then the Clan discount or allegiance, each with its price; each Tactician in battle has a Tactical Advantage - <title> box (no generic entry), performs it from that box, and has none once his Tactical action is spent; Dislodge the Foe asks its Tacticians, then the Personality opposing them where they stand, then the province they move to; in Maneuvers a province carries the destruction symbol exactly while the attackers drawn to it would destroy it (with the defending army added in Cavalry Maneuvers).");
            GetTree().Quit(0);
        }
        catch (Exception e) { GD.PushError(e.ToString()); GetTree().Quit(1); }
    }

    private CardView? FindCardByName(string name) => View.Players.SelectMany(p => p.Home.Concat(p.Hand)).FirstOrDefault(c => c.Definition?.Name == name);
}
