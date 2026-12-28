namespace L5R.Core;

// Issue #1726, Mendon: "When the Loyal Keyword will block an action from taking control of a personality", the player is asked whether to go on. The action stays legal, because its other effects still happen (The Shadow
// Dragon still gives Shinjo Min-Hee Ninja and Shadowlands), so the engine names the refusal on the option and a client asks before sending it. Nothing here changes what the action does:
// TransferUnitControl (EmperorMechB.cs) and RaiseWithYajinden (EmperorMechD.cs) refuse the change with the same LoyaltyAllowsControl read here.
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
            if (options[i] is { Enabled: true } option && ControlRefusalsOf(option, playerId) is { Count: > 0 } refusals) options[i] = option with { ControlRefusals = refusals };
        return options;
    }

    private Dictionary<string, string>? ControlRefusalsOf(ActionOption option, int playerId)
    {
        if (option.Command is not { } command) return null;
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
            if (LoyaltyAllowsControl(card, controller.Clan, controller.Id)) continue;
            var who = controller.Id == playerId ? "you" : controller.Name;
            var why = RecruitGateFor(card, controller.Id, controller.Clan, RecruitGateKind.ControlChange).RefuseReason is { } gate && gate != LoyalRecruitRefusal ? gate
                : $"{Definition(card).Name} is Loyal to the {string.Join(" and ", ClanAlignments(card))} Clan.\nBecause of clan allegiance, {who} cannot take control of this Personality.";
            (refusals ??= [])[id] = why + (wedding ? "\nThis choice will do nothing." : "\nAny costs are still paid, and the action's other effects still happen.");
        }
        return refusals;
    }
}
