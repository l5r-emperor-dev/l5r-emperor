using System.Text.Json;
using L5R.AI;
using L5R.Core;

// Issue #1774: every Dynasty phase of the diagnosis games (never the held-out fifth): what was on offer, the Gold, both tables, what was bought, and what an arm's rules alone (no search) would
// buy first. One JSON line a phase. Opt-in.
//   L5R_BUY_RECORDS=<path>        the file to write
//   L5R_BUY_RULES=<rule,rule>     the asked arm: Highlander's rules plus these (default none)
//   L5R_BUY_JOBS=<n>              games side by side (default 2)
//   L5R_BUY_PLAY=<seat>           also play that seat's whole phase out on a copy with the arm; L5R_BUY_SEARCH=1: with its search (seconds a purchase)
//   L5R_BUY_TURNS=<2,3,4>         play only these of the player's own turns; L5R_BUY_CLASH=1: only where no Personality can be had with every Holding on offer
//   dotnet run -c Release --project tests/L5R.AI.Tests -- --filter buy-records
internal static class BuyRecords
{
    public static readonly (string, Action)[] Tests =
    [
        ("buy-records: what was offered and bought in each recorded Dynasty phase (opt-in, set L5R_BUY_RECORDS; see BuyRecords.cs)", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_BUY_RECORDS") is not { Length: > 0 } path) { Console.WriteLine("  SKIP: set L5R_BUY_RECORDS"); return; }
            var jobs = int.TryParse(Environment.GetEnvironmentVariable("L5R_BUY_JOBS"), out var j) ? j : 2;
            var lines = HighlanderDecisions.GamesFrom().AsParallel().AsOrdered().WithDegreeOfParallelism(jobs).SelectMany(Of).ToArray();
            File.WriteAllLines(path, lines); Console.WriteLine($"  {lines.Length} Dynasty phases written");
        })
    ];

    private static bool Is(CardView c, CardType type) => c.Definition?.Type == type;
    private static int Force(IEnumerable<CardView> cards) => cards.Where(c => Is(c, CardType.Personality) || Is(c, CardType.Follower)).Sum(c => Math.Max(0, c.Force));
    private static int Weakest(PlayerView p) => p.Provinces.Where(v => !v.Destroyed).Select(v => v.Strength).DefaultIfEmpty(0).Min();

    private static object Table(PlayerView p)
    {
        var all = p.Home.Concat(p.Army).ToArray(); int Gold(CardView c) => (c.Definition?.GoldProduction ?? 0) + ClanGoldEffects.Bonus(c.Definition?.Effect, p.Clan);
        return new
        {
            clan = p.Clan,
            honor = p.Honor,
            provinces = p.Provinces.Count(v => !v.Destroyed),
            weakest = Weakest(p),
            bodies = all.Count(c => Is(c, CardType.Personality)),
            force = Force(all),
            best = all.Where(c => Is(c, CardType.Personality)).Select(c => c.Force + (c.Definition!.Keywords?.Contains("Tactician") == true ? 3 : 0)).DefaultIfEmpty(0).Max(),
            holdings = p.Home.Count(c => Is(c, CardType.Holding)),
            income = Gold(p.Stronghold) + p.Home.Sum(Gold),
            ready = (p.Stronghold.Bowed ? 0 : Gold(p.Stronghold)) + p.Home.Where(c => !c.Bowed).Sum(Gold),
            hand = p.HandCount
        };
    }

    private static string? Env(string name) => Environment.GetEnvironmentVariable(name);
    private static bool Wanted(int seat, int turn) => Env("L5R_BUY_PLAY") == seat.ToString() && (Env("L5R_BUY_TURNS") is not { Length: > 0 } turns || turns.Split(',').Contains(turn.ToString()));

    // Both kinds are on offer, and the cheapest Personality with every Holding costs more than the Gold at hand.
    private static bool Clash((string Type, int Cost)[] row, PlayerView me)
    {
        var bodies = row.Where(k => k.Type == "Personality").ToArray(); var holdings = row.Where(k => k.Type == "Holding").ToArray(); int Gold(CardView c) => c.Bowed ? 0 : (c.Definition?.GoldProduction ?? 0) + ClanGoldEffects.Bonus(c.Definition?.Effect, me.Clan);
        return bodies.Length > 0 && holdings.Length > 0 && bodies.Min(b => b.Cost) + holdings.Sum(h => h.Cost) > Gold(me.Stronghold) + me.Home.Sum(Gold);
    }

    // The cards the arm buys in this phase, played out on a copy (the hidden cards dealt again; the row is public).
    private static string[] PlayOut(MatchEngine game, int seat, string[] rules)
    {
        var copy = game.Sample(seat, 1); var bot = BotContext.Highlander(rules); if (Env("L5R_BUY_SEARCH") == "1") bot.Sampler = s => copy.Sample(seat, s);
        var bought = new List<string>();
        for (var step = 0; step < 12 && copy.Phase == Phase.Dynasty && copy.State.ActivePlayerId == seat; step++)
        {
            if (HumanReplayCompare.Ask(copy, seat, bot, roundTrip: false) is not { } answer || !copy.Execute(answer).Accepted || answer.Type == "endDynasty") break;
            if (answer.Type == "purchase") bought.Add(answer.CardId!);
        }
        return [.. bought];
    }

    private static List<string> Of(string name)
    {
        var lines = new List<string>(); var game = HighlanderDecisions.Load(name, out var replay); var rules = HighlanderDecisions.RulesFrom("L5R_BUY_RULES");
        (int Turn, int Seat, object Row, object Me, object Foe, int Own, string? Pick, List<string> Bought, string[]? Played)? open = null;
        void Close() { if (open is { } o) lines.Add(JsonSerializer.Serialize(new { game = name, seat = o.Seat, turn = o.Own, at = o.Turn, me = o.Me, foe = o.Foe, row = o.Row, pick = o.Pick, bought = o.Bought, played = o.Played })); open = null; }
        foreach (var c in replay.Commands)
        {
            var dynasty = game.Phase == Phase.Dynasty && game.State.ActivePlayerId == c.PlayerId;
            if (open is { } current && (current.Turn != game.TurnNumber || !dynasty && game.Phase != Phase.Dynasty)) Close();
            if (dynasty && open is null)
            {
                var view = game.GetView(c.PlayerId); var me = view.Players.Single(p => p.Id == c.PlayerId); var foe = view.Players.Single(p => p.Id != c.PlayerId); var offers = game.QueryActions(c.PlayerId);
                var row = me.Provinces.Where(p => !p.Destroyed).Select(p => p.Card).OfType<CardView>().Where(k => k.FaceUp && k.Definition is not null).Select(k => new
                {
                    id = k.Id,
                    name = k.Definition!.Name,
                    type = k.Definition.Type.ToString(),
                    printed = k.Definition.GoldCost,
                    gold = k.Definition.GoldProduction + ClanGoldEffects.Bonus(k.Definition.Effect, me.Clan),
                    force = k.Definition.Force,
                    ph = k.Definition.PersonalHonor,
                    tactician = k.Definition.Keywords?.Contains("Tactician") == true,
                    unique = k.Definition.Keywords?.Contains("Unique") == true,
                    cost = offers.Where(a => a.Type == "purchase" && a.CardId == k.Id && a.Quote is not null).Select(a => a.Quote!.Cost).DefaultIfEmpty(-1).Min(),
                    can = offers.Any(a => a.Enabled && a.Type == "purchase" && a.CardId == k.Id)
                }).ToArray();
                var buys = offers.Where(a => a.Enabled && a.Type is "purchase" or "endDynasty").Where(a => a.Enabled).ToArray();
                var bot = BotContext.Highlander(rules); // no sampler: the rules alone
                var pick = buys.Any(a => a.Type == "purchase") ? TrainingOpponent.Choose(view, buys, bot).Command : null;
                open = (game.TurnNumber, c.PlayerId, row, Table(me), Table(foe), me.TurnsTaken, pick?.Type == "purchase" ? pick.CardId : null, [], Wanted(c.PlayerId, me.TurnsTaken) && buys.Any(a => a.Type == "purchase") && (Env("L5R_BUY_CLASH") != "1" || Clash(row.Where(k => k.can).Select(k => (k.type, k.cost)).ToArray(), me)) ? PlayOut(game, c.PlayerId, rules) : null);
            }
            if (dynasty && c.Type == "purchase") open!.Value.Bought.Add(c.CardId!);
            if (!game.Execute(c).Accepted) break;
        }
        Close(); return lines;
    }
}
