using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using L5R.Core;

// Issue #1530: the card validation sweep, engine layer (docs/audits/card-validation-brief.md). Not a test suite: its class name does not end in "Tests", so the normal run, CI and
// the nightly never execute it. Run it with
//     dotnet tests/L5R.Core.Tests/bin/Release/net10.0/L5R.Core.Tests.dll --card-sweep --out artifacts/card-validation/<run-id> [--limit N] [--cards id,id] [--from-decks-only]
// For every playable card it builds positions on a rich table, offers the card to the engine at every timing, and for every enabled option it runs the engine checks of the brief,
// writing results-engine.jsonl and findings-engine.jsonl (append-only; a case already recorded for this run is skipped, so a stopped run resumes).
//
// Expectations come from the PRINTED text only: the action designators (Limited, Open, Battle, Engage, Reaction, Interrupt) and the usage wording. The engine's ability catalogue is read
// to know which options belong to the card, never to decide what is correct.
internal static class CardSweep
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private static string _out = "";
    private static string _run = "";
    private static int _findingSeq;
    private static readonly HashSet<string> Done = new(StringComparer.Ordinal);
    private static StreamWriter? _results, _findings;

    public static int Sweep(string[] args)
    {
        string Arg(string name, string fallback = "") { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
        if (args.Contains("--traits")) // every ability modelled as a reaction that the card prints as a trait, with the card's text (triage of optional vs mandatory)
        {
            foreach (var def in CardCatalog.PlayableFromDecks.OrderBy(d => d.Name))
                foreach (var a in def.Abilities ?? [])
                    if (TraitReactions.Is(a)) Console.WriteLine($"{a}\t{def.Name}\t{def.Id}\t{AbilityCatalog.All[a].Timing}\t{def.Text.Replace('\n', ' ')}");
            return 0;
        }
        if (args.Contains("--dump")) return Dump(Arg("--cards").Split(',', StringSplitOptions.RemoveEmptyEntries));
        _out = Arg("--out", "artifacts/card-validation/engine");
        _run = Path.GetFileName(_out.TrimEnd('/'));
        Directory.CreateDirectory(_out);
        var resultsPath = Path.Combine(_out, "results-engine.jsonl");
        if (File.Exists(resultsPath))
            foreach (var line in File.ReadLines(resultsPath))
                try { using var doc = JsonDocument.Parse(line); var r = doc.RootElement; if (r.GetProperty("layer").GetString() == "engine") Done.Add(CaseKey(r.GetProperty("card_id").GetString()!, r.GetProperty("ability").GetString()!, r.GetProperty("position").GetString()!, r.GetProperty("seat").GetInt32())); } catch { }
        var findingsPath = Path.Combine(_out, "findings-engine.jsonl");
        if (File.Exists(findingsPath)) _findingSeq = File.ReadLines(findingsPath).Count();
        _results = new StreamWriter(resultsPath, append: true) { AutoFlush = true };
        _findings = new StreamWriter(findingsPath, append: true) { AutoFlush = true };

        var only = Arg("--cards") is { Length: > 0 } list ? list.Split(',').ToHashSet(StringComparer.Ordinal) : null;
        var limit = int.TryParse(Arg("--limit"), out var n) ? n : int.MaxValue;
        var cards = OrderedCards(args.Contains("--from-decks-only")).Where(c => only is null || only.Contains(c.Id)).Take(limit).ToArray();
        File.WriteAllLines(Path.Combine(_out, "scope.txt"), OrderedCards(false).Select(c => c.Id)); // every card in scope, for coverage.csv
        File.WriteAllText(Path.Combine(_out, "scope-engine.txt"), $"commit-run {_run}\ncards in scope {CardCatalog.PlayableFromDecks.Count()}\ncards this invocation {cards.Length}\n");
        Console.WriteLine($"CARD_SWEEP engine: {cards.Length} card(s) -> {_out}");
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < cards.Length; i++)
        {
            try { SweepCard(cards[i]); }
            catch (Exception e) { Finding("CRASH", "S1", cards[i], "(card)", "harness", "The sweep of this card threw outside any check", "", e.GetType().Name + ": " + e.Message, [], "harness:card-exception", "medium"); }
            if ((i + 1) % 25 == 0) Console.WriteLine($"CARD_SWEEP {i + 1}/{cards.Length} {clock.Elapsed:hh\\:mm\\:ss}");
        }
        _results.Dispose(); _findings.Dispose();
        Console.WriteLine($"CARD_SWEEP done in {clock.Elapsed:hh\\:mm\\:ss}");
        return 0;
    }

    // --dump --cards id,id: what the engine offers each card in each generic position, with every target's zone, owner and facing (for triage, not a check).
    private static int Dump(string[] ids)
    {
        foreach (var id in ids)
        {
            var def = CardCatalog.Get(id);
            Console.WriteLine($"== {def.Name} ({id})");
            foreach (var pos in Positions(def, 0))
                foreach (var o in CardOptions(pos.Engine, 0, pos.CardId))
                {
                    Console.WriteLine($"  [{pos.Name}] {AbilityKey(o)} enabled={o.Enabled} label={o.Label} reason={o.Reason}");
                    var c = o.Command;
                    Console.WriteLine($"      command: performer={c?.PerformerId} target={c?.TargetId} cardIds={string.Join(",", c?.CardIds ?? [])} player={c?.TargetPlayerId} province={c?.Province}");
                    foreach (var t in o.TargetIds ?? [])
                        Console.WriteLine(pos.Engine.State.Cards.TryGetValue(t, out var tc)
                            ? $"      target {t}: {CardCatalog.Get(tc.DefinitionId).Name} zone={tc.Zone} owner={tc.OwnerId} faceUp={tc.FaceUp} province={tc.ProvinceIndex}"
                            : $"      target {t}: NOT A CARD IN STATE");
                }
        }
        return 0;
    }

    // ---- scope and order: the cards of the preloaded decks first, then the rest by type and name ----
    internal static CardDefinition[] OrderedCards(bool decksOnly)
    {
        var byName = CardCatalog.PlayableFromDecks.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var decked = new List<CardDefinition>();
        var root = Batch336Support.RepoRoot();
        using (var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "src/L5R.Client/Content/preloaded-decks.json"))))
            foreach (var deck in doc.RootElement.EnumerateArray())
                foreach (var entry in DeckFormat.Parse(deck.GetProperty("text").GetString()!).Entries)
                    if (byName.TryGetValue(entry.Name, out var def) && !decked.Contains(def)) decked.Add(def);
        var rest = CardCatalog.PlayableFromDecks.Except(decked).OrderBy(c => c.Type).ThenBy(c => c.Name, StringComparer.Ordinal);
        return decksOnly ? [.. decked] : [.. decked, .. rest];
    }

    // ---- the printed text: designators and usage wording (source 2 of the brief) ----
    private static readonly Regex Designator = new(@"\b(Limited|Open|Battle|Engage|Reaction|Interrupt)(?:/(Limited|Open|Battle|Engage|Reaction|Interrupt))?\s*(?:\([^)]*\))?\s*[:,]", RegexOptions.Compiled); // "Open:" or "Open, :bow::" (a cost after the comma)
    private static readonly Regex AbilityIs = new(@"ability is (Limited|Open|Battle|Engage|Reaction)(?:/(Limited|Open|Battle|Engage|Reaction))?", RegexOptions.Compiled);
    private static readonly Regex AsAction = new(@"\bas (?:an? )?(Limited|Open|Battle|Engage|Reaction)(?:/\w+)? action", RegexOptions.Compiled);
    internal static HashSet<string> PrintedDesignators(string text)
    {
        text = Regex.Replace(text, @"\([^()]*\)", " "); // reminder text in parentheses describes a keyword, not a printed action
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in AbilityIs.Matches(text)) { set.Add(m.Groups[1].Value); if (m.Groups[2].Success) set.Add(m.Groups[2].Value); } // "its printed ability is Battle/Limited"
        foreach (Match m in Designator.Matches(text)) { set.Add(m.Groups[1].Value); if (m.Groups[2].Success) set.Add(m.Groups[2].Value); }
        foreach (Match m in AsAction.Matches(text)) set.Add(m.Groups[1].Value); // a timing granted in prose: "may Lobby as an Open action"
        return set;
    }
    private static bool PrintedRepeatable(string text) => Regex.IsMatch(text, @"any number of times|Repeatable|twice|three times|two times|times per turn|once per (battle|phase)|may be used (again|more than once)", RegexOptions.IgnoreCase);

    // Which printed designators allow an option taken in this window.
    private static bool AllowedBy(HashSet<string> printed, string window) => window switch
    {
        "limited-own" => printed.Contains("Limited") || printed.Contains("Open"),
        "open-opponent-turn" => printed.Contains("Open"),
        "battle" => printed.Contains("Battle"),
        "engage" => printed.Contains("Engage") || printed.Contains("Reaction") || printed.Contains("Interrupt"),
        "reaction" => printed.Contains("Reaction") || printed.Contains("Interrupt") || printed.Contains("Engage"),
        _ => true
    };

    // A card implemented by its own id in Core (Truce's payment Reaction, Wave732.cs) is not blank.
    private static string? _coreSource;
    private static bool ImplementedById(string id)
    {
        _coreSource ??= string.Join("\n", Directory.GetFiles(Path.Combine(Batch336Support.RepoRoot(), "src/L5R.Core"), "*.cs").Select(File.ReadAllText));
        return _coreSource.Contains('"' + id + '"', StringComparison.Ordinal);
    }

    // ---- positions ----
    private sealed record Position(string Name, string Window, MatchEngine Engine, string CardId, int Owner, string? Note);

    private static readonly string[] BroadKeywords = ["Samurai", "Shugenja", "Courtier", "Scout", "Kensai", "Tactician", "Duelist", "Monk", "Magistrate", "Commander"];

    private static IEnumerable<Position> Positions(CardDefinition def, int owner)
    {
        var placements = def.Type switch
        {
            CardType.Personality => new[] { "in-play" },
            CardType.Holding => ["in-play"],
            CardType.Strategy or CardType.Ring => ["hand"],
            CardType.Spell or CardType.Item or CardType.Follower => ["hand", "attached"],
            CardType.Stronghold => ["stronghold"],
            CardType.Region => ["region"],
            _ => []
        };
        foreach (var placement in placements)
        {
            foreach (var (name, window) in new[] { ("action-own-turn", "limited-own"), ("action-opponent-turn", "open-opponent-turn"), ("battle-attacker", "battle"), ("battle-defender", "battle") })
                if (Build(def, owner, placement, name) is { } p) yield return p with { Window = window };
            foreach (var role in new[] { "attacker", "defender" })
                if (BuildEngage(def, owner, placement, role) is { } p) yield return p;
            if (BuildBowTrigger(def, owner, placement) is { } bow) yield return bow;
        }
    }

    private static CardInstance AddCard(MatchState s, string def, int owner, Zone zone, int? province = null, string? parent = null, bool bowed = false)
    {
        var c = Batch336Support.Add(s, def, owner, zone, bowed, province, parent);
        if (zone is Zone.FateDiscard or Zone.DynastyDiscard or Zone.Home or Zone.Battlefield or Zone.Attached) c.FaceUp = true;
        return c;
    }

    // The table: both players with Personalities at the battle and at home (owner's granted the common keywords so a performer with a keyword exists), five farms each, fodder in hand and
    // in the discard piles. `scene` decides the phase, whose turn it is and who holds priority.
    private static (MatchState State, string CardId)? Table(CardDefinition def, int owner, string placement, string scene)
    {
        var battle = scene.StartsWith("battle", StringComparison.Ordinal);
        var engage = scene.StartsWith("engage", StringComparison.Ordinal);
        var ownerAttacks = scene.EndsWith("attacker", StringComparison.Ordinal);
        var active = scene switch { "action-own-turn" => owner, "action-opponent-turn" => 1 - owner, _ => ownerAttacks ? owner : 1 - owner };
        var phase = engage ? Phase.BattleSelection : battle ? Phase.Battle : Phase.Action;
        var s = Batch336Support.Table(phase, active);
        s.PriorityPlayerId = scene == "action-opponent-turn" ? owner : battle && !ownerAttacks ? owner : active;
        if (engage) { s.CurrentBattleProvince = null; s.UnresolvedBattlefields = [0]; }
        var opp = 1 - owner;
        var homeOf = new Dictionary<int, CardInstance>();
        CardInstance? hostAtBattle = null;
        foreach (var side in new[] { owner, opp })
        {
            for (var i = 0; i < 2; i++)
            {
                var p = AddCard(s, side == owner ? "training-lion-samurai" : "training-crane-samurai", side, battle || engage ? Zone.Battlefield : Zone.Home, battle || engage ? 0 : null);
                if (side == owner) { foreach (var k in BroadKeywords) p.GrantedKeywords.Add(new(k, "card-sweep", GrantDuration.Permanent)); hostAtBattle ??= p; }
            }
            var home = AddCard(s, side == owner ? "training-lion-samurai" : "training-crane-samurai", side, Zone.Home);
            if (side == owner) foreach (var k in BroadKeywords) home.GrantedKeywords.Add(new(k, "card-sweep", GrantDuration.Permanent));
            homeOf[side] = home;
            for (var i = 0; i < 5; i++) AddCard(s, "training-farm", side, Zone.Home);
            AddCard(s, "training-costly-weapon", side, Zone.FateDiscard);
            AddCard(s, "training-rally", side, Zone.FateDiscard);
            AddCard(s, "training-lion-samurai", side, Zone.DynastyDiscard);
        }
        AddCard(s, "oracle-l5r-10135", owner, Zone.Hand); // Advanced Intelligence: a Reaction that answers a Recon action, so its after-action window opens (brief E4, #1511)
        if (battle || engage) foreach (var province in s.Players.SelectMany(p => p.Provinces).Where(p => p.Index == 0)) for (var i = 0; i < province.Reconnaissance.Length; i++) province.Reconnaissance[i] = true;
        AddCard(s, "training-costly-weapon", owner, Zone.Hand);
        AddCard(s, "training-rally", owner, Zone.Hand);
        AddCard(s, "training-rally", opp, Zone.Hand);
        var host = hostAtBattle ?? homeOf[owner];
        CardInstance card;
        switch (placement)
        {
            case "hand": card = AddCard(s, def.Id, owner, Zone.Hand); break;
            case "attached": card = AddCard(s, def.Id, owner, Zone.Attached, host.ProvinceIndex, host.Id); card.FaceUp = true; break;
            case "stronghold":
                {
                    var sh = s.Cards.Values.FirstOrDefault(c => c.OwnerId == owner && c.Zone == Zone.Stronghold);
                    if (sh is null) return null;
                    sh.DefinitionId = def.Id; card = sh; break;
                }
            case "region":
                {
                    var province = s.Players[owner].Provinces.FirstOrDefault(p => !p.Destroyed);
                    if (province is null) return null;
                    card = AddCard(s, def.Id, owner, Zone.Region, province.Index); province.RegionId = card.Id; break;
                }
            default:
                card = def.Type == CardType.Personality
                    ? AddCard(s, def.Id, owner, battle || engage ? Zone.Battlefield : Zone.Home, battle || engage ? 0 : null)
                    : AddCard(s, def.Id, owner, Zone.Home);
                break;
        }
        foreach (var c in s.Cards.Values.Where(c => c.Zone is Zone.Home or Zone.Battlefield or Zone.Stronghold)) c.Bowed = false;
        return (s, card.Id);
    }

    private static Position? Build(CardDefinition def, int owner, string placement, string scene)
    {
        if (Table(def, owner, placement, scene) is not { } t) return null;
        try { return new($"{placement}/{scene}", "", MatchEngine.FromTestState(t.State), t.CardId, owner, null); } catch { return null; }
    }

    // The Engage window: the Attacker selects the battle; for the Defender's position, the Attacker declines first.
    private static Position? BuildEngage(CardDefinition def, int owner, string placement, string role)
    {
        if (Table(def, owner, placement, "engage-" + role) is not { } t) return null;
        try
        {
            var e = MatchEngine.FromTestState(t.State);
            var attacker = role == "attacker" ? owner : 1 - owner;
            if (!e.Execute(new GameCommand("selectBattle", attacker, e.Version, Province: 0)).Accepted) return null;
            if (e.State.PendingChoice?.Type != "engageReaction") return null;
            if (role == "defender" && e.State.PriorityPlayerId != owner) e.Execute(new GameCommand("declineReaction", e.State.PriorityPlayerId, e.Version));
            if (e.State.PendingChoice?.Type != "engageReaction" || e.State.PriorityPlayerId != owner) return null;
            return new($"{placement}/engage-{role}", "engage", e, t.CardId, owner, null);
        }
        catch { return null; }
    }

    // A Reaction's window: the opponent's Battle action bows one of the owner's Personalities at the battle.
    private static Position? BuildBowTrigger(CardDefinition def, int owner, string placement)
    {
        if (Table(def, owner, placement, "battle-defender") is not { } t) return null;
        var s = t.State; var opp = 1 - owner;
        var bower = AddCard(s, "training-battle-bower", opp, Zone.Battlefield, 0);
        s.PriorityPlayerId = opp;
        try
        {
            var e = MatchEngine.FromTestState(s);
            var victim = e.State.Cards.Values.First(c => c.OwnerId == owner && c.Zone == Zone.Battlefield && CardCatalog.Get(c.DefinitionId).Type == CardType.Personality && c.Id != t.CardId);
            var bow = e.QueryActions(opp).FirstOrDefault(a => a.Enabled && a.CardId == bower.Id && a.Command?.AbilityId == "training-bow-at-battle" && a.TargetIds?.Contains(victim.Id) == true);
            if (bow is null || !e.Execute(bow.Command! with { TargetId = victim.Id }).Accepted) return null;
            if (e.State.PendingChoice is null) return null;
            // Let the opponent pass its own opportunity in the window so the owner is asked.
            for (var i = 0; i < 4 && e.State.PendingChoice is { } pc && (pc.PlayerId != owner && e.State.PriorityPlayerId != owner); i++)
                if (!e.Execute(new GameCommand("declineReaction", e.State.PriorityPlayerId, e.Version)).Accepted) break;
            if (e.State.PendingChoice is null) return null;
            return new($"{placement}/opponent-bows-your-personality", "reaction", e, t.CardId, owner, "Opponent's Battle action bows the owner's Personality at the battle");
        }
        catch { return null; }
    }

    // ---- the card's options ----
    private static string AbilityKey(ActionOption o) => o.Command?.AbilityId ?? o.AlternativeCost?.AbilityId ?? o.Type;

    private static ActionOption[] CardOptions(MatchEngine e, int owner, string cardId) =>
        e.QueryActions(owner).Where(o => o.CardId == cardId || o.Command?.CardId == cardId
            || o.Command?.AbilityId == "equip-battle" && o.TargetIds?.Contains(cardId) == true).ToArray();

    // The option made complete as the engine offers it: the first target, the first candidates of each required slot. Null when it needs an input the harness cannot supply.
    private static GameCommand? Complete(ActionOption o, string? target)
    {
        if (o.Command is not { } c) return null;
        if (target is not null) c = c with { TargetId = target, SourceIds = o.TargetGold?.TryGetValue(target, out var quote) == true && quote.Payments.Length > 0 ? quote.Payments[0].SourceIds : c.SourceIds };
        else if (o.TargetIds is { Length: > 0 } t && c.TargetId is null && c.CardIds is null) c = c with { TargetId = t[0] };
        if ((c.CardIds is { Length: 0 } || c.AbilityId is { } aid && AbilityCatalog.All.TryGetValue(aid, out var ad) && ad.Target == "provinces") && o.TargetIds is { Length: > 0 } chosen)
            c = c with { CardIds = [chosen[0]], TargetId = null }; // a set the player selects (Border Keep's province cards): the first
        if (o.Slots is { Length: > 0 } slots && c.Selections is null)
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            var picks = new List<SlotSelection>();
            foreach (var slot in slots.Where(sl => sl.Timing == TargetSlotTimings.UpFront && sl.Min > 0))
            {
                if (slot.CardIds.Length > 0) { var ids = slot.CardIds.Where(used.Add).Take(slot.Min).ToArray(); if (ids.Length < slot.Min) return null; picks.Add(new(slot.Slot, ids)); }
                else if (slot.PlayerIds.Length > 0) picks.Add(new(slot.Slot, PlayerId: slot.PlayerIds[0]));
                else if (slot.ProvinceChoices is { Length: > 0 } pcs) picks.Add(new(slot.Slot, ProvinceOwner: pcs[0].Owner, Province: pcs[0].Index));
                else return null;
            }
            if (picks.Count > 0) c = c with { Selections = picks.ToArray() };
        }
        if (o.Gold is { Kind: GoldCostKind.Variable }) return null;
        return c;
    }

    // ---- one card ----
    private static void SweepCard(CardDefinition def)
    {
        var printed = PrintedDesignators(def.Text);
        var abilities = def.Abilities ?? [];
        var expected = $"Printed: \"{Short(def.Text, 300)}\". Designators: [{string.Join(",", printed.Order())}]. Source: printed text (CardCatalog.Text).";
        // E1 (printed but blank): a card whose printed text has an action but which carries no ability and no effect would be a blank card.
        if (printed.Count > 0 && abilities.Length == 0 && def.Effect == "none" && !ImplementedById(def.Id))
        {
            var f = Finding("E1", "S2", def, "(card)", "none", "A printed action has no implementation (blank card)", "Each printed action is usable (printed text).", $"Text has designators [{string.Join(",", printed)}] but the card has no abilities and no effect.", [], "engine:printed-action-unimplemented", "high");
            Result(def, "(card)", "printed-text", 0, "engine", expected, new() { ["E1"] = "FAIL" }, "FAIL", [f], "generic", 0, null);
        }
        if (def.Type is CardType.Event or CardType.Celestial)
        {
            Result(def, "(card)", "all", 0, "engine", expected, new() { ["E1"] = "NOT_RUN" }, "BLOCKED", [], "generic", 0, null,
                $"No generic position for a {def.Type} (an Event resolves on reveal, a Celestial needs the Celestial deck): needs a hand-written fixture");
            return;
        }
        var offeredEnabled = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var disabledReasons = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var owner in new[] { 0, 1 })
        {
            Position[] positions;
            try { positions = Positions(def, owner).ToArray(); }
            catch (Exception e) { Finding("CRASH", "S1", def, "(card)", "harness", "Building a position threw", "", e.GetType().Name + ": " + e.Message, [], "harness:position-exception", "medium"); continue; }
            foreach (var pos in positions)
            {
                ActionOption[] options;
                try { options = CardOptions(pos.Engine, owner, pos.CardId); }
                catch (Exception e)
                {
                    var f = Finding("CRASH", "S1", def, "(query)", pos.Name, "QueryActions threw for this position", "Listing legal actions never throws.", e.GetType().Name + ": " + e.Message + " @ " + TopFrame(e), [$"Position {pos.Name}, seat {owner}", "QueryActions(owner)"], "engine:query-exception:" + e.GetType().Name, "high");
                    Result(def, "(query)", pos.Name, owner, "engine", expected, new() { ["E1"] = "FAIL" }, "FAIL", [f], "generic", 0, null); continue;
                }
                foreach (var group in options.GroupBy(AbilityKey))
                {
                    var key = group.Key;
                    foreach (var off in group.Where(o => !o.Enabled && o.Reason is not null)) (disabledReasons.TryGetValue(key, out var r) ? r : disabledReasons[key] = []).Add(off.Reason!);
                    var enabled = group.Where(o => o.Enabled && o.Command is not null).ToArray();
                    if (enabled.Length == 0) continue;
                    (offeredEnabled.TryGetValue(key, out var w) ? w : offeredEnabled[key] = []).Add(pos.Name);
                    if (Done.Contains(CaseKey(def.Id, key, pos.Name, owner))) continue;
                    RunCase(def, printed, expected, pos, key, enabled);
                }
            }
        }
        if (def.Type is CardType.Strategy && !Done.Contains(CaseKey(def.Id, "(granted twice)", "twice/action-own-turn", 0)))
            try { GrantedTwice(def, expected); } catch (Exception e) { Finding("CRASH", "S1", def, "(granted twice)", "twice/action-own-turn", "The twice position threw", "", e.GetType().Name + ": " + e.Message + " @ " + TopFrame(e), [], "harness:twice-exception", "medium"); }
        // E1 per printed ability: offered enabled somewhere, else BLOCKED with the reasons the engine gave (the harness cannot tell a missing condition from a defect).
        foreach (var id in abilities)
        {
            if (offeredEnabled.ContainsKey(id) || Done.Contains(CaseKey(def.Id, id, "never-offered", 0))) continue;
            var timing = AbilityCatalog.All.TryGetValue(id, out var a) ? a.Timing : "?";
            var actionTiming = Regex.IsMatch(timing, "Battle|Open|Limited|Reaction|Engage|Interrupt|BeforeResolution");
            var reasons = disabledReasons.TryGetValue(id, out var rs) ? string.Join(" | ", rs.Take(4)) : "never listed";
            Result(def, id, "never-offered", 0, "engine", expected, new() { ["E1"] = actionTiming ? "NOT_RUN" : "N/A" }, actionTiming ? "BLOCKED" : "PASS", [], "generic", 0, null,
                actionTiming ? $"Not offered enabled in any generic position ({timing}); engine reasons: {reasons}" : $"Not an action ({timing}): a trait or effect, checked only through the actions that read it");
        }
    }

    private static void RunCase(CardDefinition def, HashSet<string> printed, string expected, Position pos, string key, ActionOption[] enabled)
    {
        var clock = Stopwatch.StartNew();
        var checks = new Dictionary<string, string>(StringComparer.Ordinal) { ["E1"] = "PASS", ["E3.effect"] = "NOT_RUN", ["E7"] = "NOT_RUN", ["E8"] = "NOT_RUN" };
        var findings = new List<string>();
        var repro = new List<string> { $"Position {pos.Name}, seat {pos.Owner}" + (pos.Note is null ? "" : $" ({pos.Note})") };

        // E2: offered in a window its printed text allows. Rulebook actions (Equip, Equip (Battle)) carry their own timing.
        var rulebook = key is "equip" or "equip-battle" or "purchase" or "recruitReserve";
        if (rulebook) checks["E2"] = "N/A";
        else if (printed.Count == 0)
        {
            checks["E2"] = "FAIL";
            findings.Add(Finding("E2", "S3", def, key, pos.Name, "An action is offered that the printed text does not have", "Only printed actions (or rulebook actions) are offered (printed text).",
                $"Offered enabled in window '{pos.Window}' ({enabled[0].Label}) but the printed text has no action designator.", repro, "engine:offered-without-printed-designator", "medium"));
        }
        else if (!AllowedBy(printed, pos.Window))
        {
            checks["E2"] = "FAIL";
            findings.Add(Finding("E2", "S1", def, key, pos.Name, $"Offered at a timing its printed text does not allow ({pos.Window})", $"Printed designators [{string.Join(",", printed)}] allow it only at those timings.",
                $"Offered enabled in window '{pos.Window}': {enabled[0].Label}", repro, $"engine:offered-outside-printed-timing:{pos.Window}", "medium"));
        }
        else checks["E2"] = "PASS";

        // Per option: E3 accept, E4 windows, E5 opportunities, E6 reuse, E9 hidden information, E10 determinism, E11 afterwards. At most three options and two targets each.
        var tried = 0;
        foreach (var option in enabled)
        {
            foreach (var target in (option.TargetIds is { Length: > 0 } ts && option.Command?.CardIds is not { Length: > 0 } && option.Command?.TargetId is null ? ts.Take(2).Cast<string?>() : [null]))
            {
                if (tried++ >= 4) break;
                var command = Complete(option, target);
                if (command is null) { checks.TryAdd("E3.accept", "NOT_RUN"); continue; }
                RunOption(def, printed, pos, key, option, command, checks, findings, repro);
            }
            if (tried >= 4) break;
        }
        var status = checks.Values.Contains("FAIL") ? "FAIL" : checks.Values.All(v => v is "NOT_RUN" or "N/A") ? "NOT_RUN" : "PASS";
        Result(def, key, pos.Name, pos.Owner, "engine", expected, checks, status, findings, "generic", clock.ElapsedMilliseconds, null);
    }

    // Brief section 7, "twice" (E6): two copies of a Strategy played on the same Personality. Every ability they leave granted twice on him (two sources) must be usable twice in a turn:
    // each copy is used separately (core rules, Abilities; #1515). The grants are then given to a Personality at the battle with Reconnaissance, so a "bow unless Reconnaissance" cost does not hide it.
    private static void GrantedTwice(CardDefinition def, string expected)
    {
        if (Table(def, 0, "hand", "action-own-turn") is not { } t) return;
        var s = t.State;
        var second = AddCard(s, def.Id, 0, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        var first = CardOptions(e, 0, t.CardId).FirstOrDefault(o => o.Enabled && o.Command?.PerformerId is not null && o.TargetIds is not { Length: > 0 } && o.Slots is null);
        if (first is null) return;
        var performer = first.Command!.PerformerId!;
        if (!e.Execute(first.Command).Accepted) return;
        Quiesce(e);
        var st = e.State; st.PriorityPlayerId = 0; st.ActivePlayerId = 0; e = MatchEngine.FromTestState(st);
        var again = CardOptions(e, 0, second.Id).FirstOrDefault(o => o.Enabled && o.Command?.PerformerId == performer && o.Command.AbilityId == first.Command.AbilityId);
        if (again is null || !e.Execute(again.Command!).Accepted) return;
        Quiesce(e);
        var twice = e.State.Cards[performer].GrantedAbilities.GroupBy(g => g.AbilityId).Where(g => g.Select(x => x.Source + "/" + x.GetType().GetProperty("Instance")?.GetValue(x)).Distinct().Count() >= 2).ToArray();
        if (twice.Length == 0) return;
        foreach (var grant in twice)
        {
            var clock = Stopwatch.StartNew();
            var checks = new Dictionary<string, string>(StringComparer.Ordinal);
            var findings = new List<string>();
            var b = Table(def, 0, "hand", "battle-attacker")!.Value.State;
            var holder = b.Cards.Values.First(c => c.OwnerId == 0 && c.Zone == Zone.Battlefield && c.DefinitionId == "training-lion-samurai");
            holder.GrantedAbilities.AddRange(grant);
            var be = MatchEngine.FromTestState(b);
            var uses = 0;
            for (; uses < 3; uses++)
            {
                var use = be.QueryActions(0).FirstOrDefault(o => o.Enabled && o.Command?.AbilityId == grant.Key && (o.CardId == holder.Id || o.Command.PerformerId == holder.Id));
                if (use is null || Complete(use, null) is not { } cmd || !be.Execute(cmd).Accepted) break;
                Quiesce(be);
                var bs = be.State; bs.PriorityPlayerId = 0; bs.Cards[holder.Id].Bowed = false; be = MatchEngine.FromTestState(bs); // re-readied: a bow cost must not hide the usage limit being tested
            }
            var repro = new List<string> { "Action phase, seat 0: two copies of the card in hand, both played on the same Personality", $"Granted twice: {grant.Key}", "Battle, seat 0 attacking with Reconnaissance: use it, priority back, use it again" };
            var tactical = def.Text.Contains("Tactical", StringComparison.Ordinal); // core rules, Tactical: "Each Tactician can only perform one Tactical action per turn"
            if (uses == 1 && tactical) { checks["E6"] = "N/A"; }
            else if (uses == 1) { checks["E6"] = "FAIL"; findings.Add(Finding("E6", "S1", def, grant.Key, "twice/granted-twice", "Two copies of a granted ability give only one use a turn", "Each copy of an ability is used separately (core rules, Abilities; #1515).", "After the first use the ability was not offered again.", repro, "engine:stacked-copies-share-one-use", "high")); }
            else if (!checks.ContainsKey("E6")) checks["E6"] = uses >= 2 ? "PASS" : "NOT_RUN";
            Result(def, "(granted twice) " + grant.Key, "twice/granted-twice", 0, "engine", expected, checks, checks["E6"] == "FAIL" ? "FAIL" : checks["E6"] is "PASS" or "N/A" ? "PASS" : "NOT_RUN", findings, "generic", clock.ElapsedMilliseconds, null,
                uses == 0 ? "The granted ability was not usable at all in the battle position" : tactical && uses == 1 ? "One use: a Tactician performs one Tactical action per turn (core rules, Tactical)" : null);
        }
        Done.Add(CaseKey(def.Id, "(granted twice)", "twice/action-own-turn", 0));
    }

    // Answers every window by declining and every other decision by its first answer, until nothing is pending (as in E4); used to set up a later step.
    private static void Quiesce(MatchEngine e)
    {
        for (var i = 0; i < 60; i++)
        {
            var st = e.State;
            if (st.WinnerId is not null || st.PendingChoice is null && !OpenDecisions(st).Any(n => n != nameof(MatchState.PendingChoice))) return;
            var acts = e.QueryActions(st.PriorityPlayerId).Concat(e.QueryActions(1 - st.PriorityPlayerId)).ToArray();
            var a = acts.FirstOrDefault(x => x.Enabled && x.Type == "declineReaction") ?? acts.FirstOrDefault(x => x.Enabled && x.Command is not null && x.Type is not ("concede" or "pass" or "passAllBattles" or "wait"));
            if (a?.Command is null || !e.Execute(Complete(a, null) ?? a.Command).Accepted) return;
        }
    }

    private static readonly MethodInfo OpenDecision = typeof(MatchEngine).GetMethod("HasOpenDecisionState", BindingFlags.NonPublic | BindingFlags.Instance)!;
    private static readonly (string Name, Func<MatchState, bool> Open)[] DecisionStates =
        ((string Name, Func<MatchState, bool> Open)[])typeof(MatchEngine).GetField("DecisionStates", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
    // The engine's open decision records by name (SeppukuTiming.DecisionStates): what "nothing is left open" is measured against.
    internal static string[] OpenDecisions(MatchState s) => DecisionStates.Where(d => d.Open(s)).Select(d => d.Name).ToArray();

    private static void RunOption(CardDefinition def, HashSet<string> printed, Position pos, string key, ActionOption option, GameCommand command, Dictionary<string, string> checks, List<string> findings, List<string> repro0)
    {
        var start = pos.Engine.State;
        var e = MatchEngine.FromTestState(start);
        var owner = pos.Owner; var opp = 1 - owner;
        var windowBefore = start.PendingChoice?.Type;
        var eventsBefore = start.Events.Count;
        var firstBefore = start.FirstActionPlayerId; var passesBefore = start.ConsecutivePasses;
        var commands = new List<GameCommand>();
        var repro = new List<string>(repro0) { $"Execute {command.Type} {command.AbilityId} card={command.CardId} performer={command.PerformerId} target={command.TargetId} provinces=[{string.Join(",", command.Provinces ?? [])}]" };
        var label = $"{option.Label}";
        void Fail(string code, string severity, string title, string exp, string actual, string cls, string confidence = "high")
        { checks[code] = "FAIL"; findings.Add(Finding(code, severity, def, key, pos.Name, title, exp, actual, repro, cls, confidence)); }
        void Pass(string code) => checks.TryAdd(code, "PASS");

        // E3: accepted on a fresh engine.
        CommandResult result;
        try { result = e.Execute(command); commands.Add(command); }
        catch (Exception ex) { Fail("E3.accept", "S1", "Executing an offered option threw", "An offered option executes.", ex.GetType().Name + ": " + ex.Message + " @ " + TopFrame(ex), "engine:execute-exception:" + ex.GetType().Name); return; }
        if (!result.Accepted)
        {
            Fail("E3.accept", "S2", "An option offered enabled is refused", "Every enabled option the engine offers is accepted (brief E3, C8).", $"'{label}' refused: {result.Error}", "engine:offered-but-refused:" + Normalize(result.Error));
            return;
        }
        Pass("E3.accept");

        // E4: answer every window by declining (never "pass"), every other decision by its first enabled answer, until nothing is pending. If a window was open before, it must come back.
        var returned = windowBefore is not "engageReaction"; // other windows may close when no one can react to the trigger any more (rules: an action round), so only the Engage window is required back
        var steps = 0; string? stuck = null;
        var opened0 = OpenDecisions(start).Where(n => n != nameof(MatchState.PendingChoice)).ToHashSet();
        try
        {
            while (steps++ < 80)
            {
                var st = e.State;
                if (st.WinnerId is not null) break;
                var openNow = OpenDecisions(st).Where(n => n != nameof(MatchState.PendingChoice) && !opened0.Contains(n)).ToArray();
                if (st.PendingChoice is null && openNow.Length == 0) break;
                var pc = st.PendingChoice ?? new PendingChoice(string.Join("+", openNow), st.PriorityPlayerId, null, "");
                if (!returned && pc.Type == windowBefore && steps > 1) returned = true;
                var decider = st.PriorityPlayerId;
                var acts = e.QueryActions(decider);
                var decline = acts.FirstOrDefault(a => a.Enabled && a.Type == "declineReaction") ?? acts.FirstOrDefault(a => a.Enabled && a.Type == "declineAdditionalAction");
                var answer = decline ?? acts.FirstOrDefault(a => a.Enabled && a.Command is not null && a.Type is not ("concede" or "pass" or "passAllBattles" or "wait"));
                if (answer?.Command is null)
                {
                    var other = 1 - decider;
                    var acts2 = e.QueryActions(other);
                    answer = acts2.FirstOrDefault(a => a.Enabled && a.Type == "declineReaction") ?? acts2.FirstOrDefault(a => a.Enabled && a.Command is not null && a.Type is not ("concede" or "pass" or "passAllBattles" or "wait"));
                    if (answer?.Command is null) { stuck = $"'{pc.Type}' open for player {pc.PlayerId}, priority {decider}, and neither player has an answer"; break; }
                }
                var cmd = Complete(answer, null) ?? answer.Command!;
                var r = e.Execute(cmd); commands.Add(cmd);
                if (!r.Accepted) { stuck = $"answering '{pc.Type}' with {answer.Type}/{answer.Command?.AbilityId} was refused: {r.Error}"; break; }
                if (windowBefore is not null && !returned && e.State.PendingChoice?.Type == windowBefore) returned = true;
            }
        }
        catch (Exception ex) { Fail("E4", "S1", "Resolving the action's windows threw", "Resolution never throws.", ex.GetType().Name + ": " + ex.Message + " @ " + TopFrame(ex), "engine:resolution-exception:" + ex.GetType().Name); return; }
        var end = e.State;
        if (stuck is not null) Fail("E4", "S1", "The game is stuck after the action", "Every window can be answered (brief E4).", stuck, "engine:stuck:" + Normalize(stuck));
        else if (steps >= 80) Fail("E4", "S1", "Windows keep opening after the action (no end in 80 answers)", "The action's windows close.", $"Last open: {end.PendingChoice?.Type}", "engine:window-loop", "medium");
        else if (end.WinnerId is null)
        {
            var baseline = OpenDecisions(start).Where(n => n != nameof(MatchState.PendingChoice)).ToHashSet();
            var leftOpen = OpenDecisions(end).Where(n => n != nameof(MatchState.PendingChoice) && !baseline.Contains(n)).ToArray();
            var openDecision = leftOpen.Length > 0;
            if (!returned) Fail("E4", "S1", $"The window open before the action ('{windowBefore}') was not given back", "A window open before an action is open again once the action's own windows close (#1511).", $"It never reappeared; now: {end.PendingChoice?.Type ?? "none"}", "engine:window-not-given-back:" + windowBefore);
            else if (openDecision || end.PendingEngage is not null && end.PendingChoice?.Type != "engageReaction")
                Fail("E4", "S1", "A decision record stays open with no window", "Nothing is left open once every window is answered (#1511).", $"Left open: [{string.Join(", ", leftOpen)}], PendingEngage={(end.PendingEngage is not null)}, PendingChoice={end.PendingChoice?.Type}", "engine:stale-decision-state:" + string.Join("+", leftOpen));
            else Pass("E4");
        }
        else Pass("E4");

        // E5: no pass recorded for anyone (the harness never passed); after an Engage-window action, the Engage window closing gives the Defender the first opportunity.
        var passed = end.Events.Skip(eventsBefore).Where(ev => ev.Type == "passed").ToArray();
        if (passed.Length > 0) Fail("E5", "S1", "A pass was recorded that no player made", "Only a player's own pass is recorded (#1513).", string.Join(" / ", passed.Select(p => p.Message)), "engine:phantom-pass");
        else if (windowBefore == "engageReaction" && returned && end.Phase == Phase.Battle && end.PendingChoice is null && end.FirstActionPlayerId is { } first && first != 1 - end.ActivePlayerId
            && !Regex.IsMatch(def.Text, @"first (action|opportunity|chance)", RegexOptions.IgnoreCase))
            Fail("E5", "S1", "After the Engage window the Defender does not hold the first opportunity", "The Defender takes the first action unless a card says otherwise (#1513).", $"First action: player {first}; Attacker {end.ActivePlayerId}", "engine:first-opportunity-lost", "medium");
        else Pass("E5");

        // E6: the same ability on the same card is not offered again this turn unless the text says it may be used more than once.
        if (key is "equip" or "equip-battle" or "playStrategy" || PrintedRepeatable(def.Text) || end.WinnerId is not null || end.PendingChoice is not null) checks.TryAdd("E6", "N/A");
        else
        {
            try
            {
                var again = end; again.PriorityPlayerId = owner;
                var e2 = MatchEngine.FromTestState(again);
                var repeat = CardOptions(e2, owner, pos.CardId).FirstOrDefault(o => o.Enabled && AbilityKey(o) == key && o.Command is not null);
                if (repeat is not null && end.Cards.TryGetValue(pos.CardId, out var still) && still.Zone is not (Zone.Hand))
                    Fail("E6", "S1", "Usable a second time in the same turn", "An ability can be used once per turn unless its text says otherwise (core rules, Abilities).", $"After one use it is offered again: {repeat.Label}", "engine:reuse-same-turn", "medium");
                else Pass("E6");
            }
            catch (Exception ex) { Fail("E6", "S1", "Querying actions after the use threw", "Listing actions never throws.", ex.GetType().Name + ": " + ex.Message, "engine:query-exception:" + ex.GetType().Name); }
        }

        // E9: the opponent's view names no card of the owner's hand or decks that the action did not show.
        try
        {
            var shown = end.Events.Skip(eventsBefore).Where(ev => ev.CardId is not null).Select(ev => ev.CardId!).ToHashSet(StringComparer.Ordinal);
            var view = e.GetView(opp);
            var mine = view.Players.Single(p => p.Id == owner);
            var leaked = mine.Hand.Where(c => c.Definition is not null && end.Cards.TryGetValue(c.Id, out var real) && real.Zone == Zone.Hand && !real.FaceUp && !shown.Contains(c.Id)).Select(c => c.Definition!.Name).ToArray();
            if (leaked.Length > 0) Fail("E9", "S1", "The opponent's view names cards in the owner's hand", "Hidden cards stay hidden unless shown (core rules).", string.Join(", ", leaked), "engine:hand-identity-leak", "medium");
            else Pass("E9");
        }
        catch (Exception ex) { Fail("E9", "S1", "GetView threw", "GetView never throws.", ex.GetType().Name + ": " + ex.Message, "engine:view-exception:" + ex.GetType().Name); }

        // E10: the same commands from the same start reach the same state.
        try
        {
            var replay = MatchEngine.FromTestState(start);
            foreach (var c in commands) replay.Execute(c);
            if (replay.Digest() != e.Digest()) Fail("E10", "S1", "Replaying the same commands reaches a different state", "The engine is deterministic.", "Digests differ", "engine:nondeterministic", "medium");
            else Pass("E10");
        }
        catch (Exception ex) { Fail("E10", "S1", "Replaying the commands threw", "Replay never throws.", ex.GetType().Name + ": " + ex.Message, "engine:replay-exception:" + ex.GetType().Name); }

        // E11: in a battle, Pass all battles is taken when offered, and passing ends the battle.
        if (end.Phase != Phase.Battle || end.WinnerId is not null) checks.TryAdd("E11", "N/A");
        else
        {
            try
            {
                var b = MatchEngine.FromTestState(e.State);
                string? problem = null;
                for (var i = 0; i < 120 && b.State.Phase == Phase.Battle && b.State.WinnerId is null; i++)
                {
                    var who = b.State.PriorityPlayerId;
                    var acts = b.QueryActions(who);
                    var all = acts.FirstOrDefault(a => a.Enabled && a.Type == "passAllBattles");
                    var step = all ?? acts.FirstOrDefault(a => a.Enabled && a.Type is "pass" or "declineReaction" or "declineAdditionalAction")
                        ?? acts.FirstOrDefault(a => a.Enabled && a.Command is not null && a.Type is not ("concede" or "wait"));
                    if (step?.Command is null) { problem = $"no way on in the battle for player {who} ({b.State.PendingChoice?.Type ?? "no window"})"; break; }
                    var r = b.Execute(Complete(step, null) ?? step.Command);
                    if (!r.Accepted) { problem = $"{step.Type} offered and refused: {r.Error}"; break; }
                }
                if (problem is null && b.State.Phase == Phase.Battle && b.State.WinnerId is null) problem = "the battle did not end after 120 passes";
                if (problem is not null) Fail("E11", "S1", "The battle cannot be finished after the action", "Passing (and Pass all battles) ends the battle (#1511).", problem, "engine:battle-cannot-finish:" + Normalize(problem));
                else Pass("E11");
            }
            catch (Exception ex) { Fail("E11", "S1", "Finishing the battle threw", "Passing never throws.", ex.GetType().Name + ": " + ex.Message + " @ " + TopFrame(ex), "engine:pass-exception:" + ex.GetType().Name); }
        }
    }

    // ---- logging ----
    private static string CaseKey(string card, string ability, string position, int seat) => $"{card}|{ability}|{position}|{seat}";

    private static void Result(CardDefinition def, string ability, string position, int seat, string layer, string expected, Dictionary<string, string> checks, string status, List<string> findings, string fixture, long ms, object? evidence, string? note = null)
    {
        Done.Add(CaseKey(def.Id, ability, position, seat));
        var timing = AbilityCatalog.All.TryGetValue(ability, out var a) ? a.Timing : null;
        _results!.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["run"] = _run,
            ["card_id"] = def.Id,
            ["card"] = def.Name,
            ["type"] = def.Type.ToString(),
            ["ability"] = ability,
            ["timing"] = timing,
            ["position"] = position,
            ["seat"] = seat,
            ["layer"] = layer,
            ["expected"] = expected,
            ["checks"] = checks,
            ["status"] = status,
            ["findings"] = findings,
            ["fixture"] = fixture,
            ["duration_ms"] = ms,
            ["note"] = note,
            ["evidence"] = evidence
        }, Json));
    }

    private static string Finding(string code, string severity, CardDefinition def, string ability, string position, string title, string expected, string actual, List<string> repro, string classKey, string confidence)
    {
        var id = $"F-{++_findingSeq:D6}";
        _findings!.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = id,
            ["code"] = code,
            ["severity"] = severity,
            ["card_id"] = def.Id,
            ["card"] = def.Name,
            ["ability"] = ability,
            ["position"] = position,
            ["layer"] = "engine",
            ["title"] = title,
            ["expected"] = expected,
            ["actual"] = actual,
            ["rule_ref"] = "Printed text; docs/rules/COMPREHENSIVE_RULES.md",
            ["repro"] = repro.ToArray(),
            ["evidence"] = new { commands = repro.ToArray() },
            ["class_key"] = classKey,
            ["also_affects"] = Array.Empty<string>(),
            ["confidence"] = confidence
        }, Json));
        return id;
    }

    private static string Short(string s, int n) => s.Length <= n ? s : s[..n] + "…";
    private static string TopFrame(Exception e) => e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("L5R.Core", StringComparison.Ordinal))?.Trim() ?? "";
    private static string Normalize(string? error) => Regex.Replace(error ?? "", @"\b(fx|support-native|hidden)-[\w-]+|\d+", "#").Trim().ToLowerInvariant() is var t && t.Length > 80 ? t[..80] : Regex.Replace(error ?? "", @"\b(fx|support-native|hidden)-[\w-]+|\d+", "#").Trim().ToLowerInvariant();
}
