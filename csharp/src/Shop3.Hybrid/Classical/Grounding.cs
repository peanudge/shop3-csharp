using Shop3.State;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// A small set of ground actions over numbered atoms: the goal projection that <see cref="RelaxedPlanHeuristic"/> reads
/// (ADR-027). <see cref="Closure"/> holds the start state's atoms and every atom of the projection.
/// <see cref="Fallback"/> holds the leaves h falls back on when it finds no relaxed plan with <see cref="Actions"/>
/// alone (ADR-035); none when null.
/// </summary>
internal sealed record Grounding(AtomTable Atoms, IReadOnlyList<GroundAction> Actions, MixedState Closure,
    IReadOnlyList<GroundAction>? Fallback = null);
