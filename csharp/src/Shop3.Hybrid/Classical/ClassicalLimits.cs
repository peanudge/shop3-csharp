namespace Shop3.Hybrid.Classical;

/// <summary>How big may the classical solver's search space get before the depth-first path takes over?</summary>
internal static class ClassicalLimits
{
    public const int MaxGroundActions = 200_000;
    public const int MaxDynamicAtoms = 100_000;
    public const int MaxGoalConjunctions = 1_000;
}
