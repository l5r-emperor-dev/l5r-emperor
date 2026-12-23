using System.Text.RegularExpressions;
using L5R.Core;
using static Batch336Support;

// Issue #1666 (Mendon): Unseen Assailant showed no Ranged Attack tab and, compared against Chi, no destruction symbol; then an audit of every Strategy card that makes a Ranged or Melee
// Attack. The Attack tab (AttackCueView) must name the printed kind, and its destruction symbol must say exactly what resolution then does. Mendon chose how the three Attacks the
// screens could not show are shown: Engulfing Flames' second target on the Attack target screen, Deliberations' symbol following the Gold paid, Power of Strength's tab and symbol once
// its two Personalities are chosen.
internal static class AttackCueAuditTests
{
    private const string UnseenAssailant = "oracle-l5r-9011", Deliberations = "oracle-l5r-10548", EngulfingFlames = "oracle-l5r-2342", PowerOfStrength = "oracle-l5r-6034", Yurishi = "oracle-l5r-2862";
    private static readonly Regex PrintedAttack = new(@"\b(Ranged|Melee)\b[^.""]{0,20}\bAttack", RegexOptions.Compiled);
    private static readonly string[] Keywords = ["Samurai", "Shugenja", "Courtier", "Scout", "Kensai", "Tactician", "Duelist", "Monk", "Magistrate", "Commander", "Ninja", "Paragon", "Fire", "Tattooed", "Yojimbo", "Cavalry", "Archer"];

    private static void Check(bool ok, string message) => Batch336Support.Check(ok, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, int? province = null, string? parent = null) => Batch336Support.Add(s, def, owner, zone, false, province, parent);

    public static void Run(TestRunner runner) => runner.Run("attack-cue-audit", [
        ("Unseen Assailant compared against Chi: the Attack is aimed with its Ranged tab, the symbol says the low-Chi Personality is destroyed while choosing and in the Reaction window, and resolution agrees", UnseenAssailantChi),
        ("Every Strategy printing a Ranged or Melee Attack: each Attack it offers carries the printed kind, and its destruction symbol (per Gold amount for Deliberations) agrees with resolution", EveryStrategyAttack),
        ("A Strategy Attack with no performer (Precision's Ranged 3): announced, its cue names the played Strategy, now in the discard pile, and its target with the symbol, for both seats", PerformerlessStrategyAnnounced),
        ("Engulfing Flames: while its Attack's second target is chosen, the Ranged tab is on the Monk and lists the targets Ranged 4 destroys", EngulfingFlamesSecondTarget),
        ("Power of Strength: the Ranged tab shows while its targets are chosen, and once they are, the symbol says whether the first's Force destroys the other; resolution agrees", PowerOfStrengthTab),
    ]);

    // A battle at province 0, player 0 acting: two of his Personalities with the common keywords; the enemy has a 1 Force/1 Chi, a 14/14 (with a Follower) and a 14 Force/1 Chi Personality.
    private sealed record Board(MatchEngine Engine, CardInstance Card, CardInstance Weak, CardInstance Strong, CardInstance LowChi, CardInstance[] Own);
    private static Board Battle(string card, bool ownerAttacks = true, Action<MatchState, CardInstance[]>? extra = null)
    {
        var s = Table(Phase.Battle, ownerAttacks ? 0 : 1); s.PriorityPlayerId = 0;
        var played = Add(s, card, 0, Zone.Hand);
        var own = Enumerable.Range(0, 2).Select(_ => Add(s, "training-lion-samurai", 0, Zone.Battlefield, province: 0)).ToArray();
        foreach (var p in own) foreach (var k in Keywords) p.GrantedKeywords.Add(new(k, "audit", GrantDuration.Permanent));
        var weak = Stats(Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0), 1, 1);
        var strong = Stats(Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0), 14, 14);
        var lowChi = Stats(Add(s, "training-crane-samurai", 1, Zone.Battlefield, province: 0), 14, 1);
        Add(s, "training-follower", 1, Zone.Attached, province: 0, parent: strong.Id).FaceUp = true;
        for (var i = 0; i < 8; i++) Add(s, "training-farm", 0, Zone.Home);
        extra?.Invoke(s, own);
        foreach (var c in s.Cards.Values.Where(c => c.Zone is Zone.Home or Zone.Battlefield)) c.Bowed = false;
        return new(MatchEngine.FromTestState(s), played, weak, strong, lowChi, own);
    }
    private static CardInstance Stats(CardInstance c, int force, int chi)
    {
        c.Modifiers.Add(new("audit", "audit", "Force", force - CardCatalog.Get(c.DefinitionId).Force));
        c.Modifiers.Add(new("audit", "audit", "Chi", chi - CardCatalog.Get(c.DefinitionId).Chi));
        return c;
    }
    private static bool InPlay(MatchEngine e, string id) => e.State.Cards[id].Zone is Zone.Battlefield or Zone.Home or Zone.Attached;

    // Every Reaction window passed, so the Attack resolves as announced.
    private static void Resolve(MatchEngine e)
    {
        for (var i = 0; i < 40 && e.State.WinnerId is null && e.State.PendingChoice is not null; i++)
            if (e.QueryActions(e.State.PriorityPlayerId).FirstOrDefault(a => a.Enabled && a.Type == "declineReaction") is not { Command: { } pass } || !e.Execute(pass).Accepted) return;
    }

    private static void UnseenAssailantChi()
    {
        var b = Battle(UnseenAssailant);
        var chi = Options(b.Engine, 0, "unseen-assailant-attack", b.Card.Id).Single(o => o.Enabled && o.Command?.Choice == "chi" && o.Label.Contains(b.Own[0].Id));
        Check(chi.Attack is { Kind: "Ranged" } && chi.Attack.SourceId == b.Own[0].Id, "the Chi option carries the Ranged tab on the performing Ninja: " + chi.Attack);
        Check(!chi.NoTarget && chi.Type == "useAbility" && chi.Movement is null, "compared against Chi it has no no-target choice, so the client aims it as an Attack with a target (Main.AttackTargets.cs)");
        Check(chi.Attack!.DestroysTargets!.Contains(b.LowChi.Id) && chi.Attack.DestroysTargets.Contains(b.Weak.Id) && !chi.Attack.DestroysTargets.Contains(b.Strong.Id),
            $"compared against Chi, Ranged 3 destroys the 14 Force / 1 Chi and the 1/1 Personality, not the 14/14: [{string.Join(",", chi.Attack.DestroysTargets!)}]");
        var force = Options(b.Engine, 0, "unseen-assailant-attack", b.Card.Id).Single(o => o.Enabled && o.Command?.Choice == "force" && o.Label.Contains(b.Own[0].Id));
        Check(!force.Attack!.DestroysTargets!.Contains(b.LowChi.Id), "compared against Force, the 14 Force Personality survives");

        // In a Reaction window (Yurishi's), the announced cue still compares Chi.
        var w = Battle(UnseenAssailant, extra: (s, _) => Add(s, Yurishi, 1, Zone.Battlefield, province: 0).FaceUp = true);
        var yurishi = w.Engine.State.Cards.Values.Single(c => c.DefinitionId == Yurishi);
        Stats(yurishi, 14, 1);
        var engine = MatchEngine.FromTestState(w.Engine.State);
        var aimed = Options(engine, 0, "unseen-assailant-attack", w.Card.Id).Single(o => o.Enabled && o.Command?.Choice == "chi" && o.Label.Contains(w.Own[0].Id));
        Check(aimed.Attack!.DestroysTargets!.Contains(yurishi.Id), "choosing: Yurishi (Chi 1) would be destroyed");
        Check(engine.Execute(aimed.Command! with { TargetId = yurishi.Id }).Accepted, "the Chi Attack on Yurishi was refused");
        Check(engine.State.PendingAttack is not null, "Yurishi's Reaction holds the Attack in its window");
        foreach (var viewer in new[] { 0, 1 })
            Check(engine.GetView(viewer).PendingAttack is { Kind: "Ranged", TargetId: { } t, DestroysTargets: { } d } && t == yurishi.Id && d.Contains(yurishi.Id),
                $"seat {viewer}: the announced Chi Attack shows Yurishi destroyed: {engine.GetView(viewer).PendingAttack}");
        Resolve(engine);
        Check(!InPlay(engine, yurishi.Id), "resolution agrees: Yurishi (14 Force, 1 Chi) is destroyed by the Chi comparison");
    }

    private static void EveryStrategyAttack()
    {
        var cards = CardCatalog.PlayableFromDecks.Where(c => c.Type == CardType.Strategy && PrintedAttack.IsMatch(c.Text)).OrderBy(c => c.Name, StringComparer.Ordinal).ToArray();
        Check(cards.Length >= 30, $"the audit found only {cards.Length} Strategy cards printing an Attack");
        var findings = new List<string>();
        var exercised = 0;
        foreach (var def in cards)
        {
            var b = Battle(def.Id);
            foreach (var o in b.Engine.QueryActions(0).Where(o => o.Enabled && o.CardId == b.Card.Id && o.Command?.AbilityId is { } id && AbilityCatalog.All[id].Target == "attack"))
            {
                var id = o.Command!.AbilityId!;
                var printed = PrintedAttack.Match(AbilityCatalog.All[id].Label);
                var head = $"{def.Name} [{id}{(o.Command.Choice is { } choice ? " " + choice : "")}]";
                if (o.Attack is null) { findings.Add($"{head}: no Attack tab"); continue; }
                if (printed.Success && o.Attack.Kind != printed.Groups[1].Value) findings.Add($"{head}: tab {o.Attack.Kind}, printed {printed.Groups[1].Value}");
                foreach (var t in o.TargetIds ?? [])
                    foreach (var (amount, predicted) in Predictions(o, t))
                    {
                        var run = b.Engine.Clone();
                        var paid = amount is int a && o.Gold?.PaymentsByAmount?.TryGetValue(a, out var payments) == true && payments.Length > 0 ? payments[0].SourceIds : o.Command.SourceIds;
                        if (!run.Execute(o.Command with { TargetId = t, GoldAmount = amount ?? o.Command.GoldAmount, SourceIds = paid }).Accepted) continue;
                        Resolve(run);
                        exercised++;
                        if (predicted != !InPlay(run, t)) findings.Add($"{head} -> {t}{(amount is null ? "" : $" paying {amount}")}: symbol {predicted}, destroyed {!InPlay(run, t)}");
                    }
            }
        }
        Check(exercised >= 60, $"only {exercised} Attacks were resolved: the audit no longer reaches the cards");
        Check(findings.Count == 0, "Attack tab findings:\n" + string.Join("\n", findings));
    }

    // The symbol for a target: one prediction, or one per Gold amount the player may pay.
    private static IEnumerable<(int? Amount, bool Destroys)> Predictions(ActionOption o, string target) =>
        o.Attack!.DestroysByGold is { } byGold ? byGold.Select(kv => ((int?)kv.Key, kv.Value.Contains(target))) : [(null, o.Attack.DestroysTargets?.Contains(target) == true)];

    // Mendon: "on the target" -- the client mounts this tab on the target, since the Strategy is not on the table.
    private const string Precision = "oracle-l5r-6047";
    private static void PerformerlessStrategyAnnounced()
    {
        var b = Battle(Precision, extra: (s, _) => Add(s, Yurishi, 1, Zone.Battlefield, province: 0).FaceUp = true);
        var yurishi = b.Engine.State.Cards.Values.Single(c => c.DefinitionId == Yurishi);
        var e = Edit(b.Engine, st => Stats(st.Cards[yurishi.Id], 2, 2));
        var option = Options(e, 0, "precision-attack", b.Card.Id).Single(o => o.Enabled);
        Check(option.Attack is { Kind: "Ranged" } && option.Attack.SourceId == b.Card.Id && option.Attack.DestroysTargets!.Contains(yurishi.Id), "choosing: the Strategy's own seat sees its Ranged cue, Yurishi (2 Force) destroyed: " + option.Attack);
        Check(e.Execute(option.Command! with { TargetId = yurishi.Id }).Accepted, "Precision's Attack on Yurishi was refused");
        Check(e.State.PendingAttack is not null && e.State.Cards[b.Card.Id].Zone != Zone.Hand, "Yurishi's Reaction holds the Attack, with Precision played out of the hand");
        foreach (var viewer in new[] { 0, 1 })
            Check(e.GetView(viewer).PendingAttack is { Kind: "Ranged", TargetId: { } t, DestroysTargets: { } d } cue && cue.SourceId == b.Card.Id && t == yurishi.Id && d.Contains(yurishi.Id),
                $"seat {viewer}: the announced Strategy Attack's cue names Precision and Yurishi, destroyed: {e.GetView(viewer).PendingAttack}");
        Resolve(e);
        Check(!InPlay(e, yurishi.Id), "resolution agrees: Ranged 3 destroys the 2 Force Yurishi");
    }

    private static void EngulfingFlamesSecondTarget()
    {
        var b = Battle(EngulfingFlames, extra: (_, own) => own[0].Tokens.Add(new("audit-fire", "Fire", "audit")));
        var play = Options(b.Engine, 0, "engulfing-flames-destroy", b.Card.Id).First(o => o.Enabled && o.Label.Contains(b.Own[0].Id));
        Check(b.Engine.Execute(play.Command! with { Selections = play.Slots?.Where(s => s.Min > 0).Select(s => new SlotSelection(s.Slot, s.CardIds.Take(s.Min).ToArray())).ToArray() }).Accepted, "Engulfing Flames was refused");
        Resolve(b.Engine);
        Check(b.Engine.State.PendingChoice?.Type == "sequencedTarget", "the Attack's second target is asked: " + b.Engine.State.PendingChoice?.Type);
        var cue = b.Engine.GetView(0).PendingAttack;
        Check(cue is { Kind: "Ranged", TargetId: null } && cue.SourceId == b.Own[0].Id, "the Ranged tab is on the Monk, with no target chosen yet: " + cue);
        Check(b.Engine.GetView(1).PendingAttack?.SourceId == b.Own[0].Id, "the other seat sees the same tab (the action was announced in the open)");
        foreach (var t in new[] { b.Weak, b.LowChi })
        {
            var run = b.Engine.Clone();
            var choice = run.QueryActions(0).Single(a => a.Type == "chooseSequencedTarget" && a.Command?.TargetId == t.Id);
            Check(run.Execute(choice.Command!).Accepted, "choosing the second target was refused");
            Resolve(run);
            Check(cue!.DestroysTargets!.Contains(t.Id) == !InPlay(run, t.Id), $"the symbol for {t.Id} agrees with Ranged 4's result");
        }
        Check(cue!.DestroysTargets!.Contains(b.Weak.Id) && !cue.DestroysTargets.Contains(b.LowChi.Id), "Ranged 4 destroys the 1 Force Personality, not the 14 Force one");
    }

    private static void PowerOfStrengthTab()
    {
        // A performer with 7 or higher base Force and a Gold Cost above the enemy units' (5, or 5 plus a Follower).
        var strongman = CardCatalog.PlayableFromDecks.Where(c => c.Type == CardType.Personality && c.Force >= 7 && c.GoldCost >= 9).OrderBy(c => (c.Abilities ?? []).Length).ThenBy(c => c.Id, StringComparer.Ordinal).First();
        foreach (var (firstForce, destroys) in new[] { (14, true), (1, false) })
        {
            var b = Battle(PowerOfStrength);
            var e = Edit(b.Engine, st =>
            {
                st.Cards[b.Own[0].Id].DefinitionId = strongman.Id; st.Cards[b.Own[0].Id].Modifiers.Clear();
                foreach (var f in st.Cards.Values.Where(c => c.AttachedTo == b.Strong.Id).ToArray()) st.Cards.Remove(f.Id);
                st.Cards[b.Strong.Id].Modifiers.Clear(); Stats(st.Cards[b.Strong.Id], 9, 1);
            });
            var first = firstForce == 14 ? b.LowChi : b.Weak; var other = b.Strong;
            var option = Options(e, 0, EmperorP4MoreAbilities.PowerOfStrength, b.Card.Id).First(o => o.Enabled && o.Label.Contains(b.Own[0].Id));
            Check(option.Attack is { Kind: "Ranged", DestroysTargets: null } && option.Attack.SourceId == b.Own[0].Id, "while its targets are chosen, the Ranged tab is on the performer, with no symbol yet: " + option.Attack);
            var fired = e.Execute(option.Command! with { TargetId = first.Id, Selections = [new("first", [first.Id]), new("other", [other.Id])] });
            Check(fired.Accepted, "Power of Strength was refused: " + fired.Error + " slots " + string.Join(";", option.Slots!.Select(sl => sl.Slot + "=" + string.Join(",", sl.CardIds))));
            Check(e.State.PendingEffectChoice is not null, "the bow choice is asked");
            var cue = e.GetView(1).PendingAttack;
            Check(cue is { Kind: "Ranged", TargetId: { } aimed } && aimed == other.Id && cue.DestroysTargets!.Contains(other.Id) == destroys,
                $"first target Force {firstForce} against the other's 9: the symbol says {(destroys ? "destroyed" : "survives")}: {cue}");
            var bow = e.QueryActions(0).First(a => a.Enabled && a.Command?.Choice == $"bow-{first.Id}");
            Check(e.Execute(bow.Command!).Accepted, "bowing the first target was refused");
            Resolve(e);
            Check(InPlay(e, other.Id) != destroys, $"resolution agrees: Ranged {firstForce} against Force 9");
        }
    }
}
