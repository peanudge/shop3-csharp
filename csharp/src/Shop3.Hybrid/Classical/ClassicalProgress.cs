namespace Shop3.Hybrid.Classical;

/// <summary>
/// How far has one classical search got? Passed to the <c>checkLimits</c> callback of
/// <see cref="ClassicalGoalSearch.Plans(ShopState, object, int, Action{ClassicalProgress})"/>, which may throw to stop
/// the search (ADR-044). Both counts are of that one <c>Plans</c> call, and each call counts the step it announces: so
/// <c>if (p.StatesReached &gt; n) throw …</c> stops the search with exactly <c>n</c> states stored.
/// </summary>
/// <param name="Expansions">States expanded, the one about to be expanded included when the call announces an
/// expansion.</param>
/// <param name="StatesReached">Distinct states stored by the search, the start state included (so the first is 1), and
/// the one about to be stored included when the call announces a new state.</param>
public readonly record struct ClassicalProgress(int Expansions, int StatesReached);
