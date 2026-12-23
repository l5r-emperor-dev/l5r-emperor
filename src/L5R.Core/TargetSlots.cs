namespace L5R.Core;

/// <summary>One independent target of a multi-target action (issue #336). An ability with Slots names its targets as an
/// ordered list instead of the single AbilityDefinition.Target: each slot has its own Category -- any category the single
/// Target accepts, or "player" for a chosen player -- its own Min..Max count ("one to three attachments" is Min 1, Max 3;
/// "up to three" is Min 0), and an optional TargetMustBe status. Slots are independent: each candidate is checked on its
/// own, exactly as it would be as the ability's only target, and the selection as a whole must satisfy every slot's count.
/// Label is the words a viewer shows for the slot. Performing: the cards of this slot PERFORM the action ("one or more of your performing Tacticians", Dislodge the
/// Foe -- Mendon: N Tacticians may be designated as performers) and are not its targets: no targeted-by-action reaction is offered for them, they are not the
/// primary target, and a lock on one of them bars the action.
///
/// Two timings (Mendon's ruling, issue #336: conditional sentences are independent, and a conditional follow-up is prompted only when its
/// condition holds). An UP-FRONT slot (Resolution null) is chosen with the command, before anything happens: Yoshitada's enemy Personality, the
/// up-to-three attachments. A CONDITIONAL FOLLOW-UP slot (Resolution set) is not part of the selection at all: it names a decision the engine
/// opens when the action RESOLVES, and only if its condition holds -- Yoshitada's "choose a player who gains or loses 2 Honor" after the bow, only
/// if he is dishonorable; Fear Me!'s only if he moved. The decision reuses the pending effect choice (EffectChoice.cs): the acting player is
/// offered each of Resolution.Options as one action, and the action then finishes exactly as any action does.</summary>
public sealed record TargetSlot(string Id, string Category, string Label, int Min = 1, int Max = 1, TargetStatus? MustBe = null,
    ConditionalChoice? Resolution = null, bool Performing = false)
{
    /// <summary>The same card may be chosen more than once: each choice is one share ("attach them to one or more of your Personalities", Suiteiru no Oni: a host named twice takes two Followers; emperor proxy pass, issue #492).</summary>
    public bool Repeatable { get; init; }
    /// <summary>The slot names a card only to pay a cost with (Isawa Koiso's Shugenja to destroy, his card to discard; issue #503): not a target of the action.</summary>
    public bool CostOnly { get; init; }
    /// <summary>A later slot that reads this one's selection (Suiteiru no Oni's hosts, excluding the Personality destroyed as the cost) is offered candidates against its DEFAULT
    /// choice only -- never a probed alternate. Unlike Dislodge the Foe's performers (issue #429, the ordinary case, every earlier candidate tried so a later slot's legal
    /// candidates are never hidden behind one arbitrary default), the effect here always uses the one card actually named, so widening the later slot's offer past that single
    /// card would offer a choice (e.g. the Personality who could be destroyed) that is only ever legal against a target no one submitted.</summary>
    public bool ProbeDefaultOnlyForLaterSlots { get; init; }
    /// <summary>P25 (issue #723): a predicate over the cards chosen for this slot and every earlier card slot, in order ("two Personalities that do not share a Clan alignment"). It runs after the per-slot
    /// checks, refuses the whole selection with <see cref="CrossConstraintReason"/> when it returns false, and also filters the candidates this slot offers (a candidate is offered while some legal earlier
    /// selection satisfies it). It is not part of the saved game: it lives on the ability's definition, like the slot itself.</summary>
    public Func<MatchEngine, IReadOnlyList<CardInstance>, bool>? CrossConstraint { get; init; }
    /// <summary>The words shown when <see cref="CrossConstraint"/> refuses a selection.</summary>
    public string? CrossConstraintReason { get; init; }
    /// <summary>Issue #1536: this slot's legal cards depend on the one card chosen for the earlier slot named here ("another Personality of the same player's, at a different location"; Suiteiru no
    /// Oni's hosts, never the Personality destroyed). The offer then carries, for each candidate of that slot, the cards of this one that are legal beside it
    /// (<see cref="TargetSlotOption.NarrowedCandidates"/>), so a viewer never lets a pair be confirmed that the engine refuses.</summary>
    public string? NarrowedBy { get; init; }
    /// <summary>Issue #1600: the cards chosen for this slot share a budget ("one or two Personalities whose total Chi is lower than or equal to your Duelist's Chi", Final Confrontation): each counts
    /// <see cref="TotalWeight"/> towards a total that may not exceed <see cref="TotalLimit"/> (read from the command, so from its performer). The offer carries each candidate's weight and the limit
    /// (<see cref="TargetSlotOption.Weights"/>, <see cref="TargetSlotOption.MaxTotal"/>) so a viewer never lets a set be confirmed that the engine refuses. The ability still validates the total.</summary>
    public Func<MatchEngine, CardInstance, int>? TotalWeight { get; init; }
    public Func<MatchEngine, GameCommand, int?>? TotalLimit { get; init; }
    public bool IsPlayer => Category == TargetSlotKinds.Player;
    /// <summary>The slot names a Province (either player's, face-up or face-down) rather than a card or a player (Benediction, issue #699): its selection is a province owner and index.</summary>
    public bool IsProvince => Category == TargetSlotKinds.Province;
    /// <summary>A province slot printed "one of your Provinces" (The Inevitable Grasp of Conquest, issue #833): only the acting player's own Provinces are offered, so the default selection is always a legal one for either seat.</summary>
    public bool OwnProvincesOnly { get; init; }
    public bool AtResolution => Resolution is not null;
}

public static class TargetSlotKinds
{
    public const string Card = "card";
    public const string Player = "player";
    /// <summary>A Province of either player (issue #699, Benediction): the selection is SlotSelection.ProvinceOwner and SlotSelection.Province; the slot's Category is this same word.</summary>
    public const string Province = "province";
    public const string FollowUp = "follow-up";
}

/// <summary>What the acting player chose for one slot: the cards, or -- for a "player" slot -- the player.</summary>
public sealed record SlotSelection(string Slot, string[]? CardIds = null, int? PlayerId = null, int? ProvinceOwner = null, int? Province = null);

/// <summary>One Province a province slot may name: whose it is and its index. Face-up or face-down is read from the view, never decided here.</summary>
public sealed record ProvinceSlotChoice(int Owner, int Index);

/// <summary>One slot as offered to the acting player: its counts and every legal candidate. Kind is "card" (CardIds holds the
/// legal cards, each checked on its own), "player" (PlayerIds holds the legal players) or "follow-up". Timing "up-front" slots are answered in
/// the command's Selections; Timing "at-resolution" slots (Kind "follow-up", Min 0, Max 0) are NOT: Condition names when the engine will ask
/// (BranchCondition) and OptionLabels lists what the acting player will then be offered, so a viewer can say so beforehand.
/// PlaceKeys (issue #1448): set when every card chosen across the slots that carry them must stand at one place (Dislodge the Foe's Tacticians and the Personality opposing
/// them, ValidatePerformersTogether): each candidate's place, as an opaque key. Cards whose keys differ can never be chosen together, so a viewer narrows the later choices to
/// the place of the first card chosen without re-deriving the rule.
/// NarrowedBy and NarrowedCandidates (issue #1536): set when this slot's legal cards depend on the one card chosen for the earlier slot NarrowedBy. NarrowedCandidates maps each candidate
/// of that slot to the cards of this one that are legal beside it; once that card is chosen, a viewer offers only those (CardIds stays every card legal beside some choice).
/// Weights and MaxTotal (issue #1600): set when the cards chosen for this slot share a budget (Final Confrontation's total Chi): each candidate's weight, and the most the chosen weights may add up to.
/// A viewer offers a further card only while it still fits.</summary>
public sealed record TargetSlotOption(string Slot, string Label, string Kind, int Min, int Max, string[] CardIds, int[] PlayerIds,
    string Timing = TargetSlotTimings.UpFront, string? Condition = null, string[]? OptionLabels = null, ProvinceSlotChoice[]? ProvinceChoices = null, bool NotPrimary = false,
    Dictionary<string, string>? PlaceKeys = null, string? NarrowedBy = null, Dictionary<string, string[]>? NarrowedCandidates = null,
    Dictionary<string, int>? Weights = null, int? MaxTotal = null);

public static class TargetSlotTimings
{
    public const string UpFront = "up-front";
    public const string AtResolution = "at-resolution";
}

public sealed partial class MatchEngine
{
    // The card a normalised command carries in TargetId: the first card of the first card slot. Every reader written for a
    // single-target action (Akodo Kakihara's "targets him", the before-action window, the targeting traits) then sees the
    // primary target of a multi-target one without knowing about slots; a reader that must see all of them uses ActionTargetIds.
    private static string? PrimarySlotCardId(AbilityDefinition ability, SlotSelection[]? selections)
    {
        foreach (var slot in ability.Slots ?? [])
            if (!slot.IsPlayer && !slot.Performing && !slot.CostOnly && selections?.FirstOrDefault(s => s.Slot == slot.Id)?.CardIds is { Length: > 0 } ids) return ids[0];
        return null;
    }

    // Issue #1502: abilities that named their cards on TargetId or CardIds before they became a slot. A command of that shape (a recorded game, an older client) is read as the
    // same choice in the slot, so it is accepted and does exactly what it did; one that uses both shapes is left as it is and refused.
    private static readonly Dictionary<string, string> FormerCardIdsAbilities = new(StringComparer.Ordinal) { ["kyuden-hida-exp-scouts"] = "personalities" };

    private static GameCommand NormalizeSlotCommand(GameCommand command)
    {
        if (command.AbilityId is not null && command.Selections is null && FormerCardIdsAbilities.TryGetValue(command.AbilityId, out var formerSlot)
            && (command.TargetId is null) != (command.CardIds is null or { Length: 0 }))
            command = command with { TargetId = null, CardIds = null, Selections = [new(formerSlot, command.CardIds is { Length: > 0 } ids ? ids : [command.TargetId!])] };
        if (command.TargetId is not null || command.AbilityId is null || !AbilityCatalog.All.TryGetValue(command.AbilityId, out var ability) || ability.Slots is null) return command;
        return PrimarySlotCardId(ability, command.Selections) is { } primary ? command with { TargetId = primary } : command;
    }

    // The cards chosen for a slot, in the order chosen (empty when the slot was left empty), and the chosen player.
    private IEnumerable<CardInstance> SlotCards(GameCommand command, string slot) =>
        (command.Selections?.FirstOrDefault(s => s.Slot == slot)?.CardIds ?? []).Select(id => Card(id));
    private static int? SlotPlayer(GameCommand command, string slot) => command.Selections?.FirstOrDefault(s => s.Slot == slot)?.PlayerId;

    // Every card a slot could name: all the cards in play, the acting player's own hand (a private zone the opponent's slot
    // never lists) and every public discard pile. Whether a candidate is legal is decided by ValidateSlotCard, never here.
    // A face-up province card is public too (The Moon's Imperative, The Shadow's Embrace pass issue #476 batch 6: "face-up Personalities in provinces").
    private IEnumerable<CardInstance> SlotCandidateCards(int playerId) =>
        _state.Cards.Values.Where(c => InPlay(c) || c.OwnerId == playerId && c.Zone == Zone.Hand || c.Zone is Zone.FateDiscard or Zone.DynastyDiscard or Zone.Dead || c.Zone == Zone.Province && c.FaceUp || c.Zone == Zone.Underneath && (c.FaceUp || c.OwnerId == playerId) /* issue #503: The New Foundries' Spells, public; P21: a face-down under-card is private to its owner */)
            .OrderBy(c => c.Id, StringComparer.Ordinal);

    // ValidateAbility's arm for a multi-target ability: the whole selection, slot by slot.
    private void ValidateSlots(GameCommand command, AbilityDefinition ability)
    {
        var slots = ability.Slots!;
        var selections = command.Selections ?? [];
        Require(command.CardIds is null or { Length: 0 } && command.TargetPlayerId is null, "A multi-target action carries its targets in its selections.");
        Require(selections.Select(s => s.Slot).Distinct().Count() == selections.Length && selections.All(s => slots.Any(x => x.Id == s.Slot)), "Choose each target once, for a target this action has.");
        Require(command.TargetId is null || command.TargetId == PrimarySlotCardId(ability, selections), "This action's target must be the first card chosen.");
        foreach (var slot in slots)
        {
            var selection = selections.FirstOrDefault(s => s.Slot == slot.Id);
            // A conditional follow-up is decided at resolution, never in the command.
            if (slot.AtResolution) { Require(selection is null, $"{slot.Label}: this is decided when the action resolves, not chosen now."); continue; }
            if (slot.IsPlayer)
            {
                Require(selection?.CardIds is null or { Length: 0 }, $"{slot.Label}: choose a player, not cards.");
                var count = selection?.PlayerId is null ? 0 : 1;
                Require(count >= slot.Min && count <= slot.Max, $"{slot.Label}: choose a player.");
                Require(selection?.PlayerId is null or 0 or 1, $"{slot.Label}: choose a real player.");
                continue;
            }
            if (slot.IsProvince)
            {
                Require(selection?.CardIds is null or { Length: 0 } && selection?.PlayerId is null, $"{slot.Label}: choose a province, not cards or a player.");
                Require(selection?.ProvinceOwner is not null && selection.Province is not null, $"{slot.Label}: choose a province.");
                Require(ProvinceSlotLegal(selection!.ProvinceOwner!.Value, selection.Province!.Value), $"{slot.Label}: choose a province that has not been destroyed.");
                continue;
            }
            var ids = selection?.CardIds ?? [];
            Require(selection?.PlayerId is null && selection?.ProvinceOwner is null && selection?.Province is null, $"{slot.Label}: choose cards, not a player or a province.");
            Require(ids.Length >= slot.Min && ids.Length <= slot.Max, slot.Min == slot.Max ? $"{slot.Label}: choose exactly {slot.Min}."
                : $"{slot.Label}: choose {slot.Min} to {slot.Max}.");
            Require(slot.Repeatable || ids.Distinct().Count() == ids.Length, $"{slot.Label}: choose different cards.");
            foreach (var id in ids) ValidateSlotCard(command, ability, slot, id);
        }
        // P25: a slot's cross-constraint, over the cards of that slot and every earlier card slot.
        if (slots.Any(s => s.CrossConstraint is not null))
        {
            var chosenCards = new List<CardInstance>();
            foreach (var slot in slots.Where(s => !s.IsPlayer && !s.IsProvince && !s.AtResolution))
            {
                chosenCards.AddRange(SlotCards(command, slot.Id));
                if (slot.CrossConstraint is { } constraint) Require(constraint(this, chosenCards), slot.CrossConstraintReason ?? $"{slot.Label}: that choice may not be made with the earlier ones.");
            }
        }
        // Dislodge the Foe: every performing Tactician stands at the SAME battlefield, and the one Personality they oppose stands there too.
        if (ability is { Move.MovesPerformingSlot: true }) ValidatePerformersTogether(command, ability);
    }

    // A province slot's candidate: a real, undestroyed province of either player.
    private bool ProvinceSlotLegal(int owner, int index) =>
        owner is 0 or 1 && _state.Players.FirstOrDefault(p => p.Id == owner) is { } holder && holder.Provinces.Any(p => p.Index == index && !p.Destroyed);

    // Every province a province slot offers: either player's undestroyed one, face-up or face-down alike (the viewer says which; nothing hidden is named here).
    private ProvinceSlotChoice[] ProvinceSlotChoices() =>
        _state.Players.OrderBy(p => p.Id).SelectMany(p => p.Provinces.Where(x => !x.Destroyed).OrderBy(x => x.Index).Select(x => new ProvinceSlotChoice(p.Id, x.Index))).ToArray();

    // The cards of the ability's performing slot(s), in the order chosen.
    private IEnumerable<CardInstance> PerformingSlotCards(GameCommand command, AbilityDefinition ability) =>
        (ability.Slots ?? []).Where(s => s.Performing).SelectMany(s => SlotCards(command, s.Id));

    // The place ValidatePerformersTogether compares (issue #1448): a battlefield by its index; a card anywhere else stands with no one, so its key is its own.
    private string TogetherPlaceKey(string cardId) => Card(cardId) is { Zone: Zone.Battlefield, ProvinceIndex: { } at } ? "battlefield:" + at : "alone:" + cardId;

    private void ValidatePerformersTogether(GameCommand command, AbilityDefinition ability)
    {
        var performers = PerformingSlotCards(command, ability).ToArray();
        if (performers.Length == 0) return;
        Require(performers.All(c => c.Zone == Zone.Battlefield && c.ProvinceIndex == performers[0].ProvinceIndex), "The performing Personalities must all stand at the same battlefield.");
        foreach (var target in (ability.Slots ?? []).Where(s => !s.Performing && !s.IsPlayer && !s.AtResolution).SelectMany(s => SlotCards(command, s.Id)))
            Require(target.Zone == Zone.Battlefield && target.ProvinceIndex == performers[0].ProvinceIndex, "The opposing Personality must stand where the performing Personalities do.");
    }

    // One candidate of one slot, judged exactly as the ability's single Target of that category would be: the same
    // ValidateAbility, run for a copy of the ability whose Target is the slot's category. Its target check is the only new
    // work; the payment step is skipped (the whole command is priced once, by the caller).
    private void ValidateSlotCard(GameCommand command, AbilityDefinition ability, TargetSlot slot, string cardId)
    {
        if (SlotCardRejection(command, ability, slot, cardId) is { } why) throw new RuleViolation(why);
    }

    // ValidateSlotCard's reason as a value (null when the candidate is legal), for the listing, which judges every candidate of every slot.
    private string? SlotCardRejection(GameCommand command, AbilityDefinition ability, TargetSlot slot, string cardId)
    {
        if (!_state.Cards.ContainsKey(cardId)) return "Unknown card.";
        // The selections stay on the command: a category that compares a candidate with the cards another slot holds (Dislodge the Foe's opposing Personality) reads them.
        return TryValidateAbility(command with { TargetId = cardId },
            ability with { Target = slot.Category, Slots = null, TargetMustBe = slot.MustBe, RequireNoAttachments = false });
    }

    // The slots of a multi-target ability as the acting player is offered them, and the command that takes the first legal
    // choice everywhere (up to each slot's Min) -- null when some slot has too few legal candidates, with the first reason a
    // candidate was refused (or the slot's own shortfall) in Error.
    private (TargetSlotOption[] Options, GameCommand? Default, string? Error) BuildSlotOffer(GameCommand prototype, AbilityDefinition ability)
    {
        var options = new List<TargetSlotOption>(); var chosen = new List<SlotSelection>(); var complete = true;
        // Each earlier card slot's own legal candidates, for the probes below.
        var offered = new List<(string Slot, string[] Candidates)>();
        // Why candidates were refused, most common first: a refusal every candidate shares (the action's timing, its source
        // or its performer) is the reason the whole action is unavailable, and outnumbers any one candidate's own.
        var refusals = new Dictionary<string, int>();
        foreach (var slot in ability.Slots!)
        {
            if (slot.AtResolution)
            {
                options.Add(new(slot.Id, slot.Label, TargetSlotKinds.FollowUp, 0, 0, [], [], TargetSlotTimings.AtResolution, slot.Resolution!.Condition, slot.Resolution.Options.Select(o => o.Label).ToArray()));
                continue;
            }
            if (slot.IsPlayer)
            {
                options.Add(new(slot.Id, slot.Label, TargetSlotKinds.Player, slot.Min, slot.Max, [], [0, 1]));
                if (slot.Min > 0) chosen.Add(new(slot.Id, PlayerId: prototype.PlayerId));
                continue;
            }
            if (slot.IsProvince)
            {
                var provinces = ProvinceSlotChoices();
                if (slot.OwnProvincesOnly) provinces = provinces.Where(p => p.Owner == prototype.PlayerId).ToArray();
                options.Add(new(slot.Id, slot.Label, TargetSlotKinds.Province, slot.Min, slot.Max, [], [], ProvinceChoices: provinces));
                if (provinces.Length < slot.Min) complete = false;
                else if (slot.Min > 0) chosen.Add(new(slot.Id, ProvinceOwner: provinces[0].Owner, Province: provinces[0].Index));
                continue;
            }
            var legal = new List<string>();
            // A category that compares a candidate with another slot's cards (Dislodge the Foe's opposing Personality, judged
            // against where the chosen Tacticians stand) would otherwise be judged against the DEFAULT earlier selection only,
            // hiding every candidate that is legal beside a different one. Each earlier choice is probed, so a candidate is
            // offered when some legal earlier selection admits it; the combination itself is still validated on submission.
            var probes = SlotProbes(prototype, chosen, offered);
            var firstProbe = new Dictionary<string, int>(StringComparer.Ordinal); // P25: the first probe (earlier selection) under which a candidate satisfies the slot's cross-constraint
            foreach (var candidate in SlotCandidateCards(prototype.PlayerId))
            {
                string? refused = null;
                for (var probeIndex = 0; probeIndex < probes.Length; probeIndex++)
                {
                    var probe = probes[probeIndex];
                    if (SlotCardRejection(probe, ability, slot, candidate.Id) is { } why) { refused ??= why; continue; }
                    try
                    {
                        if (slot.CrossConstraint is { } cross && !cross(this, [.. (probe.Selections ?? []).SelectMany(s => s.CardIds ?? []).Select(Card), candidate]))
                        { refused ??= slot.CrossConstraintReason ?? $"{slot.Label}: that choice may not be made with the earlier ones."; continue; }
                        refused = null; firstProbe[candidate.Id] = probeIndex; break;
                    }
                    catch (RuleViolation e) { refused ??= e.Message; }
                }
                if (refused is null) legal.Add(candidate.Id);
                else refusals[refused] = refusals.GetValueOrDefault(refused) + 1;
            }
            var narrowed = slot.NarrowedBy is { } earlierSlot && options.FirstOrDefault(o => o.Slot == earlierSlot) is { Kind: TargetSlotKinds.Card } earlier
                ? NarrowedSlotCandidates(prototype, ability, slot, chosen, earlier, legal) : null;
            options.Add(new(slot.Id, slot.Label, TargetSlotKinds.Card, slot.Min, slot.Max, legal.ToArray(), [], NotPrimary: slot.Performing || slot.CostOnly,
                PlaceKeys: ability is { Move.MovesPerformingSlot: true } ? legal.ToDictionary(id => id, TogetherPlaceKey) : null,
                NarrowedBy: narrowed is null ? null : slot.NarrowedBy, NarrowedCandidates: narrowed,
                Weights: slot is { TotalWeight: { } weight, TotalLimit: { } } ? legal.ToDictionary(id => id, id => weight(this, Card(id)), StringComparer.Ordinal) : null,
                MaxTotal: slot.TotalLimit?.Invoke(this, prototype)));
            if (!slot.ProbeDefaultOnlyForLaterSlots) offered.Add((slot.Id, legal.ToArray()));
            if (legal.Count < slot.Min) complete = false;
            else if (slot.Min > 0)
            {
                // Two independent slots drawing from the same candidate pool (Sudden Movement's "first"/"second", each any
                // Personality with a partner) must not default to the SAME card for both: that default would fail the
                // ability's own distinctness rule even though other, genuinely legal combinations exist. Prefer a candidate
                // no earlier up-front slot already picked; only repeat one when the slot has no other legal candidate left
                // (Repeatable slots, e.g. Suiteiru no Oni's hosts, still take the plain first-legal default).
                // P25: a slot with a cross-constraint defaults to a candidate that satisfies it beside the default earlier choice, or else beside the first earlier choice that admits one.
                if (slot.CrossConstraint is not null && legal.Count > 0 && !legal.Any(id => firstProbe.GetValueOrDefault(id, -1) == 0))
                {
                    var best = legal.Min(id => firstProbe.GetValueOrDefault(id, int.MaxValue));
                    if (best < probes.Length) { chosen = (probes[best].Selections ?? []).ToList(); legal = legal.Where(id => firstProbe.GetValueOrDefault(id, -1) == best).ToList(); }
                }
                else if (slot.CrossConstraint is not null) legal = legal.Where(id => firstProbe.GetValueOrDefault(id, -1) == 0).ToList();
                var alreadyChosen = chosen.SelectMany(c => c.CardIds ?? []).ToHashSet(StringComparer.Ordinal);
                var distinct = legal.Where(id => !alreadyChosen.Contains(id)).ToArray();
                chosen.Add(new(slot.Id, distinct.Length >= slot.Min ? distinct.Take(slot.Min).ToArray() : legal.Take(slot.Min).ToArray()));
            }
        }
        var error = refusals.Count == 0 ? null : refusals.OrderByDescending(r => r.Value).First().Key;
        if (!complete) return (options.ToArray(), null, error ?? "No legal target.");
        return (options.ToArray(), NormalizeSlotCommand(prototype with { Selections = chosen.ToArray() }), null);
    }

    // Issue #1536: for each candidate of the earlier slot, the cards of this slot that are legal beside it, judged as the submission is (the slot's own check and its cross-constraint, with
    // that card as the earlier slot's whole selection). The pool is this slot's offered cards plus the earlier slot's: a card left out of the offer only because the default earlier choice
    // excluded it (Suiteiru no Oni's default Personality to destroy, as a host) is legal beside another choice.
    private Dictionary<string, string[]> NarrowedSlotCandidates(GameCommand prototype, AbilityDefinition ability, TargetSlot slot, List<SlotSelection> chosen, TargetSlotOption earlier, IReadOnlyCollection<string> legal)
    {
        var pool = legal.Concat(earlier.CardIds).Distinct(StringComparer.Ordinal).ToArray();
        var map = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var pick in earlier.CardIds)
        {
            var selections = chosen.Any(c => c.Slot == earlier.Slot) ? chosen.Select(c => c.Slot == earlier.Slot ? c with { CardIds = [pick] } : c).ToArray() : [.. chosen, new SlotSelection(earlier.Slot, [pick])];
            var probe = prototype with { Selections = selections };
            map[pick] = pool.Where(id => SlotCardRejection(probe, ability, slot, id) is null && CrossConstraintHolds(slot, selections, id)).ToArray();
        }
        return map;
    }

    private bool CrossConstraintHolds(TargetSlot slot, SlotSelection[] earlier, string candidate)
    {
        if (slot.CrossConstraint is not { } cross) return true;
        try { return cross(this, [.. earlier.SelectMany(s => s.CardIds ?? []).Select(Card), Card(candidate)]); }
        catch (RuleViolation) { return false; }
    }

    // The default selection, plus one variant per alternative single choice of each earlier card slot. Bounded: a table with many
    // candidates is probed against a capped number of variants, the default always among them.
    private static GameCommand[] SlotProbes(GameCommand prototype, List<SlotSelection> chosen, List<(string Slot, string[] Candidates)> offered)
    {
        const int limit = 48;
        var probes = new List<GameCommand> { prototype with { Selections = chosen.ToArray() } };
        foreach (var (slotId, candidates) in offered)
        {
            var current = chosen.FirstOrDefault(c => c.Slot == slotId);
            if (current?.CardIds is null) continue;
            foreach (var candidate in candidates)
            {
                if (current.CardIds.Contains(candidate, StringComparer.Ordinal)) continue;
                if (probes.Count >= limit) return probes.ToArray();
                probes.Add(prototype with { Selections = chosen.Select(c => c.Slot == slotId ? c with { CardIds = [candidate] } : c).ToArray() });
            }
        }
        return probes.ToArray();
    }

    // AbilityActions' entry for a multi-target ability: one option whose Slots carry every legal candidate and whose Command
    // is the default selection (so a viewer that has no slot picker still submits a complete, legal command).
    private ActionOption SlotAbilityOption(GameCommand prototype, AbilityDefinition ability, string label, string? sourceId)
    {
        var (options, defaultCommand, error) = BuildSlotOffer(prototype, ability);
        if (defaultCommand is null) return new("useAbility", label, false, error ?? "No legal target.", prototype, sourceId, Slots: options, MoveTo: ability.Move?.Destination);
        // Mutual Support's default is a pair with different Clans (issue #622, TfStrategiesB.cs); issue #503: an aggregate condition's default (EmperorP6.cs).
        defaultCommand = TfStrategiesBDefaultSelection(defaultCommand, ability, options) ?? defaultCommand;
        defaultCommand = EmperorP6DefaultSelection(defaultCommand, ability, options) ?? defaultCommand;
        defaultCommand = Wave741DefaultAmount(defaultCommand) ?? defaultCommand;
        var quote = QuoteAbilityGold(defaultCommand);
        defaultCommand = defaultCommand with { SourceIds = quote is null ? [] : quote.Payments.FirstOrDefault()?.SourceIds };
        if (TryValidateAbility(defaultCommand) is { } defaultRefusal)
        {
            // The first-legal default can be an illegal pair even though a legal one exists (Iuchi Karasu at home with one other Personality at home and one at the battlefield: his first two
            // candidates share a location). Offer the action enabled with the first legal single-slot variant of the default rather than disabled with a legal selection on the table.
            if (LegalSlotVariant(defaultCommand, options) is { } variant)
            {
                var variantQuote = QuoteAbilityGold(variant);
                return new("useAbility", label, true, null, variant with { SourceIds = variantQuote is null ? [] : variantQuote.Payments.FirstOrDefault()?.SourceIds }, sourceId, Gold: variantQuote, Slots: options, MoveTo: ability.Move?.Destination, Attack: AttackCue(variant));
            }
            return new("useAbility", label, false, defaultRefusal, defaultCommand, sourceId, Gold: quote, Slots: options, MoveTo: ability.Move?.Destination);
        }
        // Issue #1666: an action that ends in an Attack (Power of Strength) shows its Attack tab while its targets are chosen; the destruction symbol waits for the chosen targets.
        return new("useAbility", label, true, null, defaultCommand, sourceId, Gold: quote, Slots: options, MoveTo: ability.Move?.Destination, Attack: AttackCue(defaultCommand)); // issue #1448: where the moved cards go, for the viewer's last step
    }

    private GameCommand? LegalSlotVariant(GameCommand command, TargetSlotOption[] options)
    {
        var tried = 0;
        foreach (var chosen in command.Selections ?? [])
        {
            if (chosen.CardIds is not { Length: 1 } || options.FirstOrDefault(o => o.Slot == chosen.Slot) is not { Kind: TargetSlotKinds.Card } offered) continue;
            foreach (var candidate in offered.CardIds)
            {
                if (candidate == chosen.CardIds[0] || ++tried > 64) continue;
                var variant = command with { Selections = command.Selections!.Select(c => c.Slot == chosen.Slot ? c with { CardIds = [candidate] } : c).ToArray() };
                var variantQuote = QuoteAbilityGold(variant);
                variant = variant with { SourceIds = variantQuote is null ? [] : variantQuote.Payments.FirstOrDefault()?.SourceIds };
                if (TryValidateAbility(variant) is null) return variant;
            }
        }
        return null;
    }
}
