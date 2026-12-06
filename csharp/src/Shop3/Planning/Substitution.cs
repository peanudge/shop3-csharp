using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Planning;

/// <summary>
/// A Lisp BINDING struct (unify.lisp:138). Mutable: COMPOSE-SUBSTITUTIONS (unify.lisp:249) rewrites
/// <c>binding-val</c> in place, and the planner's binding lists share these cells (see <see cref="Substitution"/>).
/// </summary>
internal sealed class BindingCell(Symbol variable, object value)
{
    public Symbol Variable { get; } = variable;
    public object Value { get; set; } = value;
}

/// <summary>
/// The planner's binding lists, as the Lisp keeps them: a list of SHARED, MUTABLE binding cells; <c>null</c> is NIL.
/// The immutable <see cref="Bindings"/> used by the unifier and theorem prover cannot reproduce what the Lisp
/// planner does with COMPOSE-SUBSTITUTIONS: it pushes the cells of SUB2 onto SUB1 (sharing them) and mutates the
/// values of SUB1's cells. Because every method application composes onto the unifier it was handed, a binding a
/// descendant makes can rewrite a cell an ancestor still holds — visible when that ancestor backtracks (a self-bound
/// variable becomes bound). Reproducing the sharing keeps first plans equal to the oracle's in those cases.
/// </summary>
internal sealed class Substitution(BindingCell cell, Substitution? next)
{
    public BindingCell Cell { get; } = cell;
    public Substitution? Next { get; } = next;

    /// <summary>Fresh cells for a unifier/prover answer, in the same list order (Lisp builds fresh bindings there).</summary>
    public static Substitution? From(Bindings b)
    {
        if (b.IsEmpty) return null;
        var pairs = b.Pairs.ToList();
        Substitution? s = null;
        for (int i = pairs.Count - 1; i >= 0; i--) s = new Substitution(new BindingCell(pairs[i].Item1, pairs[i].Item2), s);
        return s;
    }

    /// <summary>APPLY-SUBSTITUTION / REAL-APPLY-SUBSTITUTION (unify.lisp:187, :217): single pass, first binding wins.</summary>
    public static object Apply(object target, Substitution? s)
    {
        if (s is null) return target;
        switch (target)
        {
            case Symbol { IsVariable: true } v:
                for (var b = s; b is not null; b = b.Next)
                    if (ReferenceEquals(b.Cell.Variable, v)) return b.Cell.Value;
                return v;
            case Cons c:
                var a = Apply(c.Car, s);
                var d = Apply(c.Cdr, s);
                return ReferenceEquals(a, c.Car) && ReferenceEquals(d, c.Cdr) ? c : new Cons(a, d);
            default:
                return target;
        }
    }

    /// <summary>
    /// COMPOSE-SUBSTITUTIONS (unify.lisp:249-277): <c>(dolist (pair sub1) (setf (binding-val pair) (apply-substitution
    /// (binding-val pair) sub2)))</c>, then <c>(dolist (pair sub2) (push pair sub1))</c>. Mutates SUB1's cells; the result
    /// shares SUB2's cells.
    /// </summary>
    public static Substitution? Compose(Substitution? sub1, Substitution? sub2)
    {
        if (sub2 is not null)
            for (var b = sub1; b is not null; b = b.Next)
                b.Cell.Value = Apply(b.Cell.Value, sub2);
        var result = sub1;
        for (var b = sub2; b is not null; b = b.Next) result = new Substitution(b.Cell, result);
        return result;
    }
}
