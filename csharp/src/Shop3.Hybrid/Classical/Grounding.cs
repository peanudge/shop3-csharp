using Shop3.State;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// A small set of ground actions over numbered atoms: the goal projection that <see cref="RelaxedPlanHeuristic"/> reads
/// (ADR-027). <see cref="Closure"/> holds the start state's atoms and every atom of the projection.
/// </summary>
internal sealed record Grounding(AtomTable Atoms, IReadOnlyList<GroundAction> Actions, MixedState Closure);
