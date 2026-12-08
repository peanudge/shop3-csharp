using Shop3.Parsing;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Goals;

/// <summary>
/// Reduces goal tasks <c>(:goal g)</c> (design spec, "goal task 처리"). Rule 1: when the state satisfies g, one
/// <c>GOAL-HOLDS</c> candidate per satisfier, with an empty reduction. Rule 2: otherwise each goal method's reductions,
/// with <c>(:goal g)</c> posted again after the method's subtasks, so the goal stays until it holds.
/// One instance per <c>FindPlans</c> call (ADR-007).
/// </summary>
internal sealed class GoalTaskReducer(HybridOptions options) : ITaskReducer
{
    static readonly Symbol GoalKw = Symbol.Keyword("GOAL");
    static readonly Symbol TaskKw = Symbol.Keyword("TASK");
    static readonly Symbol OrderedKw = Symbol.Keyword("ORDERED");
    static readonly Symbol GoalHolds = Symbol.Intern("GOAL-HOLDS");

    // Read by the action candidates (Task 4): ActionOrdering, MaxStepsPerGoal, Operators.
    readonly HybridOptions options = options ?? throw new ArgumentNullException(nameof(options));

    public bool Claims(Symbol taskName) => ReferenceEquals(taskName, GoalKw);

    public IEnumerable<TaskReductionCandidate> Reduce(TaskReductionContext context)
    {
        // The task body is (:goal g); g is the whole goal, never split (rule 5).
        if (context.TaskBody is not Cons { Cdr: Cons { Car: var g, Cdr: var rest } } || !Lisp.IsNil(rest))
            throw new ShopPlanningException(
                $"goal task must have exactly one goal formula: {SExprPrinter.Prin1(context.TaskBody)}");
        var goal = Substitution.Apply(g, context.InUnifier);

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

        // Rule 2: goal methods, as the planner's method path applies them, with the goal posted again at the end.
        foreach (var method in context.Domain.MethodsFor(GoalKw))
        {
            var (answers, unifiers) = TaskReduction.ApplyMethod(context.Prover, context.State, context.TaskBody, method, context.InUnifier);
            for (int i = 0; i < answers.Count; i++)
            {
                context.CheckLimits();
                yield return new TaskReductionCandidate(answers[i].Label, RePost(answers[i].Reduction, goal), unifiers[i]);
            }
        }
    }

    /// <summary>
    /// <c>(:ordered t1 ... tn (:task :goal g))</c> for an ordered reduction, else <c>(:ordered net (:task :goal g))</c>.
    /// Builds new cells: reductions may share structure with each other.
    /// </summary>
    internal static object RePost(object reduction, object goal)
    {
        var rePosted = Lisp.List(TaskKw, GoalKw, goal);
        if (reduction is Cons { Car: var first } c && ReferenceEquals(first, OrderedKw))
            return Lisp.List([OrderedKw, .. Lisp.Iterate(c.Cdr), rePosted]);
        return Lisp.List(OrderedKw, reduction, rePosted);
    }
}
