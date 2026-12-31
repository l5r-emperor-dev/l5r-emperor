using L5R.Core;

namespace L5R.Client;

/// <summary>Issue #1801: where a Personality's or Follower's Force and Chi come from, for the mouseover and the inspector: the base value, every bonus and penalty with its source, their totals and
/// the current value. The engine supplies every amount and the name of every live source (CardView.CurrentValues); nothing here is worked out from the difference between two values.</summary>
public static class StatSummary
{
    public sealed record Line(string Source, int Amount, string Note = "");

    /// <summary>Force for a Personality or Follower, Chi for a Personality.</summary>
    public static string[] StatsOf(CardView card) => card.Definition?.Type switch { CardType.Personality => ["Force", "Chi"], CardType.Follower => ["Force"], _ => [] };

    public static Line[] Lines(CardView card, string stat, Func<string, string?>? sourceName = null) =>
    [
        .. (card.CurrentValues ?? []).Where(v => v.Stat == stat).Select(v => new Line(v.Label, v.Amount)),
        .. (card.Modifiers ?? []).Where(m => m.Stat == stat).GroupBy(m => (Name: ModifierSource(m, sourceName), m.Permanent, Penalty: m.Amount < 0))
            .Select(g => new Line(g.Key.Name, g.Sum(m => m.Amount), g.Key.Permanent ? "permanent" : "until the turn ends")),
        .. (card.Tokens ?? []).Select(t => (t.Type, Amount: (t.Stat == stat ? t.Amount : 0) + (t.Stat2 == stat ? t.Amount2 : 0) + (t.Stat3 == stat ? t.Amount3 : 0))).Where(t => t.Amount != 0)
            .GroupBy(t => (t.Type, Penalty: t.Amount < 0)).Select(g => new Line(g.Key.Type + (g.Count() == 1 ? " token" : $" tokens ×{g.Count()}"), g.Sum(t => t.Amount)))
    ];

    // The card that gave a modifier may have left the view (into a deck or a hand). The ability that gave it was announced, so the card that prints the ability can still be named.
    private static string ModifierSource(AppliedModifier modifier, Func<string, string?>? sourceName)
    {
        if (sourceName?.Invoke(modifier.Source) is { Length: > 0 } name) return name;
        if (CardCatalog.Cards.TryGetValue(modifier.Source, out var definition)) return definition.Name;
        return CardCatalog.Cards.Values.FirstOrDefault(d => !d.ScenarioOnly && (d.Effect == modifier.Effect || d.Abilities?.Contains(modifier.Effect) == true))?.Name ?? "A card effect";
    }

    /// <summary>"Force 5 · base 3" and, when anything changes it, the totals and a line for each source.</summary>
    public static string Text(CardView card, string stat, Func<string, string?>? sourceName = null)
    {
        var (current, printed) = stat == "Force" ? (card.Force, card.Definition!.Force) : (card.Chi, card.Definition!.Chi);
        var lines = Lines(card, stat, sourceName);
        var text = $"{stat} {current} · base {printed}";
        if (lines.Length == 0) return text;
        int bonuses = lines.Where(l => l.Amount > 0).Sum(l => l.Amount), penalties = lines.Where(l => l.Amount < 0).Sum(l => l.Amount);
        text += $"\nBonuses +{bonuses} · Penalties {(penalties == 0 ? "0" : "−" + -penalties)}{(printed + bonuses + penalties < 0 ? $" · {stat} is never below 0" : "")}";
        foreach (var line in lines) text += $"\n   {(line.Amount > 0 ? "+" + line.Amount : "−" + -line.Amount)}  {line.Source}{(line.Note.Length > 0 ? $" ({line.Note})" : "")}";
        return text;
    }

    public static string Text(CardView card, Func<string, string?>? sourceName = null) => string.Join("\n", StatsOf(card).Select(stat => Text(card, stat, sourceName)));
    public static bool Changed(CardView card) => StatsOf(card).Any(stat => Lines(card, stat).Length > 0);
}
