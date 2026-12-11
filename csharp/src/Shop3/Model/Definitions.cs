using Shop3.Syntax;

namespace Shop3.Model;

/// <summary>How a primitive was defined: a SHOP3 <c>:operator</c>/<c>:op</c>, or a PDDL <c>:action</c> (an ActionSchema).</summary>
public enum OperatorKind { Operator, Action }

/// <summary>
/// An operator (input.lisp <c>make-operator</c>). <c>Cost</c> is an S-expression; the default is <c>1.0f</c>.
/// <see cref="Kind"/> is <see cref="OperatorKind.Action"/> for a PDDL <c>:action</c> (pddl.lisp <c>process-action</c>),
/// which is stored here in SHOP3 operator form: its parameter types are atoms at the front of the precondition.
/// </summary>
public sealed record OperatorDef(object Head, object Precondition, object Delete, object Add, object Cost)
{
    public OperatorKind Kind { get; init; } = OperatorKind.Operator;
}

/// <summary>
/// One precondition/task-net pair of a method. <c>TaskNet</c> is the normalized net (see <c>TaskNet.Normalize</c>);
/// nets that must be evaluated at expansion time are wrapped: <c>(QUOTE net)</c>, <c>(BACKQUOTE net)</c> for an explicit
/// quote/backquote, or <c>(SIMPLE-BACKQUOTE net)</c> when the net contains a <c>call</c> form.
/// </summary>
public sealed record MethodBranch(Symbol Label, object Precondition, object TaskNet);

public sealed record MethodDef(Symbol? Id, object Head, IReadOnlyList<MethodBranch> Branches);

public sealed record AxiomBranch(Symbol Label, object Body);

public sealed record AxiomDef(object Head, IReadOnlyList<AxiomBranch> Branches);
