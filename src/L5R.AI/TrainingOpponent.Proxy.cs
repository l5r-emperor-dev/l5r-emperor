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
        static IOrderedEnumerable<ProxyOption> Ordered(List<ProxyOption> options) => options.OrderByDescending(c => c.HardScore)
            .ThenBy(c => c.Offer.Type, StringComparer.Ordinal).ThenBy(c => c.Command.CardId, StringComparer.Ordinal)
            .ThenBy(c => c.Command.AbilityId, StringComparer.Ordinal);
        var moves = Ordered(baseOptions).Concat(Ordered(alternatives)).ToArray();
        if (moves.Length > 1) ProxyFeatures(x, family, moves, baseOptions.Count);
        return new(family, moves);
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
