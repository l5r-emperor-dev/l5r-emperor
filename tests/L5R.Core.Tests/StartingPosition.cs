using System.Text.Json;
using L5R.Core;

/// <summary>Issue #1780: a command never changes the position it starts from, not even one that is set aside to ask a player something first. The server tries a move on a fork that shares that
/// position, and a command that fails goes back to it.</summary>
internal static class StartingPosition
{
    public static void Kept(MatchEngine engine, GameCommand command, string asks)
    {
        var before = JsonSerializer.Serialize(engine.State); var fork = engine.Fork();
        var result = fork.Execute(command);
        if (!result.Accepted || fork.State.PendingChoice?.Type != asks) throw new InvalidOperationException($"The command should be set aside for {asks}: {result.Error}");
        if (JsonSerializer.Serialize(engine.State) != before) throw new InvalidOperationException($"A command set aside for {asks} changed the position it started from.");
    }
}
