using System.Runtime.CompilerServices;
using L5R.Client;
using L5R.Core;
using static Batch336Support;

// Issue #1801: every live bonus and penalty to Force and Chi names the card that gives it. RequireNamedStats is on for the WHOLE test program, so each card's own suite also proves that its
// term is named: a view of a card with an unnamed term is an error (StatSources.cs).
internal static class StatSourcesTests
{
    [ModuleInitializer]
    internal static void RequireNames() => MatchEngine.RequireNamedStats = true;

    public static void Run(TestRunner runner) => runner.Run("stat-sources", [
        ("Zansho's bonus to a Follower and The Second City's to a Magistrate are named, seen by both players, and gone with their source", NamedSources),
        ("Printed value, modifiers, tokens and named sources add up to the current Force; copies of one card share a row; an Item is named", AddsUp),
        ("A modifier set aside for the turn is not listed; a maximum Force names the card that sets it", SetAsideAndMaximum),
        ("Nothing is said about a card outside play or face-down", OutOfPlay),
    ]);

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null, string? parent = null) => Batch336Support.Add(s, def, owner, zone, bowed, province, parent);
    private static CardView Seen(MatchEngine e, string id, int viewer = 0) => e.GetView(viewer).Players.SelectMany(p => p.Home.Concat(p.Army)).Single(c => c.Id == id);
    private static string Rows(CardView card, string stat = "Force") => string.Join(", ", (card.CurrentValues ?? []).Where(v => v.Stat == stat).Select(v => $"{v.Label} {v.Amount:+0;-0}"));
    private static CardDefinition WithEffect(string effect) => CardCatalog.Cards.Values.First(d => d.Effect == effect && !d.ScenarioOnly);
    private static int Total(CardView c) => c.Definition!.Force + (c.Modifiers ?? []).Where(m => m.Stat == "Force").Sum(m => m.Amount)
        + (c.Tokens ?? []).Sum(t => (t.Stat == "Force" ? t.Amount : 0) + (t.Stat2 == "Force" ? t.Amount2 : 0) + (t.Stat3 == "Force" ? t.Amount3 : 0))
        + (c.CurrentValues ?? []).Where(v => v.Stat == "Force").Sum(v => v.Amount);

    private static void NamedSources()
    {
        var s = Table(Phase.Action, 0);
        var hero = Add(s, "training-magistrate-personality", 0, Zone.Home);
        var follower = Add(s, CardCatalog.PlayableFromDecks.First(d => d.Type == CardType.Follower && d.Effect == "none" && d.HonorRequirement is > 1).Id, 0, Zone.Attached, parent: hero.Id);
        var before = MatchEngine.FromTestState(s);
        Eq(Rows(Seen(before, hero.Id)), "", "no bonus, no row"); Eq(Rows(Seen(before, follower.Id)), "", "none on the Follower either");
        var requirement = CardCatalog.Get(follower.DefinitionId).HonorRequirement!.Value;
        Add(s, WithEffect("zansho-follower-force").Id, 0, Zone.Home);
        Add(s, CardCatalog.Cards.Values.Single(d => d.Name == "The Second City").Id, 0, Zone.Region, province: 0);
        var e = MatchEngine.FromTestState(s);
        foreach (var viewer in new[] { 0, 1 })
        {
            Eq(Rows(Seen(e, follower.Id, viewer)), $"Zansho +{requirement}", $"the Follower's bonus is Zansho's (player {viewer})");
            Eq(Rows(Seen(e, hero.Id, viewer)), "The Second City +1", $"the Magistrate's is The Second City's (player {viewer})");
        }
        Eq(Seen(e, follower.Id).Force, CardCatalog.Get(follower.DefinitionId).Force + requirement, "and it is applied");
    }

    private static void AddsUp()
    {
        var s = Table(Phase.Battle, 1);
        var hero = Add(s, "training-crane-samurai", 0, Zone.Battlefield, province: 0);
        var sword = Add(s, CardCatalog.PlayableFromDecks.First(d => d.Type == CardType.Item && d.Force > 0 && d.Effect == "none").Id, 0, Zone.Attached, parent: hero.Id);
        for (var i = 0; i < 2; i++) Add(s, CardCatalog.Cards.Values.Single(d => d.Name == "Hold the Walls").Id, 0, Zone.Battlefield, province: 0);
        var attacker = Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0);
        Force(attacker, 7); attacker.Tokens.Add(new("t1", "Fire", "test-source", "Force", 2));
        var e = MatchEngine.FromTestState(s);
        var item = CardCatalog.Get(sword.DefinitionId);
        Eq(Rows(Seen(e, hero.Id)), $"{item.Name} +{item.Force}", "his Item is named");
        Eq(Rows(Seen(e, attacker.Id)), "Hold the Walls -2", "two copies share one row");
        var printed = CardCatalog.Get(attacker.DefinitionId).Force;
        Eq(StatSummary.Text(Seen(e, attacker.Id), "Force", _ => "Test card"), $"Force {printed + 7} · base {printed}\nBonuses +9 · Penalties −2\n   −2  Hold the Walls\n   +7  Test card (until the turn ends)\n   +2  Fire token", "the mouseover's words");
        foreach (var card in new[] { hero, attacker }) Eq(Total(Seen(e, card.Id)), Seen(e, card.Id).Force, $"{card.Id}: the parts add up to the current Force");
    }

    private static void SetAsideAndMaximum()
    {
        var s = Table(Phase.Action, 0);
        var hero = Add(s, "training-crane-samurai", 0, Zone.Home); var source = Add(s, "training-crane-samurai", 0, Zone.Home);
        hero.Modifiers.Add(new("test-source", "test", "Force", -1, SuppressedTurn: s.TurnNumber)); hero.Modifiers.Add(new("test-source", "test", "Force", 4));
        var seen = Seen(MatchEngine.FromTestState(s), hero.Id);
        Eq(seen.Modifiers!.Length, 1, "only the modifier that applies is listed"); Eq(Total(seen), seen.Force, "and the parts add up");
        MatchEngine.TestForceCaps = (_, card) => card.Id == hero.Id ? [new ForceCap(1, source.Id, "test")] : [];
        try
        {
            var capped = Seen(MatchEngine.FromTestState(s), hero.Id);
            Eq(capped.Force, 1, "the maximum applies"); Eq(Total(capped), 1, "and its row makes the parts add up");
            Check(Rows(capped).StartsWith(CardCatalog.Get(source.DefinitionId).Name, StringComparison.Ordinal), "named for the card that sets it");
        }
        finally { MatchEngine.TestForceCaps = null; }
    }

    private static void OutOfPlay()
    {
        var s = Table(Phase.Action, 0);
        var card = Add(s, "training-magistrate-personality", 0, Zone.DynastyDiscard);
        Add(s, CardCatalog.Cards.Values.Single(d => d.Name == "The Second City").Id, 0, Zone.Region, province: 0);
        var view = MatchEngine.FromTestState(s).GetView(1);
        Check(view.Players.SelectMany(p => p.Discard).Where(c => c.Id == card.Id).All(c => c.CurrentValues is null), "a discarded card has no rows");
        Check(view.Players.SelectMany(p => p.Provinces).Select(p => p.Card).Where(c => c is { Definition: null }).All(c => c!.CurrentValues is null), "nor has a face-down one");
    }
}
