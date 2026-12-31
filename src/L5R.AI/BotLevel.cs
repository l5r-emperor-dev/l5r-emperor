namespace L5R.AI;

/// <summary>Issue #1214: how hard the practice opponent plays. Since issue #1685 Easy is the Contender (docs/bots/CONTENDER.md), Moderate Conan (docs/bots/CONAN.md) and Hard Highlander
/// (docs/bots/HIGHLANDER_ARCHITECTURE.md); before it, Easy was the Champion, now retired from play, Moderate the Contender and Hard Conan.</summary>
public enum BotLevel { Easy, Moderate, Hard }

public static class BotLevels
{
    public static string Label(this BotLevel level) => level switch { BotLevel.Easy => "Easy", BotLevel.Moderate => "Moderate", _ => "Hard" };

    /// <summary>A fresh memory for one match at this level. Every level needs the caller to set <see cref="BotContext.Sampler"/>: with it no level takes an action that
    /// would change nothing (issue #1816), and Moderate and Hard play out candidate moves. A decision is then slow enough to run off the UI thread.</summary>
    public static BotContext NewMemory(this BotLevel level) => level switch { BotLevel.Easy => BotContext.Contender(), BotLevel.Moderate => BotContext.Hard(), _ => BotContext.Highlander() };

    public static BotLevel Parse(string? value) => Enum.TryParse<BotLevel>(value, true, out var level) && Enum.IsDefined(level) ? level : BotLevel.Easy;
}
