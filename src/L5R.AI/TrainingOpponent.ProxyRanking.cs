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

    // A pass is just one command. In an army menu its alternative may have a
    // hundred spellings. Decide whether to send units by summing their mass,
    // then take the most probable assignment. Keep all other ranks for search.
    public static int ProxyChoice(ProxyDecision decision) => ProxyChoice(decision, ProxyLogProbabilities(decision));

    private static int ProxyChoice(ProxyDecision decision, double[] log)
    {
        if (log.Length == 0) return -1;
        int best = Array.IndexOf(log, log.Max());
        if (decision.Family is not ("attack" or "defend") || !ProxyWeights.ByContext.ContainsKey(decision.Family)) return best;
        double send = 0, stay = 0;
        int sent = -1, pass = -1;
        for (int i = 0; i < log.Length; i++)
        {
            var c = decision.Options[i].Command;
            if (c.Assignments is { Count: > 0 })
            {
                send += Math.Exp(log[i]);
                if (sent < 0 || log[i] > log[sent]) sent = i;
            }
            else if (c.Type == "pass")
            {
                stay += Math.Exp(log[i]);
                if (pass < 0 || log[i] > log[pass]) pass = i;
            }
            else return best;
        }
        if (sent < 0 || pass < 0 || send == stay) return best;
        return send > stay ? sent : pass;
    }

    private static (ActionOption Action, GameCommand Command, double Score)[] RankedProxy(Ctx x)
    {
        var decision = ProxyOptions(x);
        var log = ProxyLogProbabilities(decision);
        int pick = ProxyChoice(decision, log);
        return Enumerable.Range(0, log.Length).OrderByDescending(i => i == pick).ThenByDescending(i => log[i])
            .Select(i => (decision.Options[i].Offer, decision.Options[i].Command, log[i])).ToArray();
    }
}
