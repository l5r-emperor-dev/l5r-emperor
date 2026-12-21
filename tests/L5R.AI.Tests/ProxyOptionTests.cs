using System.Text.Json;
using L5R.AI;
using L5R.Core;

internal static class ProxyOptionTests
{
    public static readonly (string, Action)[] Tests =
    [
        ("A free target of a priced offer keeps its empty payment and a refused target can be replaced", Payment),
        ("Redealing the unseen cards leaves the Proxy's alternatives, features and priors identical", SameInput)
    ];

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
