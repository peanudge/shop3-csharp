using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Planning;

/// <summary>Raised for errors the Lisp planner signals while searching (missing method/operator, arity mismatch).</summary>
public sealed class ShopPlanningException(string message) : Shop3Exception(message);

/// <summary>
/// The classic SHOP3 depth-first planner: port of SEEK-PLANS and its helpers (shop3/planning-engine/search.lisp) as
/// driven by FIND-PLANS / FIND-PLANS-1 / ID-SEARCH (shop3/shop3.lisp:93-360). Internal: <see cref="Shop3Library.FindPlans(Model.Problem, PlanOptions?, CancellationToken)"/>
/// creates one per call, with the domain's local functions chained to the library's. One instance runs exactly one
/// search (<see cref="Run"/> throws on a second call); not thread-safe. Implements every <see cref="Which"/> mode, <c>:optimize-cost</c> (T or a numeric bound),
/// <c>:plan-num-limit</c>, <c>:depth-cutoff</c>, <c>:tasks</c>, protections, a wall-clock time limit, cancellation,
/// <c>:plan-tree</c> (which implies <c>:collect-state</c>, shop3.lisp:172), <c>:collect-state</c> and <c>:explanation</c>.
/// Dependency recording (<c>*record-dependencies-p*</c>) is never on: the Lisp enables it only in the explicit-stack
/// search (explicit-search.lisp:103), which is not ported.
/// </summary>
/// <remarks>
/// Granularity of the limits: the time limit and the cancellation token are checked on entry to every SEEK-PLANS call
/// (as the Lisp checks the time limit, search.lisp:93) and, inside the theorem prover, every
/// <see cref="ProverCheckInterval"/> inferences, so one long precondition proof overruns by at most that many
/// inferences. They are not checked inside a single unification, evaluation of a Lisp expression, or a C# function
/// a domain calls.
/// </remarks>
internal sealed class Planner
{
    /// <summary>The search recurses a few frames per expansion, as the Lisp does; give it a deep stack.</summary>
    const int SearchStackBytes = 256 * 1024 * 1024;

    /// <summary>The prover calls the limit check once per this many inferences (REAL-SEEK-SATISFIERS calls).</summary>
    public const int ProverCheckInterval = 256;

    /// <summary>
    /// <c>:GOAL</c>, the name of a goal task <c>(:goal g)</c>. Only a task reducer handles goal tasks (ADR-018):
    /// without one the planner rejects them instead of taking the method path as the Lisp does.
    /// </summary>
    static readonly Symbol GoalTaskName = Symbol.Keyword("GOAL");

    readonly Domain domain;
    readonly PlanOptions options;
    readonly CancellationToken ct;
    readonly TheoremProver prover;
    readonly Random random; // :which :random and (:random ...) queries; the Lisp *random-state* cannot be reproduced
    readonly List<Plan> plansFound = []; // *plans-found*
    readonly List<Substitution?> unifiersFound = []; // *unifiers-found*: only with :plan-tree
    readonly List<IReadOnlyList<object>> statesFound = []; // *states-found*: only with :collect-state (or :plan-tree)
    readonly PlanTree? planTree; // the :plan-tree tables; null without :plan-tree
    readonly Stopwatch clock = new();
    MixedState state = new([]);
    bool moreTasksP; // the Lisp special *more-tasks-p*: dynamically bound, so every binding is save/restore
    int expansions;
    int? depthCutoff;     // *depth-cutoff*: set by :shallowest/:all-shallowest when a plan is found, and by ID-SEARCH
    object? optimalCost;  // *optimal-cost*: null is NIL
    bool haveOptimalPlan; // (not (eq *optimal-plan* 'fail))
    int oldDepth = -1;    // *old-depth* (ID-SEARCH)

    public Planner(Domain domain, Evaluator evaluator, PlanOptions options, CancellationToken ct)
    {
        this.domain = domain;
        this.options = options;
        this.ct = ct;
        depthCutoff = options.DepthCutoff;
        if (options.PlanTree) planTree = new PlanTree();
        random = new Random(options.RandomSeed);
        prover = new TheoremProver(domain, evaluator)
        {
            RandomSource = random,
            CheckInterval = ProverCheckInterval,
            Check = CheckLimits,
        };
    }

    Which Which => options.Which;

    /// <summary><c>*collect-state*</c>: <c>(or collect-state plan-tree)</c> (shop3.lisp:172).</summary>
    bool CollectState => options.CollectState || options.PlanTree;

    sealed class TimeExpired : Exception;

    /// <summary>A partial plan: newest step first, as the Lisp <c>(cons cost (cons action partial-plan))</c>.</summary>
    sealed record PartialPlan(object Action, object Cost, PartialPlan? Previous);

    bool ran;

    public PlanResult Run(Problem problem)
    {
        // The search state (plans found, counters, clock, cutoffs, state) is per run: a second run would mix results.
        if (ran) throw new InvalidOperationException("a Planner runs one search; create a new one (Shop3Library.FindPlans does)");
        ran = true;
        bool timedOut = false;
        ExceptionDispatchInfo? error = null;
        var worker = new Thread(() =>
        {
            try { timedOut = Search(problem); }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        }, SearchStackBytes) { Name = "SHOP3 planner" };
        worker.Start();
        worker.Join();
        error?.Throw();

        // shop3.lisp:282-306: trees only with :plan-tree; states with :collect-state or :plan-tree.
        IReadOnlyList<object>? trees = planTree is null ? null : ExtractTrees(planTree);
        IReadOnlyList<IReadOnlyList<object>>? states = CollectState ? statesFound.ToList() : null;
        return new PlanResult(plansFound.ToList(), clock.Elapsed, timedOut, trees, states)
        {
            Expansions = expansions,
            Inferences = prover.Inferences,
        };
    }

    /// <summary>
    /// EXTRACT-TREES (shop3.lisp:362): each plan's tree with the unifier stored with the plan applied — that unifier's
    /// binding cells as they are at the end of the search (later compositions may have rewritten them, as in the Lisp).
    /// </summary>
    List<object> ExtractTrees(PlanTree tree)
    {
        if (plansFound.Count != unifiersFound.Count) // (assert (= (length plans-found) (length unifiers-found)))
            throw new ShopPlanningException("The assertion (= (LENGTH PLANS-FOUND) (LENGTH UNIFIERS-FOUND)) failed.");
        var trees = new List<object>(plansFound.Count);
        for (int i = 0; i < plansFound.Count; i++)
            trees.Add(Substitution.Apply(tree.ExtractTree(plansFound[i].Steps), unifiersFound[i]));
        return trees;
    }

    /// <summary>
    /// FIND-PLANS-1 (shop3.lisp:228-311). Returns true when the time limit stopped the search. <c>:tasks</c> replaces
    /// the problem's task network as given (shop3.lisp:206), so it must already be normalized, e.g.
    /// <c>(:ordered (:task deliver letter office))</c>, as the Lisp requires (<see cref="Parsing.TaskNet.Normalize"/>).
    /// </summary>
    bool Search(Problem problem)
    {
        clock.Start();
        try
        {
            state = new MixedState(problem.State); // make-initial-state with (problem->state domain problem)
            var tasks = options.Tasks ?? problem.Tasks;
            var topTasks = TaskReduction.GetTopTasks(tasks); // shop3.lisp:239
            bool timedOut = Which is Which.IdFirst or Which.IdAll
                ? IdSearch(tasks, topTasks)
                : CatchInternalTime(() => SeekPlans(tasks, topTasks, null, 0L, 0, ProtectionList.Empty, null)); // :262 (seek-plans ... nil 0 0 which nil nil)
            // :269 a numeric :optimize-cost bound drops every plan that costs more. Only *plans-found* is filtered,
            // not the unifiers and states (so a removal would trip EXTRACT-TREES' assertion); in practice nothing is
            // removed, since ACCEPTABLE-COST-P already kept such plans out.
            if (options.OptimizeCost && options.CostBound is { } bound)
                plansFound.RemoveAll(p => Numbers.Compare(p.Cost, bound) > 0);
            return timedOut;
        }
        finally
        {
            clock.Stop();
        }
    }

    /// <summary>catch-internal-time (decls.lisp:235): keep the plans found so far. True when the time limit fired.</summary>
    static bool CatchInternalTime(Action body)
    {
        try
        {
            body();
            return false;
        }
        catch (TimeExpired)
        {
            return true;
        }
    }

    /// <summary>
    /// ID-SEARCH (shop3.lisp:318-360) with depth-increment 1: SEEK-PLANS with <c>*depth-cutoff*</c> 0, 1, 2, ...
    /// The user's <c>:depth-cutoff</c> is shadowed, and nothing is reset between iterations: the plans found, the
    /// optimal cost, the state (whose last, choice-point-free changes are never retracted) and the shared binding
    /// cells all carry over, as in the Lisp. Stops when an iteration does exactly as many expansions and inferences
    /// as the one before, or (unless optimizing or <c>:id-all</c>) once a plan is found.
    /// </summary>
    bool IdSearch(object tasks, object topTasks)
    {
        int oldExpansions = 0, oldInferences = 0;
        bool timedOut = false;
        for (depthCutoff = 0; ; depthCutoff++)
        {
            // (until (or (time-expired-p) (and *plans-found* (not (or (optimize-continue-p ...) (eq which :id-all))))))
            if (TimeExpiredP()) return true;
            if (plansFound.Count > 0 && !(OptimizeContinueP(Which == Which.IdFirst ? Which.First : Which.All) || Which == Which.IdAll))
                return timedOut;
            int startExpansions = expansions, startInferences = prover.Inferences;
            timedOut |= CatchInternalTime(() => SeekPlans(tasks, topTasks, null, 0L, 0, ProtectionList.Empty, null));
            int iterExpansions = expansions - startExpansions, iterInferences = prover.Inferences - startInferences;
            if (iterExpansions == oldExpansions && iterInferences == oldInferences) return timedOut; // nothing new
            oldExpansions = iterExpansions;
            oldInferences = iterInferences;
            oldDepth = depthCutoff.Value;
        }
    }

    /// <summary>time-expired-p (search.lisp:485), on wall-clock time.</summary>
    bool TimeExpiredP() => options.TimeLimit is { } limit && clock.Elapsed >= limit;

    /// <summary>Called on entry to SEEK-PLANS and periodically by the prover: cancellation, then the time limit.</summary>
    void CheckLimits()
    {
        ct.ThrowIfCancellationRequested();
        if (TimeExpiredP()) throw new TimeExpired(); // (throw *internal-time-tag* nil)
    }

    /// <summary>The <c>when-done</c> macro (search.lisp:63).</summary>
    bool Done => plansFound.Count > 0
        && Which is Which.First or Which.Random && plansFound.Count >= options.PlanNumLimit
        && !OptimizeContinueP(Which);

    /// <summary>OPTIMIZE-CONTINUE-P (search.lisp:462): does cost optimization still need more search?</summary>
    bool OptimizeContinueP(Which which)
    {
        if (!options.OptimizeCost) return false;
        if (which == Which.First && optimalCost is not null && Numbers.Compare(optimalCost, 0L) == 0) return false; // (zerop *optimal-cost*)
        if (options.CostBound is { } bound && optimalCost is not null) return Numbers.Compare(optimalCost, bound) >= 0;
        return true;
    }

    /// <summary>ACCEPTABLE-COST-P (search.lisp:475): is COST within the bound or no worse than the best plan so far?</summary>
    bool AcceptableCostP(object cost)
    {
        if (options.CostBound is { } bound) return Numbers.Compare(cost, bound) <= 0;
        if (options.OptimizeCost && haveOptimalPlan) return Numbers.Compare(cost, optimalCost!) <= 0;
        return true;
    }

    /// <summary>RANDOMIZE-LIST (decls.lisp:891): a shuffled copy (Fisher-Yates); lists shorter than two are kept.</summary>
    List<T> RandomizeList<T>(IReadOnlyList<T> list)
    {
        var copy = list.ToList();
        for (int i = copy.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (copy[i], copy[j]) = (copy[j], copy[i]);
        }
        return copy;
    }

    /// <summary>SEEK-PLANS (search.lisp:89-153).</summary>
    void SeekPlans(object tasks, object topTasks, PartialPlan? partialPlan, object partialPlanCost, int depth, ProtectionList protections, Substitution? unifier)
    {
        CheckLimits(); // :93 time-expired-p (and cancellation)
        expansions++;

        // :105 no top tasks: we have an answer
        if (Lisp.IsNil(topTasks) || (topTasks is Cons { Car: var only, Cdr: var rest } && Lisp.IsNil(only) && Lisp.IsNil(rest)))
        {
            SeekPlansNull(partialPlan, partialPlanCost, depth, unifier);
            return;
        }
        if (depthCutoff is { } cutoff && depth >= cutoff) return; // :110

        var immediateTasks = TaskReduction.GetImmediateList(topTasks); // :114
        if (immediateTasks is Cons { Car: var task1 })
        {
            // :116 choose-immediate-task = (car immediate-tasks)
            if (!Lisp.IsNil(task1)) SeekPlansTask(task1, tasks, topTasks, partialPlan, partialPlanCost, depth, protections, unifier);
            return;
        }
        // :136 sort-tasks: the identity (task-sorter), shuffled for :random
        var remainingTasks = Which == Which.Random && topTasks is Cons { Cdr: Cons }
            ? Lisp.List([.. RandomizeList(Lisp.Iterate(topTasks).ToList())])
            : topTasks;
        if (remainingTasks is Cons { Cdr: Cons })
        {
            foreach (var t in Lisp.Iterate(remainingTasks))
            {
                bool saved = moreTasksP;
                moreTasksP = true; // (let ((*more-tasks-p* t)) ...)
                try { SeekPlansTask(t, tasks, topTasks, partialPlan, partialPlanCost, depth, protections, unifier); }
                finally { moreTasksP = saved; }
                if (Done) return;
            }
            return;
        }
        SeekPlansTask(((Cons)remainingTasks).Car, tasks, topTasks, partialPlan, partialPlanCost, depth, protections, unifier);
    }

    /// <summary>SEEK-PLANS-TASK (search.lisp:188).</summary>
    void SeekPlansTask(object task1, object tasks, object topTasks, PartialPlan? partialPlan, object partialPlanCost, int depth, ProtectionList protections, Substitution? unifier)
    {
        if (TaskReduction.GetTaskName(task1) is Symbol { IsPrimitive: true }) // primitivep
            SeekPlansPrimitive(task1, tasks, topTasks, partialPlan, partialPlanCost, depth, protections, unifier);
        else
            SeekPlansNonprimitive(task1, tasks, topTasks, partialPlan, partialPlanCost, depth, protections, unifier);
    }

    /// <summary>SEEK-PLANS-PRIMITIVE (search.lisp:204) with SEEK-PLANS-PRIMITIVE-1 (:235).</summary>
    void SeekPlansPrimitive(object task1, object tasks, object topTasks, PartialPlan? partialPlan, object partialPlanCost, int depth, ProtectionList protections, Substitution? unifier)
    {
        var taskName = (Symbol)TaskReduction.GetTaskName(task1);
        if (!domain.Operators.TryGetValue(taskName, out var op))
            throw new ShopPlanningException($"No operator for task {SExprPrinter.Prin1(task1)}");
        var applied = OperatorApplication.Apply(prover, state, TaskReduction.GetTaskBody(task1), op, unifier, protections, options.Explanation);
        if (applied is null) return; // FAIL
        planTree?.RecordOperator(task1, applied.Action); // :262
        var (topTasks1, tasks1) = TaskReduction.DeleteTaskTopList(topTasks, tasks, task1); // :266

        var newCost = Numbers.Add(applied.Cost, partialPlanCost); // :213 (+ cost partial-plan-cost)
        if (options.OptimizeCost && !AcceptableCostP(newCost)) // :214 branch and bound: the plan already costs too much
        {
            state.RetractTo(applied.Tag);
            return;
        }
        var plan1 = new PartialPlan(applied.Action, applied.Cost, partialPlan);
        if (moreTasksP)
        {
            SeekPlans(tasks1, topTasks1, plan1, newCost, depth + 1, applied.Protections, applied.Unifier);
            state.RetractTo(applied.Tag); // :230 retract-state-changes
        }
        else
            SeekPlans(tasks1, topTasks1, plan1, newCost, depth + 1, applied.Protections, applied.Unifier);
    }

    /// <summary>SEEK-PLANS-NONPRIMITIVE (search.lisp:270-303) with APPLY-METHOD-BINDINGS (:305).</summary>
    void SeekPlansNonprimitive(object task1, object tasks, object topTasks, PartialPlan? partialPlan, object partialPlanCost, int depth, ProtectionList protections, Substitution? inUnifier)
    {
        var taskName = TaskReduction.GetTaskName(task1);
        var taskBody = TaskReduction.GetTaskBody(task1);
        if (options.TaskReducer is { } reducer && taskName is Symbol claimed && reducer.Claims(claimed))
        {
            var context = new TaskReductionContext(domain, prover, state, task1, taskBody, inUnifier, CheckLimits) { Protections = protections };
            // ADR-043: the context's View is usable only while the reducer's code runs, never while the search below a
            // candidate runs nor after the reduction is done. The loop is foreach's, with the lease around the reducer.
            var lease = context.Lease;
            IEnumerator<TaskReductionCandidate>? candidates = null;
            try
            {
                candidates = reducer.Reduce(context).GetEnumerator();
                while (true)
                {
                    lease.Active = true;
                    bool more;
                    try { more = candidates.MoveNext(); }
                    finally { lease.Active = false; }
                    if (!more) return;
                    var c = candidates.Current;
                    // a later candidate may follow: always (let ((*more-tasks-p* t)) ...)
                    if (ApplyReduction(task1, c.Reduction, c.Label, c.Unifier, tasks, topTasks, partialPlan, partialPlanCost, depth, protections, moreWork: true))
                        return;
                }
            }
            finally
            {
                lease.Active = true;
                try { candidates?.Dispose(); }
                finally { lease.Active = false; }
            }
        }
        // ADR-018: goal tasks are HybridShop3's, even when the domain has :GOAL methods (the Lisp takes the method path).
        if (ReferenceEquals(taskName, GoalTaskName))
            throw new ShopPlanningException(
                $"Goal task {SExprPrinter.Print(taskBody)} needs HybridShop3Library (Shop3.Hybrid); Shop3Library does not plan goal tasks.");
        // decls.lisp:483 (methods domain task-name) :around: no methods is a (continuable, here fatal) error.
        IReadOnlyList<MethodDef> methods = taskName is Symbol s ? domain.MethodsFor(s) : [];
        if (methods.Count == 0)
            throw new ShopPlanningException($"No method definition for task {SExprPrinter.Print(taskName)}");
        if (Which == Which.Random) methods = RandomizeList(methods); // sort-methods (decls.lisp:490)

        for (int m = 0; m < methods.Count; m++)
        {
            var (answers, unifiers) = TaskReduction.ApplyMethod(prover, state, taskBody, methods[m], inUnifier);
            if (answers.Count == 0) continue;
            if (Which == Which.Random && answers.Count > 1) // sort-results (decls.lisp:499): shuffle the pairs together
            {
                var pairs = RandomizeList(answers.Zip(unifiers).ToList());
                answers = [.. pairs.Select(p => p.First)];
                unifiers = [.. pairs.Select(p => p.Second)];
            }
            for (int r = 0; r < answers.Count; r++)
            {
                bool moreWork = r < answers.Count - 1 || m < methods.Count - 1; // (or results methods)
                if (ApplyReduction(task1, answers[r].Reduction, answers[r].Label, unifiers[r], tasks, topTasks, partialPlan, partialPlanCost, depth, protections, moreWork))
                    return;
            }
        }
    }

    /// <summary>
    /// APPLY-METHOD-BINDINGS (search.lisp:305-310): replaces <paramref name="task1"/> by <paramref name="reduction"/> and
    /// searches on. With <paramref name="moreWork"/>, binds <c>*more-tasks-p*</c> to T around the search (another
    /// reduction may follow); without, the search is the tail call. Returns true when the caller must stop: the search
    /// is <see cref="Done"/>, or this was the tail call.
    /// </summary>
    bool ApplyReduction(object task1, object reduction, Symbol label, Substitution? unifier, object tasks, object topTasks, PartialPlan? partialPlan, object partialPlanCost, int depth, ProtectionList protections, bool moreWork)
    {
        planTree?.RecordReduction(task1, reduction, label);
        var topTasks1 = TaskReduction.ReplaceTaskTopList(topTasks, task1, reduction);
        var (tasks1, _) = TaskReduction.ReplaceTaskMainList(tasks, task1, reduction);
        if (moreWork)
        {
            bool saved = moreTasksP;
            moreTasksP = true;
            try { SeekPlans(tasks1, topTasks1, partialPlan, partialPlanCost, depth + 1, protections, unifier); }
            finally { moreTasksP = saved; }
            return Done;
        }
        SeekPlans(tasks1, topTasks1, partialPlan, partialPlanCost, depth + 1, protections, unifier); // tail call
        return true;
    }

    /// <summary>SEEK-PLANS-NULL (search.lisp:313-389): the task network is done; decide whether to keep the plan.</summary>
    void SeekPlansNull(PartialPlan? partialPlan, object partialPlanCost, int depth, Substitution? unifier)
    {
        bool acceptableCost = AcceptableCostP(partialPlanCost); // :319, before *optimal-cost* changes below
        var reversed = new List<PlanStep>();
        for (var p = partialPlan; p is not null; p = p.Previous) reversed.Add(new PlanStep(p.Action, p.Cost));
        reversed.Reverse();
        var finalPlan = TaskReduction.StripNops(reversed); // :320 (strip-NOPs (reverse partial-plan))

        // :340 only the first optimal plan is wanted, and this one costs exactly what the best one so far does
        if (options.OptimizeCost && acceptableCost && Which == Which.First
            && optimalCost is not null && Lisp.Equal(optimalCost, partialPlanCost))
            return;
        if (options.OptimizeCost && acceptableCost)
        {
            if (optimalCost is null || Numbers.Compare(partialPlanCost, optimalCost) < 0) // :353
            {
                haveOptimalPlan = true;
                optimalCost = partialPlanCost;
            }
            if (Which is Which.First or Which.Shallowest) DumpPreviousPlans(); // :361
            else DumpHigherCostPlans();
        }
        if (Which == Which.AllShallowest || (Which == Which.Shallowest && options.OptimizeCost)) // :371
        {
            if (depthCutoff != depth)
            {
                DumpPreviousPlans();
                depthCutoff = depth;
            }
        }
        else if (Which == Which.IdAll) // :376 a plan this shallow was already found by an earlier iteration
        {
            if (depth <= oldDepth) return;
        }
        else if (Which == Which.Shallowest) // :384
        {
            depthCutoff = depth - 1;
            DumpPreviousPlans();
        }
        if (acceptableCost) StorePlan(finalPlan, unifier);
    }

    /// <summary>STORE-PLAN! (search.lisp:391).</summary>
    void StorePlan(List<PlanStep> finalPlan, Substitution? unifier)
    {
        plansFound.Add(new Plan(finalPlan, PlanCost(finalPlan)));
        if (CollectState) statesFound.Add(state.Atoms()); // (copy-state state)
        if (planTree is not null) unifiersFound.Add(unifier);
    }

    /// <summary>DUMP-PREVIOUS-PLANS! (search.lisp:404).</summary>
    void DumpPreviousPlans()
    {
        plansFound.Clear();
        unifiersFound.Clear();
        statesFound.Clear();
    }

    /// <summary>
    /// DUMP-HIGHER-COST-PLANS! (search.lisp:411). Its ITERATE walks <c>*plans-found*</c>, <c>*unifiers-found*</c> and
    /// <c>*states-found*</c> in parallel and stops at the shortest; unifiers are only recorded with <c>:plan-tree</c>,
    /// so without it the loop collects nothing and EVERY earlier plan is dropped (SBCL: <c>:which :all
    /// :optimize-cost t</c> returns only the last acceptable plan). Reproduced as observed. With <c>:plan-tree</c>
    /// (and so states) the three lists have equal length and the plans that cost too much are dropped.
    /// </summary>
    void DumpHigherCostPlans()
    {
        int n = Math.Min(plansFound.Count, Math.Min(unifiersFound.Count, statesFound.Count));
        var plans = new List<Plan>();
        var unifiers = new List<Substitution?>();
        var states = new List<IReadOnlyList<object>>();
        for (int i = 0; i < n; i++)
        {
            if (!AcceptableCostP(plansFound[i].Cost)) continue;
            plans.Add(plansFound[i]);
            unifiers.Add(unifiersFound[i]);
            states.Add(statesFound[i]);
        }
        DumpPreviousPlans();
        plansFound.AddRange(plans);
        unifiersFound.AddRange(unifiers);
        statesFound.AddRange(states);
    }

    /// <summary>PLAN-COST (io/output.lisp:113): <c>(+ (second plan) (plan-cost (cddr plan)))</c>, 0 for the empty plan.</summary>
    static object PlanCost(IReadOnlyList<PlanStep> steps)
    {
        object cost = 0L;
        for (int i = steps.Count - 1; i >= 0; i--) cost = Numbers.Add(steps[i].Cost, cost);
        return cost;
    }
}
