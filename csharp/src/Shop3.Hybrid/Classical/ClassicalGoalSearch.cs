using System.Diagnostics;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which plans of ground actions reach a goal from this state? The goal reducer's entry to classical search
/// (spec 2026-12-11 §4.4), searched lifted (ADR-027): nothing is grounded ahead. It plans with the domain's declared
/// actions only (<see cref="OperatorKind.Action"/>), compiled once. Each <see cref="Plans"/> call builds a goal
/// projection for h_FF from its state, checks relaxed reachability, then runs greedy best-first search over
/// <see cref="LiftedSuccessors"/>. What it cannot handle throws <see cref="ShopPlanningException"/> naming the goal;
/// nothing falls back. One instance per <c>FindPlans</c> call (ADR-007).
/// <para>
/// Public for an embedding program (ADR-043): set it up with <see cref="ClassicalGoalSearch(Domain, ClassicalLimits, object)"/>
/// and search from a <see cref="ShopState"/> with <see cref="Plans(ShopState, object, int, Action?)"/>, or with
/// <see cref="PlansWithProgress"/> to stop it by the states it reached
/// (ADR-044); read what the searches did in <see cref="Stats"/>. Not safe to use from several threads at once.
/// </para>
/// </summary>
public sealed class ClassicalGoalSearch
{
    readonly Domain domain;
    readonly StaticAnalysis statics;
    readonly ClassicalLimits limits;
    readonly IReadOnlyList<Grounder.LiftedOperator> actions;

    /// <summary>
    /// Compiles the domain's actions, with <see cref="ClassicalLimits.Default"/>. Throws
    /// <see cref="ShopPlanningException"/>, naming <paramref name="goal"/>, when an action cannot be compiled.
    /// </summary>
    public ClassicalGoalSearch(Domain domain, object goal) : this(domain, ClassicalLimits.Default, goal)
    {
    }

    /// <summary>
    /// Compiles the domain's actions. Throws <see cref="ShopPlanningException"/>, naming <paramref name="goal"/> (the
    /// goal task that set the solver up), when an action cannot be compiled (spec §4.3 R3b, R4).
    /// </summary>
    public ClassicalGoalSearch(Domain domain, ClassicalLimits limits, object goal)
    {
        ArgumentNullException.ThrowIfNull(domain);
        ArgumentNullException.ThrowIfNull(limits);
        this.domain = domain;
        statics = StaticAnalysis.Of(domain);
        this.limits = limits;
        actions = Guard(goal, () => Grounder.Compile(domain, statics));
    }

    /// <summary>Does the domain declare any action? Without one the solver has nothing to plan with.</summary>
    public bool HasActions => actions.Count > 0;

    /// <summary>
    /// What the searches of this instance did and how long they took, summed over all its <c>Plans</c> and
    /// <see cref="PlansWithProgress"/> calls (ADR-044); see <see cref="ClassicalSearchStats"/> for which values are
    /// summed. The search runs while the plans are enumerated, so for one call take the difference before and after
    /// enumerating its result (not before and after the call itself), or use <see cref="ClassicalProgress"/>.
    /// Read-only to callers; read it on the thread that searches.
    /// </summary>
    public ClassicalSearchStats Stats { get; } = new();

    /// <summary>
    /// Plans (lists of ground action heads) from <paramref name="state"/> to <paramref name="goal"/> of at most
    /// <paramref name="maxDepth"/> actions, lazily, one per goal state; none when the goal is unreachable with the
    /// actions within the depth. A goal that holds already gives one empty plan. The goal projection and the goal test
    /// are built eagerly, so this throws <see cref="ShopPlanningException"/> naming the goal, before any plan, when the
    /// goal cannot be compiled or a limit is exceeded. <paramref name="state"/> is only read.
    /// <paramref name="checkLimits"/> runs during the projection, the reachability check and the search.
    /// </summary>
    internal IEnumerable<IReadOnlyList<object>> Plans(TheoremProver prover, MixedState state, object goal,
        int maxDepth, Action checkLimits) =>
        Plans(prover, state, goal, maxDepth, _ => checkLimits(), perNewState: false);

    /// <summary>
    /// The plans of <see cref="Plans(TheoremProver, MixedState, object, int, Action)"/>. <paramref name="checkLimits"/>
    /// gets no progress (<c>default</c>) during the projection and the reachability check, the search's progress before
    /// each expansion, and, when <paramref name="perNewState"/>, before each new state too (ADR-044).
    /// </summary>
    IEnumerable<IReadOnlyList<object>> Plans(TheoremProver prover, MixedState state, object goal, int maxDepth,
        Action<ClassicalProgress> checkLimits, bool perNewState)
    {
        if (IsGoal(prover, goal, state)) return [[]];
        Action noProgress = () => checkLimits(default);

        long t = Stopwatch.GetTimestamp();
        // One set of fact counts for every join order of this call (ADR-030).
        var stats = JoinStats.Of(state);
        var projection = Guard(goal, () => GoalProjection.Build(actions, statics, prover, state, goal, limits, noProgress, stats));
        Stats.Projections++;
        Stats.ProjectionActions = projection.Actions.Count;
        Stats.ProjectionTicks += Stopwatch.GetTimestamp() - t;
        var test = Guard(goal, () => GoalTest.Create(goal, projection, statics, prover));

        // The projection compiled the goal, so its DNF exists and is within the conjunction limit.
        if (!FormulaCompiler.TryToDnf(goal, statics, out var dnf, out _))
            throw new InvalidOperationException("the goal compiled for the projection but not for the reachability check");
        t = Stopwatch.GetTimestamp();
        var verdict = Guard(goal, () => RelaxedReachability.Check(actions, statics, prover, state, dnf, limits, noProgress, stats));
        Stats.ReachabilityTicks += Stopwatch.GetTimestamp() - t;
        Stats.LastReachability = verdict;
        if (verdict == Reachability.Unreachable)
        {
            Stats.UnreachableVerdicts++;
            return [];
        }

        var successors = new LiftedSuccessors(domain, actions, statics, prover, state, stats);
        var heuristic = new ProjectedHeuristic(successors.Atoms, projection, test);
        var search = new LiftedGbfs(successors, heuristic.Evaluate, working => IsGoal(prover, goal, working), heuristic.Helpful);
        return Search(goal, search, successors, maxDepth, checkLimits, perNewState);
    }

    /// <summary>
    /// Plans (lists of ground action heads such as <c>(!move r1 a b)</c>) from <paramref name="state"/> to
    /// <paramref name="goal"/> of at most <paramref name="maxDepth"/> actions, lazily, one per goal state: the same
    /// plans in the same order as the planner's goal tasks get, because the search runs on the state's own atoms and
    /// prover, not a copy (ADR-043). None when the goal is unreachable with the actions within the depth; one empty plan
    /// when it holds already. <paramref name="state"/> is only read; do not change it while the plans are enumerated.
    /// <paramref name="checkLimits"/>, if given, runs during the projection, the reachability check and the search,
    /// and may throw to stop it.
    /// </summary>
    /// <param name="state">The state to search from; a reducer's <see cref="Planning.TaskReductionContext.View"/> too,
    /// used only within the reducer's callback.</param>
    /// <param name="goal">The goal, as in a goal task <c>(:goal g)</c>; an s-expression or text to read.</param>
    /// <param name="maxDepth">The most actions in a plan.</param>
    /// <param name="checkLimits">Called during the search; null for none.</param>
    /// <exception cref="ShopPlanningException">The goal cannot be compiled, or one of the <see cref="ClassicalLimits"/>
    /// was exceeded.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="state"/> is a view used outside its callback.</exception>
    public IEnumerable<IReadOnlyList<object>> Plans(ShopState state, object goal, int maxDepth, Action? checkLimits = null)
    {
        checkLimits ??= () => { };
        return Plans(state, goal, maxDepth, _ => checkLimits(), perNewState: false);
    }

    /// <summary>
    /// The plans of <see cref="Plans(ShopState, object, int, Action?)"/>, with an <paramref name="onProgress"/> that sees
    /// how far the search has got and is also called for each new state, so a caller can stop the search by the states
    /// it reached (ADR-044). A name of its own, not an overload of <c>Plans</c>: the two callbacks run at different
    /// rates, and a <c>null</c> or a parameterless <c>delegate { }</c> given to <c>Plans</c> stays unambiguous. It is called with <c>default</c> progress during the projection and the reachability check,
    /// once before each expansion, and once before each state not yet reached (the start included) is stored and
    /// evaluated, never for a state reached again. Each call's <see cref="ClassicalProgress"/> counts the step it
    /// announces, so throwing once <see cref="ClassicalProgress.StatesReached"/> exceeds <c>n</c> stops the search with
    /// exactly <c>n</c> states. What it throws reaches the caller unchanged. When the goal holds at the start, or the
    /// reachability check proves it unreachable, no search runs: no state is reached and the callback gets at most the
    /// zero-progress calls.
    /// </summary>
    /// <param name="state">The state to search from, as for the other overload.</param>
    /// <param name="goal">The goal, as in a goal task <c>(:goal g)</c>; an s-expression or text to read.</param>
    /// <param name="maxDepth">The most actions in a plan.</param>
    /// <param name="onProgress">Called with the search's progress; may throw to stop it. Keep it cheap: it runs for
    /// every new state.</param>
    /// <exception cref="ShopPlanningException">The goal cannot be compiled, or one of the <see cref="ClassicalLimits"/>
    /// was exceeded.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="state"/> is a view used outside its callback.</exception>
    public IEnumerable<IReadOnlyList<object>> PlansWithProgress(ShopState state, object goal, int maxDepth,
        Action<ClassicalProgress> onProgress)
    {
        ArgumentNullException.ThrowIfNull(onProgress);
        return Plans(state, goal, maxDepth, onProgress, perNewState: true);
    }

    IEnumerable<IReadOnlyList<object>> Plans(ShopState state, object goal, int maxDepth,
        Action<ClassicalProgress> checkLimits, bool perNewState)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(goal);
        if (goal is string text) goal = SExprReader.ReadOne(text);
        var plans = Plans(state.Prover, state.MixedState, Lisp.Canonicalize(goal), maxDepth, checkLimits, perNewState);
        return WhileUsable(state, plans);
    }

    /// <summary>The plans, each requested only while <paramref name="state"/> may be used (a view: ADR-043).</summary>
    static IEnumerable<IReadOnlyList<object>> WhileUsable(ShopState state, IEnumerable<IReadOnlyList<object>> plans)
    {
        using var e = plans.GetEnumerator();
        while (true)
        {
            state.EnsureUsable();
            if (!e.MoveNext()) yield break;
            yield return e.Current;
        }
    }

    /// <summary>
    /// The search's plans, with its counters added to <see cref="Stats"/> after every step. A limit
    /// (<see cref="LiftedSuccessors.CheckAtomLimit"/>, checked at each expansion) or another solver error becomes a
    /// <see cref="ShopPlanningException"/> naming the goal.
    /// </summary>
    IEnumerable<IReadOnlyList<object>> Search(object goal, LiftedGbfs search, LiftedSuccessors successors, int maxDepth,
        Action<ClassicalProgress> checkLimits, bool perNewState)
    {
        using var plans = search.Plans(maxDepth, progress =>
        {
            checkLimits(progress);
            successors.CheckAtomLimit(limits);
        }, perNewState ? checkLimits : null).GetEnumerator();
        int expansions = 0, preferredExpansions = 0, statesReached = 0, generated = 0;
        long successorTicks = 0, heuristicTicks = 0;
        while (true)
        {
            bool more;
            try
            {
                more = Guard(goal, plans.MoveNext);
            }
            finally
            {
                Stats.Expansions += search.Expansions - expansions;
                Stats.PreferredExpansions += search.PreferredExpansions - preferredExpansions;
                preferredExpansions = search.PreferredExpansions;
                Stats.StatesReached += search.StatesReached - statesReached;
                Stats.Generated += search.Generated - generated;
                (statesReached, generated) = (search.StatesReached, search.Generated);
                Stats.SuccessorTicks += search.SuccessorTicks - successorTicks;
                Stats.HeuristicTicks += search.HeuristicTicks - heuristicTicks;
                (expansions, successorTicks, heuristicTicks) = (search.Expansions, search.SuccessorTicks, search.HeuristicTicks);
            }
            if (!more) yield break;
            yield return plans.Current;
        }
    }

    /// <summary>GOAL-HOLDS (ADR-023 rule 1): the goal proves in the state.</summary>
    static bool IsGoal(TheoremProver prover, object goal, MixedState state) =>
        prover.FindSatisfiers(goal, state, Bindings.Empty, justOne: true).Count > 0;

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

    /// <summary>
    /// h_FF of a search state over the goal projection. The search's atom ids are mapped to the projection's once
    /// each, as the search meets them; atoms the projection does not know are left out.
    /// </summary>
    sealed class ProjectedHeuristic(AtomTable searchAtoms, Grounding projection, GoalTest test)
    {
        readonly RelaxedPlanHeuristic ff = new(projection);
        readonly List<int> map = []; // search atom id -> projection atom id, or -1
        readonly List<int> ids = [];
        readonly List<int> needed = [];
        // The first-layer atoms of each evaluated state not yet expanded, kept from its h so that Helpful need not
        // run h_FF again. Taken out when the state is expanded.
        readonly Dictionary<SearchState, int[]> firstLayer = [];

        public int? Evaluate(SearchState s)
        {
            var h = ff.Evaluate(Project(s), test, needed);
            firstLayer[s] = needed.Count > 0 ? [.. needed] : [];
            return h;
        }

        /// <summary>
        /// Which children of <paramref name="parent"/> are reached by a helpful action (ADR-036): one that makes true
        /// an atom the parent's relaxed plan needs at its first layer. The children come from the domain's actions, not
        /// the projection's, so an action the projection lacks (putting a blocker down) is helpful when it adds what a
        /// fallback leaf stood for. Null when the relaxed plan needs nothing at its first layer.
        /// </summary>
        public Func<IReadOnlyList<int>, bool>? Helpful(SearchState parent)
        {
            // A state reopened at a smaller depth was taken out at its first expansion: evaluate it again.
            if (!firstLayer.Remove(parent, out var atoms))
            {
                ff.Evaluate(Project(parent), test, needed);
                atoms = [.. needed];
            }
            if (atoms.Length == 0) return null;
            var set = new HashSet<int>(atoms);
            return added =>
            {
                Extend();
                foreach (var id in added)
                    if (map[id] >= 0 && set.Contains(map[id])) return true;
                return false;
            };
        }

        SolverState Project(SearchState s)
        {
            Extend();
            ids.Clear();
            foreach (var id in s.Ids)
                if (map[id] >= 0) ids.Add(map[id]);
            return SolverState.FromIds(ids, projection.Atoms.Count);
        }

        void Extend()
        {
            for (int id = map.Count; id < searchAtoms.Count; id++)
                map.Add(projection.Atoms.TryGet(searchAtoms.Atom(id), out var pid) ? pid : -1);
        }
    }
}

/// <summary>
/// Counters and timings of a <see cref="ClassicalGoalSearch"/> (ADR-044). The counters and timings are summed over all
/// its searches and only grow; <see cref="ProjectionActions"/> is the latest projection's size. A search runs while a
/// <c>Plans</c> result is enumerated, so enumerating one result twice adds its search counters twice (and
/// <see cref="Projections"/> once). Callers read them; only the search sets them. A limit given through
/// <see cref="ClassicalProgress"/> counts <see cref="Expansions"/> and <see cref="StatesReached"/> of one call;
/// <see cref="Generated"/> and the timings are for measurement only.
/// </summary>
public sealed class ClassicalSearchStats
{
    internal ClassicalSearchStats()
    {
    }

    /// <summary>Goal projections built: one per <c>Plans</c> call whose start state is not a goal state.</summary>
    public int Projections { get; internal set; }
    /// <summary>Stopwatch ticks spent building goal projections.</summary>
    public long ProjectionTicks { get; internal set; }
    /// <summary>The ground actions of the latest goal projection, leaves included. Not summed.</summary>
    public int ProjectionActions { get; internal set; }
    /// <summary>Stopwatch ticks spent in relaxed reachability checks.</summary>
    public long ReachabilityTicks { get; internal set; }
    /// <summary>The verdict of the latest relaxed reachability check; null before the first. Internal: the verdict
    /// type is.</summary>
    internal Reachability? LastReachability { get; set; }
    /// <summary>Checks that proved the goal unreachable, so no search ran.</summary>
    public int UnreachableVerdicts { get; internal set; }
    /// <summary>Expansions. A goal state is never expanded; a state reopened by a shorter path is expanded again, so
    /// this can exceed the states expanded. <see cref="ClassicalProgress.Expansions"/> counts the same for one call.</summary>
    public int Expansions { get; internal set; }
    /// <summary>Of <see cref="Expansions"/>, those taken from the preferred open list (ADR-036).</summary>
    public int PreferredExpansions { get; internal set; }
    /// <summary>
    /// Distinct states each search stored in its visited set, its start state included; a state reached again, by any
    /// path, is not counted again. What the search's memory grows with. <see cref="ClassicalProgress.StatesReached"/>
    /// counts the same for one call, and is what a limit on states reached uses. Nothing is added when no search runs:
    /// the goal holds at the start, or the reachability check proves it unreachable.
    /// </summary>
    public int StatesReached { get; internal set; }
    /// <summary>
    /// Children produced by expansions, states already reached included: at least <see cref="StatesReached"/> minus one
    /// per enumeration that ran a search. Not used by any limit.
    /// </summary>
    public int Generated { get; internal set; }
    /// <summary>Stopwatch ticks spent materializing and expanding states.</summary>
    public long SuccessorTicks { get; internal set; }
    /// <summary>Stopwatch ticks spent evaluating the heuristic and choosing preferred children.</summary>
    public long HeuristicTicks { get; internal set; }
}
