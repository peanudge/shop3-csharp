using Shop3.Building;
using Shop3.Syntax;

namespace Shop3.Hybrid.Building;

/// <summary>Builder helpers for the hybrid goal task notation.</summary>
public static class HybridDsl
{
    /// <summary>The goal task <c>(:goal g)</c>; the whole condition <paramref name="goal"/> is one unit, <c>and</c> is never split.</summary>
    public static TaskExpr Goal(Cond goal)
    {
        ArgumentNullException.ThrowIfNull(goal.Sexpr, nameof(goal));
        return new(Lisp.List(Symbol.Keyword("GOAL"), goal.Sexpr));
    }
}
