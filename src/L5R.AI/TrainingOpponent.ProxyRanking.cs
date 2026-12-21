using L5R.Core;

namespace L5R.AI;

public static partial class TrainingOpponent
{
    // #1633. Scores and their order are the same in prediction tests and in play.
    // Log probabilities are normalised within a decision. A rare context retains
    // the prepared rule order (and a uniform likelihood for the diagnostic).
    public static double[] ProxyLogProbabilities(ProxyDecision decision)
    {
        if (decision.Options.Length == 0) return [];
        ProxyWeights.ByContext.TryGetValue(decision.Family, out var weights);
        var logits = new double[decision.Options.Length];
        if (weights is not null)
        {
            for (int i = 0; i < logits.Length; i++)
                foreach (var (key, value) in decision.Options[i].Features)
                    logits[i] += weights.GetValueOrDefault(key) * value;
        }
        var high = logits.Max();
        var offset = high + Math.Log(logits.Sum(z => Math.Exp(z - high)));
        for (int i = 0; i < logits.Length; i++) logits[i] -= offset;
        return logits;
    }

    private static (ActionOption Action, GameCommand Command, double Score)[] RankedProxy(Ctx x)
    {
        var decision = ProxyOptions(x);
        var log = ProxyLogProbabilities(decision);
        return decision.Options.Select((m, i) => (Action: m.Offer, Command: m.Command, Score: log[i]))
            .OrderByDescending(m => m.Score).ToArray();
    }
}
