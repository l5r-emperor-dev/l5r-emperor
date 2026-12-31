namespace L5R.Core;

// Issue #1726, Mendon: "When the Loyal Keyword will block an action from taking control of a personality", the player is asked whether to go on. The action stays legal, because its other effects still happen (The Shadow
// Dragon still gives Shinjo Min-Hee Ninja and Shadowlands), so the engine names the refusal on the option and a client asks before sending it. Nothing here changes what the action does:
// TransferUnitControl (EmperorMechB.cs) and RaiseWithYajinden (EmperorMechD.cs) refuse the change with the same LoyaltyAllowsControl and CopyRefusesControl read here. Unique and Singular are named
// too (Mendon: "probably rarer than loyal but still worth calling out to the player").
public static class ControlWarnings
{
    /// <summary>Which card an ability tries to change the control of, and to whom.</summary>
    internal enum Change { TakeTarget, TakeNonhumanTarget, GiveSource, GivePerformer }

    // Every ability that takes or gives control of a Personality. ControlWarningTests fails when an ability whose text does so is missing here.
    internal static readonly IReadOnlyDictionary<string, Change> Abilities = new Dictionary<string, Change>(StringComparer.Ordinal)
    {
        [EmperorMechBAbilities.ShadowDragonTake] = Change.TakeTarget,
        [EmperorMechBAbilities.DarkNagaBattle] = Change.TakeNonhumanTarget, // "If he is Nonhuman, take control of him"
        [EmperorMechBAbilities.SachinaTake] = Change.TakeTarget,
        [EmperorMechBAbilities.BlackMarketeering] = Change.TakeTarget,
        [EmperorMechBAbilities.GojuAsukaGive] = Change.GiveSource,
        [EmperorMechBAbilities.OnlyAShadow] = Change.GivePerformer,
        [EmperorMechDAbilities.YajindenRaise] = Change.TakeTarget,
        ["shadows-walk-take"] = Change.TakeTarget,
        [Wave827Abilities.PanKuTake] = Change.TakeTarget,
        [Wave827Abilities.KokujinDuel] = Change.TakeTarget, // only offered if Kokujin wins; a Loyal loser is destroyed without the offer
        [EffectPrimitiveFixtures.TakeUntilStraighten] = Change.TakeTarget
    };

    /// <summary>The refusal this command would meet, in the player's words, or null when no change of control is refused. <paramref name="options"/> are the player's current actions.</summary>
    public static string? For(GameCommand command, IEnumerable<ActionOption> options)
    {
        var chosen = new[] { command.TargetId, command.PerformerId, command.CardId }.Concat(command.CardIds ?? []).Concat((command.Selections ?? []).SelectMany(s => s.CardIds ?? []))
            .OfType<string>().ToArray();
        foreach (var option in options)
            if (option.ControlRefusals is { } refusals && option.Command is { } offered && offered.Type == command.Type && offered.CardId == command.CardId && offered.AbilityId == command.AbilityId)
                foreach (var id in chosen)
                    if (refusals.TryGetValue(id, out var refusal)) return refusal;
        return null;
    }
}

public sealed partial class MatchEngine
{
    private ActionOption[] WithControlRefusals(ActionOption[] options, int playerId)
    {
        for (var i = 0; i < options.Length; i++)
        {
            if (options[i] is not { Enabled: true } option) continue;
            var refusals = ControlRefusalsOf(option, playerId);
            if (SecondBattleRefusalsOf(option) is { } still) // issue #1796: no ability both moves a card to a battle and takes control of it
            {
                refusals ??= [];
                foreach (var (id, why) in still) refusals.TryAdd(id, why);
            }
            if (refusals is { Count: > 0 }) options[i] = option with { ControlRefusals = refusals };
        }
        return options;
    }

    /// <summary>Unique / Singular: a player who controls a copy (same title and experience level) cannot gain control of another. <paramref name="leaving"/>: a card that will be gone by then.</summary>
    private bool CopyRefusesControl(CardInstance card, int controllerId, string? leaving = null) => (Keyword(card, "Unique") || Keyword(card, "Singular"))
        && _state.Cards.Values.Any(c => c.Id != leaving && c.OwnerId == controllerId && InPlay(c) && Definition(c).Name == Definition(card).Name && ExperienceLevel(c) == ExperienceLevel(card));

    /// <summary>Why this player cannot gain control of this Personality, in <paramref name="viewerId"/>'s words, or null when nothing refuses it.</summary>
    private string? ControlRefusal(CardInstance card, PlayerState controller, int viewerId, string? leaving = null)
    {
        var (name, you) = (Definition(card).Name, controller.Id == viewerId);
        if (!LoyaltyAllowsControl(card, controller.Clan, controller.Id))
            return RecruitGateFor(card, controller.Id, controller.Clan, RecruitGateKind.ControlChange).RefuseReason is { } gate && gate != LoyalRecruitRefusal ? gate
                : $"{name} is Loyal to the {string.Join(" and ", ClanAlignments(card))} Clan.\nBecause of clan allegiance, {(you ? "you" : controller.Name)} cannot take control of this Personality.";
        return CopyRefusesControl(card, controller.Id, leaving)
            ? $"{name} is {(Keyword(card, "Unique") ? "Unique" : "Singular")}, and {(you ? "you already control" : controller.Name + " already controls")} a copy.\nBecause of that, {(you ? "you" : controller.Name)} cannot take control of this one."
            : null;
    }

    private Dictionary<string, string>? ControlRefusalsOf(ActionOption option, int playerId)
    {
        if (option.Command is not { } command) return null;
        // Kokujin won: each answer destroys one of the player's own Personalities to take control of the loser. Destroying the copy itself makes room for him. (A Loyal loser is never offered.)
        if (command.Type == Wave827Abilities.KokujinCommand)
            return command.TargetId is { } sacrifice && _state.PendingDuel is { } won && ControlRefusal(Card(won.ChallengedId), Player(playerId), playerId, sacrifice) is { } wasted
                ? new() { [sacrifice] = $"{wasted}\n{Definition(Card(sacrifice)).Name} would be destroyed for nothing." } : null;
        // Cross-Clan Wedding gives by a decision, not an ability: the Event's controller first, then the other player.
        var wedding = command.Type == Wave829Abilities.WeddingCommand
            || command.Type == "eventChoice" && command.CardId is { } eventId && Definition(Card(eventId)).Effect == Wave829Abilities.WeddingEffect;
        ControlWarnings.Change change = default;
        if (!wedding && (command.AbilityId is null || !ControlWarnings.Abilities.TryGetValue(command.AbilityId, out change))) return null;
        var gives = wedding || change is ControlWarnings.Change.GiveSource or ControlWarnings.Change.GivePerformer;
        string?[] ids = change switch
        {
            _ when wedding => [command.TargetId],
            ControlWarnings.Change.GiveSource => [command.CardId],
            ControlWarnings.Change.GivePerformer => [command.PerformerId],
            _ => [command.TargetId, .. option.TargetIds ?? [], .. (option.Slots ?? []).SelectMany(s => s.CardIds)]
        };
        var controller = Player(gives ? 1 - playerId : playerId);
        Dictionary<string, string>? refusals = null;
        foreach (var id in ids)
        {
            if (id is null || !_state.Cards.TryGetValue(id, out var card) || Definition(card).Type != CardType.Personality || card.OwnerId == controller.Id) continue;
            if (change == ControlWarnings.Change.TakeNonhumanTarget && !Keyword(card, "Nonhuman")) continue;
            if (ControlRefusal(card, controller, playerId) is not { } why) continue;
            (refusals ??= [])[id] = why + (wedding ? "\nThis choice will do nothing." : "\nAny costs are still paid, and the action's other effects still happen.");
        }
        return refusals;
    }
}
