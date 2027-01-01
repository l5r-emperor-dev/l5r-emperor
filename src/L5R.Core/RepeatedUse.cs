using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace L5R.Core;

// Issue #1837, ruling R-133: an ability usable any number of times and costing nothing (Isawa Kaname's Ranged 1 Attack) could keep a battle from ever ending. The same use of it, from a position in which
// nothing has changed since, is refused. A cost paid, a card's Force lowered, a Reaction spent on it: each is a change. The records every action writes are not.
public sealed partial class MatchState
{
    /// <summary>The uses of unlimited abilities announced since the position last changed; null when there are none.</summary>
    [JsonPropertyOrder(1144)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UnlimitedUseRecord? UnlimitedUses { get; set; }
}

/// <param name="Position">A digest of the match when they were announced.</param>
/// <param name="Uses">Each use: the command, with its player, card and targets.</param>
public sealed record UnlimitedUseRecord(string Position, string[] Uses);

public sealed partial class MatchEngine
{
    private const int RepeatedUseRevision = 35;
    internal const string RepeatedUseReason = "Nothing has changed since this ability was last used this way.";
    private (MatchState State, long Version, string Digest)? _positionDigest;

    private static bool IsUnlimitedAction(string? abilityId) =>
        abilityId is not null && AbilityCatalog.All.TryGetValue(abilityId, out var ability) && ability.UsesPerTurn == AbilityUseLimit.Unlimited && ability.Timing != "Reaction";

    /// <summary>An attack that may be taken any number of times and costs nothing (Isawa Kaname's).</summary>
    public static bool IsFreeRepeatableAttack(string? abilityId) =>
        IsUnlimitedAction(abilityId) && AbilityCatalog.All[abilityId!] is { Target: "attack", Cost: null } ability && ability.Costs is null or { Length: 0 };

    // An attack is told apart by its player, card and target alone, so no field the attack ignores can make a repeat look new.
    private static string UseOf(GameCommand command) => AbilityCatalog.All[command.AbilityId!].Target == "attack"
        ? $"{command.PlayerId}|{command.CardId}|{command.AbilityId}|{command.TargetId ?? "province " + command.Province}" : JsonSerializer.Serialize(command with { ExpectedVersion = 0 });

    private string? RepeatedUseRefusal(GameCommand command) =>
        _state.UnlimitedUses is { } made && _state.RulesRevision >= RepeatedUseRevision && IsUnlimitedAction(command.AbilityId) && made.Uses.Contains(UseOf(command)) && made.Position == PositionDigest()
            ? RepeatedUseReason : null;

    private void NoteUnlimitedUse(GameCommand command)
    {
        if (_state.RulesRevision < RepeatedUseRevision || !IsUnlimitedAction(command.AbilityId)) return;
        var position = PositionDigest();
        _state.UnlimitedUses = new(position, _state.UnlimitedUses is { } made && made.Position == position ? [.. made.Uses, UseOf(command)] : [UseOf(command)]);
    }

    /// <summary>A digest of the match without the records an action writes about itself. The uses of a limited ability stay in it: one spent on an action is a change.</summary>
    private string PositionDigest()
    {
        if (_positionDigest is { } known && ReferenceEquals(known.State, _state) && known.Version == _state.Version) return known.Digest;
        var state = JsonSerializer.SerializeToNode(_state)!.AsObject();
        ForgetActionRecords(state);
        foreach (var player in state["Players"]!.AsArray())
        {
            foreach (var name in PlayerBookkeeping) if (name != nameof(PlayerState.AbilityUses)) player!.AsObject().Remove(name);
            ForgetUnlimitedUses(player![nameof(PlayerState.AbilityUses)]);
        }
        foreach (var (_, card) in state["Cards"]!.AsObject())
        {
            card!.AsObject().Remove(nameof(CardInstance.EnteredPlayTurn));
            ForgetUnlimitedUses(card[nameof(CardInstance.AbilityUses)]);
        }
        var digest = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(state)))[..32];
        _positionDigest = (_state, _state.Version, digest);
        return digest;
    }

    private static void ForgetUnlimitedUses(JsonNode? uses)
    {
        if (uses is JsonObject marks) foreach (var key in marks.Select(m => m.Key).Where(UnlimitedUsageKeys.Value.Contains).ToArray()) marks.Remove(key);
    }

    // Read on first use: the catalogue is still being built when this class is first touched.
    private static readonly Lazy<HashSet<string>> UnlimitedUsageKeys = new(() => AbilityCatalog.All.Where(a => IsUnlimitedAction(a.Key)).Select(a => a.Value.UsageKey ?? a.Key).ToHashSet(StringComparer.Ordinal));
}
