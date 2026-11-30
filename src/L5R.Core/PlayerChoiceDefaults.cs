using System.Text.RegularExpressions;

namespace L5R.Core;

// Issue #1388 (Mendon): an action that has its player choose a player who GAINS Honor pre-selects that player himself; one that chooses a player who LOSES Honor pre-selects the
// opponent (Words Have Strength, Kitsuki Horume's loss, Bayushi Rentatsu, Crippled Sensei ...). A choice of who gains OR loses (Doji Yoshitada, Fear Me!) has no default. Core marks the
// pre-selected answer (ActionOption.Default); the client starts on it and the bots choose the same way. Nothing here changes what is legal: the other player stays a choice.
public sealed partial class MatchEngine
{
    private static readonly Regex ChoosePlayerHonor = new(@"choose a player\b(?<rest>.{0,40})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>+1 when the ability's own text has its player choose a player who gains Honor, -1 when who loses Honor, 0 otherwise (none, or "gains or loses").</summary>
    public static int PlayerHonorDirection(string abilityId)
    {
        if (abilityId == "crippled-sensei-focus") return -1; // "choose a player who loses 2 Honor" (a Focus Effect choice)
        if (!AbilityCatalog.All.TryGetValue(abilityId, out var ability) || ChoosePlayerHonor.Match(ability.Label) is not { Success: true } match) return 0;
        var rest = match.Groups["rest"].Value;
        if (rest.Contains("gains or loses", StringComparison.OrdinalIgnoreCase) || !rest.Contains("Honor", StringComparison.OrdinalIgnoreCase)) return 0;
        return Regex.IsMatch(rest, @"\bgains?\b", RegexOptions.IgnoreCase) ? 1 : Regex.IsMatch(rest, @"\blos(es|e)\b", RegexOptions.IgnoreCase) ? -1 : 0;
    }

    private ActionOption[] WithPlayerChoiceDefaults(ActionOption[] options, int playerId)
    {
        if (!options.Any(o => o.Enabled && o.Command is { TargetPlayerId: not null } || o.Type is "chooseFocusEffect")) return options;
        return options.Select(o =>
        {
            if (!o.Enabled || o.Command is not { } command) return o;
            var (direction, chosen) = o.Type switch
            {
                "useAbility" when command is { AbilityId: { } id, TargetPlayerId: int who } => (PlayerHonorDirection(id), (int?)who),
                "chooseRentatsuLoss" when command.TargetPlayerId is int who => (-1, (int?)who), // "choose a player who loses 2 Honor"
                "chooseFocusEffect" when _state.PendingFocusChoice?.AbilityId is { } focus && int.TryParse(command.TargetId, out var who) => (PlayerHonorDirection(focus), (int?)who),
                _ => (0, null),
            };
            if (direction == 0 || chosen is not int player) return o;
            return o with { Default = direction > 0 ? player == playerId : player != playerId };
        }).ToArray();
    }
}
