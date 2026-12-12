namespace L5R.Core;

public static class AbilityUseLimit
{
    /// <summary>"Any number of times per turn": no per-turn limit on this ability.</summary>
    public const int Unlimited = 0;
}

public sealed partial class MatchEngine
{
    // AbilityUses[key] is the turn of the latest use, for every ability. A limit above one also keeps "count:<key>" = turn * scale + uses that
    // turn; both live in the same dictionary, so they are wiped and overlay-merged (larger value wins) together.
    private const string UseCountKeyPrefix = "count:";
    private const int UseCountTurnScale = 1024;

    // The Fires of War (Emperor Edition remaining-cards pass, group C, issue #492): a Stronghold whose mark names this turn may use each of its abilities one more time (never an ability limited to once per game).
    private int EffectiveUsesPerTurn(Dictionary<string, int> uses, AbilityDefinition ability) =>
        ability.UsesPerTurn == AbilityUseLimit.Unlimited || ability.OncePerGame ? ability.UsesPerTurn : ability.UsesPerTurn + (uses.TryGetValue(SecondUseKey, out var marked) && marked == _state.TurnNumber ? 1 : 0) + P3AdditionalUses(uses) // Centering the Soul (issue #503): additional uses this turn
            + RegisteredExtraUsesPerTurn(uses, ability) // the registered additive channel (Mempo of the Amethyst Champion, issue #667, FavorMempo.cs)
            + StackedCopyUses(uses, ability); // issue #1515: each further copy of the ability the card holds

    private int AbilityUsesThisTurn(Dictionary<string, int> uses, AbilityDefinition ability, string key)
    {
        if (!uses.TryGetValue(key, out var stamp) || stamp != _state.TurnNumber) return 0;
        if (EffectiveUsesPerTurn(uses, ability) <= 1) return 1;
        return uses.TryGetValue(UseCountKeyPrefix + key, out var counted) && counted / UseCountTurnScale == _state.TurnNumber ? counted % UseCountTurnScale : 1;
    }

    private bool AbilityUseSpent(Dictionary<string, int> uses, AbilityDefinition ability, string key) =>
        ability.UsesPer is { } per ? PeriodUseSpent(uses, key, per) : // P7 (PeriodWatches.cs): once per turn / battle / phase / game
        ability.UsesPerTurn != AbilityUseLimit.Unlimited && AbilityUsesThisTurn(uses, ability, key) is > 0 and var used && used >= EffectiveUsesPerTurn(uses, ability); // the limit is only read once the ability was used this turn

    private void SpendAbilityUse(Dictionary<string, int> uses, AbilityDefinition ability, string key)
    {
        if (ability.UsesPer is { } per) { TrySpendPeriodUse(uses, key, per); return; } // P7 (PeriodWatches.cs)
        var counted = EffectiveUsesPerTurn(uses, ability) > 1;
        var used = counted ? AbilityUsesThisTurn(uses, ability, key) + 1 : 1;
        uses[key] = _state.TurnNumber;
        if (counted) uses[UseCountKeyPrefix + key] = _state.TurnNumber * UseCountTurnScale + used;
    }

    // Issue #1515, core rules (Abilities): "Abilities given to a card or player 'stack,' unlike keywords and traits. A card or player can have more than one identical copy of an ability,
    // each of which is used separately." Each ability on each separate source is a separate ability. A card's uses are recorded per ability (or UsageKey), so each copy beyond the first
    // adds that ability's own uses per turn: Spirit of the Scout played twice on a Scout gives two Ranged 4 Attacks, each usable once a turn. The copies are the printed one and one per
    // source that grants it, and per resolution of a recycled source (issue #1524) (a source granting two catalogue entries of one UsageKey grants one ability). Static, conditional grants (StaticGrantedAbilityIds) are one copy each.
    private int StackedCopyUses(Dictionary<string, int> uses, AbilityDefinition ability)
    {
        if (ability.OncePerGame || ability.UsesPerTurn == AbilityUseLimit.Unlimited) return 0;
        CardInstance? card = null;
        foreach (var c in _state.Cards.Values) if (ReferenceEquals(c.AbilityUses, uses)) { card = c; break; }
        if (card is null || card.GrantedAbilities.Count == 0) return 0;
        bool Same(string id) => AbilityCatalog.All.TryGetValue(id, out var other) && (ReferenceEquals(other, ability) || ability.UsageKey is { } key && other.UsageKey == key);
        var copies = card.GrantedAbilities.Where(g => GrantHolds(g.Duration, card) && Same(g.AbilityId)).Select(g => g.Source + "/" + g.Instance).Distinct(StringComparer.Ordinal).Count()
            + ((Definition(card).Abilities ?? []).Any(Same) ? 1 : 0);
        return copies > 1 ? (copies - 1) * ability.UsesPerTurn : 0;
    }

    // Issue #1515 tests: spend one use of a card's ability as taking it would, and read whether its uses are spent.
    internal void SpendCardAbilityUseForTest(string cardId, string abilityId) { var ability = AbilityCatalog.All[abilityId]; SpendAbilityUse(Card(cardId).AbilityUses, ability, ActionUsageKey(ability, abilityId)); }
    internal bool CardAbilityUseSpentForTest(string cardId, string abilityId) { var ability = AbilityCatalog.All[abilityId]; return AbilityUseSpent(Card(cardId).AbilityUses, ability, ActionUsageKey(ability, abilityId)); }
}
