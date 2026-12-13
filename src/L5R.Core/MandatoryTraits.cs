namespace L5R.Core;

// Issue #1533, Mendon's ruling (2026-12-12): "If a trait doesn't say 'may' it is not optional." A trait triggers like a Reaction but is not one (R4, TraitReactions), and one that
// prints no "may" and asks nothing of its controller is applied by the engine when its trigger happens; it is never offered, and a command to use it is refused. The abilities
// keep their catalogue entries (labels, ability regions, copy rules) and their own execution text below is the same as the Reaction case it replaces.
//
// Not here (still offered as before): a trait that says "may" (Daigotsu Aya, Kyuden Otomo, Never Safe, Small-Time Bully, The Castle of Order), an Invest (paying is the controller's
// choice), and a mandatory trait that needs a choice (Celestial Sword of the Scorpion's player, Thick Marsh's enemy card, Bayushi Makubesu's Followers, The Spider's Web's Weapon):
// those need a prompt that cannot be declined, which the engine has no shape for yet (issue #1533 remaining work).
public static class MandatoryTraits
{
    // "After [this card] enters play: ..." with nothing to choose.
    private static readonly Dictionary<string, int> EntryHonor = new(StringComparer.Ordinal)
    {
        ["nojima-entry"] = -1,
        ["ayumi-entry"] = -2,
        ["tsudoken-exp2-entry"] = -3,
        ["celestial-sword-crab-honor"] = 2,
        ["celestial-sword-crane-honor"] = 2,
        ["celestial-sword-lion-honor"] = 2,
        ["celestial-sword-mantis-honor"] = 2,
        ["celestial-sword-phoenix-honor"] = 2,
        ["celestial-sword-unicorn-honor"] = 2,
        ["ancestral-sword-hantei-honor"] = 2,
    };

    /// <summary>Akodo Shihiro: "Before (each time) another player's action resolves during a battle at Shihiro's battlefield: Give Shihiro +1F (until the turn ends)."</summary>
    public const string ShihiroBoost = "shihiro-boost";
    /// <summary>Matsu Rika: "Three times per turn, after your Bushido Virtue action resolves: Give this card +1F."</summary>
    public const string RikaBonus = "rika-bushido-virtue-bonus";

    public static bool Is(string abilityId) => EntryHonor.ContainsKey(abilityId) || abilityId is ShihiroBoost or RikaBonus;
    public static bool IsEntry(string abilityId) => EntryHonor.ContainsKey(abilityId);
    public static int EntryHonorChange(string abilityId) => EntryHonor[abilityId];
    public static IReadOnlyCollection<string> All => [.. EntryHonor.Keys, ShihiroBoost, RikaBonus];
}

public sealed partial class MatchEngine
{
    /// <summary>The trait is applied by the engine and never offered: from rules revision 6 (issue #1533). A game recorded before it took them as Reactions, and replays that way.</summary>
    private bool AppliedTrait(string abilityId) => _state.RulesRevision >= 6 && MandatoryTraits.Is(abilityId);

    // From ApplyMandatoryEntryEffects: every entry trait of the card that entered, each time it enters.
    private void ApplyMandatoryEntryTraits(int playerId, CardInstance card)
    {
        foreach (var id in (Definition(card).Abilities ?? []).Where(id => MandatoryTraits.IsEntry(id) && AppliedTrait(id)))
        {
            var change = MandatoryTraits.EntryHonorChange(id);
            GainHonor(playerId, change, Definition(card).Name, card);
            Emit("traitApplied", $"{Definition(card).Name}: {(change < 0 ? "lose" : "gain")} {Math.Abs(change)} Honor.", playerId, card.Id);
        }
    }

    // From RunAbilityEffects, before the action's own effects: Akodo Shihiro's +1F for every action another player takes during a battle at his battlefield.
    private void ApplyBeforeActionTraits(GameCommand command)
    {
        if (!AppliedTrait(MandatoryTraits.ShihiroBoost)) return;
        if (command.AbilityId is null || !AbilityCatalog.All.TryGetValue(command.AbilityId, out var acting) || !IsAction(acting)) return;
        foreach (var shihiro in _state.Cards.Values.Where(c => InPlay(c) && c.OwnerId != command.PlayerId && c.Zone == Zone.Battlefield && _state.CurrentBattleProvince == c.ProvinceIndex
                     && (Definition(c).Abilities ?? []).Contains(MandatoryTraits.ShihiroBoost)).OrderBy(c => c.Id, StringComparer.Ordinal).ToList())
        {
            ApplyModifier(shihiro, shihiro.Id, MandatoryTraits.ShihiroBoost, "Force", 1);
            Emit("traitApplied", $"{Definition(shihiro).Name}: +1F.", shihiro.OwnerId, shihiro.Id);
        }
    }

    // From FinishActionEffectTrackingCore, once an action has resolved: Matsu Rika's +1F after her controller's Bushido Virtue action, three times per turn.
    private void ApplyAfterActionTraits(string abilityId, int playerId, string? sourceId)
    {
        if (!AppliedTrait(MandatoryTraits.RikaBonus)) return;
        if (!AbilityCatalog.All.TryGetValue(abilityId, out var acting) || !IsAction(acting)) return;
        if (!ActionCarriesKeyword(acting, sourceId is null ? null : Card(sourceId), "Bushido Virtue")) return;
        var bonus = AbilityCatalog.All[MandatoryTraits.RikaBonus];
        foreach (var rika in _state.Cards.Values.Where(c => InPlay(c) && c.OwnerId == playerId && (Definition(c).Abilities ?? []).Contains(MandatoryTraits.RikaBonus))
                     .OrderBy(c => c.Id, StringComparer.Ordinal).ToList())
        {
            if (AbilityUseSpent(rika.AbilityUses, bonus, MandatoryTraits.RikaBonus)) continue;
            SpendAbilityUse(rika.AbilityUses, bonus, MandatoryTraits.RikaBonus);
            ApplyModifier(rika, rika.Id, MandatoryTraits.RikaBonus, "Force", 1);
            Emit("traitApplied", $"{Definition(rika).Name}: +1F.", playerId, rika.Id);
        }
    }
}
