using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Planning;

/// <summary>
/// Extension point of SEEK-PLANS-NONPRIMITIVE: supplies the reductions of the task names it claims, in place of the
/// domain's methods. Set through <see cref="PlanOptions.TaskReducer"/>; null (the default) leaves the planner unchanged.
/// </summary>
internal interface ITaskReducer
{
    /// <summary>Does this reducer handle tasks named <paramref name="taskName"/>? False: the planner uses methods.</summary>
    bool Claims(Symbol taskName);

    /// <summary>
    /// The reductions of a claimed task, in the order to try them, enumerated lazily: the planner requests the next
    /// candidate only after the search below the previous one returned, and disposes the enumerator when done.
    /// The state must be as it was given whenever a candidate is yielded (retract any trial application first).
    /// </summary>
    IEnumerable<TaskReductionCandidate> Reduce(TaskReductionContext context);
}

/// <summary>
/// One reduction of a claimed task. <paramref name="Reduction"/> is a normalized task net (<c>TaskNet.Normalize</c>
/// output), e.g. <c>(:ordered (:task !turn-on lamp1))</c>; <paramref name="Label"/> is recorded in the plan tree.
/// </summary>
internal sealed record TaskReductionCandidate(Symbol Label, object Reduction, Substitution? Unifier);

/// <summary>
/// What a reducer sees: <paramref name="Task"/> is the planner's task, e.g. <c>(:task :goal (on lamp1))</c>, and
/// <paramref name="TaskBody"/> its body; <paramref name="CheckLimits"/> throws on cancellation or time-out.
/// </summary>
internal sealed record TaskReductionContext(
    Domain Domain, TheoremProver Prover, MixedState State,
    object Task, object TaskBody, Substitution? InUnifier, Action CheckLimits);
