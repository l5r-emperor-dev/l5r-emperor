using System.Security.Cryptography;
using System.Text.Json;

namespace L5R.Core;

// Issue #1847 (Mendon): the practice bot thinks about its next action while the other player decides. It thinks about the position that follows if the other player passes, found here on a copy of
// the match, and its answer counts only when the match reaches that very position.
public sealed partial class MatchEngine
{
    /// <summary>A digest of the whole position: two matches with the same key are the same to play on from. It leaves out how the position was reached (the version and the event log) and
    /// whether a player who passed chose "Pass all battles", which is a pass to the player who acts next. It covers hidden cards, so it is for comparing positions, never for a player.</summary>
    public string PositionKey()
    {
        var state = Copy(_state);
        state.Version = 0; state.Events.Clear(); state.PassAllBattles = [false, false];
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(state)));
    }

    /// <summary>Passes for the player, as often as it takes, until the other player has priority. For a copy of the match, never the match itself. False when that is not where passing leads:
    /// the player has a decision that is not a pass, or the match ends.</summary>
    public bool PassUntilOther(int playerId)
    {
        for (var i = 0; i < 24; i++)
        {
            if (WinnerId is not null) return false;
            if (PriorityPlayerId != playerId) return true;
            var pass = QueryActions(playerId).Where(a => a.Enabled && a.Command is not null && IsPassing(a.Type)).MinBy(a => a.Type is "pass" ? 0 : a.Type is "passAllBattles" ? 2 : 1);
            if (pass is null || !Execute(pass.Command!).Accepted) return false;
        }
        return false;
    }

    private static bool IsPassing(string type) => type is "endDynasty" || type.StartsWith("pass", StringComparison.Ordinal) || type.StartsWith("decline", StringComparison.Ordinal);
}
