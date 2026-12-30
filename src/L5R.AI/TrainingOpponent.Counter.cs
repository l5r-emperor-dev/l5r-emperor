using L5R.Core;

namespace L5R.AI;

// Issue #1770: the counter-attack, from Mendon's answer to T3 of the thirty decisions (docs/bots/interviews/2026-12-26-thirty-decisions.md). Off unless named.
//   hlCounter  an attack's playout, which ends with the attack, is also charged for the Provinces the opponent can then destroy on their turn: units that attacked are bowed and do not defend, units
//              kept home do, and so do the Personalities the bot can still recruit. Not attacking is charged the same way, so only the difference counts. Mendon: "estimating how many provinces an
//              opponent can destroy in a counter attack ... dynasty phase unicorn recruits will be sufficient to defend at least 1-2 provinces".
public static partial class TrainingOpponent
{
    /// <summary>The opponent's next attack as the view stands at the end of the bot's: their Force straightened, the Force that will defend, the Provinces standing and how many of them fall.</summary>
    public sealed record CounterEstimate(int Attack, int Home, int Recruits, int Standing, int Lost);

    /// <summary>hlCounter: every opposing unit that may attack straightens and attacks; the viewer's unbowed Personalities at home and the face-up ones it can pay for defend.</summary>
    public static CounterEstimate CounterAttack(MatchView view)
    {
        var me = view.Players.Single(p => p.Id == view.ViewerId); var them = view.Players.Single(p => p.Id != view.ViewerId);
        static IEnumerable<CardView> Bodies(IEnumerable<CardView> cards) => cards.Where(c => c.Definition?.Type == CardType.Personality).DistinctBy(c => c.Id);
        static int Unit(PlayerView p, CardView c, bool straightened) => (straightened || !c.Bowed ? Math.Max(0, c.Force) : 0)
            + p.Home.Concat(p.Army).Where(a => a.AttachedTo == c.Id && a.Definition?.Type == CardType.Follower && (straightened || !a.Bowed)).DistinctBy(a => a.Id).Sum(a => Math.Max(0, a.Force));
        var attackers = Bodies(them.Home.Concat(them.Army)).Where(c => !c.MayNotAttack).Select(c => Unit(them, c, true)).Where(f => f > 0).ToArray();
        var home = Bodies(me.Home).Where(c => !c.Bowed).Select(c => Unit(me, c, false)).Where(f => f > 0).ToArray();
        var gold = Production(me.Stronghold, me.Clan) + me.Home.Sum(c => Production(c, me.Clan)); var recruits = new List<int>();
        var row = me.Provinces.Where(p => !p.Destroyed).SelectMany(DynastyCards).Where(c => c.FaceUp && c.Definition?.Type == CardType.Personality)
            .Select(c => (Force: Math.Max(0, c.Definition!.Force), Cost: ClanAligned(c.Definition, me.Clan) ? Math.Max(0, c.Definition.GoldCost - 2) : c.Definition.GoldCost));
        foreach (var body in row.Where(b => b.Force > 0).OrderByDescending(b => b.Force).ThenBy(b => b.Cost)) if (body.Cost <= gold) { gold -= body.Cost; recruits.Add(body.Force); }
        var strengths = me.Provinces.Where(p => !p.Destroyed).Select(p => p.Strength).ToArray();
        return new(attackers.Sum(), home.Sum(), recruits.Sum(), strengths.Length, ProvincesLost(attackers, [.. home, .. recruits], strengths));
    }

    /// <summary>hlCounter at the end of an attack's playout: hlCounterW percent of a Province for each one the counter-attack takes, and hlCounterL more when it takes them all, which ends the game.</summary>
    private static double CounterCharge(Ctx x, MatchView after)
    {
        if (!Rule(x, "hlCounter") || x.View.ActivePlayerId != x.Self.Id || x.View.Phase is not (Phase.AttackDeclaration or Phase.InfantryDeclaration or Phase.CavalryDeclaration) || after.TurnNumber != x.View.TurnNumber) return 0;
        var e = CounterAttack(after);
        return Knob(x, "hlCounterW", 60) / 100 * Knob(x, "lkP", 12) * e.Lost + (e.Lost > 0 && e.Lost == e.Standing ? Knob(x, "hlCounterL", 50) : 0);
    }

    /// <summary>The most Provinces an army can take, on Force alone: for each number of Provinces, the weakest, its units dealt so the margins over Strength are as even as possible; then the defenders,
    /// who see the attack first, save the Provinces that need the least.</summary>
    public static int ProvincesLost(int[] attackers, int[] defenders, int[] strengths)
    {
        var order = strengths.Order().ToArray(); var most = 0;
        for (var n = 1; n <= Math.Min(order.Length, attackers.Length); n++)
        {
            var margins = order.Take(n).Select(s => -s).ToArray();
            foreach (var force in attackers.OrderDescending()) margins[Array.IndexOf(margins, margins.Min())] += force;
            var free = defenders.OrderDescending().ToList(); var fallen = 0;
            foreach (var margin in margins.Where(m => m > 0).Order())
            {
                // the smallest single defender that holds it, else the largest ones until it is held; a Province that cannot be held costs no defender
                var used = free.Where(d => d >= margin).TakeLast(1).ToList();
                if (used.Count == 0) foreach (var d in free) { if (used.Sum() >= margin) break; used.Add(d); }
                if (used.Sum() < margin) { fallen++; continue; }
                foreach (var d in used) free.Remove(d);
            }
            most = Math.Max(most, fallen);
        }
        return most;
    }
}
