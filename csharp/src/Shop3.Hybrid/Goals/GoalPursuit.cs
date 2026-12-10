namespace Shop3.Hybrid.Goals;

/// <summary>
/// One goal task's pursuit (design spec, "GoalPursuit"): the goal task and the goal tasks the reducer posted again
/// for it share one pursuit. It holds the states on the current search path of the pursuit and the number of
/// refinements (goal-method and action candidates) on that path. Both follow the search: the reducer adds a state
/// and raises <see cref="Steps"/> while a candidate's subtree is searched, and undoes both when it returns.
/// </summary>
internal sealed class GoalPursuit
{
    readonly HashSet<string> visited = new(StringComparer.Ordinal);

    /// <summary>
    /// True once the classical solver gave up on this pursuit (ADR-022): the pursuit stays on the depth-first path, so
    /// the solver is not asked again and the fallback is recorded once.
    /// </summary>
    public bool FellBack { get; set; }

    /// <summary>Refinements made for this pursuit on the current search path.</summary>
    public int Steps { get; set; }

    /// <summary>Has the current path of this pursuit already been in the state with this key?</summary>
    public bool HasVisited(string stateKey) => visited.Contains(stateKey);

    /// <summary>Records the state the pursuit is in; false when it was already recorded.</summary>
    public bool Enter(string stateKey) => visited.Add(stateKey);

    /// <summary>Forgets a state recorded by <see cref="Enter"/>, when the search leaves it.</summary>
    public void Leave(string stateKey) => visited.Remove(stateKey);
}
