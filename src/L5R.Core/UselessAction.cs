using System.Text.Json;
using System.Text.Json.Nodes;

namespace L5R.Core;

// "Stop bots from playing actions that have no effect" (Mendon, issue #1816): whether an action would change nothing, found by taking it on a copy of the match rather than by reading its text, so it
// holds for every card. What the action itself spends or records is not a change: the card played, its use, a bow or an Honor loss of its player's, priority, the log. Anything else that differs, a
// field nobody listed here included, counts as an effect, so the answer errs towards letting the action be played.
public sealed partial class MatchEngine
{
    // Records of an action having been taken, which every action writes.
    private static readonly string[] ActionBookkeeping = [nameof(MatchState.Version), nameof(MatchState.PriorityPlayerId), nameof(MatchState.ConsecutivePasses), nameof(MatchState.Events), nameof(MatchState.LastResolvedAction),
        nameof(MatchState.BattleActions), nameof(MatchState.DishonoredDuringAction), nameof(MatchState.ReactionsTakenThisTrigger), nameof(MatchState.UnlimitedUses)];
    private static readonly string[] CardBookkeeping = [nameof(CardInstance.AbilityUses), nameof(CardInstance.EnteredPlayTurn)]; // a card that enters play changes zone as well
    private static readonly string[] PlayerBookkeeping = [nameof(PlayerState.AbilityUses), nameof(PlayerState.BattleActionTitles), nameof(PlayerState.BattleActionsStamp), nameof(PlayerState.StrategyActionsPhase), nameof(PlayerState.StrategyActionsThisPhase)];

    /// <summary>True when <paramref name="command"/>, an ability or Strategy, would resolve with everyone passing and leave the match as it was but for what it spent; a Reaction, as it is when the window
    /// is let go instead. False when it is refused or stops for a choice. The match itself is not touched; a bot asks this of a redealt copy (<see cref="Sample"/>), so it learns nothing hidden.</summary>
    public bool ChangesNothing(GameCommand command) => !ActionChanges(command).Any() && !OwnReactionHelps(command);

    // An attack that does nothing by itself but would with a Reaction of its own player's (Isawa Kaname: "Give the Ranged Attack +2 strength") is not useless.
    private bool OwnReactionHelps(GameCommand command)
    {
        if (command.AbilityId is not { } id || AttackKind(id) == "") return false;
        var copy = Clone();
        if (!copy.Execute(command).Accepted) return false;
        for (var i = 0; copy._state.PendingChoice is not null && i < 12; i++)
        {
            if (copy._state.PriorityPlayerId == command.PlayerId)
                foreach (var option in copy.QueryActions(command.PlayerId).Where(a => a is { Enabled: true, Command.Type: "useAbility" or "playStrategy" }))
                    if (!copy.ChangesNothing(option.Command!)) return true;
            if (!copy.Execute(new("pass", copy._state.PriorityPlayerId, copy.Version)).Accepted) return false;
        }
        return false;
    }

    /// <summary>What <paramref name="command"/> changes besides what it spends, as state paths (see <see cref="ChangesNothing"/>).</summary>
    internal IEnumerable<string> ActionChanges(GameCommand command)
    {
        var (without, copy) = (this, Clone());
        if (_state.PendingChoice is not null)
        {
            without = Clone();
            if (without.PassedToTheEnd() is { } held) return ["choice " + held];
        }
        if (!copy.Execute(command).Accepted) return ["refused"];
        if (copy.PassedToTheEnd() is { } asked) return ["choice " + asked];
        var (before, after) = (JsonSerializer.SerializeToNode(without._state)!.AsObject(), JsonSerializer.SerializeToNode(copy._state)!.AsObject());
        foreach (var state in new[] { before, after }) ForgetActionRecords(state);
        var cards = after["Cards"]!.AsObject();
        foreach (var (id, was) in before["Cards"]!.AsObject())
        {
            if (cards[id] is not JsonObject now || was is not JsonObject old) continue;
            foreach (var card in new[] { old, now })
                foreach (var name in CardBookkeeping) card.Remove(name);
            if (without._state.Cards[id].OwnerId == command.PlayerId && !without._state.Cards[id].Bowed && copy._state.Cards[id].Bowed) now[nameof(CardInstance.Bowed)] = false;
            if (id == command.CardId && without._state.Cards[id].Zone == Zone.Hand && copy._state.Cards[id].Zone == Zone.FateDiscard)
                foreach (var name in new[] { nameof(CardInstance.Zone), nameof(CardInstance.FaceUp) }) now[name] = old[name]?.DeepClone();
        }
        var (own, spent) = (before["Players"]![command.PlayerId]!.AsObject(), after["Players"]![command.PlayerId]!.AsObject());
        foreach (var player in new[] { own, spent })
        {
            foreach (var name in PlayerBookkeeping) player.Remove(name);
            if (player[nameof(PlayerState.Hand)] is JsonArray hand && hand.FirstOrDefault(c => c?.GetValue<string>() == command.CardId) is { } played) hand.Remove(played);
        }
        if (without.Player(command.PlayerId).Honor > copy.Player(command.PlayerId).Honor) spent[nameof(PlayerState.Honor)] = own[nameof(PlayerState.Honor)]!.DeepClone();
        return Differences("", before, after);
    }

    private static void ForgetActionRecords(JsonObject state)
    {
        foreach (var name in ActionBookkeeping) state.Remove(name);
        (state["P3"]?["Priority"] as JsonObject)?.Remove("Announcements");
        if (state["MechA"] is not JsonObject battle) return;
        foreach (var name in new[] { nameof(MechAState.TookBattleActionBattle), nameof(MechAState.LastPasserId) }) battle.Remove(name); // who acted and who passed last
    }

    // Everyone passes until no decision is open; the type of the first decision that may not be passed, or null.
    private string? PassedToTheEnd()
    {
        for (var i = 0; _state.PendingChoice is { } open; i++)
            if (i >= 12 || !Execute(new("pass", _state.PriorityPlayerId, Version)).Accepted) return open.Type;
        return null;
    }

    private static IEnumerable<string> Differences(string path, JsonNode? a, JsonNode? b)
    {
        if (JsonNode.DeepEquals(a, b)) return [];
        if (a is JsonObject x && b is JsonObject y) return x.Select(p => p.Key).Union(y.Select(p => p.Key)).SelectMany(k => Differences($"{path}/{k}", x[k], y[k]));
        if (a is JsonArray m && b is JsonArray n && m.Count == n.Count) return Enumerable.Range(0, m.Count).SelectMany(i => Differences($"{path}/{i}", m[i], n[i]));
        return [path];
    }
}
