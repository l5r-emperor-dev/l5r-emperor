using System.Text.Json;
using L5R.Core;

namespace L5R.AI;

// #1633. The fitting instrument and the player use the same generator. The input ends at
// the acting seat's view, offers and memory. No engine, history of future moves or replay.
public sealed record ProxyOption(ActionOption Offer, GameCommand Command, double HardScore, Dictionary<string, double> Features);
public sealed record ProxyDecision(string Family, ProxyOption[] Options);

public static partial class TrainingOpponent
{
    /// <summary>Build options in pre-search rule order. Used to record the design matrix before looking at a label.</summary>
    public static ProxyDecision ProxyOptions(MatchView view, ActionOption[] actions, BotContext memory)
    {
        memory.Observe(view);
        if (memory.UsePlannerTriage) memory.NoteBattleActions(view);
        var x = NewCtx(view, actions, memory);
        if (memory.UsePlanner) x = x with { Plan = PlanFor(x) };
        return ProxyOptions(x);
    }

    /// <summary>When following a public game record the actual earlier action, after exporting that decision.</summary>
    public static void ProxyRemember(MatchView view, GameCommand command, BotContext memory)
    {
        if (command.PlayerId != view.ViewerId) throw new ArgumentException("Expected the acting seat's own command.");
        Remember(NewCtx(view, [], memory), command);
        if (command.Type is "useAbility" or "playStrategy" or "equip")
            memory.NoteUse(view.TurnNumber, command.AbilityId, command.CardId);
    }

    private static string ProxyContext(MatchView v, ActionOption[] offers)
    {
        if (v.PendingDuel is not null) return v.PendingDuel.Stage is "Focusing" or "DuelistRefocus" ? "focus" : "duel";
        if (offers.Any(o => o.Type == "discardHand")) return "discard";
        if (offers.Any(o => o.Type == "proclaim")) return "proclaim";
        if (offers.Any(o => o.Type == "declineReaction")) return "reaction";
        return v.Phase switch
        {
            Phase.AttackDeclaration => "declare",
            Phase.InfantryDeclaration or Phase.CavalryDeclaration => "attack",
            Phase.DefenseAssignment or Phase.CavalryDefense => "defend",
            Phase.Battle => "battle",
            Phase.BattleSelection => "select",
            Phase.Dynasty or Phase.DynastyDiscard => "buy",
            Phase.Action => "action",
            _ => "other"
        };
    }

    // Only the offer's explicit templates are expanded. Gold sources are chosen by the
    // normal completer. Two payments for the same option must not get two votes.
    private static string ProxyKey(GameCommand c) => JsonSerializer.Serialize(c with
    {
        ExpectedVersion = 0,
        SourceIds = null,
        PaymentDiscards = null,
        CardIds = c.CardIds?.Order(StringComparer.Ordinal).ToArray(),
        Provinces = c.Provinces?.Order().ToArray(),
        Assignments = c.Assignments?.OrderBy(a => a.Key, StringComparer.Ordinal).ToDictionary()
    });

    private static ProxyDecision ProxyOptions(Ctx x)
    {
        var v = x.View;
        var offers = x.Actions.Where(o => o.Enabled && o.Type is not ("concede" or "wait")).ToArray();
        var family = ProxyContext(v, offers);
        var duel = v.PendingDuel is null ? null : DuelOpponent.Choose(v, offers);
        var baseOptions = new List<ProxyOption>();
        var alternatives = new List<ProxyOption>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(ActionOption a, GameCommand? c, bool original)
        {
            if (c is null || c.PlayerId != v.ViewerId || c.ExpectedVersion != v.Version) return;
            // Complete can reapply the first target's payment to a different free target.
            // Use this target's own public quote, including its empty list of sources.
            if (c.TargetId is { } id && a.TargetGold?.GetValueOrDefault(id) is { } quote)
            {
                if (quote.Error is not null || quote.Payments.Length == 0) return;
                c = c with { SourceIds = quote.Payments[0].SourceIds };
            }
            if (x.Memory.IsRejected(v.Version, c) || !seen.Add(ProxyKey(c))) return;
            var score = duel is null ? Score(x, a, c) : duel == c ? 1 : 0;
            (original ? baseOptions : alternatives).Add(new(a, c, score, new(StringComparer.Ordinal)));
        }
        foreach (var a in offers)
            Add(a, v.PendingDuel is null ? Prepare(x, a) : a.Command, true);
        foreach (var a in offers)
        {
            if (v.PendingDuel is not null || a.Command is not { } template) continue;
            if (template.Assignments is { Count: > 0 } army && a.Type is "attack" or "assignDefense")
            {
                Add(a, template, false);
                // A manual partial assignment can be legal even if the whole group is barred.
                var ids = army.Keys.ToArray();
                foreach (var subset in ProxySubsets(ids, null))
                    Add(a, template with { Assignments = subset.ToDictionary(id => id, id => army[id]) }, false);
                continue;
            }
            if (a.Type == "discardHand")
            {
                int count = x.Self.HandCount - x.MaxHand;
                if (count > 0) foreach (var subset in ProxySubsets(x.Self.Hand.Select(h => h.Id).ToArray(), count))
                    Add(a, template with { CardIds = subset }, false);
                continue;
            }
            if (a.Type is not ("useAbility" or "equip" or "playStrategy") || a.Slots is { Length: > 0 }) continue;
            if (a.TargetIds is not { Length: > 0 } targets) continue;
            if (template.CardIds is not null)
            {
                if (targets.All(id => x.Card(id)?.Zone == Zone.Province))
                    foreach (var subset in ProxySubsets(targets, null))
                        Add(a, Complete(x, a, template with { CardIds = subset }), false);
                continue;
            }
            foreach (var id in targets)
                if (WithTarget(template, a, id) is { } targeted)
                    Add(a, Complete(x, a, targeted), false);
        }
        if (family is "attack" or "defend")
            foreach (var (offer, command) in ProxySplits(x, offers)) Add(offer, command, false);
        static IOrderedEnumerable<ProxyOption> Ordered(List<ProxyOption> options) => options.OrderByDescending(c => c.HardScore)
            .ThenBy(c => c.Offer.Type, StringComparer.Ordinal).ThenBy(c => c.Command.CardId, StringComparer.Ordinal)
            .ThenBy(c => c.Command.AbilityId, StringComparer.Ordinal);
        var moves = Ordered(baseOptions).Concat(Ordered(alternatives)).ToArray();
        if (moves.Length > 1) ProxyFeatures(x, family, moves, baseOptions.Count);
        return new(family, moves);
    }

    // Each template tells us which units may be offered together at one battlefield.
    // Propose two-front partitions and a few spreads. Never send a solo-only unit
    // alongside the group, or combine a one-unit-only additional attack.
    private static IEnumerable<(ActionOption Offer, GameCommand Command)> ProxySplits(Ctx x, ActionOption[] offers)
    {
        var fronts = offers.Where(a => a.Type is "attack" or "assignDefense" &&
                a.Provinces is { Length: > 1 } && a.Command?.Assignments is { Count: > 1 })
            .GroupBy(a => a.Command!.Assignments!.First().Value)
            .Select(g => g.OrderByDescending(a => a.Command!.Assignments!.Count).First()).ToArray();
        if (fronts.Length < 2) yield break;
        var template = fronts[0].Command!;
        bool attack = template.Type == "attack";
        int At(ActionOption a) => a.Command!.Assignments!.First().Value;
        int Need(ActionOption a) => attack
            ? (x.Opponent.Provinces.FirstOrDefault(q => q.Index == At(a))?.Strength ?? 0) + EnemyForceAt(x, At(a)) + 1
            : EnemyForceAt(x, At(a));
        fronts = fronts.OrderBy(a => attack ? Need(a) : -Need(a)).ThenBy(At).ToArray();
        if (!attack && fronts.Count(a => Need(a) > 0) >= 2)
            fronts = fronts.Where(a => Need(a) > 0).ToArray();
        int Power(string id) => x.Card(id) is { } unit ? UnitForce(x, unit) : 0;
        var units = fronts[0].Command!.Assignments!.Keys
            .Where(id => fronts.All(a => a.Command!.Assignments!.ContainsKey(id)))
            .OrderByDescending(Power).ToArray();
        if (units.Length < 2) yield break;
        var count = 0;
        for (int i = 0; i < fronts.Length; i++)
        {
            // Concentrate just enough to meet each front before moving down the line.
            var ordered = fronts.Skip(i).Concat(fronts.Take(i)).ToArray();
            if (units.Length > 2 && fronts.Length > 2)
            {
                foreach (bool spread in new[] { true, false })
                {
                    Dictionary<string, int> plan = new();
                    int force = 0, index = 0;
                    foreach (var id in units)
                    {
                        plan[id] = At(ordered[index]);
                        force += Power(id);
                        if (spread || force >= Need(ordered[index]))
                        {
                            force = 0;
                            if (++index == ordered.Length) break;
                        }
                    }
                    if (plan.Values.Distinct().Count() > 1)
                        yield return (fronts[0], template with { Assignments = plan });
                }
            }
            for (int j = i + 1; j < fronts.Length; j++)
            {
                int left = At(fronts[i]), right = At(fronts[j]);
                // Full partitions through four units. For bigger armies, split by
                // strength at each cut in either direction, or send alternate units.
                int n = units.Length;
                int total = n <= 4 ? (1 << n) - 2 : 2 * n;
                for (int k = 1; k <= total; k++)
                {
                    bool First(int ix) => n <= 4 ? (k & 1 << ix) != 0 :
                        k < n ? ix < k : k < 2 * n - 1 ? ix >= k - n + 1 : (ix + k) % 2 == 0;
                    Dictionary<string, int> split = new();
                    for (int h = 0; h < n; h++) split[units[h]] = First(h) ? left : right;
                    yield return (fronts[i], template with { Assignments = split });
                    if (++count == 96) yield break;
                }
            }
        }
    }

    // For ordinary armies enumerate the single-front subsets. Large armies keep solos,
    // a line one unit short and the prepared split. Limit hand combinations too.
    private static IEnumerable<string[]> ProxySubsets(string[] ids, int? required)
    {
        if (ids.Length > (required.HasValue ? 12 : 4))
        {
            if (required is null) foreach (var id in ids)
            {
                yield return [id];
                yield return ids.Where(k => k != id).ToArray();
            }
            yield break;
        }
        int emitted = 0;
        for (int mask = 1; mask < 1 << ids.Length; mask++)
        {
            if (required is int n && System.Numerics.BitOperations.PopCount((uint)mask) != n) continue;
            yield return ids.Where((_, i) => (mask & 1 << i) != 0).ToArray();
            if (++emitted >= 96) yield break;
        }
    }
}
