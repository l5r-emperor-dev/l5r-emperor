namespace L5R.Core;

// One printed action, several engine ids (issue #1497, Mendon). The engine holds a printed action that has a choice in it -- an effect ("+2 or -2 strength"), a destination ("home or
// to a battlefield"), a price ("ignoring costs if you are a Phoenix Clan player"), a timing -- as one ability id per option. They are ONE ability: it is used once a turn as either
// option (AbilityDefinition.UsageKey, shared), and a card that copies "one ability" copies all of it (CardCopy.cs, GroupPrintedAbilities).
//
// Most such actions carry their shared UsageKey where they are defined. The ones below were catalogued without it, so each option had a use of its own and a copier took one option;
// the audit of 2026-12-10 checked each against its printed text. They are marked here, after every feature has registered its abilities, rather than at nine definition sites.
// PrintedActionAuditTests fails when a card in play pairs two same-timing abilities whose labels differ only by an opposite pair and they share no usage limit.
internal static class PrintedActions
{
    private static readonly (string Key, string[] Ids)[] Unmarked =
    [
        ("w734-norimichi-province", ["w734-norimichi-raise", "w734-norimichi-lower"]),       // Isawa Norimichi: "Battle: Give this Province +2 or -2 strength."
        ("w734-chizuru-bonus", ["w734-chizuru-force", "w734-chizuru-honor"]),                 // Shosuro Chizuru: "... a Force or Personal Honor bonus ..."
        ("kamalakar-move", ["kamalakar-move-home", "kamalakar-move-battlefield"]),            // Kamalakar: "Move Kamalakar home or to a battlefield with enemy units."
        ("kunji-exp-return", ["kunji-exp-return-free", "kunji-exp-return-paid"]),             // Kunji: "Bring it into play, ignoring costs if you are a Phoenix Clan player."
        ("w735-gensai", ["w735-gensai-move", "w735-gensai-attack"]),                          // Daidoji Gensai: "... After he moves, you may discard a card ..."
        ("w735-sorrow", ["w735-sorrow-battle", "w735-sorrow-limited"]),                       // The Sorrow: "The Sorrow's printed ability is Battle/Limited."
        ("w735-lash", ["w735-lash-plus", "w735-lash-minus"]),                                 // Scorching Lash: "Give him +3F or -3F."
        ("ring-of-water-move", ["ring-of-water-move-home", "ring-of-water-move-battlefield"]), // Ring of Water: "Move him home or to a battlefield ..."
        ("togashis-guidance-ring", ["togashis-guidance-ring-play", "togashis-guidance-ring-search"]), // Togashi's Guidance: "You may either put a Ring ... or search ..."
    ];

    /// <summary>A usage key this file added: a game recorded before it (MatchState.RulesRevision under 3) gave each option a use of its own, and replays that way.</summary>
    internal static bool AddedKey(string key) => Array.Exists(Unmarked, u => u.Key == key);

    internal static Dictionary<string, AbilityDefinition> Mark(Dictionary<string, AbilityDefinition> abilities)
    {
        foreach (var (key, ids) in Unmarked)
            foreach (var id in ids)
            {
                var ability = abilities[id];
                if (ability.UsageKey is not null && ability.UsageKey != key) throw new InvalidOperationException($"{id} already has the usage key {ability.UsageKey}.");
                abilities[id] = ability with { UsageKey = key };
            }
        return abilities;
    }
}

public sealed partial class MatchEngine
{
    /// <summary>The key an action's use is stamped under: its shared UsageKey, or its own id. A game recorded before issue #1497 stamps the options marked in PrintedActions separately.</summary>
    private string ActionUsageKey(AbilityDefinition ability, string id) => ability.UsageKey is { } key && !(_state.RulesRevision < 3 && PrintedActions.AddedKey(key)) ? key : id;
}
