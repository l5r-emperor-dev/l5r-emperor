namespace L5R.Core;

/// <summary>
/// The modes of one printed action that Core lists as separate abilities sharing a UsageKey, when the modes differ only in the outcome (same target, cost and performer). The client asks
/// the mode as one question of a single play instead of listing near-identical actions. Kaiu Esumi (issue #1613): "Ranged 4 Attack. If this targeted a card, give the current
/// battlefield's province +2 or -2 strength" is chosen up front, before the Attack's target.
/// </summary>
public static class AbilityModes
{
    public static string? ModeLabel(string? abilityId) => abilityId switch
    {
        "esumi-attack-raise" => "+2 strength to this battlefield's province (if the Attack targets a card)",
        "esumi-attack-lower" => "-2 strength to this battlefield's province (if the Attack targets a card)",
        _ => null,
    };
}
