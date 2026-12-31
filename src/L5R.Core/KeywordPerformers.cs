namespace L5R.Core;

// Issue #1797 (Mendon; rulings R-119 and R-128): "your performing Scout" names no card type, and a Follower may perform an action (Comprehensive Rules, Perform), so a Follower with the keyword is offered beside
// the Personalities. #1692 did this for Yojimbo. A card that prints "Scout Personality" keeps Personalities only and is not listed; KeywordPerformerTests reads every card's text and fails when one is missing or
// wrongly here. Two that print no card type are left out on purpose: Fading Shadows and Shinobi Vassal attach themselves to the performer, and nothing attaches to a Follower.
internal static class KeywordPerformers
{
    internal static readonly string[] AttachToThePerformer = ["fading-shadows-equip", "wl-vassal-equip"];

    private static readonly string[] FollowerToo =
    [
        "sound-of-thunder-move", // Battle Maiden
        "chokehold", "weakness-of-man-toggle", "engulfing-flames-destroy", "strength-of-the-mountain-bow", "strength-of-the-mountain-earth", "world-disappears-bow", "world-disappears-void", "thoughts-of-wind-cavalry",
        "grappling-the-snake-watch", "deadly-discipline-tokens", "deadly-discipline-bow", "steadfast-defense-straighten", "paralyzing-touch-move", "lesson-of-earth-move", "falling-leaf-strike", "nerve-strike-freeze",
        "martial-instruction-search", "spinning-heel-kick-straighten", "serpents-deception-move", EmperorP2Abilities.TurningAwayRaise, EmperorP2Abilities.TurningAwayLower, EmperorP4Abilities.RideTheBreeze,
        EmperorP4WatchAbilities.ShowOfRestraint, "warriors-wisdom-boost", "striking-void-reduce", Wave835Abilities.Pierce, Wave741Abilities.Harmony, Wave741Abilities.StrengthEarth, // Monk
        "never-safe-penalty", "metsubushi-attack", "unseen-assailant-attack", EmperorP5Abilities.TsubuteDestroy, EmperorP5Abilities.TsubuteHand, // Ninja
        "channel-moon-grant", // Nonhuman
        "requesting-reinforcements-recruit", "seeking-truth-recon", "unstable-ground-destroy", "watchers-dark-recon", "torch-flame-recon", EmperorP2Abilities.SurroundedRecon, EmperorP5Abilities.DisruptingBow,
        EmperorP5HiddenAbilities.ScoutingPass, // Scout
        "wrathful-ancestor-move", "rage-of-the-spirits-destroy", "sentinel-spirit-watch", "incite-phantoms-bow", "sudden-guardian-move" // Spirit
    ];

    // These bring the performer to the battle. An effect that would move an attached card alone fails (Comprehensive Rules, Move), so a Follower cannot come this way: he may perform them only where he already is
    // at the battle (Rule of Location: a performer elsewhere needs an action able to move his unit there).
    internal static readonly string[] MoveThePerformer = ["falling-leaf-strike", "sound-of-thunder-move"];

    internal static Dictionary<string, AbilityDefinition> Mark(Dictionary<string, AbilityDefinition> abilities)
    {
        foreach (var id in FollowerToo) abilities[id] = abilities[id] with { FollowerMayPerform = true, FollowerOnlyAtBattle = MoveThePerformer.Contains(id) };
        return abilities;
    }
}

public sealed partial class MatchEngine
{
    /// <summary>The card type of a performer named by a keyword: a Personality, or a Follower where the card names no type. A game recorded before rules revision 27 keeps Personalities only.</summary>
    private bool MayPerformByType(CardInstance card, AbilityDefinition ability) => Definition(card).Type == CardType.Personality
        || ability.FollowerMayPerform && _state.RulesRevision >= 27 && Definition(card).Type == CardType.Follower && card.Zone == Zone.Attached && (!ability.FollowerOnlyAtBattle || AtBattle(card));
}
