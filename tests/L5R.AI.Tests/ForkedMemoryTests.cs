using System.Reflection;
using System.Text.Json;
using L5R.AI;
using L5R.Core;

// Issue #1847: a decision works on its own copy of the bot's memory. The copy decides exactly as the original would, nothing it notes reaches the original, and stopping it does not stop the original.
internal static class ForkedMemoryTests
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    public static readonly (string Name, Action Test)[] Tests = [("A decision made on a copy of the memory equals the original's, and leaves no trace in the original", DecidesAlike), ("Stopping a copy stops only the copy", StopsAlone)];

    // Every stored field, its collections written out whole, so a collection shared with the copy shows.
    private static string Contents(BotContext memory) => string.Join("\n", typeof(BotContext).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        .Where(f => !typeof(Delegate).IsAssignableFrom(f.FieldType)).Select(f => f.Name + "=" + JsonSerializer.Serialize(f.GetValue(memory), f.FieldType, new JsonSerializerOptions { IncludeFields = true })));

    private static void DecidesAlike()
    {
        foreach (var level in new[] { BotLevel.Easy, BotLevel.Hard })
        {
            var game = MatchEngine.CreatePublishedTestMatch(7); BotContext[] memories = [level.NewMemory(), level.NewMemory()];
            var clock = System.Diagnostics.Stopwatch.StartNew(); var decisions = 0;
            for (var step = 0; step < 160 && game.WinnerId is null && (decisions < 12 || clock.Elapsed.TotalSeconds < 5); step++)
            {
                var seat = game.PriorityPlayerId; var copy = game.Clone(); var memory = memories[seat];
                GameCommand? Decide(BotContext bot) { bot.Sampler = s => copy.Sample(seat, s); return TrainingOpponent.Choose(copy.GetView(seat), copy.QueryActions(seat), bot).Command; }
                var before = Contents(memory); var fork = memory.Fork();
                Check(Contents(fork) == before, $"{level}, step {step}: the copy differs from the original");
                var chosen = Decide(fork);
                Check(Contents(memory) == before, $"{level}, step {step}: a decision on the copy changed the original");
                if (fork.SearchesCut == memory.SearchesCut) // a search the clock cut off may end differently
                {
                    var again = Decide(memory);
                    if (memory.SearchesCut == fork.SearchesCut) { Check(JsonSerializer.Serialize(again) == JsonSerializer.Serialize(chosen), $"{level}, step {step}: the copy chose {chosen?.Type}, the original {again?.Type}"); decisions++; }
                }
                memories[seat] = fork;
                if (chosen is null || !game.Execute(chosen).Accepted) break;
            }
            Check(decisions >= 12, $"{level}: only {decisions} decisions compared");
        }
    }

    private static void StopsAlone()
    {
        var game = MatchEngine.CreatePublishedTestMatch(7); var seat = game.PriorityPlayerId; var memory = BotLevel.Easy.NewMemory(); var fork = memory.Fork();
        fork.Abandoned = true;
        try { TrainingOpponent.Choose(game.GetView(seat), game.QueryActions(seat), fork); Check(false, "a stopped copy still decided"); } catch (BotDeadlineException) { }
        Check(TrainingOpponent.Choose(game.GetView(seat), game.QueryActions(seat), memory).Command is not null, "the original was stopped too");
    }
}
