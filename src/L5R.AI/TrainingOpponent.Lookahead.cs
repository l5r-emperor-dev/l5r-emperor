using L5R.Core;

namespace L5R.AI;

// Issue #1206 (battle lookahead): instead of a rule guessing whether a battle is won, the bot plays its best few battle actions out to the end of the attack on
// copies of the match whose hidden cards are redealt (MatchEngine.Sample), with the Contender playing both seats, and keeps the action whose outcomes score best.
// Card-agnostic: the engine resolves every card; the score reads only Provinces, units, Honor and cards. Opt-in rule "look", and only when the caller supplies
// BotContext.Sampler (the bot-vs-bot arena does). Knobs:
//   lkK, lkN, lkM  candidates searched (3), samples per candidate (4), margin a searched action needs over the Contender's own first choice (0);
//   lkAtk, lkDef   also search whether to attack, and the defenders' assignment; lkVar: with lkDef, also compare the defence shapes of DefenceShapes;
//   lkDrop         after half the samples, stop playing out a candidate trailing the best by more than this (0, off);
//   lkOpp          the other seat is played by the Champion in playouts (an opponent model);
//   lkT            a search's time limit in seconds (10): past it the search is abandoned and the Contender's own choice stands, so a player is never kept waiting;
//   lkB            a search's work budget in playout decisions (0, none): past it the search ends as at lkT. Unlike the time limit it does not depend on the machine
//                  or its load, so arena arms run side by side compare fairly (block 7400 found the time limit cut arms run three at a time 5-8 times as often);
//   lkAny          anytime search: at the time limit, decide on the samples every candidate has completed instead of abandoning the search (none completed: as lkT);
//   lkP, lkU, lkH, lkC  the score's weights for a Province (12), a unit's Gold Cost plus Force (1), Honor (1.5) and a card in hand (1.5).
//   lkVal          the end state is scored by the learned win chance of ValueModel (in percent) instead of the material score;
//   lkPS, lkHS     Provinces worth more as fewer remain; Honor past lkHT (30) worth lkHx (3) times more. lkDedup: a move offered twice is searched once.
// The plan-driven parts (Mendon, 2026-11-10: "start with the plan and then make updated decisions based on new information"):
//   lkPlan    the attack is chosen by search: at the attack declaration, not attacking and each of AttackShapes are played out to the end of the attack; the best
//             becomes the turn plan's attack (BotContext.PlannedAttack), the infantry declaration carries it out, and searches it again if the table has changed;
//   lkShapes  with lkPlan, two more attack shapes: each unit alone at a Province it beats on its own Force, and the strongest pair at the weakest Province;
//   lkFar     with lkPlan, the attack's options are played out through the opponent's next attack, so units lost, Honor given away and the counter-attack count;
//   lkIntent  playouts are scored for the plan's intent: under Develop the bot's own units count lkIw (1.5) times, under Attack the opponent's Provinces, under Defend its own;
//   lkAct     an Action-phase move (outside battle: equipping, Holdings, other actions, passing) is searched too, played out through the end of this turn's attack;
//   lkMix     with lkBuy, the best Holding and the best Personality on offer are always searched; lkBH: purchase playouts run lkBH (2) turns ahead (also lkFar's);
//             lkBB: the budget of a search played through later turns (lkB times twice lkBH);
//   lkClock   a playout that ends with the next player at 40 Honor is scored as that player's Honor win (it is checked at the start of their turn); and one that ends with the
//             opponent within lkCl (1) rounds of 40 at the rate their Honor has climbed lately scores -lkCw (500) plus only the Provinces and Honor it took from them;
//   hlPass    (Highlander stage 1) in a battle the bot is ahead in, passing is always one of the moves searched (Mendon: pass when winning, force the opponent to act);
//   hlPassAll (Highlander stage 1) in every battle, passing is always one of the moves searched; nothing is barred (the ledger's useful half, block 12101);
//   hlLedger  (Highlander stage 1, the battle ledger) in a battle, passing is always searched, and a move whose playouts end the attack exactly as passing does (the same
//             Provinces, the same cards in play on both sides, the same winner) on every sample is dropped: a card is played only if it changes the result (Mendon's rounds 2-3);
//   hlHand    (Highlander stage 1) the k-th card in hand is worth lkC times (1 + hlHx / k): the last cards are worth more than the first (hlHx 1, so the last card counts double);
//   lkBuy     a Dynasty purchase is chosen by playing the best lkBK (3) purchases (or none) out on lkBN (3) samples through the bot's next attack; the score then also
//             counts each Holding's Gold production lkG (3) times.
// Highlander stage 2 (issue #1586), each off unless named:
//   hlAct     Action-phase moves are searched (as lkAct) with passing always among them; hlActFar: those playouts run through the bot's next attack;
//             hlActCost: only a move that spends something is searched (an equip, an ability with a Gold cost, an ability of a Holding);
//             hlActN (issue #1623): an Action-phase search in which no move spends anything plays hlActN samples (off: lkN);
//   lkTD      a defence search's time limit in seconds (lkT);
//   hlDefPass not defending is always one of the defences searched; hlDefFar: defence playouts run through the bot's next attack;
//   hlStay    (issue #1856) not defending is also searched with the Cavalry kept home: in "no defence" the playout still sends it at the Cavalry step, so staying out was never weighed;
//             and when staying home is worth as much as the best defence, the units stay home;
//   hlDefOne  with lkVar, one more defence shape: one defender to each threatened Province, the strongest to the most threatened.
public static partial class TrainingOpponent
{
    private const int RolloutDecisions = 400, LongRolloutDecisions = 2000;

    /// <summary>One move a search compares: the command, and for an attack plan the infantry assignment the playout then makes.</summary>
    private sealed record Option(ActionOption Action, GameCommand Command, string Label, Dictionary<string, int>? Infantry = null, bool Stays = false);

    private static (GameCommand Command, ActionOption Action)? LookAhead(Ctx x, (ActionOption Action, GameCommand Command, double Score)[] candidates)
    {
        if (x.Memory.Sampler is not { } sampler || !Rule(x, "look") || candidates.Length == 0) return null;
        x.Memory.SeenHonor.TryAdd(x.View.TurnNumber, x.Opponent.Honor); x.Memory.SeenOwnHonor.TryAdd(x.View.TurnNumber, x.Self.Honor);
        if (FinalTurnMove(x, candidates) is { } final) return final; // hlFinal (issue #1649): the final turn is not left to the search
        if (!Searched(x)) return null;
        if (Rule(x, "hlSpare") && x.View.PendingDuel is { Stage: "Focusing" }) return null; // issue #1773: a duel inside a battle was searched, and the search overruled the duel rule (T18)
        if (candidates.Any(c => CardRuleBars(x, c.Command))) candidates = [.. candidates.Where(c => !CardRuleBars(x, c.Command))]; // hlRedraw, hlLoad (issue #1677): a barred move is not searched
        if (Rule(x, "hlWon") && candidates.Any(c => SparesWonBattle(x, c.Action, c.Command))) candidates = [.. candidates.Where(c => !SparesWonBattle(x, c.Action, c.Command))];
        if (candidates.Length == 0) return null;
        // A plan built at declaration may fail a restriction that the engine checks only
        // at assignment. After a refusal, use the next ranked alternative at this version.
        if (Rule(x, "pxPolicy") && x.Memory.RejectionMessages(x.View.Version, "attack").Any()) return null;
        if (x.View.Phase == Phase.InfantryDeclaration) return KeepCavalryBack(x, candidates, FollowAttackPlan(x, sampler, candidates));
        if (x.View.Phase == Phase.CavalryDeclaration) return PlaceCavalry(x, sampler, candidates);
        // hlActCost (issue #1586): under hlAct, only a move that spends something is searched: an ability of a Holding (bowing it gives up its Gold) or one with a Gold cost, or an equip.
        if (x.View.Phase == Phase.Action && Rule(x, "hlActCost") && !Rule(x, "lkAct") && !Spends(x, candidates[0])) return null;
        if (x.View.Phase == Phase.AttackDeclaration && Rule(x, "lkPlan")) return PlanAttack(x, sampler, candidates);
        var dynasty = x.View.Phase == Phase.Dynasty;
        var pool = dynasty ? candidates.Where(c => c.Command.Type is "purchase" or "endDynasty").ToArray() : candidates;
        // Passing and passing every remaining battle are the same move in this battle; searching both spends the budget on a tie.
        // lkDedup: the same move offered twice (differing only in how it is paid for) is searched once, so the budget goes to a different move.
        if (Rule(x, "lkDedup")) pool = pool.DistinctBy(c => System.Text.Json.JsonSerializer.Serialize(c.Command with { SourceIds = null })).ToArray();
        var searched = pool.Where((c, i) => !IsPass(c.Command) || !pool.Take(i).Any(o => IsPass(o.Command))).Take((int)Knob(x, dynasty ? "lkBK" : "lkK", 3))
            .Select(c => new Option(c.Action, c.Command, Label(c.Command))).ToList();
        // lkMix: the best Holding and the best Personality on offer are always among the purchases searched, so the choice between economy and bodies is made by
        // playing both forward from this position (its threats and openings), not by the Contender's ranking (Mendon, 2026-11-11: decisions by opportunities and threats).
        if (dynasty && Rule(x, "lkMix"))
            foreach (var type in new[] { CardType.Holding, CardType.Personality })
                if (pool.FirstOrDefault(c => c.Command.Type == "purchase" && x.Card(c.Command.CardId)?.Definition?.Type == type) is { Action: not null } pick && !searched.Any(o => o.Command.CardId == pick.Command.CardId))
                    searched.Add(new(pick.Action, pick.Command, Label(pick.Command)));
        if (dynasty && pool.FirstOrDefault(c => c.Command.Type == "endDynasty") is { Action: not null } end && !searched.Any(o => o.Command.Type == "endDynasty"))
            searched.Add(new(end.Action, end.Command, "endDynasty")); // buying nothing more is always one of the options
        // lkVar: the defenders' assignment is searched over a few card-agnostic shapes besides the one the Contender's rules built (DefenceShapes).
        if (Rule(x, "lkVar") && candidates.FirstOrDefault(c => c.Command.Type == "assignDefense" && c.Command.Assignments is not null) is { Action: not null } defend)
            searched.AddRange(DefenceShapes(x, defend.Action).Where(a => !searched.Any(o => SameAssignment(o.Command.Assignments, a)))
                .Select(a => new Option(defend.Action, defend.Command with { Assignments = a }, "defend " + a.Count)));
        // lkStand (issue #1336, replay 115409): when the attack can take every Province the bot has left, its rules always defend (Mendon's last stand); the search may choose
        // among defences but not a pass, which its playouts can misjudge whenever the simulated attacker holds back.
        // hlDefPass (Highlander stage 2, issue #1586; Mendon: decline a defence that cannot hold): not defending is always one of the defences searched.
        var defending = x.View.Phase is Phase.DefenseAssignment or Phase.CavalryDefense;
        if (defending && Rule(x, "hlDefPass") && !searched.Any(o => IsPass(o.Command)) && candidates.FirstOrDefault(c => IsPass(c.Command)) is { Action: not null } decline)
            searched.Add(new(decline.Action, decline.Command, "no defence"));
        // hlStay: with Cavalry at home, "no defence" at the first step only postpones the choice; staying home is an option of its own.
        var riding = x.View.Phase == Phase.DefenseAssignment && PossibleCavalryForce(x.Self) > 0;
        if (defending && riding && Rule(x, "hlStay") && candidates.FirstOrDefault(c => IsPass(c.Command)) is { Action: not null } home)
            searched.Add(new(home.Action, home.Command, "stay home", Stays: true));
        // hlAct (issue #1586: Action-phase abilities Hard uses where Mendon passes): in the Action phase, passing is always one of the moves searched.
        if (x.View.Phase == Phase.Action && Rule(x, "hlAct") && !searched.Any(o => IsPass(o.Command)) && candidates.FirstOrDefault(c => IsPass(c.Command)) is { Action: not null } wait)
            searched.Add(new(wait.Action, wait.Command, "pass"));
        if (Rule(x, "lkStand") && candidates[0].Command.Type == "assignDefense" && LastStandApplies(x, candidates[0].Action)) searched.RemoveAll(o => IsPass(o.Command));
        // hlPass, hlPassAll, hlLedger (Highlander stage 1): passing joins the moves searched in a battle; under hlPass only when the bot is ahead on paper.
        var ledger = x.View.Phase == Phase.Battle && Rule(x, "hlLedger");
        if (x.View.Phase == Phase.Battle && (ledger || Rule(x, "hlPassAll") || Rule(x, "hlPass") && x.Odds is { Satisfied: true }) && !searched.Any(o => IsPass(o.Command))
            && candidates.Where(c => IsPass(c.Command)).OrderBy(c => c.Command.Type == "pass" ? 0 : 1).FirstOrDefault() is { Action: not null } hold)
            searched.Add(new(hold.Action, hold.Command, "pass"));
        if (searched.Count < 2 || candidates[0].Command != searched[0].Command) return null;
        var results = ledger ? new string?[searched.Count][] : null;
        // hlDefFar, hlActFar (issue #1586): a defence or an Action-phase move is played out through the bot's own next attack, so the units a defence spends and what an
        // ability gains for later turns count (the brief's stage 2: the playout through the next turn).
        var far = dynasty || defending && Rule(x, "hlDefFar") || x.View.Phase == Phase.Action && Rule(x, "hlActFar");
        var samples = (int)Knob(x, dynasty ? "lkBN" : "lkN", dynasty ? 3 : 4);
        // hlActN (issue #1623): an Action-phase search in which no move spends anything (Spends) plays this many samples, not lkN: such a move risks less, and most of
        // hlAct's thinking time is spent there.
        if (x.View.Phase == Phase.Action && Knob(x, "hlActN", 0) is > 0 and var few && !searched.Any(o => Spends(x, (o.Action, o.Command, 0)))) samples = Math.Min(samples, (int)few);
        if (Search(x, sampler, searched, samples, far, results) is not { } values) return null;
        if (results is not null) Ledger(x, searched, values, results);
        var best = Enumerable.Range(0, searched.Count).MaxBy(i => values[i]);
        if (defending && Rule(x, "hlStay") && searched.FindIndex(o => riding ? o.Stays : IsPass(o.Command)) is >= 0 and var stay && values[stay] >= values[best]) return (searched[stay].Command, searched[stay].Action);
        return best > 0 && values[best] > values[0] + Knob(x, "lkM", 0) ? (searched[best].Command, searched[best].Action) : null;
    }

    /// <summary>hlLedger: a move that ends the attack exactly as passing does on every sample it was played on changes nothing but the cards it spends, and is not chosen.</summary>
    private static void Ledger(Ctx x, List<Option> options, double[] values, string?[][] results)
    {
        var pass = options.FindIndex(o => IsPass(o.Command));
        if (pass < 0 || results[pass] is not { Length: > 0 } held) return;
        for (var i = 0; i < options.Count; i++)
            if (i != pass && results[i] is { Length: > 0 } r && r.Length == held.Length && r.Zip(held).All(p => p.First is not null && p.First == p.Second))
            {
                values[i] = double.MinValue / 8;
                x.Memory.LookLog.Add($"T{x.View.TurnNumber} {x.View.Phase} v{x.View.Version}: {options[i].Label} ends the attack as passing does; not played");
            }
    }

    /// <summary>hlLedger: the result of an attack as a playout ends it: the winner, both sides' standing Provinces and every card in play on either side.</summary>
    private static string Result(MatchView view) => $"{view.WinnerId}|" + string.Join("|", view.Players.OrderBy(p => p.Id).Select(p =>
        string.Join(",", p.Provinces.Where(q => !q.Destroyed).Select(q => q.Index).Order()) + ":" + string.Join(",", p.Home.Concat(p.Army)
            .Where(c => c.Definition?.Type is CardType.Personality or CardType.Follower or CardType.Item or CardType.Spell).Select(c => c.Id).Order(StringComparer.Ordinal))));

    /// <summary>lkStand: the last-stand rules apply here, as in the Contender's defence (CavalryLastStandPlan, LastStandProvince).</summary>
    private static bool LastStandApplies(Ctx x, ActionOption defend) =>
        CavalryLastStandPlan(x, defend, null) is not null || LastStandProvince(x, defend.Provinces ?? x.Self.Provinces.Where(p => !p.Destroyed).Select(p => p.Index).ToArray()) is not null;

    /// <summary>The mean value of each option over the same redealt samples (a paired comparison), logged with the time it took; null when it ran past its time limit (lkT).</summary>
    private static double[]? Search(Ctx x, Func<ulong, MatchEngine> sampler, IReadOnlyList<Option> options, int samples, bool throughNextAttack = false, string?[][]? results = null)
    {
        var ends = results is null ? null : options.Select(_ => new List<string?>()).ToArray();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var sums = new double[options.Count]; var counts = new int[options.Count];
        var live = Enumerable.Range(0, options.Count).ToList();
        var drop = Knob(x, "lkDrop", 0);
        // lkTD (issue #1586): a defence's time limit, when it differs from lkT; a defence played through the next turn (hlDefFar) takes about twice the other searches.
        // lkTA, lkTP (issue #1811): the same for an Action-phase search and a purchase, so a rule that needs longer there can be given it without slowing every other search.
        var seconds = x.View.Phase switch
        {
            Phase.DefenseAssignment or Phase.CavalryDefense => Knob(x, "lkTD", Knob(x, "lkT", 10)),
            Phase.Action => Knob(x, "lkTA", Knob(x, "lkT", 10)),
            Phase.Dynasty => Knob(x, "lkTP", Knob(x, "lkT", 10)),
            _ => Knob(x, "lkT", 10)
        };
        var limit = DateTime.UtcNow.AddSeconds(seconds * x.Memory.LimitScale);
        var deadline = x.Memory.Deadline is { } cutoff && cutoff < limit ? cutoff : limit;
        var rounds = 0; x.Memory.LookWork = 0;
        void Note(bool cut) { if (cut) x.Memory.SearchesCut++; x.Memory.Searches?.Add(new(x.View.Phase, clock.Elapsed.TotalSeconds, options.Count, rounds, samples, cut, x.Memory.LimitScale > 1)); }
        try
        {
            for (var s = 0; s < samples; s++)
            {
                // lkDrop: after half the samples, a candidate trailing the best by more than this is not played out further (successive halving).
                if (drop > 0 && s == samples / 2 && live.Count > 1) { var lead = live.Max(i => sums[i] / counts[i]); live.RemoveAll(i => sums[i] / counts[i] < lead - drop); }
                var seed = (ulong)x.View.Version * 1_000_003UL + (ulong)s * 7919UL + (ulong)x.View.ViewerId;
                // A round is added only once every live candidate has played this sample, so a search cut short (lkAny) still compares like with like.
                var round = live.ToDictionary(i => i, i => SafePlayout(x, sampler, seed, options[i], throughNextAttack, deadline));
                foreach (var (i, (value, end)) in round) { sums[i] += value; counts[i]++; ends?[i].Add(end); }
                rounds++;
            }
        }
        catch (BotDeadlineException) when ((x.Memory.Deadline is not { } game || DateTime.UtcNow < game) && Rule(x, "lkAny") && rounds > 0)
        {
            Note(cut: true);
            x.Memory.LookLog.Add($"T{x.View.TurnNumber} {x.View.Phase} v{x.View.Version}: limit after {rounds} of {samples} samples ({x.Memory.LookWork} decisions), deciding on those");
        }
        catch (BotDeadlineException) when (x.Memory.Deadline is not { } game || DateTime.UtcNow < game)
        {
            Note(cut: true);
            x.Memory.ThinkMs.Add(clock.Elapsed.TotalMilliseconds);
            var fallback = Rule(x, "pxPolicy") ? "Proxy" : "Contender";
            x.Memory.LookLog.Add($"T{x.View.TurnNumber} {x.View.Phase} v{x.View.Version} {clock.Elapsed.TotalMilliseconds:0}ms {x.Memory.LookWork}w: over the limit, the {fallback}'s choice stands");
            return null;
        }
        if (rounds == samples) Note(cut: false);
        var values = Enumerable.Range(0, options.Count).Select(i => live.Contains(i) ? sums[i] / counts[i] : double.MinValue / 8).ToArray();
        if (results is not null) for (var i = 0; i < options.Count; i++) results[i] = live.Contains(i) ? [.. ends![i]] : [];
        x.Memory.ThinkMs.Add(clock.Elapsed.TotalMilliseconds);
        x.Memory.LookLog.Add($"T{x.View.TurnNumber} {x.View.Phase} v{x.View.Version} {clock.Elapsed.TotalMilliseconds:0}ms {x.Memory.LookWork}w: {string.Join(" | ", options.Select((o, i) => $"{o.Label} {values[i]:0.0}"))} -> {Array.IndexOf(values, values.Max())}");
        return values;
    }

    /// <summary>Issue #1206: stops a decision that has run past the seat's deadline (BotContext.Deadline).</summary>
    internal static void CheckDeadline(BotContext memory)
    {
        if (memory.Abandoned) throw new BotDeadlineException("the decision was abandoned");
        if (memory.Deadline is { } deadline && DateTime.UtcNow > deadline) throw new BotDeadlineException("a decision ran past the bot's deadline");
    }

    private static string Label(GameCommand command) => command.Type + (command.AbilityId ?? command.CardId) switch { null => "", var id => "/" + id };

    // Battle actions always; with lkAtk or lkPlan the attack, with lkDef the choice of defenders, with lkBuy the Dynasty purchases, with lkAct Action-phase moves.
    private static bool Searched(Ctx x) => x.View.Phase switch
    {
        Phase.Battle => true,
        Phase.AttackDeclaration => Rule(x, "lkAtk") || Rule(x, "lkPlan"),
        Phase.InfantryDeclaration => Rule(x, "lkPlan"),
        Phase.CavalryDeclaration => Rule(x, "hlCav"),
        Phase.DefenseAssignment or Phase.CavalryDefense => Rule(x, "lkDef"),
        Phase.Dynasty => Rule(x, "lkBuy"),
        Phase.Action => Rule(x, "lkAct") || Rule(x, "hlAct"),
        _ => false
    };

    private static bool InAttack(Phase phase) => phase is Phase.AttackDeclaration or Phase.InfantryDeclaration or Phase.DefenseAssignment or Phase.CavalryDeclaration or Phase.CavalryDefense or Phase.BattleSelection or Phase.Battle;

    // ---- the attack plan (lkPlan) ---------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>At the attack declaration: not attacking, and attacking with each shape, played out to the end of the attack; the best becomes the plan.</summary>
    private static (GameCommand, ActionOption)? PlanAttack(Ctx x, Func<ulong, MatchEngine> sampler, (ActionOption Action, GameCommand Command, double Score)[] candidates)
    {
        var declare = candidates.FirstOrDefault(c => c.Command.Type == "declareAttack");
        var pass = candidates.FirstOrDefault(c => IsPass(c.Command));
        if (declare.Action is null) return null;
        var options = new List<Option>();
        // hlRace (issue #1649): behind in the Honor race, the bot attacks (Mendon: "it plays as a military deck until it is ahead").
        if (pass.Action is not null && !(Rule(x, "hlRace") && BehindInHonorRace(x))) options.Add(new(pass.Action, pass.Command, "no attack"));
        // The policy chooses an assignment from the real infantry offers after declaration.
        // Leave the playout unconstrained for that candidate, alongside the usual shapes.
        if (Rule(x, "pxPolicy")) options.Add(new(declare.Action, declare.Command, "proxy assignment"));
        options.AddRange(AttackShapes(x).Select(s => new Option(declare.Action, declare.Command, s.Label, s.Assignment)));
        if (options.Count == 1 && options[0].Infantry is { } only) { x.Memory.PlannedAttack = (x.View.TurnNumber, only, options[0].Label); return (options[0].Command, options[0].Action); }
        // hlWhy (issue #1695): no shape has a reason, so there is no attack; the Contender's own choice is not asked.
        if (options.Count == 1 && Rule(x, "hlWhy"))
        {
            x.Memory.PlannedAttack = null;
            x.Memory.PlanLog.Add($"T{x.View.TurnNumber} no attack: no army beats what can defend");
            return (options[0].Command, options[0].Action);
        }
        if (options.Count < 2) return null;
        if (Search(x, sampler, options, (int)Knob(x, "lkN", 4), Rule(x, "lkFar")) is not { } values) { x.Memory.PlannedAttack = null; return null; }
        var best = BestAttack(x, options, values);
        x.Memory.PlannedAttack = best.Infantry is null ? null : (x.View.TurnNumber, best.Infantry, best.Label);
        x.Memory.PlanLog.Add($"T{x.View.TurnNumber} attack plan by search: {best.Label} ({string.Join(", ", options.Select((o, i) => $"{o.Label} {values[i]:0.0}"))})");
        return (best.Command, best.Action);
    }

    /// <summary>At the infantry declaration: the planned shape, as far as its units and Provinces are still legal; searched again when nothing of it is.</summary>
    private static (GameCommand, ActionOption)? FollowAttackPlan(Ctx x, Func<ulong, MatchEngine> sampler, (ActionOption Action, GameCommand Command, double Score)[] candidates)
    {
        var attack = candidates.FirstOrDefault(c => c.Command.Type == "attack");
        if (attack.Action is null) return null;
        if (Rule(x, "pxPolicy") && x.Memory.PlannedAttack is null) return null;
        if (x.Memory.PlannedAttack is { } plan && plan.Turn == x.View.TurnNumber && Legal(attack.Action, plan.Assignment) is { Count: > 0 } kept)
        {
            x.Memory.PlanLog.Add($"T{x.View.TurnNumber} infantry: the planned {plan.Label}{(kept.Count < plan.Assignment.Count ? $" ({plan.Assignment.Count - kept.Count} unit(s) no longer able)" : "")}");
            return (attack.Command with { Assignments = kept }, attack.Action);
        }
        // The table changed since the plan (or there was none): the shapes are searched again from here.
        // hlAim: the Contender's own assignment is aimed at the better cards too, whether or not a search follows
        var own = Reaim(x, attack.Action, attack.Command); (GameCommand, ActionOption)? unsearched = own != attack.Command && candidates[0].Command.Type == "attack" ? (own, attack.Action) : null;
        var options = new List<Option> { new(attack.Action, own, "contender") };
        foreach (var (label, shape) in AttackShapes(x))
        {
            var a = Legal(attack.Action, shape);
            if (a.Count > 0 && !options.Any(o => SameAssignment(o.Command.Assignments, a))) options.Add(new(attack.Action, attack.Command with { Assignments = a }, $"{label} ({a.Count})")); // the shape's name in the search log (step 4 reads it)
        }
        if (options.Count < 2) return unsearched;
        if (Search(x, sampler, options, (int)Knob(x, "lkN", 4), Rule(x, "lkFar")) is not { } values) return unsearched;
        var best = BestAttack(x, options, values);
        x.Memory.PlanLog.Add($"T{x.View.TurnNumber} infantry re-planned by search: {best.Label}");
        return (best.Command, best.Action);
    }

    private static Dictionary<string, int> Legal(ActionOption action, Dictionary<string, int> assignment) =>
        assignment.Where(p => (action.TargetIds is null || action.TargetIds.Contains(p.Key)) && (action.Provinces is null || action.Provinces.Contains(p.Value)))
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);

    /// <summary>Attacks worth comparing, whatever the cards: everyone at the weakest Province; the strongest units until they beat the weakest Province and every
    /// unbowed enemy defender (the rest kept home); the strongest units spread so each Province they reach is beaten on Force; and the single strongest unit (a probe).</summary>
    /// <summary>The attack shapes lkPlan compares: the Contender's own (below), then, under lkRead, the Read's opportunity options that repeat none of them.</summary>
    private static IEnumerable<(string Label, Dictionary<string, int> Assignment)> AttackShapes(Ctx x)
    {
        var listed = BaseShapes(x).ToList(); // ReadShapes adds to it as it is read
        foreach (var shape in listed.ToArray().Concat(ReadShapes(x, listed)).Where(s => !Rule(x, "hlWhy") || HasReason(x, s.Label, s.Assignment))) yield return shape;
    }

    private static IEnumerable<(string Label, Dictionary<string, int> Assignment)> BaseShapes(Ctx x)
    {
        var units = x.Self.Home.Where(c => c.Definition?.Type == CardType.Personality && !c.Bowed && !c.MayNotAttack && UnitForce(x, c) > 0)
            .OrderByDescending(c => UnitForce(x, c)).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
        var targets = ByAim(x, x.Opponent.Provinces.Where(p => !p.Destroyed), p => p.Strength);
        if (units.Count == 0 || targets.Length == 0) yield break;
        var weakest = targets[0]; var defence = ArmyForce(x.Opponent.Home);
        yield return ("all at the weakest", units.ToDictionary(u => u.Id, _ => weakest.Index, StringComparer.Ordinal));
        var raze = new Dictionary<string, int>(StringComparer.Ordinal); var force = 0;
        foreach (var unit in units) { if (force > weakest.Strength + defence) break; raze[unit.Id] = weakest.Index; force += UnitForce(x, unit); }
        if (raze.Count < units.Count) yield return ("enough to raze", raze);
        // hlAim (issue #1698): the same two at the Province worth most, when that is not the weakest.
        if (Rule(x, "hlAim") && targets.MaxBy(p => Prize(x, p)) is { } best && best.Index != weakest.Index)
        {
            yield return ("all at the best", units.ToDictionary(u => u.Id, _ => best.Index, StringComparer.Ordinal));
            var enough = new Dictionary<string, int>(StringComparer.Ordinal); var sent = 0;
            foreach (var unit in units) { if (sent > best.Strength + defence) break; enough[unit.Id] = best.Index; sent += UnitForce(x, unit); }
            if (enough.Count < units.Count) yield return ("enough at the best", enough);
        }
        var spread = new Dictionary<string, int>(StringComparer.Ordinal); var free = new Queue<CardView>(units);
        foreach (var province in targets)
        {
            var sent = 0;
            while (free.Count > 0 && sent <= province.Strength) { var unit = free.Dequeue(); spread[unit.Id] = province.Index; sent += UnitForce(x, unit); }
            if (free.Count == 0) break;
        }
        if (spread.Values.Distinct().Count() > 1) yield return ("spread", spread);
        if (units.Count > 1) yield return ("probe", new(StringComparer.Ordinal) { [units[0].Id] = weakest.Index });
        if (!Rule(x, "lkShapes")) yield break;
        // lkShapes: each unit alone at a Province it beats on its own Force (strongest unit at the strongest Province it beats), the rest home; Mendon's split attacks.
        var split = new Dictionary<string, int>(StringComparer.Ordinal); var open = targets.ToList();
        foreach (var unit in units)
            if (open.Where(p => UnitForce(x, unit) > p.Strength).OrderByDescending(p => p.Strength).FirstOrDefault() is { } beaten) { split[unit.Id] = beaten.Index; open.Remove(beaten); }
        if (split.Values.Distinct().Count() > 1) yield return ("split", split);
        // and the strongest two units together at the weakest Province, the rest home (a raze that keeps defenders back).
        if (units.Count > 2) yield return ("pair", new(StringComparer.Ordinal) { [units[0].Id] = weakest.Index, [units[1].Id] = weakest.Index });
    }

    /// <summary>lkRead (step 4): the Read's opportunity options (the lone unit, the split, the sufficient group, everything; Questions.Of) as further candidate assignments for lkPlan, each labelled
    /// "read:" plus the option's label, restricted to the units the declaration offers and left out when it repeats a shape already listed.</summary>
    private static IEnumerable<(string Label, Dictionary<string, int> Assignment)> ReadShapes(Ctx x, List<(string Label, Dictionary<string, int> Assignment)> listed)
    {
        if (!Rule(x, "lkRead") || ReadAnswers(x) is not { } answers) yield break;
        var offered = x.Self.Home.Where(c => c.Definition?.Type == CardType.Personality && !c.Bowed && !c.MayNotAttack).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var option in answers.Opportunity.Options.Where(o => !o.IsHold))
        {
            var assignment = option.Assignment.Where(a => offered.Contains(a.Key)).ToDictionary(a => a.Key, a => a.Value, StringComparer.Ordinal);
            if (assignment.Count == 0 || listed.Any(l => SameAssignment(l.Assignment, assignment))) continue;
            listed.Add(("read:" + option.Label, assignment));
            yield return ("read:" + option.Label, assignment);
        }
    }

    // ---- defence shapes (lkVar) ---------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Defences worth comparing, whatever the cards: every defender at the most threatened Province; at each threatened Province in turn, the strongest
    /// units until it holds on Force (the rest kept home); and the single strongest unit there (presence for the bot's removals, nothing more risked).</summary>
    private static IEnumerable<Dictionary<string, int>> DefenceShapes(Ctx x, ActionOption action)
    {
        var legal = action.TargetIds?.ToHashSet(StringComparer.Ordinal);
        var units = x.Self.Home.Where(c => c.Definition?.Type == CardType.Personality && !c.Bowed && (legal is null || legal.Contains(c.Id)))
            .OrderByDescending(c => UnitForce(x, c)).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
        var threatened = x.Self.Provinces.Where(p => !p.Destroyed && (action.Provinces is null || action.Provinces.Contains(p.Index)) && AttackersAt(x, p.Index) > 0)
            .OrderByDescending(p => AttackersAt(x, p.Index) - p.Strength).ToArray();
        if (units.Count == 0 || threatened.Length == 0) yield break;
        yield return units.ToDictionary(u => u.Id, _ => threatened[0].Index, StringComparer.Ordinal);
        var holding = new Dictionary<string, int>(StringComparer.Ordinal); var free = new Queue<CardView>(units);
        foreach (var province in threatened)
        {
            var force = ArmyForce(x.Self.Army.Where(c => c.ProvinceIndex == province.Index));
            while (free.Count > 0 && province.Strength + force <= AttackersAt(x, province.Index)) { var unit = free.Dequeue(); holding[unit.Id] = province.Index; force += UnitForce(x, unit); }
        }
        if (holding.Count > 0) yield return holding;
        yield return new(StringComparer.Ordinal) { [units[0].Id] = threatened[0].Index };
        // hlDefOne (issue #1586; Mendon's defence rule, interview round 1: one defender a Province): the strongest units, one to each threatened Province, most threatened first.
        if (Rule(x, "hlDefOne") && threatened.Length > 1 && units.Count > 1)
            yield return threatened.Zip(units).ToDictionary(p => p.Second.Id, p => p.First.Index, StringComparer.Ordinal);
    }

    private static bool SameAssignment(Dictionary<string, int>? a, Dictionary<string, int> b) => a is not null && a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var v) && v == p.Value);

    /// <summary>hlActCost: the move spends a resource: an equip, an ability with a Gold cost, or an ability of a Holding.</summary>
    private static bool Spends(Ctx x, (ActionOption Action, GameCommand Command, double Score) move) =>
        move.Command.Type == "equip" || move.Command.Type == "useAbility" && (move.Action.Gold is { Cost: > 0 } || x.Card(move.Command.CardId)?.Definition?.Type == CardType.Holding);

    private static bool IsPass(GameCommand command) => command.Type is "pass" or "passAllBattles";

    // ---- playouts -----------------------------------------------------------------------------------------------------------------------------------------------------

    // A redealt copy can hold a combination the real match never reaches (a card where its owner's deck could not have put it); a playout the engine cannot finish is no evidence either way.
    private static (double Value, string? End) SafePlayout(Ctx x, Func<ulong, MatchEngine> sampler, ulong seed, Option option, bool throughNextAttack, DateTime deadline)
    {
        try { return Playout(x, sampler(seed), option, throughNextAttack, deadline); }
        catch (Exception e) when (e is not BotDeadlineException) { x.Memory.LookLog.Add($"playout failed: {e.GetType().Name}: {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("L5R."))?.Trim()}"); return (0, null); }
    }

    /// <summary>The value, to the deciding seat, of playing the option on one redealt copy and letting the Contender play both seats until the attack is over
    /// (or, for a purchase, until the bot's own next attack is over). An attack plan's infantry assignment is made as planned.</summary>
    private static (double Value, string? End) Playout(Ctx x, MatchEngine game, Option option, bool throughNextAttack, DateTime deadline)
    {
        var before = Material(x, x.View); // a sample shows its viewer exactly this view (HiddenSampleTests)
        return PlayOn(x, game, option, throughNextAttack, deadline) is { } after ? (EndScore(x, after, before), Result(after)) : (double.MinValue / 4, null);
    }

    /// <summary>The playout itself: the option played on the redealt copy, then the Contender on both seats to the playout's end; the deciding seat's view there, or null when the option is refused.</summary>
    private static MatchView? PlayOn(Ctx x, MatchEngine game, Option option, bool throughNextAttack, DateTime deadline)
    {
        var me = x.View.ViewerId;
        if (!game.Execute(option.Command).Accepted) return null;
        var bots = new BotContext[2];
        // lkFight (step 4): the viewer's playout bot plays its battles by the Fight (family E's exchange policy, readE) instead of the Contender's battle rules
        for (var seat = 0; seat < 2; seat++) bots[seat] = seat != me && Rule(x, "lkOpp") ? new BotContext() : BotContext.Contender(rules: x.Memory.Rules.Where(r => r != "look").Concat(seat == me && Rule(x, "lkFight") && !x.Memory.Has("readE") ? ["readE"] : []));
        bots[me].Archetype = x.Memory.Archetype; bots[me].Profile = x.Memory.Profile;
        bots[0].Deadline = bots[1].Deadline = deadline; // a playout bot stuck in one decision is stopped too
        var fromAction = x.View.Phase == Phase.Action; // lkAct: an Action-phase move is played out through the end of this turn's attack
        var turn = x.View.TurnNumber; var infantry = option.Infantry; var horizon = (int)Knob(x, "lkBH", 2);
        // a playout through later turns does several times a battle's work: its search's budget is lkBB, by default lkB times twice the horizon
        var budget = (int)(throughNextAttack ? Knob(x, "lkBB", Knob(x, "lkB", 0) * horizon * 2) : Knob(x, "lkB", 0));
        for (var n = 0; n < (throughNextAttack ? LongRolloutDecisions * horizon / 2 : RolloutDecisions); n++)
        {
            if (game.WinnerId is not null) break;
            if (x.Memory.Abandoned || DateTime.UtcNow > deadline) throw new BotDeadlineException("a lookahead playout ran past its deadline");
            if (++x.Memory.LookWork > budget && budget > 0) throw new BotDeadlineException("a lookahead search used up its work budget");
            if (throughNextAttack ? game.TurnNumber > turn + horizon || game.TurnNumber == turn + horizon && game.Phase >= Phase.Dynasty : game.TurnNumber != turn || !InAttack(game.Phase) && !(fromAction && game.Phase == Phase.Action)) break;
            var seat = game.PendingChoicePlayerId ?? game.PriorityPlayerId;
            var actions = game.QueryActions(seat);
            if (!actions.Any(a => a.Enabled && a.Type is not ("concede" or "wait"))) { seat = 1 - seat; actions = game.QueryActions(seat); }
            if (infantry is not null && seat == me && game.Phase == Phase.InfantryDeclaration && actions.FirstOrDefault(a => a.Enabled && a.Type == "attack" && a.Command is not null) is { } attack)
            {
                var planned = Legal(attack, infantry); infantry = null;
                if (planned.Count > 0 && game.Execute(attack.Command! with { Assignments = planned }).Accepted) continue;
            }
            if (option.Stays && seat == me && game.Phase == Phase.CavalryDefense && actions.FirstOrDefault(a => a.Enabled && a.Type == "pass" && a.Command is not null) is { } stays && game.Execute(stays.Command!).Accepted) continue;
            var decision = Choose(game.GetView(seat), actions, bots[seat]);
            if (decision.Command is null) break;
            if (!game.Execute(decision.Command).Accepted) bots[seat].NoteRejection(game.Version, decision.Command, null);
        }
        return game.GetView(me);
    }

    /// <summary>A playout's end scored for the deciding seat: by ValueModel (lkVal), as a decided game, by the Honor clock (lkClock), or as the change in Material.</summary>
    private static double EndScore(Ctx x, MatchView after, double before)
    {
        var me = after.ViewerId;
        // lkVal: the end state is scored as the learned chance of winning, in percent (ValueModel); a decided game is 100 or 0.
        if (Rule(x, "lkVal")) return after.WinnerId is { } decided ? decided == me ? 100 : 0 : 100 / (1 + Math.Exp(-ValueModel.Logit(after)));
        if (after.WinnerId is { } winner) return winner == me ? 1000 : -1000;
        if (Rule(x, "lkClock") && Clock(x, after) is { } clock) return clock;
        return Material(x, after) - before + AimScore(x, after) - CounterCharge(x, after);
    }

    /// <summary>lkClock: the Honor win a playout's end leads to before the bot can act again, or null. The player whose turn comes next wins at 40 Honor at its start;
    /// beyond that, the opponent's Honor is projected at the rate it climbed over the last round or more the bot saw.</summary>
    private static double? Clock(Ctx x, MatchView after)
    {
        var me = after.Players.Single(p => p.Id == after.ViewerId); var them = after.Players.Single(p => p.Id != after.ViewerId);
        var next = after.ActivePlayerId == me.Id ? them : me;
        if (next.Honor >= 40) return next == me ? 1000 : -1000;
        var turn = x.View.TurnNumber; var seen = x.Memory.SeenHonor.Where(s => s.Key <= turn - 2).OrderByDescending(s => s.Key).Select(s => (int?)s.Key).FirstOrDefault();
        if (seen is not { } from) return null;
        var perRound = 2.0 * (x.Opponent.Honor - x.Memory.SeenHonor[from]) / (turn - from);
        if (perRound <= 0 || them.Honor + perRound * Knob(x, "lkCl", 1) < 40) return null;
        // the units a race costs do not matter; only what slows the opponent does: Provinces taken from them and Honor they lost
        var was = x.Opponent;
        return -Knob(x, "lkCw", 500) + Knob(x, "lkP", 12) * (was.Provinces.Count(p => !p.Destroyed) - them.Provinces.Count(p => !p.Destroyed)) + Knob(x, "lkH", 1.5) * (was.Honor - them.Honor);
    }

    /// <summary>The deciding seat's standing, card-agnostically: Provinces, the Gold and Force of what is in play, Honor and cards in hand, each side's minus the other's.
    /// With lkIntent the plan's intent weights it: Develop the bot's own units, Attack the opponent's Provinces, Defend the bot's own Provinces.</summary>
    private static double Material(Ctx x, MatchView view)
    {
        double province = Knob(x, "lkP", 12), unit = Knob(x, "lkU", 1), honor = Knob(x, "lkH", 1.5), card = Knob(x, "lkC", 1.5);
        var intent = Rule(x, "lkIntent") ? x.Plan?.Intent : null; var lean = Knob(x, "lkIw", 1.5);
        var gold = Knob(x, "lkG", Rule(x, "lkBuy") ? 3 : 0); // a purchase's worth includes the economy it buys; a battle rarely changes Holdings
        // lkPS: a Province is worth more the fewer remain (losing the last of four costs four times the first); lkHS: each point of Honor past lkHT (30) counts lkHx (3) more, as the Honor win nears.
        var scarce = Rule(x, "lkPS"); var steep = Rule(x, "lkHS"); double threshold = Knob(x, "lkHT", 30), extra = Knob(x, "lkHx", 3);
        double Provinces(int n) => scarce ? Enumerable.Range(1, n).Sum(k => 4.0 / k) : n;
        var hand = Rule(x, "hlHand"); var handExtra = Knob(x, "hlHx", 1);
        double Cards(int n) => hand ? Enumerable.Range(1, n).Sum(k => 1 + handExtra / k) : n; // hlHand: the k-th card is worth 1 + hlHx / k cards
        double Side(PlayerView p, bool mine) =>
            province * (mine && intent == PlanIntent.Defend || !mine && intent == PlanIntent.Attack ? lean : 1) * Provinces(p.Provinces.Count(q => !q.Destroyed))
            + (steep ? honor * extra * Math.Max(0, p.Honor - threshold) : 0)
            + unit * (mine && intent == PlanIntent.Develop ? lean : 1) * p.Home.Concat(p.Army).Where(c => c.Definition?.Type is CardType.Personality or CardType.Follower or CardType.Item).Sum(c => c.Definition!.GoldCost + Math.Max(0, c.Definition.Force))
            + honor * p.Honor + card * Cards(p.HandCount)
            + gold * p.Home.Where(c => c.Definition?.Type == CardType.Holding).Sum(c => c.Definition!.GoldProduction);
        return Side(view.Players.Single(p => p.Id == view.ViewerId), true) - Side(view.Players.Single(p => p.Id != view.ViewerId), false);
    }
}
