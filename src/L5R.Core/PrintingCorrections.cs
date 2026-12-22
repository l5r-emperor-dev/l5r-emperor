namespace L5R.Core;

// Printed stats corrected from Oracle of the Void's values (the later Ivory Edition reprint's) to the Emperor-era scans the game shows (content/oracle/stat-corrections.json).
// A game recorded before a correction replays the value it was played with, keyed on the rules revision that made it:
//   * 17: Ninube Shiho costs 6, not 4 (issue #1659, ruling R-116).
//   * 19: Kitsu Miro costs 7, not 5; Yasuki Tono 4, not 2; Togashi Korimi 7, not 5; Bounty Hunter has Honor Requirement 1 and Oriole Imperial Vanguard 2, not none (issue #1664, ruling R-118).
// The cost adjustment is read by CardGoldCost (the cost now, the recruit price) and PrintedGoldCost; the Honor Requirement by every Follower Honor Requirement check.
public sealed partial class MatchEngine
{
    private static readonly Dictionary<string, (int Revision, int Adjustment)> LegacyGoldCosts = new(StringComparer.Ordinal)
    {
        ["oracle-l5r-5591"] = (17, -2), // Ninube Shiho
        ["oracle-l5r-4386"] = (19, -2), // Kitsu Miro
        ["oracle-l5r-9467"] = (19, -2), // Yasuki Tono
        ["oracle-l5r-8545"] = (19, -2), // Togashi Korimi
    };

    private static readonly Dictionary<string, int> LegacyNoHonorRequirement = new(StringComparer.Ordinal)
    {
        ["oracle-l5r-1119"] = 19, // Bounty Hunter
        ["oracle-l5r-10337"] = 19, // Oriole Imperial Vanguard
    };

    private int LegacyPrintingGoldCost(CardInstance card) =>
        LegacyGoldCosts.TryGetValue(card.DefinitionId, out var legacy) && _state.RulesRevision < legacy.Revision ? legacy.Adjustment : 0;

    /// <summary>A card's printed Honor Requirement, as the game it is played in recorded it.</summary>
    private int? HonorRequirementOf(CardDefinition definition) =>
        LegacyNoHonorRequirement.TryGetValue(definition.Id, out var revision) && _state.RulesRevision < revision ? null : definition.HonorRequirement;
}
