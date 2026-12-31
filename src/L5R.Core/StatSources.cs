namespace L5R.Core;

// ======================================================================================================================================================================================
// WHERE A CARD'S FORCE AND CHI COME FROM (issue #1801).
//
// A Personality's or Follower's current Force is its printed Force, the modifiers and tokens on it (CardView.Modifiers, CardView.Tokens), and live terms: his Items, the Traits of cards in play,
// the Terrain. The view names the modifiers and tokens already. Every live term passes through By(source, amount), which gives the amount back unchanged and, while a card's view is being built,
// notes who gave it. CardView.CurrentValues then carries one row for each source. The rows are written by the sum itself, so they cannot differ from the Force the rules use.
//
// A new term must go through By. If one does not, its amount is shown as "Other card effects", and the tests, which run with RequireNamedStats, fail.
// ======================================================================================================================================================================================

public sealed partial class MatchEngine
{
    /// <summary>Set by the tests: a live Force or Chi term without a named source is an error.</summary>
    internal static bool RequireNamedStats;

    internal const string UnnamedStatSource = "Other card effects";

    // Not saved: used only inside NamedStat. The depth keeps the Force of OTHER cards, read by a term's own condition, out of the list.
    private List<(string Name, int Amount)>? _statSources;
    private bool _namingStat;
    private int _statDepth, _statRaw;

    private int By(CardInstance source, int amount) => amount == 0 || !_namingStat ? amount : By(Definition(source).Name, amount);

    private int By(string source, int amount)
    {
        if (amount != 0 && _namingStat && _statDepth == 1) (_statSources ??= []).Add((source, amount));
        return amount;
    }

    private int ByEach(IEnumerable<CardInstance> sources, int each = 1)
    {
        var total = 0;
        foreach (var source in sources) total += By(source, each);
        return total;
    }

    // Every total of live terms (PersonalityForceRaw, FollowerForceRaw, PersonalityChi) is read through here.
    private int StatTotal(CardInstance card, Func<MatchEngine, CardInstance, int> terms)
    {
        if (!_namingStat) return terms(this, card);
        _statDepth++;
        try
        {
            var total = terms(this, card);
            if (_statDepth == 1) _statRaw = total;
            return total;
        }
        finally { _statDepth--; }
    }

    /// <summary>A Personality's or Follower's current Force or Chi, with a row for each live term added to the list.</summary>
    private int NamedStat(CardInstance card, CardDefinition def, string stat, ref List<CurrentValueView>? rows)
    {
        var force = stat == "Force";
        _statSources = null; _statDepth = 0; _namingStat = true;
        int value;
        try { value = !force ? PersonalityChi(card) : def.Type == CardType.Personality ? PersonalityForce(card) : FollowerForce(card); }
        finally { _namingStat = false; }
        var sources = _statSources ?? []; _statSources = null;
        var unnamed = _statRaw - (force ? def.Force : def.Chi) - StatModifier(card, stat) - sources.Sum(s => s.Amount);
        if (unnamed != 0)
        {
            if (RequireNamedStats) throw new InvalidOperationException($"{def.Name}: {unnamed:+0;-0} {stat} is applied and no source is named. Pass the term through By (StatSources.cs).");
            sources.Add((UnnamedStatSource, unnamed));
        }
        if (force && value < Math.Max(0, _statRaw)) sources.Add((Definition(Card(ForceCapsOn(card).MinBy(c => c.Max)!.SourceCardId)).Name, value - Math.Max(0, _statRaw))); // a maximum Force (ForceCaps.cs)
        foreach (var source in sources.GroupBy(s => (s.Name, s.Amount < 0)))
            (rows ??= []).Add(new(source.Key.Name, source.Sum(s => s.Amount), stat, value));
        return value;
    }
}
