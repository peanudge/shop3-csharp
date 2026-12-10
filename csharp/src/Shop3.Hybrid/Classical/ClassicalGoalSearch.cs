using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which plans of ground actions reach a goal from this state? The goal reducer's entry to the classical solver
/// (ADR-022). It grounds the allowed operators once, and keeps that grounding while the states it is asked about stay
/// inside its closure; a state with a dynamic atom outside it is grounded again. One instance per <c>FindPlans</c>
/// call (ADR-007).
/// </summary>
internal sealed class ClassicalGoalSearch(Domain domain, IReadOnlySet<Symbol>? allowed)
{
    readonly StaticAnalysis statics = StaticAnalysis.Of(domain);
    bool? compiles;
    Grounding? grounding;
    RelaxedPlanHeuristic? heuristic;

    /// <summary>
    /// A solver run's plans, lazily, and whether the run skipped an ambiguous successor
    /// (<see cref="GbfsSearch.SkippedAmbiguous"/>), read once the plans are exhausted.
    /// </summary>
    internal sealed class Run(GbfsSearch search, IEnumerable<IReadOnlyList<GroundAction>> plans)
        : IEnumerable<IReadOnlyList<GroundAction>>
    {
        public bool SkippedAmbiguous => search.SkippedAmbiguous;
        public IEnumerator<IReadOnlyList<GroundAction>> GetEnumerator() => plans.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>Grounding runs so far: the first, and one more each time a state leaves the closure.</summary>
    internal int Groundings { get; private set; }

    /// <summary>
    /// Plans from <paramref name="state"/> to <paramref name="goal"/> of at most <paramref name="maxDepth"/> actions,
    /// lazily, one per goal state; none when the goal is unreachable within the depth, or when an ambiguous successor
    /// was skipped (<see cref="Run.SkippedAmbiguous"/>). Null, with the reason, when the operators or the goal cannot
    /// be grounded or a limit is exceeded: the caller falls back to depth-first.
    /// <paramref name="state"/> is only read. <paramref name="checkLimits"/> runs during grounding and search.
    /// </summary>
    public Run? TryPlans(TheoremProver prover, MixedState state, object goal,
        int maxDepth, Action checkLimits, out FallbackReason reason)
    {
        // Whether the operators compile depends on the domain only, so it is decided once.
        compiles ??= Grounder.CanCompile(domain, statics, allowed);
        if (compiles == false)
        {
            reason = FallbackReason.OperatorNotGroundable;
            return null;
        }
        var start = grounding is null ? null : SolverState.From(state, grounding, statics);
        if (start is null)
        {
            grounding = null;
            heuristic = null;
            Groundings++;
            var g = Grounder.TryGround(domain, statics, prover, state, allowed, checkLimits, out reason);
            if (g is null) return null;
            grounding = g;
            heuristic = new RelaxedPlanHeuristic(g);
            // The closure starts from the state's own atoms, so the state is inside it.
            start = SolverState.From(state, g, statics)
                ?? throw new InvalidOperationException("state outside the closure grounded from it");
        }
        var test = GoalTest.TryCreate(goal, grounding!, statics, prover, out reason);
        if (test is null) return null;
        var search = new GbfsSearch(grounding!, test, heuristic!);
        return new Run(search, search.Plans(start, maxDepth, checkLimits));
    }
}
