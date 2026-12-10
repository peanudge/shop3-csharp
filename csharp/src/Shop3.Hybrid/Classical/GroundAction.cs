namespace Shop3.Hybrid.Classical;

/// <summary>
/// One ground instance of an operator, over dynamic atom ids: it applies when every <see cref="Pre"/> atom holds and
/// no <see cref="Neg"/> atom does; applying it removes <see cref="Del"/>, then adds <see cref="Add"/>.
/// <see cref="Head"/> is ground; <see cref="OperatorOrder"/> is the operator's position in the domain definition.
/// </summary>
internal sealed record GroundAction(object Head, int OperatorOrder, int[] Pre, int[] Neg, int[] Del, int[] Add);
