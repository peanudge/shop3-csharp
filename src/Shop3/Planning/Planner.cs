using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Planning;

/// <summary>Raised for errors the Lisp planner signals while searching (missing method/operator, arity mismatch).</summary>
public sealed class ShopPlanningException(string message) : Exception(message);

/// <summary>
/// The classic SHOP3 depth-first planner: port of SEEK-PLANS and its helpers (shop3/planning-engine/search.lisp) as
/// driven by FIND-PLANS / FIND-PLANS-1 (shop3/shop3.lisp:93-311). One instance runs one search; not thread-safe.
/// Implements <c>:which :first</c> with <c>:plan-num-limit</c>; other modes, cost optimization, protections, plan
/// trees and collected states come in later tasks and are rejected with <see cref="NotSupportedException"/>.
/// </summary>
public sealed class Planner
{
    /// <summary>The search recurses a few frames per expansion, as the Lisp does; give it a deep stack.</summary>
    const int SearchStackBytes = 256 * 1024 * 1024;

    readonly Domain domain;
    readonly PlanOptions options;
    readonly CancellationToken ct;
    readonly TheoremProver prover;
    readonly List<Plan> plansFound = [];
    readonly Stopwatch clock = new();
    MixedState state = new([]);
    bool moreTasksP; // the Lisp special *more-tasks-p*: dynamically bound, so every binding is save/restore
    int expansions;

    public Planner(Domain domain, Evaluator evaluator, PlanOptions options, CancellationToken ct)
    {
        this.domain = domain;
        this.options = options;
        this.ct = ct;
        prover = new TheoremProver(domain, evaluator);
    }

    sealed class TimeExpired : Exception;

    /// <summary>A partial plan: newest step first, as the Lisp <c>(cons cost (cons action partial-plan))</c>.</summary>
    sealed record PartialPlan(object Action, object Cost, PartialPlan? Previous);

    public PlanResult Run(Problem problem)
    {
        if (options.Which != Which.First) throw new NotSupportedException($":which :{options.Which.ToString().ToUpperInvariant()} is not supported yet (planned: Task 15)");
        if (options.OptimizeCost) throw new NotSupportedException(":optimize-cost is not supported yet (planned: Task 15)");
        if (options.Tasks is not null) throw new NotSupportedException(":tasks is not supported yet (planned: Task 15)");
        if (options.PlanTree || options.CollectState || options.Explanation)
            throw new NotSupportedException(":plan-tree, :collect-state and :explanation are not supported yet (planned: Task 17)");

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

        return new PlanResult(plansFound.ToList(), clock.Elapsed, timedOut, null, null)
        {
            Expansions = expansions,
            Inferences = prover.Inferences,
        };
    }

    /// <summary>FIND-PLANS-1 for <c>:first</c> (shop3.lisp:228-264). Returns true when the time limit stopped the search.</summary>
    bool Search(Problem problem)
    {
        clock.Start();
        state = new MixedState(problem.State); // make-initial-state with (problem->state domain problem)
        var tasks = problem.Tasks;
        var topTasks = TaskReduction.GetTopTasks(tasks); // shop3.lisp:239
        try
        {
            SeekPlans(tasks, topTasks, null, 0L, 0, null); // shop3.lisp:262 (seek-plans ... nil 0 0 which nil nil)
            return false;
        }
        catch (TimeExpired)
        {
            return true; // catch-internal-time: keep the plans found so far
        }
        finally
        {
            clock.Stop();
        }
    }

    /// <summary>The <c>when-done</c> macro (search.lisp:63) for <c>:first</c> without cost optimization.</summary>
    bool Done => plansFound.Count > 0 && plansFound.Count >= options.PlanNumLimit;

    /// <summary>SEEK-PLANS (search.lisp:89-153).</summary>
    void SeekPlans(object tasks, object topTasks, PartialPlan? partialPlan, object partialPlanCost, int depth, Substitution? unifier)
    {
        ct.ThrowIfCancellationRequested();
        if (options.TimeLimit is { } limit && clock.Elapsed >= limit) throw new TimeExpired(); // :93 time-expired-p
        expansions++;

        // :105 no top tasks: we have an answer
        if (Lisp.IsNil(topTasks) || (topTasks is Cons { Car: var only, Cdr: var rest } && Lisp.IsNil(only) && Lisp.IsNil(rest)))
        {
            SeekPlansNull(partialPlan, partialPlanCost);
            return;
        }
        if (options.DepthCutoff is { } cutoff && depth >= cutoff) return; // :110

        var immediateTasks = TaskReduction.GetImmediateList(topTasks); // :114
        if (immediateTasks is Cons { Car: var task1 })
        {
            // :116 choose-immediate-task = (car immediate-tasks)
            if (!Lisp.IsNil(task1)) SeekPlansTask(task1, tasks, topTasks, partialPlan, partialPlanCost, depth, unifier);
            return;
        }
        // :136 sort-tasks is the identity for :first
        if (topTasks is Cons { Cdr: Cons })
        {
            foreach (var t in Lisp.Iterate(topTasks))
            {
                bool saved = moreTasksP;
                moreTasksP = true; // (let ((*more-tasks-p* t)) ...)
                try { SeekPlansTask(t, tasks, topTasks, partialPlan, partialPlanCost, depth, unifier); }
                finally { moreTasksP = saved; }
                if (Done) return;
            }
            return;
        }
        SeekPlansTask(((Cons)topTasks).Car, tasks, topTasks, partialPlan, partialPlanCost, depth, unifier);
    }

    /// <summary>SEEK-PLANS-TASK (search.lisp:188).</summary>
    void SeekPlansTask(object task1, object tasks, object topTasks, PartialPlan? partialPlan, object partialPlanCost, int depth, Substitution? unifier)
    {
        if (TaskReduction.GetTaskName(task1) is Symbol { IsPrimitive: true }) // primitivep
            SeekPlansPrimitive(task1, tasks, topTasks, partialPlan, partialPlanCost, depth, unifier);
        else
            SeekPlansNonprimitive(task1, tasks, topTasks, partialPlan, partialPlanCost, depth, unifier);
    }

    /// <summary>SEEK-PLANS-PRIMITIVE (search.lisp:204) with SEEK-PLANS-PRIMITIVE-1 (:235).</summary>
    void SeekPlansPrimitive(object task1, object tasks, object topTasks, PartialPlan? partialPlan, object partialPlanCost, int depth, Substitution? unifier)
    {
        var taskName = (Symbol)TaskReduction.GetTaskName(task1);
        if (!domain.Operators.TryGetValue(taskName, out var op))
            throw new ShopPlanningException($"No operator for task {SExprPrinter.Prin1(task1)}");
        var applied = OperatorApplication.Apply(prover, state, TaskReduction.GetTaskBody(task1), op, unifier);
        if (applied is null) return; // FAIL
        var (topTasks1, tasks1) = TaskReduction.DeleteTaskTopList(topTasks, tasks, task1); // :266

        var newCost = Numbers.Add(applied.Cost, partialPlanCost); // :213 (+ cost partial-plan-cost)
        var plan1 = new PartialPlan(applied.Action, applied.Cost, partialPlan);
        if (moreTasksP)
        {
            SeekPlans(tasks1, topTasks1, plan1, newCost, depth + 1, applied.Unifier);
            state.RetractTo(applied.Tag); // :230 retract-state-changes
        }
        else
            SeekPlans(tasks1, topTasks1, plan1, newCost, depth + 1, applied.Unifier);
    }

    /// <summary>SEEK-PLANS-NONPRIMITIVE (search.lisp:270-303) with APPLY-METHOD-BINDINGS (:305).</summary>
    void SeekPlansNonprimitive(object task1, object tasks, object topTasks, PartialPlan? partialPlan, object partialPlanCost, int depth, Substitution? inUnifier)
    {
        var taskName = TaskReduction.GetTaskName(task1);
        var taskBody = TaskReduction.GetTaskBody(task1);
        // decls.lisp:483 (methods domain task-name) :around: no methods is a (continuable, here fatal) error.
        IReadOnlyList<MethodDef> methods = taskName is Symbol s ? domain.MethodsFor(s) : [];
        if (methods.Count == 0)
            throw new ShopPlanningException($"No method definition for task {SExprPrinter.Print(taskName)}");

        for (int m = 0; m < methods.Count; m++) // sort-methods is the identity for :first
        {
            var (answers, unifiers) = TaskReduction.ApplyMethod(prover, state, taskBody, methods[m], inUnifier);
            if (answers.Count == 0) continue;
            for (int r = 0; r < answers.Count; r++) // sort-results is the identity for :first
            {
                var reduction = answers[r].Reduction;
                var u1 = unifiers[r];
                // apply-method-bindings (:305-310)
                var topTasks1 = TaskReduction.ReplaceTaskTopList(topTasks, task1, reduction);
                var (tasks1, _) = TaskReduction.ReplaceTaskMainList(tasks, task1, reduction);
                bool moreWork = r < answers.Count - 1 || m < methods.Count - 1; // (or results methods)
                if (moreWork)
                {
                    bool saved = moreTasksP;
                    moreTasksP = true;
                    try { SeekPlans(tasks1, topTasks1, partialPlan, partialPlanCost, depth + 1, u1); }
                    finally { moreTasksP = saved; }
                    if (Done) return;
                }
                else
                {
                    SeekPlans(tasks1, topTasks1, partialPlan, partialPlanCost, depth + 1, u1); // tail call
                    return;
                }
            }
        }
    }

    /// <summary>SEEK-PLANS-NULL (search.lisp:313-389) for <c>:first</c> without cost optimization: store the plan.</summary>
    void SeekPlansNull(PartialPlan? partialPlan, object partialPlanCost)
    {
        _ = partialPlanCost; // the stored plan's cost is recomputed from its steps, as PLAN-COST does
        var reversed = new List<PlanStep>();
        for (var p = partialPlan; p is not null; p = p.Previous) reversed.Add(new PlanStep(p.Action, p.Cost));
        reversed.Reverse();
        var finalPlan = TaskReduction.StripNops(reversed); // :320 (strip-NOPs (reverse partial-plan))
        plansFound.Add(new Plan(finalPlan, PlanCost(finalPlan))); // store-plan! :393 push-last
    }

    /// <summary>PLAN-COST (io/output.lisp:113): <c>(+ (second plan) (plan-cost (cddr plan)))</c>, 0 for the empty plan.</summary>
    static object PlanCost(IReadOnlyList<PlanStep> steps)
    {
        object cost = 0L;
        for (int i = steps.Count - 1; i >= 0; i--) cost = Numbers.Add(steps[i].Cost, cost);
        return cost;
    }
}
