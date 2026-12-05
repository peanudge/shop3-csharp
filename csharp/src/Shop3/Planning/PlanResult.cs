using Shop3.Syntax;

namespace Shop3.Planning;

/// <summary>One primitive step of a plan: the ground action (a list headed by the operator) and its cost.</summary>
public sealed record PlanStep(object Action, object Cost)
{
    public Symbol Operator => Action is Cons { Car: Symbol s } ? s : throw new InvalidOperationException("plan step has no operator symbol");

    public IReadOnlyList<object> Arguments => Action is Cons c ? Lisp.Iterate(c.Cdr).ToList() : [];
}

public sealed record Plan(IReadOnlyList<PlanStep> Steps, object Cost);

/// <summary>
/// The outcome of FIND-PLANS. <see cref="Trees"/> (with <c>:plan-tree</c>): one forest per plan, a Lisp list of root
/// nodes — complex <c>(task label children)</c>, primitive <c>(cost action position)</c> — printable with
/// <see cref="SExprPrinter"/>; labels and unbound variables may be uninterned symbols (see
/// <see cref="PlanFormatter.NormalizeGenerated"/>). <see cref="FinalStates"/> (with <c>:collect-state</c> or
/// <c>:plan-tree</c>): the state atoms at the end of each plan. Both are null when not requested.
/// </summary>
public sealed record PlanResult(
    IReadOnlyList<Plan> Plans,
    TimeSpan Elapsed,
    bool TimedOut,
    IReadOnlyList<object>? Trees,
    IReadOnlyList<IReadOnlyList<object>>? FinalStates)
{
    public int Expansions { get; init; }
    public int Inferences { get; init; }
}
