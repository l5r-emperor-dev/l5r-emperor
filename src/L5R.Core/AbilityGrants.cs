namespace L5R.Core;

public sealed partial class MatchEngine
{
    // Grant a predefined ability to this card, without changing its definition or resetting usage.
    // Keep independent sources/durations: a permanent grant must outlive an existing temporary one.
    private void GrantAbility(CardInstance receiver, string abilityId, string source, string duration = GrantDuration.Turn,
        string? copiedFrom = null, string? copiedFromName = null)
    {
        Require(AbilityCatalog.All.TryGetValue(abilityId, out var ability) && !ability.PlayerAbility,
            "Only a catalogued card ability can be granted.");
        Require(duration is GrantDuration.Turn or GrantDuration.Permanent or GrantDuration.Battle or GrantDuration.Attachment or GrantDuration.Copy,
            "Unknown ability grant duration.");
        if (copiedFrom is null && Delay(receiver, DelayedKinds.Ability, arg: $"{abilityId}/{duration}", sourceId: source)) return; // The shared delay mechanism (issue #492, EmperorRulingR2.cs).
        // Issue #1524 (ruling): a source not in play is a Strategy or Event resolving, which resolves again only after it is recycled; each resolution grants its own copy.
        var instance = _state.RulesRevision >= 5 && _state.Cards.TryGetValue(source, out var sourceCard) && !InPlay(sourceCard) ? "v" + _state.Version : null;
        var grant = new GrantedAbility(abilityId, source, duration, copiedFrom, copiedFromName, instance);
        if (!receiver.GrantedAbilities.Contains(grant)) receiver.GrantedAbilities.Add(grant);
    }

    // The Spirit Strategies (Second City): "Choose your performing unbowed Personality: If he is a [keyword], permanently give him [the ability]; otherwise, permanently
    // give him [keyword]." Returns whether he already had the keyword, i.e. whether the ability was the branch taken.
    private bool GrantSpirit(CardInstance performer, string keyword, string abilityId, string sourceId, int playerId)
    {
        if (!Keyword(performer, keyword))
        {
            GrantKeyword(performer, keyword, sourceId, GrantDuration.Permanent);
            return false;
        }
        GrantAbility(performer, abilityId, sourceId, GrantDuration.Permanent);
        Emit("abilityGranted", $"{Definition(performer).Name} permanently gains {AbilityCatalog.All[abilityId].Timing}: {AbilityCatalog.All[abilityId].Label}", playerId, performer.Id);
        return true;
    }

    private void RemoveAttachmentGrants(CardInstance receiver, string source)
    {
        receiver.GrantedKeywords.RemoveAll(g => g.Source == source && g.Duration == GrantDuration.Attachment);
        receiver.GrantedAbilities.RemoveAll(g => g.Source == source && g.Duration == GrantDuration.Attachment);
    }

    private string GrantSourceName(GrantedAbility grant) =>
        grant.CopiedFromName ?? (_state.Cards.TryGetValue(grant.Source, out var source) ? Definition(source).Name :
        AbilityCatalog.All.TryGetValue(grant.Source, out var ability) ? ability.Label : grant.Source);

    private GrantedAbilityView[]? GrantedAbilityViews(CardInstance card)
    {
        // Issue #1515: copies of one ability share the card's count of uses; the uses are read as spent from the printed copy first, then the grants in order.
        var sources = new Dictionary<string, List<string>>(StringComparer.Ordinal); // per usage key, the granting sources in order: one copy each
        var grants = card.GrantedAbilities.Where(g => GrantHolds(g.Duration, card)).Select(g =>
        {
            var ability = AbilityCatalog.All[g.AbilityId];
            var key = ability.UsageKey ?? g.AbilityId;
            var used = AbilityUsesThisTurn(card.AbilityUses, ability, key);
            if (!sources.TryGetValue(key, out var seen)) sources[key] = seen = [];
            var copy = g.Source + "/" + g.Instance; // issue #1524: each resolution of a recycled source is its own copy
            if (!seen.Contains(copy)) seen.Add(copy);
            var earlier = seen.IndexOf(copy) + ((Definition(card).Abilities ?? []).Any(id => (AbilityCatalog.All.TryGetValue(id, out var printed) ? printed.UsageKey ?? id : id) == key) ? 1 : 0);
            return new GrantedAbilityView(g.AbilityId, ability.Label, DescribeTiming(ability), g.Source, g.Duration,
                g.CopiedFrom, g.CopiedFromName, GrantSourceName(g), ability.UsesPerTurn,
                ability.UsesPerTurn == AbilityUseLimit.Unlimited ? null : Math.Clamp(ability.UsesPerTurn - Math.Max(0, used - earlier * ability.UsesPerTurn), 0, ability.UsesPerTurn));
        }).ToArray();
        return grants.Length == 0 ? null : grants;
    }
}
