namespace L5R.Core;

/// <summary>
/// Issue #1424 (Mendon): how an action puts a Ring into play, so the client can ask before it happens. By its own text (each Ring's printed "put this Ring into play", and Usohara's, which
/// "counts as playing it by its own text"), the Ring counts towards an Enlightenment victory; by another card's text (Starting on the Path, Togashi's Guidance, Togashi's Guidance's search
/// into play) it does not while it remains in play. Read from the catalogue and the engine's own entry paths (WlRings.cs RingEntersPlay); nothing here changes what the engine does.
/// </summary>
public static class RingEntry
{
    /// <summary>The abilities that put a Ring into play by the Ring's own text: every Ring's printed ability that puts it into play, and Usohara's.</summary>
    public static IReadOnlySet<string> OwnTextAbilities { get; } = CardCatalog.Cards.Values.Where(card => card.Type == CardType.Ring).SelectMany(card => card.Abilities ?? [])
        .Where(id => AbilityCatalog.All.TryGetValue(id, out var ability) && ability.Label.Contains("into play", StringComparison.OrdinalIgnoreCase))
        .Append(Wave739Abilities.UsoharaRing).ToHashSet(StringComparer.Ordinal);

    /// <summary>The abilities that put a Ring from the hand into play by another card's text.</summary>
    public static IReadOnlySet<string> OtherTextAbilities { get; } = new HashSet<string>(StringComparer.Ordinal) { EmperorP5Abilities.StartingPathRing, "togashis-guidance-ring-play" };

    /// <summary>The search destination that puts the searched Ring into play (Togashi's Guidance): by another card's text.</summary>
    public const string SearchIntoPlay = "play";

    /// <summary>True when the command puts a Ring into play by its own text.</summary>
    public static bool ByOwnText(GameCommand command) => command.Type == "useAbility" && command.AbilityId is { } id && OwnTextAbilities.Contains(id);

    /// <summary>True when the command puts a Ring into play other than by its own text, so it will not count towards an Enlightenment victory.</summary>
    public static bool NotByOwnText(GameCommand command) =>
        command.Type == "useAbility" && command.AbilityId is { } id && OtherTextAbilities.Contains(id) || command.Type == "chooseSearchDestination" && command.Choice == SearchIntoPlay;
}
