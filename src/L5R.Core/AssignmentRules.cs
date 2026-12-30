namespace L5R.Core;

/// <summary>Issue #1739: what the engine will demand of, and refuse in, the assignment being decided now, sent with every "attack" and "assignDefense" option while any such rule applies.
/// Required: the Personalities who must be assigned (Hunger, Spiritual Manipulation). Bars: who may not go where, or with whom (Star-Crossed Lovers, "may not be assigned to the same battlefield",
/// "will not attack or defend in the same army", a Personality who only goes alone). Public: every rule comes from a public card or an announced effect.</summary>
public sealed record AssignmentRules(string[] Required, AssignmentBar[] Bars);

/// <summary>One Personality's bars: the battlefields closed to him by a card already there, and the others of this decision who may not share a battlefield with him.</summary>
public sealed record AssignmentBar(string CardId, int[] Battlefields, string[] NotWith);

// Assign (MatchEngine.cs) enforces these rules; this file only answers the same questions in advance, so that an offered command, a player and a bot can keep to them.
public sealed partial class MatchEngine
{
    private bool PairRulesExist() => _state.StarCrossedPairs.Count > 0 || Restrictions.Items.Any(r => r.Kind == RestrictionKind.NoPair) || ArmyRestrictionsExist()
        || _state.Cards.Values.Any(c => c.Zone != Zone.Hand && InPlay(c) && CardRestrictionCatalog.For(Definition(c).Id).Any(s => s.Kind == RestrictionKind.NoPair));

    /// <summary>Would Assign refuse to put the card at a battlefield that holds, or is being assigned, the other?</summary>
    private bool MayNotShareBattlefield(CardInstance card, CardInstance other) =>
        card.Id != other.Id && (StarCrossedPartners(card).Any(p => p.Id == other.Id) || RestrictionPairs(card, other) || card.OwnerId == other.OwnerId && ArmyConflict(card, other) is not null);

    private bool BattlefieldClosedTo(CardInstance card, int battlefield) =>
        _state.Cards.Values.Any(c => c.Zone == Zone.Battlefield && c.ProvinceIndex == battlefield && c.AttachedTo is null && MayNotShareBattlefield(card, c));

    /// <summary>The Personalities who must be in the attackers' assignment: each forced one, except where it is impossible ("if possible", "if legal"): he may not be assigned to attack, or every battlefield
    /// is closed to him by a card already there or by another forced Personality this assignment already sends there.</summary>
    private CardInstance[] RequiredAttackers(int playerId, IReadOnlyDictionary<string, int>? assignments, bool cavalry)
    {
        // R-124 (Mendon): one who can still go in the Cavalry Maneuvers Segment may wait for it. The additional Infantry segment (Hidden Falls Dojo) comes after it, so nobody waits there.
        var mayWait = !cavalry && !_state.ExtraInfantrySegment && !CavalryAssignmentBarredP6();
        var forced = ForcedAssigneesNow(playerId, cavalry).Where(c => !MayNotBeAssignedToAttack(c) && !(mayWait && IsCavalryUnit(c))).ToArray();
        if (forced.Length == 0) return forced;
        var battlefields = AttackableBattlefields(playerId).ToArray();
        if (_state.ExtraInfantrySegment)
        {
            var (scouts, targeted) = HiddenFallsAssignmentChoices(playerId, true);
            forced = forced.Where(c => scouts.Contains(c.Id)).ToArray(); battlefields = targeted;
        }
        // Retribution (issue #492, group C): an additional Attack Phase assigns one Personality at most, so one forced Personality is all it can ask for.
        if (RetributionRestricts() && (_state.RemC.RetributionAssigned >= 1 || forced.Any(c => assignments?.ContainsKey(c.Id) == true))) return [];
        var sent = forced.Where(c => assignments?.ContainsKey(c.Id) == true).ToArray();
        return forced.Where(c => sent.Contains(c) || battlefields.Any(b => !BattlefieldClosedTo(c, b) && !sent.Any(s => assignments![s.Id] == b && MayNotShareBattlefield(c, s)))).ToArray();
    }

    /// <summary>The rules on this decision, or null when there are none (nearly always).</summary>
    private AssignmentRules? AssignmentRulesFor(int playerId, string[] unitIds, int[] battlefields, bool attack, bool cavalry)
    {
        var required = attack ? RequiredAttackers(playerId, null, cavalry).Select(c => c.Id).Order(StringComparer.Ordinal).ToArray() : [];
        var bars = new List<AssignmentBar>();
        if (PairRulesExist())
            foreach (var id in unitIds)
            {
                var card = Card(id);
                var closed = battlefields.Where(b => BattlefieldClosedTo(card, b)).ToArray();
                var notWith = unitIds.Where(other => MayNotShareBattlefield(card, Card(other))).ToArray();
                if (closed.Length + notWith.Length > 0) bars.Add(new(id, closed, notWith));
            }
        return required.Length + bars.Count > 0 ? new(required, bars.ToArray()) : null;
    }

    /// <summary>The "assign everyone" command at one battlefield, without the units the rules keep away from it or from each other; those who must go are kept first.</summary>
    private static Dictionary<string, int> WithinRules(string[] unitIds, int battlefield, AssignmentRules? rules)
    {
        if (rules is null) return unitIds.ToDictionary(id => id, _ => battlefield);
        var kept = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in unitIds.OrderBy(i => rules.Required.Contains(i) ? 0 : 1))
            if (rules.Bars.FirstOrDefault(b => b.CardId == id) is not { } bar || !bar.Battlefields.Contains(battlefield) && !bar.NotWith.Any(kept.Contains)) kept.Add(id);
        return unitIds.Where(kept.Contains).ToDictionary(id => id, _ => battlefield);
    }
}
