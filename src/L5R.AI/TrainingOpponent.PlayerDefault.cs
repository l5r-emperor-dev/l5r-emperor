using L5R.Core;

namespace L5R.AI;

// Issue #1388 (Mendon): every bot chooses itself for "choose a player who gains Honor" and the opponent for "choose a player who loses Honor". Core marks that answer (ActionOption.Default)
// among a play's per-player options; whichever player the bot's scoring picked for the play, the play is taken with Core's default player. A "gains or loses" choice has no default and keeps
// the bot's own answer.
public static partial class TrainingOpponent
{
    private static ActionOption? DefaultPlayer(Ctx x, GameCommand chosen)
    {
        if (chosen.TargetPlayerId is null && chosen.Type is not "chooseFocusEffect") return null;
        bool Sibling(ActionOption a) => a.Enabled && a.Command is { } c && c.Type == chosen.Type && c.CardId == chosen.CardId && c.AbilityId == chosen.AbilityId && c.PerformerId == chosen.PerformerId;
        var siblings = x.Actions.Where(Sibling).ToArray();
        if (siblings.Length < 2 || siblings.FirstOrDefault(a => a.Default) is not { } preset) return null;
        return preset.Command!.TargetPlayerId == chosen.TargetPlayerId && preset.Command.TargetId == chosen.TargetId ? null : preset;
    }
}
