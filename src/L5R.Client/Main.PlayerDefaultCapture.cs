using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1388: Words Have Strength ("Choose a player, who loses 3 Honor") after the other player's Battle action destroyed this player's Courtier. The window lists it once; preparing it
// starts on the opponent (Core's default for a loss); playing it costs the opponent 3 Honor. Prepared position is a fixture; every step after loading is native input.
public partial class Main
{
    private static (MatchEngine Engine, string Words) WordsDefaultFixture(int seat)
    {
        var state = ReactionCaptureTable(seat);
        var foe = 1 - seat;
        state.ActivePlayerId = state.PriorityPlayerId = foe;
        var assault = SupportFixtureCard(state, 9934, foe, Zone.Hand);
        var tactician = SupportFixtureCard(state, 2060, foe, Zone.Battlefield, 0);
        tactician.GrantedKeywords.Add(new("Tactician", "test-fixture", GrantDuration.Permanent));
        var victim = SupportFixtureCard(state, 3636, seat, Zone.Battlefield, 0);
        victim.GrantedKeywords.Add(new("Courtier", "test-fixture", GrantDuration.Permanent));
        var words = SupportFixtureCard(state, 9377, seat, Zone.Hand);
        var engine = ReactionCaptureEngine(state);
        var play = engine.QueryActions(foe).FirstOrDefault(a => a.Enabled && a.CardId == assault.Id && a.Command?.AbilityId == "tactical-assault-destroy");
        SupportRequire(play is not null, "Tactical Assault was not offered");
        ReactionCaptureAccept(engine, play!.Command! with { TargetId = victim.Id, PerformerId = tactician.Id });
        for (var i = 0; i < 8 && engine.State.PendingChoice?.Type is "beforeActionReaction" or "attackReaction"; i++)
            ReactionCaptureAccept(engine, new GameCommand("declineReaction", engine.State.PriorityPlayerId, engine.Version));
        SupportRequire(engine.State.PendingChoice?.Type == "afterActionResolvedReaction" && engine.State.PriorityPlayerId == seat, "Words Have Strength's window did not open for its player: " + engine.State.PendingChoice?.Type);
        return (engine, words.Id);
    }

    private async Task CaptureWordsDefaultFlow(int seat)
    {
        var (engine, words) = WordsDefaultFixture(seat);
        await LoadSupportFixture(engine, seat); await WaitReactionCapture();
        FocusBattle(); await EventFrames(8); await ReactionCaptureFocus();
        var entries = StabilizationButtons(_inspector).Where(b => b.IsVisibleInTree() && b.HasMeta("reaction_card") && b.GetMeta("reaction_card").AsString() == words).ToArray();
        SupportRequire(entries.Length == 1, $"Words Have Strength is listed {entries.Length} times; expected one entry");
        await SupportCapture("-words-offer");
        await ReactionNativeClick(entries[0]); await EventFrames(6);
        await OpenSelectedReaction(); await EventFrames(6); // issue #1670: the click selects; Play Reaction opens it
        SupportRequire(_chosen?.Command?.TargetPlayerId == 1 - seat, $"Preparing it did not start on the opponent (player {_chosen?.Command?.TargetPlayerId})");
        SupportRequire(PlayerTargetActive && PlayerPicked, "The player is shown as chosen, and may still be changed");
        await SupportCapture("-words-default");
        var before = View.Players.Single(p => p.Id == 1 - seat).Honor;
        await ReactionNativeClick(ReactionControl<Button>("CommitAction")); await WaitReactionCapture();
        SupportRequire(engine.State.Players[1 - seat].Honor == before - 3, $"The opponent did not lose 3 Honor ({before} -> {engine.State.Players[1 - seat].Honor})");
        await SupportCapture("-words-played");
        GD.Print($"REACTION_FLOW_PASS: Words Have Strength listed once, prepared on the opponent by default, played: the opponent lost 3 Honor; seat={seat}; reduced={_preferences.ReducedMotion}");
        GetTree().Quit();
    }
}
