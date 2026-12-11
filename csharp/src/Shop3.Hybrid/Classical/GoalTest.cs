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
    /// The grounded goal. Throws <see cref="ClassicalSolverException"/> when the formula cannot be compiled or leaves a
    /// literal non-ground, or has more than <see cref="ClassicalLimits.MaxGoalConjunctions"/> alternatives.
    /// </summary>
    public static GoalTest Create(object goal, Grounding g, StaticAnalysis statics, TheoremProver prover)
    {
        if (!FormulaCompiler.TryToDnf(goal, statics, out var dnf, out var tooLarge))
            throw new ClassicalSolverException(tooLarge
                ? $"the goal has more than {ClassicalLimits.MaxGoalConjunctions} alternatives (ClassicalLimits)"
                : "the goal cannot be grounded: it uses eval, call, a dynamic axiom or another form classical search does not "
                  + "support, or a negative literal whose variables no earlier positive atom binds");
        var result = new List<(int[] Pos, int[] Neg)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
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
                    throw new ClassicalSolverException(
                        $"the goal has more than {ClassicalLimits.MaxGoalConjunctions} ground alternatives (ClassicalLimits)");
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
