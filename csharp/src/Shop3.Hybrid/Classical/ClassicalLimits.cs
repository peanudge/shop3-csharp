namespace Shop3.Hybrid.Classical;

/// <summary>
/// How big may the search space of classical search get? Beyond these limits a goal task throws (spec 2026-12-11 §4.4).
/// Immutable: <see cref="Default"/> is the production value; tests lower it through <c>GoalTaskReducer.Limits</c>.
/// </summary>
internal sealed record ClassicalLimits
{
    public static readonly ClassicalLimits Default = new();

    public int MaxGroundActions { get; init; } = 200_000;
    public int MaxDynamicAtoms { get; init; } = 100_000;
    public const int MaxGoalConjunctions = 1_000;
}
