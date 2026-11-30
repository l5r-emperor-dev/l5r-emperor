using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1380: a Reaction that answers what an action did to particular cards (Request Authorization against a moving Personality, Feign Death for a destroyed one, Centering the Soul for a
// bowed Ring ...) carries Core's Focus: the affected cards, the pane's title and a complete command per choice, the affected cards first. The client only presents it: one entry per Reaction
// in the window's list, the first affected card pre-selected when the Reaction is prepared, a "Select a moving Personality" pane listing the choices, and the affected cards marked and clickable
// on the table. Nothing here decides who is affected or what is legal.
public partial class Main
{
    /// <summary>The Focus of the Reaction being prepared, while the reaction flow owns the controls.</summary>
    private ReactionFocusView? DraftFocus => ReactionFlowOwnsControls && _chosen?.Focus is { Choices.Length: > 0 } focus ? focus : null;

    private static bool SameFocusChoice(GameCommand a, GameCommand b) => a.TargetId == b.TargetId && a.PerformerId == b.PerformerId;

    private ReactionFocusChoice? FocusChosen(ReactionFocusView focus) => _chosen?.Command is { } command ? focus.Choices.FirstOrDefault(c => SameFocusChoice(c.Command, command)) : null;

    /// <summary>The option that carries a choice: the listed variant with that target or performer (one option per Personality), else the prepared option with the choice's command.</summary>
    private ActionOption FocusOption(ActionOption option, ReactionFocusChoice choice)
    {
        var variant = Actions.FirstOrDefault(a => a.Enabled && a.CardId == option.CardId && a.Command is { } c && c.AbilityId == option.Command!.AbilityId && SameFocusChoice(c, choice.Command)) ?? option;
        return variant with { Command = choice.Command };
    }

    /// <summary>Choose(...)'s pre-selection: a focused Reaction starts on Core's first choice unless the caller is keeping one of its choices. Null when nothing changes.</summary>
    private ActionOption? FocusPreselection(ActionOption option, bool keepTarget)
    {
        if (option.Focus is not { Choices: [var first, ..] } focus || View.ReactionPresentation is null || option.Command is not { } command) return null;
        if (keepTarget && focus.Choices.Any(c => SameFocusChoice(c.Command, command))) return null;
        return FocusOption(option, first);
    }

    private void ChooseFocus(ReactionFocusChoice choice)
    {
        if (_chosen is not { } draft || !DecisionCanSubmit) return;
        Choose(FocusOption(draft, choice), keepTarget: true);
    }

    /// <summary>The prepared Reaction's pane: its title ("Select a moving Personality"), the affected cards first, then any other card the printed text allows.</summary>
    private void RenderReactionFocus(ReactionFocusView focus)
    {
        var title = Palette.Text(focus.Prompt, 18, Palette.Gold);
        title.Name = "ReactionFocusPrompt"; _inspector.AddChild(title);
        var picker = NewChoiceList(DecisionCanSubmit);
        picker.Name = "ReactionFocusPicker";
        foreach (var choice in focus.Choices)
        {
            var card = FindCard(choice.CardId);
            var name = card is null ? choice.CardId : ShortName(card);
            var detail = card is null ? "" : card.Definition?.Type == CardType.Personality ? $" · {card.Force} F{(card.Bowed ? " · bowed" : "")}" : card.Bowed ? " · bowed" : "";
            picker.AddItem(choice.Affected ? $"{name}{detail} · {focus.Role}" : $"{name}{detail} · not {focus.Role}", choice.CardId);
        }
        picker.Selected = FocusChosen(focus) is { } chosen ? Array.IndexOf(focus.Choices, chosen) : -1;
        var choices = focus.Choices;
        picker.ItemSelected += i => ChooseFocus(choices[i]);
        _inspector.AddChild(picker);
        _inspector.AddChild(Palette.Wrapped(focus.Choices.Count(c => c.Affected) > 1 ? $"Click another highlighted card on the table to choose it instead." : "It is highlighted on the table.", 13, Palette.PaperDim));
    }

    /// <summary>The focused Reactions of the window, one per card and ability.</summary>
    private ActionOption[] FocusedReactions() => Actions.Where(a => a.Enabled && a.Focus is not null && a.Command is not null)
        .GroupBy(a => (a.CardId, a.Command!.AbilityId)).Select(g => g.First()).ToArray();

    /// <summary>The affected cards the table marks: the prepared Reaction's, or, before one is prepared, every focused Reaction's.</summary>
    private HashSet<string> FocusTableCards()
    {
        if (DraftFocus is { } focus) return focus.Choices.Where(c => c.Affected).Select(c => c.CardId).ToHashSet(StringComparer.Ordinal);
        if (!ReactionSourcesClickable) return [];
        return FocusedReactions().SelectMany(o => o.Focus!.Choices.Where(c => c.Affected).Select(c => c.CardId)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>A click on an affected card: while a focused Reaction is prepared, it becomes the choice; before one is, it prepares the one focused Reaction that answers for it.</summary>
    private bool SelectFocusCard(CardView card)
    {
        if (DraftFocus is { } focus)
        {
            if (focus.Choices.FirstOrDefault(c => c.Affected && c.CardId == card.Id) is not { } choice) return false;
            ChooseFocus(choice); return true;
        }
        if (!ReactionSourcesClickable) return false;
        var answering = FocusedReactions().Where(o => o.Focus!.Choices.Any(c => c.Affected && c.CardId == card.Id)).ToArray();
        if (answering.Length == 0) return false;
        if (answering.Length > 1) { SetNotice("More than one reaction answers for this card. Choose one in the list on the right."); return true; }
        var option = answering[0];
        SelectReactionSource(option);
        Choose(FocusOption(option, option.Focus!.Choices.First(c => c.CardId == card.Id)), keepTarget: true);
        return true;
    }
}
