using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Does this state achieve the goal? The goal's variables are existential: each lifted conjunction is grounded once
/// over the satisfiers of its positive atoms in the closure, giving "all of <c>Pos</c> hold and none of <c>Neg</c>"
/// alternatives. No alternative means the goal can never be reached from here.
/// </summary>
internal sealed class GoalTest
{
    GoalTest(IReadOnlyList<(int[] Pos, int[] Neg)> conjunctions) => Conjunctions = conjunctions;

    public IReadOnlyList<(int[] Pos, int[] Neg)> Conjunctions { get; }

    /// <summary>
    /// The grounded goal, or null with the reason: <see cref="FallbackReason.GoalNotGroundable"/> when the formula
    /// cannot be compiled or leaves a literal non-ground, <see cref="FallbackReason.TooLarge"/> beyond
    /// <see cref="ClassicalLimits.MaxGoalConjunctions"/>.
    /// </summary>
    public static GoalTest? TryCreate(object goal, Grounding g, StaticAnalysis statics, TheoremProver prover,
        out FallbackReason reason)
    {
        reason = FallbackReason.None;
        if (!FormulaCompiler.TryToDnf(goal, statics, out var dnf, out var tooLarge))
        {
            reason = tooLarge ? FallbackReason.TooLarge : FallbackReason.GoalNotGroundable;
            return null;
        }
        var result = new List<(int[] Pos, int[] Neg)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            foreach (var conjunction in dnf)
                foreach (var b in Grounder.Satisfiers(prover, conjunction.Positive, g.Closure))
                {
                    var pre = new SortedSet<int>();
                    var neg = new SortedSet<int>();
                    if (!Grounder.Literals(conjunction, x => Unifier.Substitute(x, b), proven: true, pre, neg,
                            statics, prover, g.Closure, g.Atoms)) continue;
                    if (!seen.Add($"{string.Join(",", pre)}|{string.Join(",", neg)}")) continue;
                    result.Add(([.. pre], [.. neg]));
                    if (result.Count > ClassicalLimits.MaxGoalConjunctions)
                    {
                        reason = FallbackReason.TooLarge;
                        return null;
                    }
                }
        }
        catch (Grounder.Fallback)
        {
            reason = FallbackReason.GoalNotGroundable;
            return null;
        }
        return new GoalTest(result);
    }

    public bool IsSatisfied(SolverState s)
    {
        foreach (var (pos, neg) in Conjunctions)
        {
            if (Holds(pos, neg, s)) return true;
        }
        return false;

        static bool Holds(int[] pos, int[] neg, SolverState s)
        {
            foreach (var id in pos) if (!s.Has(id)) return false;
            foreach (var id in neg) if (s.Has(id)) return false;
            return true;
        }
    }
}
