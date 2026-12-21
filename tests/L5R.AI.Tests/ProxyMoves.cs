using L5R.Core;
using System.Text.Json;

// #1633. Scoring only. Work from the acting seat's snapshot. The same equivalence
// applies to the reference, the left-out Strongholds and the final sealed comparison.
internal static class ProxyMoves
{
    public static bool Equivalent(MatchView view, GameCommand played, GameCommand? answer)
    {
        if (answer is null || played.PlayerId != answer.PlayerId) return false;
        if (HighlanderDecisions.IsPass(played) && HighlanderDecisions.IsPass(answer)) return true;
        if (played.Type != answer.Type || played.AbilityId != answer.AbilityId) return false;
        if (HumanReplayCompare.Key(played) == HumanReplayCompare.Key(answer)) return true;
        var visible = view.Players.SelectMany(p => p.Home.Concat(p.Army).Concat(p.Hand).Concat(p.Discard)
            .Concat(p.Focused ?? []).Concat(p.Provinces.Select(q => q.Card).OfType<CardView>()))
            .Where(c => c.Definition is not null).DistinctBy(c => c.Id).ToArray();
        var byId = visible.ToDictionary(c => c.Id);
        var signatures = new Dictionary<string, string>();

        // Instance ID and the little unit number on the table do not change the action.
        // A different host, modifier, attachment or spent action can. Keep unknown IDs literal.
        string Signature(string id)
        {
            if (!byId.TryGetValue(id, out var card)) return id;
            if (signatures.TryGetValue(id, out var known)) return known;
            static string State(CardView c) => JsonSerializer.Serialize(c with { Id = "", UnitNumber = 0 });
            var children = visible.Where(c => c.AttachedTo == id)
                .Select(c => State(c with { AttachedTo = null })).Order(StringComparer.Ordinal);
            return signatures[id] = State(card) + string.Concat(children);
        }

        // Use a bijection. Selecting the same copy twice must not match selecting two copies.
        string Canonical(GameCommand command)
        {
            var aliases = new Dictionary<string, string>();
            string Alias(string id)
            {
                if (aliases.TryGetValue(id, out var alias)) return alias;
                var signature = Signature(id);
                return aliases[id] = id == signature ? id : signature + "#" + aliases.Count;
            }
            string? One(string? id) => id is null ? null : Alias(id);
            string[]? Many(string[]? ids) => ids?.OrderBy(Signature, StringComparer.Ordinal).Select(Alias).ToArray();
            return HumanReplayCompare.Key(command with
            {
                CardId = One(command.CardId),
                TargetId = One(command.TargetId),
                PerformerId = One(command.PerformerId),
                CardIds = Many(command.CardIds),
                Assignments = command.Assignments?.OrderBy(p => p.Value).ThenBy(p => Signature(p.Key), StringComparer.Ordinal)
                    .ToDictionary(p => Alias(p.Key), p => p.Value),
                Selections = command.Selections?.Select(s => s with { CardIds = Many(s.CardIds) }).ToArray()
            });
        }
        return Canonical(played) == Canonical(answer);
    }

    public static readonly (string Name, Action Test)[] Tests =
    [
        ("Copy equivalence keeps real differences in the board and the command", Copies)
    ];

    private static void Copies()
    {
        var view = MatchEngine.CreateCustomMatch(1633, CustomPractice.Preset("Lion"), CustomPractice.Preset("Crane")).GetView(0);
        var p = view.Players[0];
        var a = new CardView("a", new("test", "Unit", CardType.Personality), 0, Zone.Home, true, false, null, null, 3);
        var b = a with { Id = "b", UnitNumber = 1 };
        var hit = new GameCommand("useAbility", 0, 0, TargetId: a.Id, AbilityId: "bow");
        var other = hit with { TargetId = b.Id };
        MatchView Board(params CardView[] cards) => view with { Players = [p with { Home = cards }, view.Players[1]] };
        var same = Board(a, b);
        static void Check(bool ok) { if (!ok) throw new Exception("move equivalence regression"); }
        Check(Equivalent(same, hit, other));
        Check(!Equivalent(same, hit, other with { AbilityId = "destroy" }));
        Check(!Equivalent(Board(a, b with { Bowed = true }), hit, other));
        Check(!Equivalent(Board(a, b with { SpentAbilityIds = ["used"] }), hit, other));
        Check(!Equivalent(Board(a, b, a with { Id = "child", AttachedTo = "a" }), hit, other));
        Check(!Equivalent(Board(a), hit, other));
        Check(!Equivalent(same, hit with { PerformerId = "a" }, other with { PerformerId = "a" }));
        Check(Equivalent(same, new("pass", 0, 0), new("passAllBattles", 0, 0)));
        Check(!Equivalent(same, hit, null));
    }
}
