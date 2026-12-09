using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Heuristics;

/// <summary>
/// <see cref="RelaxedAnalysis"/> results by (state, goal) for one <c>FindPlans</c> call (design spec 2026-12-09,
/// "캐시"): an estimate depends on nothing else. Emptied when it holds <see cref="MaxEntries"/> entries.
/// </summary>
internal sealed class RelaxedEstimates(RelaxedAnalysis analysis)
{
    internal const int MaxEntries = 4096;

    readonly Dictionary<string, RelaxedEstimate> cache = new(StringComparer.Ordinal);

    /// <summary>The estimate of <paramref name="goal"/> from <paramref name="state"/>, whose key is <paramref name="stateKey"/>.</summary>
    public RelaxedEstimate Get(TheoremProver prover, MixedState state, string stateKey, object goal)
    {
        var key = SExprPrinter.Prin1(goal) + "\n\n" + stateKey;
        if (cache.TryGetValue(key, out var estimate)) return estimate;
        estimate = analysis.Estimate(prover, state, goal);
        if (cache.Count >= MaxEntries) cache.Clear();
        cache.Add(key, estimate);
        return estimate;
    }
}
