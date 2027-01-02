using System.Collections.Concurrent;
using System.Text.Json;
using L5R.AI;
using L5R.Core;

// Issue #1856: how versions of Hard fight the bot's own positions in recorded games. Each arm plays the bot's seat from the recorded position to the end of that attack, against the same
// stand-in (Highlander's rules without search), and one JSON line says what each side lost. Three kinds of start:
//   defend  the bot chooses its defenders;
//   attack  the bot may declare an attack with at least one unbowed Personality;
//   press   the bot's Action phase begins on a turn when its unbowed Force beats a Province (the line gives the defenders' Force too). What it does first can spend that.
// The arm searches its Action phase, attack and defence; the battle itself is played by its rules alone, so a start takes seconds. Opt-in.
//   L5R_STAND=<path>        the file to write; L5R_STAND_ARMS=<spec> (as L5R_HL_AGREE, e.g. "base:+;ride:+hlRide"); L5R_HL_GAMES as usual
//   L5R_STAND_JOBS=<n>      starts side by side (4); L5R_STAND_KINDS=<press,attack,defend>
//   dotnet run -c Release --project tests/L5R.AI.Tests -- --filter stand-records
internal static class StandRecords
{
    private static string? Env(string name) => Environment.GetEnvironmentVariable(name);

    public static readonly (string, Action)[] Tests =
    [
        ("stand-records: the bot's recorded positions played by each arm to the end of the attack (opt-in, set L5R_STAND; see StandRecords.cs)", () =>
        {
            if (Env("L5R_STAND") is not { Length: > 0 } path) { Console.WriteLine("  SKIP: set L5R_STAND"); return; }
            var arms = HighlanderDecisions.ArmsFrom(Env("L5R_STAND_ARMS") ?? "base:+"); var kinds = (Env("L5R_STAND_KINDS") ?? "press,attack,defend").Split(',');
            var starts = HighlanderDecisions.GamesFrom().SelectMany(Starts).Where(s => kinds.Contains(s.Kind)).SelectMany(s => arms.Select(a => (Start: s, Arm: a))).ToArray();
            var lines = new ConcurrentBag<string>();
            Parallel.ForEach(Partitioner.Create(starts, EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = int.TryParse(Env("L5R_STAND_JOBS"), out var jobs) ? jobs : 4 }, s => lines.Add(Play(s.Start, s.Arm.Label, s.Arm.Make())));
            File.WriteAllLines(path, lines.Order(StringComparer.Ordinal)); Console.WriteLine($"  {starts.Length / arms.Length} starts, {arms.Length} arms");
        })
    ];

    private sealed record Start(string Game, int At, string Kind, MatchEngine Position, bool Attacked, int Razed);

    private static PlayerView Side(MatchEngine game, int seat) => game.GetView(1).Players.Single(p => p.Id == seat);
    private static CardView[] Units(PlayerView p) => [.. p.Home.Concat(p.Army).Where(c => c.Definition?.Type == CardType.Personality)];
    private static int Force(PlayerView p, bool attacking) => Units(p).Where(c => !c.Bowed && !(attacking && c.MayNotAttack)).Sum(c => Math.Max(0, c.UnitForce ?? c.Force));
    private static int Standing(PlayerView p) => p.Provinces.Count(v => !v.Destroyed);
    private static bool CanPress(MatchEngine game)
    {
        var (me, them) = (Side(game, 1), Side(game, 0));
        return Force(me, true) > them.Provinces.Where(p => !p.Destroyed).Select(p => p.Strength).DefaultIfEmpty(999).Min();
    }

    private static List<Start> Starts(string name)
    {
        var game = HighlanderDecisions.Load(name, out var replay); var found = new List<Start>(); var seen = new HashSet<(int, string)>(); var open = new List<int>(); var before = 0; var turn = -1;
        void Settle()
        {
            foreach (var i in open) found[i] = found[i] with { Razed = before - Standing(Side(game, 0)) };
            open.Clear();
        }
        for (var i = 0; i < replay.Commands.Length; i++)
        {
            var c = replay.Commands[i];
            if (game.TurnNumber != turn) { Settle(); turn = game.TurnNumber; before = Standing(Side(game, 0)); }
            if (c.PlayerId == 1)
            {
                var mine = game.State.ActivePlayerId == 1;
                var kind = mine && game.Phase == Phase.Action ? "press" : mine && game.Phase == Phase.AttackDeclaration ? "attack" : !mine && game.Phase == Phase.DefenseAssignment ? "defend" : "";
                if (kind != "" && seen.Add((turn, kind)) && (kind == "press" ? CanPress(game) : Units(Side(game, 1)).Any(u => !u.Bowed)))
                {
                    if (mine) open.Add(found.Count);
                    found.Add(new(name, i, kind, game.Clone(), false, 0));
                }
                if (c.Type == "declareAttack") foreach (var k in open) found[k] = found[k] with { Attacked = true };
            }
            if (!game.Execute(c).Accepted) break;
        }
        Settle(); return found;
    }

    private static string Play(Start start, string label, BotContext arm)
    {
        var game = start.Position.Clone(); var turn = game.TurnNumber; var other = BotContext.Highlander(); var clock = System.Diagnostics.Stopwatch.StartNew();
        var (mine, theirs) = (Units(Side(game, 1)), Units(Side(game, 0))); var (myProvinces, theirProvinces) = (Standing(Side(game, 1)), Standing(Side(game, 0))); var (myHonor, theirHonor) = (Side(game, 1).Honor, Side(game, 0).Honor);
        var force = (Mine: Force(Side(game, 1), start.Kind != "defend"), Theirs: Force(Side(game, 0), false)); var weakest = Side(game, 0).Provinces.Where(p => !p.Destroyed).Select(p => p.Strength).DefaultIfEmpty(0).Min();
        var attacked = Side(game, 1).Provinces.Where(p => !p.Destroyed && Side(game, 0).Army.Any(c => c.ProvinceIndex == p.Index)).Select(p => p.Index).ToArray();
        var sent = new HashSet<string>(); var moves = new List<string>(); var declared = false; var step = 0;
        for (; step < 400 && game.WinnerId is null && game.TurnNumber == turn && game.Phase < Phase.Dynasty; step++)
        {
            var seat = game.QueryActions(1).Any(a => a.Enabled && a.Type != "concede") ? 1 : 0; var bot = seat == 1 ? arm : other; var now = game;
            bot.Sampler = seat == 1 && game.Phase < Phase.BattleSelection ? s => now.Sample(1, s) : null;
            if (HumanReplayCompare.Ask(game, seat, bot, roundTrip: false) is not { } command || !game.Execute(command).Accepted) break;
            if (seat != 1) continue;
            declared |= command.Type == "declareAttack";
            if (command.Type is "attack" or "assignDefense") sent.UnionWith(command.Assignments?.Keys ?? Enumerable.Empty<string>());
            if (game.Phase <= Phase.AttackDeclaration || command.Type is "declareAttack" or "attack" or "assignDefense") moves.Add(HumanReplayCompare.Describe(now, command));
        }
        var (left, foes) = (Units(Side(game, 1)).Select(u => u.Id).ToHashSet(), Units(Side(game, 0)).Select(u => u.Id).ToHashSet());
        return JsonSerializer.Serialize(new
        {
            game = start.Game,
            at = start.At,
            kind = start.Kind,
            turn,
            arm = label,
            bodies = mine.Length,
            force = force.Mine,
            foe = force.Theirs,
            weakest,
            lastStand = start.Kind == "defend" && myProvinces <= attacked.Length,
            recorded = start.Attacked,
            recordedRazed = start.Razed,
            attacked = declared,
            sent = sent.Count,
            lost = mine.Count(u => !left.Contains(u.Id)),
            killed = theirs.Count(u => !foes.Contains(u.Id)),
            provincesLost = myProvinces - Standing(Side(game, 1)),
            razed = theirProvinces - Standing(Side(game, 0)),
            honor = Side(game, 1).Honor - myHonor,
            foeHonor = Side(game, 0).Honor - theirHonor,
            finished = game.TurnNumber != turn || game.Phase >= Phase.Dynasty || game.WinnerId is not null,
            winner = game.WinnerId,
            seconds = Math.Round(clock.Elapsed.TotalSeconds, 1),
            moves,
            plan = arm.PlanLog.TakeLast(3),
            look = arm.LookLog.Take(3)
        });
    }
}
