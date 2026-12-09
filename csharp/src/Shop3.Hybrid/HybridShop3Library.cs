using Shop3.Hybrid.Goals;
using Shop3.Model;
using Shop3.Planning;

namespace Shop3.Hybrid;

/// <summary>
/// Wraps a <see cref="Shop3Library"/> and adds goal tasks <c>(:goal g)</c>. Off by default: with
/// <see cref="HybridOptions.Enabled"/> false the result is that of <c>Shop3Library.FindPlans</c>.
/// </summary>
public sealed class HybridShop3Library(Shop3Library library)
{
    public Shop3Library Library { get; } = library ?? throw new ArgumentNullException(nameof(library));

    public PlanResult FindPlans(
        Problem problem,
        PlanOptions? options = null,
        HybridOptions? hybrid = null,
        CancellationToken cancellationToken = default)
    {
        if (hybrid is not { Enabled: true })
            return Library.FindPlans(problem, options, cancellationToken);

        if (hybrid.MaxStepsPerGoal < 1)
            throw new ArgumentOutOfRangeException(nameof(hybrid), hybrid.MaxStepsPerGoal, "HybridOptions.MaxStepsPerGoal must be at least 1.");
        // One reducer per call (ADR-007).
        var planOptions = (options ?? new PlanOptions()) with { TaskReducer = new GoalTaskReducer(hybrid) };
        return Library.FindPlans(problem, planOptions, cancellationToken);
    }
}
