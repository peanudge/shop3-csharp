using Shop3.State;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// The ground actions reachable from a state. <see cref="Closure"/> is the delete-relaxed fixpoint: the state's static
/// facts and every dynamic atom some sequence of actions could add.
/// </summary>
internal sealed record Grounding(AtomTable Atoms, IReadOnlyList<GroundAction> Actions, MixedState Closure);
