using Shop3.Model;
using Shop3.Planning;

namespace Shop3.Scenarios;

/// <summary>
/// One "this problem should produce these plans" case, checked by <see cref="ScenarioAssert.Solves"/>.
/// </summary>
/// <param name="Name">Shown in failure messages.</param>
/// <param name="Domain">The domain, e.g. built with <see cref="Building.DomainBuilder"/>.</param>
/// <param name="Problem">The starting state and tasks, e.g. built with <see cref="Building.ProblemBuilder"/>.</param>
/// <param name="Options"><c>find-plans</c> options; <c>new PlanOptions()</c> is the first plan.</param>
/// <param name="ExpectedPlans">
/// The plans, each a list of steps as printed, e.g. <c>"(!PICK R1 LW-1 P-1-1-1-1-1)"</c> (upper-case, single
/// spaces; the format of <see cref="PlanFormatter.FormatOracle"/> without the costs). <c>[]</c> means no plan.
/// </param>
/// <param name="OracleExpectedPath">
/// Optional: the .expected file the Lisp SHOP3 produced for the same problem (repository-relative or absolute).
/// When set, the whole <see cref="PlanFormatter.FormatOracle"/> output, costs included, must equal it.
/// </param>
public sealed record PlanningScenario(
    string Name,
    Domain Domain,
    Problem Problem,
    PlanOptions Options,
    IReadOnlyList<IReadOnlyList<string>> ExpectedPlans,
    string? OracleExpectedPath = null);
