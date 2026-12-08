using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;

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

        // One reducer per call (ADR-007).
        var planOptions = (options ?? new PlanOptions()) with { TaskReducer = new PlaceholderReducer() };
        return Library.FindPlans(problem, planOptions, cancellationToken);
    }

    /// <summary>Claims nothing; replaced by the goal reducer.</summary>
    sealed class PlaceholderReducer : ITaskReducer
    {
        public bool Claims(Symbol taskName) => false;

        public IEnumerable<TaskReductionCandidate> Reduce(TaskReductionContext context) => [];
    }
}
