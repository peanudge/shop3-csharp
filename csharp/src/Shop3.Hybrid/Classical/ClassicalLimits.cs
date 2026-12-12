namespace Shop3.Hybrid.Classical;

/// <summary>
/// How big may the search space of classical search get? Beyond these limits a goal task throws (spec 2026-12-11 §4.4).
/// Immutable: <see cref="Default"/> is the production value; tests lower it through <c>GoalTaskReducer.Limits</c>.
/// Public for <see cref="ClassicalGoalSearch"/>'s embedding use (ADR-043).
/// </summary>
public sealed record ClassicalLimits
{
    public static readonly ClassicalLimits Default = new();

    /// <summary>Distinct dynamic atoms one lifted search may meet (ADR-027).</summary>
    public int MaxDynamicAtoms { get; init; } = 100_000;
    /// <summary>Ground actions of a goal projection, leaves included (ADR-027).</summary>
    public int MaxProjectionActions { get; init; } = 200_000;
    /// <summary>New atoms the relaxed reachability check may add before it gives up with "unknown" (ADR-027). Not an error.</summary>
    public int MaxReachabilityAtoms { get; init; } = 20_000;
    public const int MaxGoalConjunctions = 1_000;
}
