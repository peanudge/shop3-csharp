using System.Runtime.CompilerServices;
using Shop3.Syntax;

namespace Shop3.Building;

/// <summary>ADR-026: puts <c>(type ?v)</c> atoms first in a goal list where typed variables are bound.</summary>
internal static class TypeAtoms
{
    static readonly Symbol AndS = Symbol.Intern("AND"), FirstK = Symbol.Keyword("FIRST"),
        SortByK = Symbol.Keyword("SORT-BY"), RandomK = Symbol.Keyword("RANDOM");

    /// <summary>
    /// <paramref name="goalList"/> (as <see cref="Dsl.GoalList"/> makes it, or NIL) with one <c>(type ?v)</c> per
    /// typed variable in front, in order. A wrapped list keeps its wrapper: <c>(:first . goals)</c> and
    /// <c>(:sort-by key [cmp] goals)</c> get them in front of their goals, <c>(:random g)</c> becomes
    /// <c>(:random (and atoms... g))</c>.
    /// </summary>
    public static object Prepend(object goalList, IReadOnlyList<(Symbol Var, TypeSpec Type)> typed)
    {
        if (typed.Count == 0) return goalList;
        var atoms = typed.Select(p => (object)Lisp.List(p.Type.Symbol, p.Var)).ToList();
        if (goalList is Cons { Car: var head } c)
        {
            if (ReferenceEquals(head, FirstK)) return new Cons(FirstK, Append(atoms, c.Cdr));
            if (ReferenceEquals(head, SortByK))
            {
                var parts = Lisp.Iterate(c).ToList();
                parts[^1] = Append(atoms, parts[^1]);
                return Lisp.List([.. parts]);
            }
            if (ReferenceEquals(head, RandomK))
            {
                var goal = Lisp.Iterate(c.Cdr).Single();
                var conjuncts = Lisp.IsNil(goal) ? Symbol.Nil
                    : goal is Cons { Car: var g } gc && ReferenceEquals(g, AndS) ? gc.Cdr : Lisp.List(goal);
                return Lisp.List(RandomK, new Cons(AndS, Append(atoms, conjuncts)));
            }
        }
        return Append(atoms, goalList);
    }

    /// <summary>
    /// The typed variables of each quantifier form the DSL made, keyed by the form itself, so <see cref="DomainBuilder.Build"/>
    /// can check their types: a <see cref="Cond"/> or <see cref="Effect"/> has nowhere else to carry them.
    /// </summary>
    static readonly ConditionalWeakTable<Cons, (Symbol Var, TypeSpec Type)[]> quantifierTypes = new();

    /// <summary><c>(head (vars) bounds body)</c> with the typed variables' atoms first in <paramref name="bounds"/>.</summary>
    public static object Quantifier(Symbol head, Term[] vars, object varList, object bounds, object body)
    {
        var typed = Dsl.TypedVars(vars, $"{head.Name.ToLowerInvariant()} {SExprPrinter.Prin1(varList)}");
        var form = (Cons)Lisp.List(head, varList, Prepend(bounds, typed), body);
        if (typed.Count > 0) quantifierTypes.Add(form, [.. typed]);
        return form;
    }

    /// <summary>The typed quantifier variables anywhere inside <paramref name="item"/>, with their quantifier form.</summary>
    public static IEnumerable<(Symbol Var, TypeSpec Type, Cons Form)> QuantifierTypesIn(object item)
    {
        var stack = new Stack<object>([item]);
        while (stack.Count > 0)
            if (stack.Pop() is Cons c)
            {
                if (quantifierTypes.TryGetValue(c, out var typed))
                    foreach (var (v, t) in typed) yield return (v, t, c);
                stack.Push(c.Cdr);
                stack.Push(c.Car);
            }
    }

    static object Append(List<object> front, object tail)
    {
        for (var i = front.Count - 1; i >= 0; i--) tail = new Cons(front[i], tail);
        return tail;
    }

    /// <summary>
    /// The <c>(:types ...)</c> item for <paramref name="types"/>: subtypes as <c>name - parent</c> in creation order,
    /// then the root types (directly under <c>object</c>), names only, also in creation order. NIL when the hierarchy is empty.
    /// </summary>
    public static object TypesItem(TypeHierarchy types)
    {
        if (types.Types.Count == 0) return Symbol.Nil;
        var dash = Symbol.Intern("-");
        var parts = new List<object> { Symbol.Keyword("TYPES") };
        foreach (var t in types.Types.Where(t => t.Parent is not null))
            parts.AddRange([t.Symbol, dash, t.Parent!.Symbol]);
        parts.AddRange(types.Types.Where(t => t.Parent is null).Select(t => (object)t.Symbol));
        return Lisp.List([.. parts]);
    }
}
