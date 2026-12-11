using L5R.Core;

// Issue #1507: the Attack tab's destruction symbol reads AttackCueView.DestroysTargets, which uses the same hit test as the Attack's resolution.
internal static class AttackDestructionCueTests
{
    private const string Shika = "oracle-l5r-3636", HorseArchers = "oracle-l5r-3456", Atsumichi = "oracle-l5r-2060", Yurishi = "oracle-l5r-2862", Chiisai = "oracle-l5r-9803";

    public static void Run(TestRunner runner) => runner.Run("attack-destruction-cue", [
        ("Choosing a Ranged 4 target: the cue lists the 3 Force and 4 Force Personalities it would destroy, not the 7 Force one", ChoosingListsDestroyedTargets),
        ("An announced Attack in its Reaction window: the cue names its target and says it would be destroyed; a Force bonus given in the window changes that, and resolution agrees", AnnouncedAttackFollowsTheWindow),
    ]);

    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, string? parent = null)
    {
        var c = new CardInstance { Id = $"adc-{s.Cards.Count}", DefinitionId = def, OwnerId = owner, Zone = zone, FaceUp = true, ProvinceIndex = zone is Zone.Battlefield or Zone.Attached ? 0 : null, AttachedTo = parent };
        s.Cards.Add(c.Id, c);
        return c;
    }
    private static (MatchEngine Engine, CardInstance Archers, CardInstance Weak, CardInstance Reactive, CardInstance Strong) Battle()
    {
        var s = Batch336Support.Table(Phase.Battle, 0);
        var shika = Add(s, Shika, 0, Zone.Battlefield);
        var archers = Add(s, HorseArchers, 0, Zone.Attached, shika.Id);
        var weak = Add(s, Atsumichi, 1, Zone.Battlefield);
        var reactive = Add(s, Yurishi, 1, Zone.Battlefield);
        var strong = Add(s, Chiisai, 1, Zone.Battlefield);
        return (MatchEngine.FromTestState(s), archers, weak, reactive, strong);
    }
    private static ActionOption Attack(MatchEngine e, string archersId) =>
        e.QueryActions(0).First(a => a.Enabled && a.Attack is not null && (a.CardId == archersId || a.Command?.CardId == archersId));

    private static void ChoosingListsDestroyedTargets()
    {
        var (e, archers, weak, reactive, strong) = Battle();
        var cue = Attack(e, archers.Id).Attack!;
        Check(cue.Kind == "Ranged" && cue.TargetId is null, "a Ranged cue with no target chosen yet: " + cue);
        var listed = (cue.DestroysTargets ?? []).Order(StringComparer.Ordinal).ToArray();
        Check(listed.SequenceEqual(new[] { weak.Id, reactive.Id }.Order(StringComparer.Ordinal)), $"Ranged 4 destroys the 3F and 4F Personalities and not the 7F one: [{string.Join(",", listed)}]");
        Check(!listed.Contains(strong.Id), "the 7 Force Personality is not listed");
    }

    private static void AnnouncedAttackFollowsTheWindow()
    {
        var (e, archers, _, reactive, _) = Battle();
        var option = Attack(e, archers.Id);
        var fired = e.Execute(option.Command! with { TargetId = reactive.Id });
        Check(fired.Accepted, "the Attack on Yurishi was refused: " + fired.Error);
        Check(e.State.PendingAttack is not null, "Yurishi's Reaction should hold the Attack in its window");
        foreach (var viewer in new[] { 0, 1 })
        {
            var cue = e.GetView(viewer).PendingAttack;
            Check(cue is { TargetId: { } t, DestroysTargets: { } d } && t == reactive.Id && d.SequenceEqual(new[] { reactive.Id }), $"seat {viewer}: the announced cue says Yurishi (4F) is destroyed by Ranged 4: {cue}");
        }
        // A Force bonus during the window (any Reaction's effect): Yurishi now survives, and the cue says so before resolution does.
        e = Batch336Support.Edit(e, st => st.Cards[reactive.Id].Modifiers.Add(new AppliedModifier("test", "window-bonus", "Force", 1)));
        Check(e.GetView(1).PendingAttack is { DestroysTargets: { Length: 0 } }, "with 5 Force Yurishi is no longer shown as destroyed: " + e.GetView(1).PendingAttack);
        for (var n = 0; n < 6 && e.State.PendingAttack is not null; n++)
        {
            var pass = e.QueryActions(e.State.PriorityPlayerId).First(a => a.Enabled && a.Type is "declineReaction" or "pass");
            Check(e.Execute(pass.Command!).Accepted, "passing the Reaction window was refused");
        }
        Check(e.State.PendingAttack is null && e.State.Cards[reactive.Id].Zone == Zone.Battlefield, "resolution agrees: the 5 Force Yurishi survives the Ranged 4 Attack");
    }
}
