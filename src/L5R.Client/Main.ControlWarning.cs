using Godot;
using L5R.Core;

namespace L5R.Client;

public partial class Main
{
    private GameCommand? _controlWarned; // the command the player chose to go on with

    /// <summary>Issue #1796: likewise before an action tries to move a unit the Second-Battle Rule keeps where it is. Before an action tries to take (or give) control of a Personality whose Loyal, Unique or Singular will not allow it: Core names the refusal (ControlWarnings), the client only asks. Continue sends the action for
    /// its other effects; Go back sends nothing and leaves the draft open, so another target can be chosen.</summary>
    private bool AskControlRefused(GameCommand command)
    {
        if (ReferenceEquals(command, _controlWarned) || ControlWarnings.For(command, Actions) is not { } refusal) return false;
        Confirm(SecondBattle.IsRefusal(refusal) ? "This unit will not move" : "Control will not change", // issue #1796
             refusal + "\n\nContinue with this action?", () => { _controlWarned = command; _ = Submit(command); }, "Continue", "Go back");
        return true;
    }
}
