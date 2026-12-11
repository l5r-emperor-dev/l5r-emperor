namespace L5R.Core;

// Issue #1509: an option that chooses a NEW target for an action already announced (ActionOption.NewTarget), so the client's commit button can say so ("Confirm New Target").
//   * No Hiding Place's Attack target step (EmperorFollowupsAttack.cs): each "chooseAttackTarget" option that names a card.
//   * A redirecting Reaction whose player chooses the card the action will target instead (TargetedActionReactions.cs). A Reaction that redirects to its own card (Ezuno, Sansesuke)
//     has nothing to choose and is not marked.
public sealed partial class MatchEngine
{
    // The redirecting Reactions whose new target is the card (or performing Personality) their option names.
    private static readonly HashSet<string> RedirectsToChosenCard = new(StringComparer.Ordinal)
    {
        "blade-of-champions-redirect", "shifting-terrain-redirect", "castle-of-order-redirect", "chugo-seido-redirect", "kisada-redirect", "ryoshun-redirect",
        EmperorP3PriorityAbilities.AroruRedirect, Wave829Abilities.BentenRedirect,
    };

    private static bool ChoosesNewTarget(ActionOption option) => option.Command is { } command && option.Type switch
    {
        "chooseAttackTarget" => command.TargetId is not null,
        "useAbility" => command.AbilityId is { } id && RedirectsToChosenCard.Contains(id) && (command.TargetId ?? command.PerformerId) is not null,
        _ => false,
    };

    private static ActionOption[] WithNewTargetFlags(ActionOption[] options)
    {
        for (var i = 0; i < options.Length; i++)
            if (ChoosesNewTarget(options[i])) options[i] = options[i] with { NewTarget = true };
        return options;
    }
}
