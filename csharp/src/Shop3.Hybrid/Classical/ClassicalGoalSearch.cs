using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which plans of ground actions reach a goal from this state? The goal reducer's entry to the classical solver
/// (spec 2026-12-11 §4.4). It plans with the domain's declared actions only (<see cref="OperatorKind.Action"/>). It
/// compiles them once, grounds them once, and keeps that grounding while the states it is asked about stay inside its
/// closure; a state with a dynamic atom outside it is grounded again. What it cannot handle throws
/// <see cref="ShopPlanningException"/> naming the goal; nothing falls back. One instance per <c>FindPlans</c> call
/// (ADR-007).
/// </summary>
internal sealed class ClassicalGoalSearch
{
    readonly StaticAnalysis statics;
    readonly ClassicalLimits limits;
    readonly IReadOnlyList<Grounder.LiftedOperator> actions;
    Grounding? grounding;
    RelaxedPlanHeuristic? heuristic;

    /// <summary>
    /// Compiles the domain's actions. Throws <see cref="ShopPlanningException"/>, naming <paramref name="goal"/> (the
    /// goal task that set the solver up), when an action cannot be compiled (spec §4.3 R3b, R4).
    /// </summary>
    public ClassicalGoalSearch(Domain domain, ClassicalLimits limits, object goal)
    {
        statics = StaticAnalysis.Of(domain);
        this.limits = limits;
        actions = Guard(goal, () => Grounder.Compile(domain, statics));
    }

    /// <summary>Does the domain declare any action? Without one the solver has nothing to plan with.</summary>
    public bool HasActions => actions.Count > 0;

    /// <summary>Grounding runs so far: the first, and one more each time a state leaves the closure.</summary>
    internal int Groundings { get; private set; }

    /// <summary>
    /// Plans from <paramref name="state"/> to <paramref name="goal"/> of at most <paramref name="maxDepth"/> actions,
    /// lazily, one per goal state; none when the goal is unreachable with the actions within the depth. Grounds
    /// eagerly, so it throws <see cref="ShopPlanningException"/> naming the goal, before any plan, when the goal cannot
    /// be grounded or a limit is exceeded. <paramref name="state"/> is only read. <paramref name="checkLimits"/> runs
    /// during grounding and search.
    /// </summary>
    public IEnumerable<IReadOnlyList<GroundAction>> Plans(TheoremProver prover, MixedState state, object goal,
        int maxDepth, Action checkLimits)
    {
        var start = grounding is null ? null : SolverState.From(state, grounding, statics);
        if (start is null)
        {
            grounding = null;
            heuristic = null;
            Groundings++;
            var g = Guard(goal, () => Grounder.Ground(actions, statics, prover, state, limits, checkLimits));
            grounding = g;
            heuristic = new RelaxedPlanHeuristic(g);
            // The closure starts from the state's own atoms, so the state is inside it.
            start = SolverState.From(state, g, statics)
                ?? throw new InvalidOperationException("state outside the closure grounded from it");
        }
        var test = Guard(goal, () => GoalTest.Create(goal, grounding!, statics, prover));
        return new GbfsSearch(grounding!, test, heuristic!).Plans(start, maxDepth, checkLimits);
    }

    static T Guard<T>(object goal, Func<T> f)
    {
        try
        {
            return f();
        }
        catch (ClassicalSolverException e)
        {
            throw new ShopPlanningException(
                $"goal task (:goal {SExprPrinter.Prin1(goal)}) cannot be planned: {e.Message}");
        }
    }
}
