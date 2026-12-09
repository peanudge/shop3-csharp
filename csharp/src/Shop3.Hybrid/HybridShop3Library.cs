using Shop3.Hybrid.Goals;
using Shop3.Model;
using Shop3.Planning;

namespace Shop3.Hybrid;

/// <summary>
/// Wraps a <see cref="Shop3Library"/> and plans goal tasks <c>(:goal g)</c>, which <c>Shop3Library.FindPlans</c> rejects
/// (ADR-018). Choosing this class is the switch: a problem without goal tasks gets the result of
/// <c>Shop3Library.FindPlans</c>.
/// </summary>
public sealed class HybridShop3Library(Shop3Library library)
{
    public Shop3Library Library { get; } = library ?? throw new ArgumentNullException(nameof(library));

    /// <summary>Finds plans as <c>Shop3Library.FindPlans</c> does, also for goal tasks. <paramref name="hybrid"/> null: the default options.</summary>
    public PlanResult FindPlans(
        Problem problem,
        PlanOptions? options = null,
        HybridOptions? hybrid = null,
        CancellationToken cancellationToken = default)
    {
        hybrid ??= new HybridOptions();
        if (hybrid.MaxStepsPerGoal < 1)
            throw new ArgumentOutOfRangeException(nameof(hybrid), hybrid.MaxStepsPerGoal, "HybridOptions.MaxStepsPerGoal must be at least 1.");
        // One reducer per call (ADR-007).
        var planOptions = (options ?? new PlanOptions()) with { TaskReducer = new GoalTaskReducer(hybrid) };
        return Library.FindPlans(problem, planOptions, cancellationToken);
    }
}
