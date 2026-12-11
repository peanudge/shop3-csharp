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
                var conjuncts = goal is Cons { Car: var g } gc && ReferenceEquals(g, AndS) ? gc.Cdr : Lisp.List(goal);
                return Lisp.List(RandomK, new Cons(AndS, Append(atoms, conjuncts)));
            }
        }
        return Append(atoms, goalList);
    }

    static object Append(List<object> front, object tail)
    {
        for (var i = front.Count - 1; i >= 0; i--) tail = new Cons(front[i], tail);
        return tail;
    }

    /// <summary>
    /// The <c>(:types ...)</c> item for <paramref name="types"/>: subtypes as <c>name - parent</c> in creation order,
    /// then the root types (directly under <c>object</c>) by name. NIL when the hierarchy is empty.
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
