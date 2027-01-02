using System.Text.Json;
using L5R.AI;
using L5R.Core;

// Issue #1856: where a player's Personalities go. For each seat of a recorded game: the share of Personalities in its Dynasty deck, the cards it discarded from its Provinces on each of its
// turns, and every Personality that left play with the phase, whose turn it was and whether it was attacking, defending or at home; and every battle as it stood when the
// battles began: the Force on each side, the Province's strength, how many Provinces the defender had left, and how it ended. One JSON line a seat. Opt-in.
//   L5R_BODY_RECORDS=<path>   the file to write; L5R_HL_GAMES=<a.l5r,b.l5r>: these games instead of the diagnosis games (never the held-out fifth)
//   dotnet run -c Release --project tests/L5R.AI.Tests -- --filter body-records
internal static class BodyRecords
{
    public static readonly (string, Action)[] Tests =
    [
        ("body-records: where each player's Personalities went in the recorded games (opt-in, set L5R_BODY_RECORDS; see BodyRecords.cs)", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_BODY_RECORDS") is not { Length: > 0 } path) { Console.WriteLine("  SKIP: set L5R_BODY_RECORDS"); return; }
            var lines = HighlanderDecisions.GamesFrom().AsParallel().AsOrdered().WithDegreeOfParallelism(4).SelectMany(Of).ToArray();
            File.WriteAllLines(path, lines); Console.WriteLine($"  {lines.Length} seats written");
        })
    ];

    private sealed record Lost(string Name, int Turn, int Own, string Phase, bool OwnTurn, string Where, int Attachments, string Command, bool ByFoe, string Said);

    /// <summary>One Province under attack when the battles began. Units and Force count Personalities with their attachments, the unbowed ones for Force.</summary>
    private sealed class Fight
    {
        public int Attacker { get; init; }
        public int Turn { get; init; }
        public int Province { get; init; }
        public int Strength { get; init; }
        public int Standing { get; init; }
        public int Attacked { get; init; }
        public int AttackForce { get; init; }
        public int DefenceForce { get; init; }
        public string[] Attackers { get; init; } = []; public string[] Defenders { get; init; } = []; public int StayedHome { get; init; }
        public bool Fell { get; set; }
        public int AttackersLost { get; set; }
        public int DefendersLost { get; set; }
    }

    private static Fight[] FightsIn(MatchEngine game)
    {
        var view = game.GetView(0); var attacker = view.Players.Single(p => p.Id == view.ActivePlayerId); var defender = view.Players.Single(p => p.Id != view.ActivePlayerId);
        static CardView[] Units(PlayerView p, int? at) => [.. p.Army.Where(c => c.Definition?.Type == CardType.Personality && c.ProvinceIndex == at)];
        static int Force(CardView[] units) => units.Where(c => !c.Bowed).Sum(c => Math.Max(0, c.UnitForce ?? c.Force));
        var attacked = defender.Provinces.Where(p => !p.Destroyed && Units(attacker, p.Index).Length > 0).ToArray();
        return [.. attacked.Select(p => new Fight
        {
            Attacker = attacker.Id, Turn = view.TurnNumber, Province = p.Index, Strength = p.Strength, Standing = defender.Provinces.Count(v => !v.Destroyed), Attacked = attacked.Length,
            AttackForce = Force(Units(attacker, p.Index)), DefenceForce = Force(Units(defender, p.Index)), Attackers = [.. Units(attacker, p.Index).Select(c => c.Id)], Defenders = [.. Units(defender, p.Index).Select(c => c.Id)],
            StayedHome = defender.Home.Count(c => c.Definition?.Type == CardType.Personality && !c.Bowed)
        })];
    }

    private static IEnumerable<string> Of(string name)
    {
        var game = HighlanderDecisions.Load(name, out var replay);
        var lost = new[] { new List<Lost>(), new List<Lost>() }; var thrown = new[] { new List<(int Own, string Type)>(), new List<(int Own, string Type)>() };
        var dynasty = Enumerable.Range(0, 2).Select(s => game.State.Cards.Values.Where(c => c.OwnerId == s && CardCatalog.Get(c.DefinitionId).Type is CardType.Personality or CardType.Holding or CardType.Event or CardType.Region or CardType.Celestial).ToArray()).ToArray();
        var share = dynasty.Select(d => d.Count(c => CardCatalog.Get(c.DefinitionId).Type == CardType.Personality) / (double)Math.Max(1, d.Length)).ToArray();
        Dictionary<string, (int Seat, CardView Card, string Where, int On)> InPlay()
        {
            var found = new Dictionary<string, (int, CardView, string, int)>(); var view = game.GetView(0);
            foreach (var p in view.Players)
            {
                var all = p.Home.Concat(p.Army).ToArray();
                foreach (var c in all.Where(c => c.Definition?.Type == CardType.Personality))
                    found[c.Id] = (p.Id, c, c.Zone != Zone.Battlefield ? "home" : view.ActivePlayerId == p.Id ? "attacking" : "defending", all.Count(a => a.AttachedTo == c.Id));
            }
            return found;
        }
        var before = InPlay(); var fights = new List<Fight>(); var open = Array.Empty<Fight>();
        foreach (var c in replay.Commands)
        {
            var (turn, phase, active, seen) = (game.TurnNumber, game.Phase, game.State.ActivePlayerId, game.State.Events.Count); var own = Enumerable.Range(0, 2).Select(s => game.GetView(s).Players.Single(p => p.Id == s).TurnsTaken).ToArray();
            if (c.Type == "discardProvince" && game.GetView(c.PlayerId).Players.Single(p => p.Id == c.PlayerId).Provinces.FirstOrDefault(p => p.Card?.Id == c.CardId)?.Card?.Definition is { } gone) thrown[c.PlayerId].Add((own[c.PlayerId], gone.Type.ToString()));
            if (!game.Execute(c).Accepted) break;
            var now = InPlay();
            foreach (var (id, was) in before.Where(b => !now.ContainsKey(b.Key)))
                lost[was.Seat].Add(new(was.Card.Definition!.Name, turn, own[was.Seat], phase.ToString(), active == was.Seat, was.Where, was.On, c.Type, c.PlayerId != was.Seat, string.Join(" / ", game.State.Events.Skip(seen).Select(e => e.Message).Take(6))));
            before = now;
            var fighting = game.Phase is Phase.BattleSelection or Phase.Battle;
            if (fighting && open.Length == 0) { open = FightsIn(game); fights.AddRange(open); }
            foreach (var fight in open)
            {
                fight.Fell |= game.GetView(0).Players.Single(p => p.Id != fight.Attacker).Provinces.Single(p => p.Index == fight.Province).Destroyed;
                fight.AttackersLost = fight.Attackers.Count(id => !now.ContainsKey(id)); fight.DefendersLost = fight.Defenders.Count(id => !now.ContainsKey(id));
            }
            if (!fighting) open = [];
        }
        for (var s = 0; s < 2; s++)
            yield return JsonSerializer.Serialize(new { game = name, seat = s, share = share[s], turns = game.GetView(s).Players.Single(p => p.Id == s).TurnsTaken, lost = lost[s], fights = fights.Where(f => f.Attacker == s), thrown = thrown[s].Select(t => new { own = t.Own, type = t.Type }) });
    }
}
