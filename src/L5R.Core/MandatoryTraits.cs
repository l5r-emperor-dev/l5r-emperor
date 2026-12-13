namespace L5R.Core;

// Issue #1533, Mendon's ruling (2026-12-12): "If a trait doesn't say 'may' it is not optional." A trait triggers like a Reaction but is not one (R4, TraitReactions), and one that
// prints no "may" and asks nothing of its controller is applied by the engine when its trigger happens; it is never offered, and a command to use it is refused. The abilities
// keep their catalogue entries (labels, ability regions, copy rules) and their own execution text below is the same as the Reaction case it replaces.
//
// Not here (still offered as before): a trait that says "may" (Daigotsu Aya, Kyuden Otomo, Never Safe, Small-Time Bully, The Castle of Order, The Spider's Web) and an Invest (paying is the
// controller's choice). A mandatory trait that needs a choice is offered, but may not be passed while it can be used (WithChoice below, issue #1538).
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

    // Issue #1538: a trait without "may" that needs a choice from its controller. It is still offered in its window with its own pickers, but while it can be used the controller may not pass
    // the window (nor finish announcing, nor skip it once announced). With no legal choice it is not offered, the window may be passed, and the trait does not resolve (Mendon, 2026-12-13).
    private static readonly HashSet<string> WithChoice = new(StringComparer.Ordinal)
    {
        "celestial-sword-scorpion-lose",                                // "After this card enters play: Choose a player. He loses 2 Honor."
        "thick-marsh-entry",                                            // "After this card enters play: Choose and bow an enemy card at the current battlefield."
        "makubesu-create",                                              // "After Makubesu enters play: Create two 1F Followers and attach them to one or two of your Personalities."
        "tf-band-brothers-create",                                      // "After this Follower enters play, target one or two of your Personalities. Create and attach a 1F Ronin Follower to each of them."
        "proxy677-shard-create",                                        // "After this Item enters play, lose 2 Honor, create three 1F ... Followers, and attach them to your Personalities."
        "proxy677-kaxt-create-home", "proxy677-kaxt-create-battle",     // Goju Kaxt: "... create a 4F/3C/0PH Ninja Personality with your Clan Alignment at any location."
        "w734-hantei-search",                                           // Hantei XVI: "After Hantei XVI enters play, search ... for a non-Unique Political Strategy." (Mendon: a card must be taken when one qualifies)
        "wlpt-shaocheng-turn",                                          // Iuchi Shaocheng: "After Shaocheng enters play: Turn a card in a province face-up. ..."
        "w732-sengmai-kiho",                                            // Sengmai: "After Sengmai enters play, put a Kiho in your discard pile into your hand."
        "pe-ivory-discard",                                             // The Ivory Sword: "... His controller chooses and discards a card."
        "words-of-consecration-honor",                                  // "After you Equip this Spell, if this Shugenja is Air, a target player gains or loses 1 Honor."
    };

    public static bool NeedsChoice(string? abilityId) => abilityId is not null && WithChoice.Contains(abilityId);
    public static IReadOnlyCollection<string> AllWithChoice => WithChoice;
    public const string PassBarred = "is not optional: resolve it before passing.";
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

    // Issue #1538: the trait without "may" that this player must still use in the open window (an enabled offer of it, or of announcing it), or null.
    private ActionOption? OwedMandatoryTrait(IEnumerable<ActionOption> options) => _state.RulesRevision < 7 ? null
        : options.FirstOrDefault(o => o.Enabled && o.Type is "useAbility" or "reactionAnnounce" && MandatoryTraits.NeedsChoice(o.Command?.AbilityId));

    private static bool PassesWindow(string type) => type is "declineReaction" or "pass" or "reactionAnnounceDone";

    private string OwedTraitReason(ActionOption owed) =>
        $"{(owed.CardId is { } id && _state.Cards.TryGetValue(id, out var card) ? Definition(card).Name : AbilityCatalog.All[owed.Command!.AbilityId!].Label)} {MandatoryTraits.PassBarred}";

    // QueryScope: the pass (or "No Reactions" / "skip") of a window holding an owed trait is listed, disabled, with the reason.
    private ActionOption[] WithMandatoryTraitPasses(ActionOption[] options)
    {
        if (OwedMandatoryTrait(options) is not { } owed) return options;
        var reason = OwedTraitReason(owed);
        return options.Select(o => o.Enabled && PassesWindow(o.Type) ? o with { Enabled = false, Reason = reason } : o).ToArray();
    }

    // ExecuteOne: a pass of such a window is refused. Only a player who holds a card printing one of these traits is queried.
    private string? MandatoryTraitPassRefusal(GameCommand command)
    {
        if (_state.RulesRevision < 7 || !PassesWindow(command.Type)) return null;
        if (!_state.Cards.Values.Any(c => c.OwnerId == command.PlayerId && (Definition(c).Abilities ?? []).Any(MandatoryTraits.NeedsChoice))) return null;
        return OwedMandatoryTrait(QueryActions(command.PlayerId)) is { } owed ? OwedTraitReason(owed) : null;
    }
}
