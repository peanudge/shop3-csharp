using Shop3.Hybrid.Classical;
using Shop3.Hybrid.Heuristics;
using Shop3.Parsing;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Goals;

/// <summary>
/// Reduces goal tasks <c>(:goal g)</c> (design spec, "goal task 처리"; spec 2026-12-11 §4.4). Rule 1: when the state
/// satisfies g, one <c>GOAL-HOLDS</c> candidate per satisfier, with an empty reduction. Otherwise the goal methods'
/// reductions, each followed by <c>(:goal g)</c> posted again, so the goal stays until it holds. Then, with
/// <see cref="GoalSearch.Classical"/>, the classical solver's plans over the domain's declared actions
/// (<c>:action</c>): one <c>GOAL-PLAN</c> candidate per plan, <c>(:ordered (:task a1) ... (:task an) (:goal g))</c>.
/// A domain without actions gets no such candidate. Running out of plans proves the goal unreachable with the actions
/// within the steps; nothing falls back, and a goal or action the solver cannot handle throws
/// <see cref="ShopPlanningException"/>. With <see cref="GoalSearch.DepthFirst"/>, the applicable operators instead, one
/// <c>GOAL-ACTION</c> candidate each. A goal posted again after a plan normally holds; when a task the
/// planner put in between (<c>:unordered</c>) made it false, the pursuit continues like any other.
/// A posted-again goal task continues its pursuit (<see cref="GoalPursuit"/>): it fails in a state the pursuit already
/// passed, and the pursuit makes at most <see cref="HybridOptions.MaxStepsPerGoal"/> refinements ("종료 보장").
/// One instance per <c>FindPlans</c> call (ADR-007).
/// </summary>
internal sealed class GoalTaskReducer(HybridOptions options) : ITaskReducer
{
    static readonly Symbol GoalKw = Symbol.Keyword("GOAL");
    static readonly Symbol TaskKw = Symbol.Keyword("TASK");
    static readonly Symbol OrderedKw = Symbol.Keyword("ORDERED");
    static readonly Symbol GoalHolds = Symbol.Intern("GOAL-HOLDS");
    static readonly Symbol GoalAction = Symbol.Intern("GOAL-ACTION");
    static readonly Symbol GoalPlan = Symbol.Intern("GOAL-PLAN");

    readonly HybridOptions options = options ?? throw new ArgumentNullException(nameof(options));

    /// <summary>Set up on the first goal task, from the planner's domain (<see cref="Prepare"/>).</summary>
    IActionOrdering ordering = new DefinitionOrder();
    RelaxedEstimates? estimates;

    /// <summary>
    /// The goal tasks <c>(:task :goal g)</c> this reducer posted again whose candidate's subtree is being searched,
    /// by reference: the planner hands the same object back as <see cref="TaskReductionContext.Task"/>. Any other goal
    /// task, even an equal one, starts a new pursuit.
    /// </summary>
    readonly Dictionary<object, GoalPursuit> rePosted = new(ReferenceEqualityComparer.Instance);

    readonly List<FallbackReason> fallbacks = [];

    /// <summary>The goal tasks among <see cref="rePosted"/> that a <c>GOAL-PLAN</c> candidate posted again.</summary>
    readonly HashSet<object> planRePosts = new(ReferenceEqualityComparer.Instance);

    bool prepared;
    IReadOnlySet<Symbol>? allowed;
    ClassicalGoalSearch? classical;

    /// <summary>Always empty: the classical path no longer falls back (spec 2026-12-11 §4.4). Task 5 deletes it.</summary>
    internal IReadOnlyList<FallbackReason> Fallbacks => fallbacks;

    /// <summary>
    /// Goals posted again after a <c>GOAL-PLAN</c> that were false when reduced: a task the planner put in between
    /// (<c>:unordered</c>) broke the goal, or the planner and the solver disagree on the plan's effects. Tests only.
    /// </summary>
    internal int FalsePlanRePosts { get; private set; }

    /// <summary>The classical solver's size limits; lowered only by tests.</summary>
    internal ClassicalLimits Limits { get; init; } = ClassicalLimits.Default;

    /// <summary>The classical solver, once the first goal task set it up; null for <see cref="GoalSearch.DepthFirst"/>. Tests only.</summary>
    internal ClassicalGoalSearch? Solver => classical;

    public bool Claims(Symbol taskName) => ReferenceEquals(taskName, GoalKw);

    public IEnumerable<TaskReductionCandidate> Reduce(TaskReductionContext context)
    {
        // The task body is (:goal g); g is the whole goal, never split (rule 5).
        if (context.TaskBody is not Cons { Cdr: Cons { Car: var g, Cdr: var rest } } || !Lisp.IsNil(rest))
            throw new ShopPlanningException(
                $"goal task must have exactly one goal formula: {SExprPrinter.Prin1(context.TaskBody)}");
        var goal = Substitution.Apply(g, context.InUnifier);
        Prepare(context, goal);
        return ReduceGoal(context, goal);
    }

    IEnumerable<TaskReductionCandidate> ReduceGoal(TaskReductionContext context, object goal)
    {
        // Rule 1: the goal holds. Each satisfier is a backtrack point, as a method precondition's are.
        var satisfiers = context.Prover.FindSatisfiers(goal, context.State, Bindings.Empty, justOne: false);
        if (satisfiers.Count > 0)
        {
            foreach (var b in satisfiers)
            {
                context.CheckLimits();
                yield return new TaskReductionCandidate(
                    GoalHolds, TaskNet.Normalize(Symbol.Nil), Substitution.Compose(Substitution.From(b), context.InUnifier));
            }
            yield break;
        }
        if (planRePosts.Contains(context.Task)) FalsePlanRePosts++;

        // A posted-again goal continues its pursuit; any other goal task starts a pursuit.
        var pursuit = rePosted.GetValueOrDefault(context.Task) ?? new GoalPursuit();

        // ADR-019: no refinement can reach a goal the delete relaxation proves unreachable. Depth-first only.
        var stateKey = StateKey.Of(context.State);
        bool useSolver = options.GoalSearch == GoalSearch.Classical;
        if (!useSolver && ProvenUnreachable(context, stateKey, goal)) yield break;

        // The pursuit fails in a state it already passed.
        if (!pursuit.Enter(stateKey)) yield break;
        int steps = pursuit.Steps;
        try
        {
            if (steps >= options.MaxStepsPerGoal) yield break;

            // Rule 2: goal methods, as the planner's method path applies them, with the goal posted again at the end.
            foreach (var method in context.Domain.MethodsFor(GoalKw))
            {
                var (answers, unifiers) = TaskReduction.ApplyMethod(context.Prover, context.State, context.TaskBody, method, context.InUnifier);
                for (int i = 0; i < answers.Count; i++)
                {
                    context.CheckLimits();
                    var goalTask = GoalTask(goal);
                    foreach (var c in Pursue(pursuit, steps, 1, goalTask,
                        new TaskReductionCandidate(answers[i].Label, Then(answers[i].Reduction, goalTask), unifiers[i])))
                        yield return c;
                }
            }

            // Rule 3 (spec 2026-12-11 §4.4): the classical solver's plans over the declared actions, within the
            // pursuit's remaining steps. Out of plans, there is no other candidate.
            if (useSolver)
            {
                if (!classical!.HasActions) yield break;
                var plans = classical.Plans(context.Prover, context.State, goal, options.MaxStepsPerGoal - steps,
                    context.CheckLimits);
                foreach (var plan in plans)
                {
                    context.CheckLimits();
                    var goalTask = GoalTask(goal);
                    var net = Lisp.List([OrderedKw, .. plan.Select(a => (object)new Cons(TaskKw, a.Head)), goalTask]);
                    planRePosts.Add(goalTask);
                    try
                    {
                        foreach (var c in Pursue(pursuit, steps, plan.Count, goalTask,
                            new TaskReductionCandidate(GoalPlan, net, context.InUnifier)))
                            yield return c;
                    }
                    finally
                    {
                        planRePosts.Remove(goalTask);
                    }
                }
                yield break;
            }

            // Rules 3–4, GoalSearch.DepthFirst only: every applicable action, in the ordering's order, skipping those that return to a passed state.
            var actions = ActionCandidates.Enumerate(context.Prover, context.Domain, context.State, allowed, ordering, goal, context.CheckLimits)
                .Where(a => !pursuit.HasVisited(a.NextStateKey))
                .OrderBy(a => a.Score).ThenBy(a => a.Order)
                .ToList();
            foreach (var a in actions)
            {
                context.CheckLimits();
                var goalTask = GoalTask(goal);
                var net = Lisp.List(OrderedKw, new Cons(TaskKw, a.Action), goalTask);
                foreach (var c in Pursue(pursuit, steps, 1, goalTask,
                    new TaskReductionCandidate(GoalAction, net, context.InUnifier)))
                    yield return c;
            }
        }
        finally
        {
            pursuit.Leave(stateKey);
        }
    }

    bool ProvenUnreachable(TaskReductionContext context, string stateKey, object goal) =>
        options.PruneUnreachableGoals && estimates!.Get(context.Prover, context.State, stateKey, goal).ProvenUnreachable;

    /// <summary>
    /// Yields <paramref name="candidate"/> as <paramref name="count"/> more refinements of <paramref name="pursuit"/>
    /// (a solver plan counts each action), which its posted-again <paramref name="goalTask"/> continues while the
    /// candidate's subtree is searched.
    /// </summary>
    IEnumerable<TaskReductionCandidate> Pursue(GoalPursuit pursuit, int steps, int count, Cons goalTask,
        TaskReductionCandidate candidate)
    {
        pursuit.Steps = steps + count;
        rePosted.Add(goalTask, pursuit);
        try
        {
            yield return candidate;
        }
        finally
        {
            rePosted.Remove(goalTask);
            pursuit.Steps = steps;
        }
    }

    /// <summary>
    /// On the first goal task: resolves <see cref="HybridOptions.Operators"/> against the planner's domain, and sets
    /// up, for <see cref="GoalSearch.Classical"/>, the classical solver with its compiled actions and grounding cache,
    /// or, for <see cref="GoalSearch.DepthFirst"/>, the relaxed analysis and the action ordering. Throws
    /// <see cref="ArgumentException"/> for an operator name the domain has no operator for, or one starting with
    /// <c>!!</c>; <see cref="ShopPlanningException"/>, naming <paramref name="goal"/>, for an action the classical
    /// solver cannot compile. The classical solver ignores <see cref="HybridOptions.Operators"/>: its actions are
    /// exactly the domain's <c>:action</c> entries.
    /// </summary>
    void Prepare(TaskReductionContext context, object goal)
    {
        if (prepared) return;
        bool depthFirst = options.GoalSearch == GoalSearch.DepthFirst;
        if (depthFirst && (options.PruneUnreachableGoals || options.ActionOrdering == ActionOrdering.RelaxedPlan))
            estimates = new RelaxedEstimates(new RelaxedAnalysis(context.Domain));
        ordering = options.ActionOrdering switch
        {
            ActionOrdering.GoalCount => new GoalCount(),
            ActionOrdering.RelaxedPlan => new RelaxedPlan(estimates!),
            _ => new DefinitionOrder(),
        };
        if (options.Operators is { } names)
        {
            var set = new HashSet<Symbol>();
            foreach (var name in names)
            {
                // The message and parameter name address the caller of HybridShop3Library.FindPlans.
                if (name.StartsWith("!!", StringComparison.Ordinal))
                    throw new ArgumentException(
                        $"HybridOptions.Operators names {name}: internal operators (names starting with !!) are never actions.",
                        "hybrid");
                var symbol = Symbol.Intern(name.ToUpperInvariant());
                if (!context.Domain.Operators.ContainsKey(symbol))
                    throw new ArgumentException(
                        $"HybridOptions.Operators names {name}, but domain {context.Domain.Name} has no such operator.",
                        "hybrid");
                set.Add(symbol);
            }
            allowed = set;
        }
        if (!depthFirst)
            classical = new ClassicalGoalSearch(context.Domain, Limits, goal);
        prepared = true;
    }

    /// <summary>
    /// <c>(:ordered t1 ... tn (:task :goal g))</c> for an ordered reduction, else <c>(:ordered net (:task :goal g))</c>.
    /// Builds new cells: reductions may share structure with each other.
    /// </summary>
    internal static object RePost(object reduction, object goal) => Then(reduction, GoalTask(goal));

    /// <summary>A new goal task <c>(:task :goal g)</c>; each re-post gets its own, as it identifies the pursuit.</summary>
    static Cons GoalTask(object goal) => (Cons)Lisp.List(TaskKw, GoalKw, goal);

    static object Then(object reduction, Cons goalTask)
    {
        if (reduction is Cons { Car: var first } c && ReferenceEquals(first, OrderedKw))
            return Lisp.List([OrderedKw, .. Lisp.Iterate(c.Cdr), goalTask]);
        return Lisp.List(OrderedKw, reduction, goalTask);
    }
}
