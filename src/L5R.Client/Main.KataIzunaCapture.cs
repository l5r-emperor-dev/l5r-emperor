using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1706: native checks by clicks (tools/check-reaction-flow-ui.sh "<res> izuna-seat0" and "<res> kata-seat0").
public partial class Main
{
    private Button KataDecisionButton(string text) => StabilizationButtons(_decisionActions).First(b => b.IsVisibleInTree() && !b.Disabled && b.Text.Contains(text, StringComparison.Ordinal));

    // Asako Izuna's Reaction is one entry. With an enemy Personality already selected on the table, only the keyword is asked; with none, the Personality is asked first.
    private async Task CaptureIzunaReaction(int seat)
    {
        foreach (var (preselected, keyword) in new[] { (true, "Ninja"), (false, "Shadowlands") })
        {
            var state = ReactionCaptureTable(seat, Phase.Dynasty); state.Players[seat].Honor = 20;
            var izuna = state.Cards[state.Players[seat].Provinces[0].CardId!]; izuna.DefinitionId = "oracle-l5r-546"; izuna.FaceUp = true;
            var foe = SupportFixtureCard(state, "training-lion-samurai", 1 - seat, Zone.Home); SupportFixtureCard(state, "training-crane-samurai", 1 - seat, Zone.Home);
            for (var i = 0; i < 8; i++) SupportFixtureCard(state, "training-marketplace", seat, Zone.Home);
            var engine = ReactionCaptureEngine(state);
            ReactionCaptureAccept(engine, engine.QueryActions(seat).First(a => a.Enabled && a.Type == "purchase" && a.CardId == izuna.Id).Command!);
            await LoadSupportFixture(engine, seat); await WaitReactionCapture();
            SupportRequire(View.PendingChoice?.Type == "entryReaction", "Izuna's entry window is not open: " + View.PendingChoice?.Type);
            SupportRequire(StabilizationButtons(_inspector).Count(b => b.IsVisibleInTree() && b.HasMeta("reaction_card") && b.GetMeta("reaction_card").AsString() == izuna.Id) == 1, "Izuna's Reaction is not one entry");
            SupportRequire(ReactionControl<Button>("ReactionDecline").Text.StartsWith("Pass Reaction", StringComparison.Ordinal) && !ReactionControl<Button>("ReactionDecline").Text.StartsWith("Pass Reactions", StringComparison.Ordinal), "One Reaction reads as several");
            await SupportCapture("-izuna-offer" + (preselected ? "" : "-2"));
            var version = View.Version;
            if (preselected) { await SupportClick(_tiles.Single(t => t.Card.Id == foe.Id)); await EventFrames(15); SupportRequire(_selected?.Id == foe.Id, "The enemy Personality was not selected"); }
            await SupportClick(_tiles.Single(t => t.Card.Id == izuna.Id)); await EventFrames(15); // Izuna herself is clicked, not the list
            SupportRequire(ReactionPick?.CardId == izuna.Id && View.Version == version, "Clicking Izuna did not select her Reaction");
            await SupportClick(ReactionControl<Button>("ReactionPlay")); await EventFrames(15);
            if (!preselected)
            {
                SupportRequire(_chosen?.Command is { TargetId: null } && !StabilizationButtons(_inspector).Any(b => b.IsVisibleInTree() && b.HasMeta("choice_row")), "With nobody selected the Personality is not asked first");
                await SupportCapture("-izuna-target");
                await SupportClick(_tiles.Single(t => t.Card.Id == foe.Id)); await EventFrames(15);
            }
            SupportRequire(_chosen?.Command?.TargetId == foe.Id && ChoiceStepActive, "The keyword is not asked for the chosen Personality: " + _chosen?.Command);
            var rows = StabilizationButtons(_inspector).Where(b => b.IsVisibleInTree() && b.HasMeta("choice_row")).ToArray();
            SupportRequire(rows.Select(b => b.Text).SequenceEqual(["Give Kolat", "Give Ninja", "Give Shadowlands"]), "The keywords offered: " + string.Join(" | ", rows.Select(b => b.Text)));
            SupportRequire(ReactionControl<Button>("CommitAction").Disabled, "The Reaction can be resolved before its keyword is chosen");
            await SupportCapture("-izuna-keyword" + (preselected ? "" : "-2"));
            await SupportClick(rows.Single(b => b.Text == "Give " + keyword)); await EventFrames(15);
            var commit = ReactionControl<Button>("CommitAction");
            SupportRequire(!commit.Disabled && commit.Text == "Resolve Reaction" && _chosen?.Command?.TargetId == foe.Id, "The chosen keyword does not lead to Resolve Reaction: " + commit.Text);
            await SupportCapture("-izuna-resolve" + (preselected ? "" : "-2"));
            await SupportClick(commit); await WaitReactionCapture();
            var hit = engine.State.Cards[foe.Id];
            SupportRequire(hit.Dishonorable && hit.GrantedKeywords.Select(k => k.Keyword).SequenceEqual([keyword]), $"The Personality is not dishonored with {keyword} alone: " + string.Join(",", hit.GrantedKeywords.Select(k => k.Keyword)));
        }
        GD.Print("REACTION_FLOW_PASS: Asako Izuna's Reaction is one entry; a Personality already selected is its target, and the keyword is asked last; seat=" + seat); GetTree().Quit();
    }

    // Practicing Kata in play: a Spell, an Item and a Follower are each equipped by clicks, as an Open action on the opponent's turn and as a Battle action.
    private async Task CaptureKataEquip(int seat)
    {
        foreach (var phase in new[] { Phase.Action, Phase.Battle })
            foreach (var type in new[] { "training-spell", "training-item", "training-follower" })
            {
                var state = ReactionCaptureTable(seat, Phase.Action);
                var kata = SupportFixtureCard(state, "oracle-l5r-10731", seat, Zone.Hand); var card = SupportFixtureCard(state, type, seat, Zone.Hand);
                var shugenja = SupportFixtureCard(state, "training-shugenja", seat, Zone.Home); var foe = SupportFixtureCard(state, "training-lion-samurai", 1 - seat, Zone.Home);
                for (var i = 0; i < 4; i++) SupportFixtureCard(state, "training-farm", seat, Zone.Home);
                var engine = ReactionCaptureEngine(state);
                ReactionCaptureAccept(engine, engine.QueryActions(seat).First(a => a.Enabled && a.CardId == kata.Id).Command!);
                var turn = engine.State; turn.Phase = phase; turn.ActivePlayerId = 1 - seat; turn.PriorityPlayerId = seat;
                if (phase == Phase.Battle)
                {
                    turn.CurrentBattleProvince = 0; turn.UnresolvedBattlefields = [0];
                    foreach (var id in new[] { shugenja.Id, foe.Id }) { turn.Cards[id].Zone = Zone.Battlefield; turn.Cards[id].ProvinceIndex = 0; }
                }
                engine = ReactionCaptureEngine(turn); await LoadSupportFixture(engine, seat); await WaitReactionCapture();
                await SupportClick(_tiles.Single(t => t.Card.Id == card.Id)); await EventFrames(20);
                await SupportCapture($"-kata-{phase}-{type}");
                // A Spell in a battle has two ways in: the rulebook's Equip (Battle) and the Kata's. Both are listed and the Kata's is taken.
                if (_chosen?.Type != "equip")
                {
                    SupportRequire(type == "training-spell" && phase == Phase.Battle, $"Clicking {type} in the {phase} phase did not begin its Equip: {_chosen?.Label}");
                    await SupportClick(StabilizationButtons(_inspector).First(b => b.IsVisibleInTree() && !b.Disabled && b.Text.Contains("Equip Training spell", StringComparison.Ordinal))); await EventFrames(20);
                }
                SupportRequire(_chosen is { Type: "equip" }, $"The Kata's Equip did not begin for {type}, {phase}: {_chosen?.Label}");
                if (_chosen!.Command!.TargetId is null) { await SupportClick(_tiles.Single(t => t.Card.Id == shugenja.Id)); await EventFrames(20); }
                for (var next = 0; next < 4 && !StabilizationButtons(_decisionActions).Any(b => b.IsVisibleInTree() && !b.Disabled && b.Text.StartsWith("Attach ", StringComparison.Ordinal)); next++)
                {
                    var sources = StabilizationButtons(_root).Where(b => b.IsVisibleInTree() && b.Text.StartsWith("Bow this card:", StringComparison.Ordinal)).ToArray();
                    if (next >= sources.Length) break;
                    await SupportClick(sources[next]); await EventFrames(15);
                }
                await SupportClick(KataDecisionButton("Attach ")); await WaitReactionCapture(); await EventFrames(20);
                SupportRequire(engine.State.Cards[card.Id].AttachedTo == shugenja.Id, $"{type} was not attached in the {phase} phase");
                GD.Print($"KATA_EQUIP: {type} attached by clicks, {phase}");
            }
        GD.Print("REACTION_FLOW_PASS: Practicing Kata equips a Spell, an Item and a Follower by clicks as an Open and as a Battle action; seat=" + seat); GetTree().Quit();
    }
}
