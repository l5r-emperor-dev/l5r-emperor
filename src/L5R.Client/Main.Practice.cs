using Godot;
using L5R.AI;
using L5R.Core;
namespace L5R.Client;

public partial class Main
{
    private CanvasLayer? _practiceLayer;
    private bool PracticeVisible => _practiceLayer is not null && IsInstanceValid(_practiceLayer) || DeckPickVisible;
    private void ClosePracticeSetup()
    {
        _practiceLayer?.QueueFree(); _practiceLayer = null;
        _opponentClock = 0;
        if (!MenuVisible) Render();
    }
    /// <summary>Issue #1214: one decision of a practice opponent, on a worker thread. <paramref name="copy"/> is a private copy of the match: the sampler redeals every card hidden from the bot's seat on it, so the bot
    /// reasons about worlds consistent with what it could see, never the real hidden cards. A failure plays the Contender's move, without a search, instead, so the opponent always acts.</summary>
    /// <summary>Issue #642: the bot keeps one memory per match (what it has seen played, what the engine refused). Issue #1847: each decision works on its own copy of it, kept only when its move is played.</summary>
    private PracticeThinker NewBotThinker()
    {
        var botLevel = _session.TutorialFreePlay ? BotLevel.Hard : _botLevel; // the Rings lesson plays out against the Hard opponent
        if (_botMemory is null || _botMemoryKey != _session.MatchKey) { _botMemory = botLevel.NewMemory(); _botMemoryKey = _session.MatchKey; }
        var memory = _botMemory.Fork();
        // Issue #1214: the bot decides in the background on a copy of the match, so the table never freezes. Every level has it since issue #1816: a move that would change nothing is found on redealt copies of it.
        return new((view, actions, copy) => ChooseSearching(view, actions, copy, memory), () => memory.Abandoned = true, moved => { if (moved) memory.ForgetPosition(); _botMemory = memory; });
    }
    private static GameCommand? ChooseSearching(MatchView view, ActionOption[] actions, MatchEngine copy, BotContext memory)
    {
        if (view.PendingDuel is not null) return DuelOpponent.Choose(view, actions, memory);
        try { memory.Sampler = seed => copy.Sample(view.ViewerId, seed); return TrainingOpponent.Choose(view, actions, memory).Command; }
        catch (Exception e) when (e is not OutOfMemoryException && !memory.Abandoned) { GD.PushWarning("The practice opponent fell back to a move without a search: " + e.Message); return TrainingOpponent.Choose(view, actions, BotContext.Contender()).Command; }
    }
    private void ShowPracticeSetup()
    {
        if (PracticeVisible) return;
        HideTableTooltip(); ReleaseTableFocus(); _cameraDragging = false;
        _practiceLayer = new CanvasLayer { Layer = 90 }; AddChild(_practiceLayer);
        var screen = new PracticeSetupScreen { Profile = _preferencesProfile }; _practiceLayer.AddChild(screen);
        screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        screen.Closed += ClosePracticeSetup;
        screen.StartMatch = (your, opponent) =>
        {
            void Begin()
            {
                try
                {
                    // Core validates before the active session is disconnected.
                    _session.OpponentLevel = screen.Difficulty.ToString(); // issue #1394: saved with the match
                    _session.StartCustomPractice(your, opponent, new(screen.Choices[0].Name, screen.Choices[1].Name, screen.Difficulty.ToString())); _session.AllowIdleBattlePasses(); _botLevel = screen.Difficulty; if (_botMemory is not null) _botMemory.Abandoned = true; _botMemory = null;
                    ResetMatchPresentation(); _autoOpponent = true; ClosePracticeSetup(); EnterTable();
                }
                catch (ArgumentException e) { var (dialog, body) = Dialog("Deck needs attention", 660, 380); body.AddChild(Palette.Wrapped(e.Message, 22)); }
            }
            if (_session.Online || _session.Snapshot is not null || _session.HasSavedPractice)
                Confirm("Start a new Practice?", _session.Online ? "Leave your private table and start Practice? This disconnects your seat; it does not concede." : "Replace the current Practice? Export a replay first if you want to keep it.", Begin);
            else Begin();
        };
    }
}
