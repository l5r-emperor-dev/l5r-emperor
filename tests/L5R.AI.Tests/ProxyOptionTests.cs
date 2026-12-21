using System.Text.Json;
using L5R.AI;
using L5R.Core;

internal static class ProxyOptionTests
{
    public static readonly (string, Action)[] Tests =
    [
        ("The searching Proxy abandons a refused attack plan and finds a legal response", BarredPlan),
        ("A single pass competes with the combined chance of sending units", Assign),
        ("The Proxy policy stays opt-in, normalises all moves and selects the highest probability", Ranking),
        ("A free target of a priced offer keeps its empty payment and a refused target can be replaced", Payment),
        ("Redealing the unseen cards leaves the Proxy's alternatives, features and priors identical", SameInput)
    ];

    // Seed a stale plan from the real declaration where the Stage 0 baseline
    // failed. Change only this fixture's policy for the retry, preserving that
    // plan, the refusal and the version. An empty memory would hide the defect.
    private static void BarredPlan()
    {
        const string name = "practice-20261202-100442-335.json";
        var game = HighlanderDecisions.Load(name, out var replay);
        foreach (var command in replay.Commands.Take(46))
            if (!game.Execute(command).Accepted) throw new Exception("Could not reach the declaration.");
        var memory = BotContext.Hard();
        memory.Sampler = seed => game.Sample(0, seed);
        GameCommand Decide() => TrainingOpponent.Choose(game.GetView(0), game.QueryActions(0), memory).Command
            ?? throw new Exception("No response to an open military decision.");
        var declaration = Decide();
        if (declaration.Type != "declareAttack" || !game.Execute(declaration).Accepted)
            throw new Exception("The fixture no longer produces the attack plan.");
        var barred = Decide();
        var result = game.Execute(barred);
        if (barred.Type != "attack" || result.Accepted || result.Error?.Contains("Shieldman", StringComparison.Ordinal) != true)
            throw new Exception("The fixture did not produce the refused assignment.");
        memory.NoteRejection(game.Version, barred, result.Error);
        memory.Rules.Add("pxPolicy");
        if (!memory.Rules.SetEquals(BotContext.Proxy(search: true).Rules)) throw new Exception("Expected the searching policy.");
        if (HumanReplayCompare.Ask(game, 0, memory, roundTrip: true) is not { } alternative ||
            !game.Execute(alternative).Accepted)
            throw new Exception("The Proxy could not recover from the barred attack plan.");
    }

    private static void Assign()
    {
        var pass = new GameCommand("pass", 0, 0);
        var one = new GameCommand("attack", 0, 0, Assignments: new() { ["unit"] = 0 });
        ProxyOption Move(GameCommand command) => new(new(command.Type, command.Type, true, null, command), command, 0, []);
        // Uniform logits. Two thirds of the mass commits, despite a tie on each
        // individual command. A single assignment vs pass retains the tied order.
        var menu = new ProxyDecision("attack", [Move(pass), Move(one), Move(one with { Assignments = new() { ["unit"] = 1 } })]);
        if (TrainingOpponent.ProxyChoice(menu) != 1 ||
            TrainingOpponent.ProxyChoice(menu with { Options = menu.Options[..2] }) != 0 ||
            TrainingOpponent.ProxyChoice(menu with { Family = "action" }) != 0)
            throw new Exception("Commitment grouping should only change an army decision with more mass on sending units.");
    }

    private static void Ranking()
    {
        if (new[] { new BotContext(), BotContext.Contender(), BotContext.Hard(), BotContext.Highlander() }
            .Any(m => m.Has("pxPolicy"))) throw new Exception("Opt-in policy changed a baseline.");
        if (BotContext.Proxy().Has("look") || !BotContext.Proxy(search: true).Has("look") ||
            !BotContext.Proxy().Rules.SetEquals(BotContext.Proxy(search: true).Rules.Except(["look"])))
            throw new Exception("The search and its continuations must use the same policy.");
        var game = MatchEngine.CreatePublishedMatch(29);
        int seat = game.PriorityPlayerId;
        var view = game.GetView(seat);
        var actions = game.QueryActions(seat);
        var decision = TrainingOpponent.ProxyOptions(view, actions, BotContext.Proxy());
        var scores = TrainingOpponent.ProxyLogProbabilities(decision);
        if (scores.Length < 2 || scores.Any(s => !double.IsFinite(s)) ||
            Math.Abs(scores.Sum(Math.Exp) - 1) > 1e-10 || scores.Max() == scores.Min())
            throw new Exception("Expected a non-uniform probability distribution.");
        var pick = decision.Options[Array.IndexOf(scores, scores.Max())];
        var actual = TrainingOpponent.Choose(view, actions, BotContext.Proxy()).Command;
        if (actual is null || HumanReplayCompare.Key(pick.Command) != HumanReplayCompare.Key(actual))
            throw new Exception("Player and probability table disagree.");
    }

    private static void Payment()
    {
        var view = MatchEngine.CreatePublishedMatch(5).GetView(0);
        string paid = view.Players[0].Hand[0].Id, free = view.Players[0].Hand[1].Id;
        var source = view.Players[0].Stronghold.Id;
        var quote = new GoldQuote(2, "derived", "target cost", null, [new([source], 2, 2, 0)]);
        var zero = new GoldQuote(0, "derived", "target cost", null, [new([], 0, 0, 0)]);
        var template = new GameCommand("useAbility", 0, view.Version, AbilityId: "equip-battle", TargetId: paid, SourceIds: [source]);
        var offer = new ActionOption("useAbility", "Equip", true, null, template, TargetIds: [paid, free],
            Gold: quote, TargetGold: new() { [paid] = quote, [free] = zero });
        var memory = BotContext.Contender();
        ProxyOption[] Choices() => TrainingOpponent.ProxyOptions(view, [offer, offer], memory).Options;
        var options = Choices();
        if (options.Length != 2 || options.Single(o => o.Command.TargetId == paid).Command.SourceIds is not [var id] || id != source)
            throw new Exception("Retain the correct payment and count each option only once.");
        var selected = options.Single(o => o.Command.TargetId == free);
        if (selected.Command.SourceIds is not [] || selected.Features.ContainsKey("cost"))
            throw new Exception("The free target inherited another target's payment.");
        memory.NoteRejection(view.Version, selected.Command, "refused");
        if (Choices() is not [{ Command.TargetId: var next }] || next != paid)
            throw new Exception("Try the other target after a rejection.");
    }

    private static void SameInput()
    {
        var game = MatchEngine.CreatePublishedMatch(29);
        int seat = game.PriorityPlayerId;
        string Read(MatchEngine world)
        {
            var decision = TrainingOpponent.ProxyOptions(world.GetView(seat), world.QueryActions(seat), BotContext.Contender());
            if (decision.Options.Length < 2 || decision.Options.All(m => m.Features.Count == 0))
                throw new Exception("Expected a genuine choice.");
            return JsonSerializer.Serialize(new
            {
                decision.Family,
                Options = decision.Options.Select(o => new { o.Command, o.HardScore, o.Features })
            });
        }
        var original = Read(game);
        for (ulong i = 0; i < 3; i++)
            if (Read(game.Sample(seat, i)) != original) throw new Exception("The alternatives depend on an unseen card.");
    }
}
