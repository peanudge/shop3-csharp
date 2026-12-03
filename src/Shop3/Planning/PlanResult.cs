using Shop3.Syntax;

namespace Shop3.Planning;

/// <summary>One primitive step of a plan: the ground action (a list headed by the operator) and its cost.</summary>
public sealed record PlanStep(object Action, object Cost)
{
    public Symbol Operator => Action is Cons { Car: Symbol s } ? s : throw new InvalidOperationException("plan step has no operator symbol");

    public IReadOnlyList<object> Arguments => Action is Cons c ? Lisp.Iterate(c.Cdr).ToList() : [];
}

public sealed record Plan(IReadOnlyList<PlanStep> Steps, object Cost);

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
