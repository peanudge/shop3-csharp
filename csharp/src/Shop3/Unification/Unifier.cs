using Shop3.Syntax;

namespace Shop3.Unification;

/// <summary>Port of shop3/unification/unify.lisp.</summary>
internal static class Unifier
{
    static long _counter;

    static bool IsVar(object x) => x is Symbol { IsVariable: true };

    /// <summary>
    /// UNIFY (unify.lisp): the most general unifier of a and b, or null for FAIL. The occurs check present in the Lisp
    /// UNIFY1 is kept. As in the Lisp callers, there are no incoming bindings: substitute them into the arguments first.
    /// </summary>
    public static Bindings? Unify(object a, object b) => UnifyRaw(a, b);

    // Pair lists are kept newest-first, like the Lisp list.
    static Bindings? UnifyRaw(object e1, object e2)
    {
        if (e1 is not Cons c1) return Unify1(e1, e2);
        if (e2 is not Cons c2) return Unify1(e2, e1);
        var hsub = UnifyRaw(c1.Car, c2.Car);
        if (hsub is null) return null;
        var tail1 = hsub.IsEmpty ? c1.Cdr : Substitute(c1.Cdr, hsub);
        var tail2 = hsub.IsEmpty ? c2.Cdr : Substitute(c2.Cdr, hsub);
        var tsub = UnifyRaw(tail1, tail2);
        if (tsub is null) return null;
        return Compose(hsub, tsub);
    }

    static Bindings? Unify1(object e1, object e2)
    {
        if (Lisp.Equal(e1, e2)) return Bindings.Empty;
        if (IsVar(e1))
            return Occurs((Symbol)e1, e2) ? null : Bindings.Empty.Bind((Symbol)e1, e2);
        if (IsVar(e2))
            return Bindings.Empty.Bind((Symbol)e2, e1);
        return null;
    }

    static bool Occurs(Symbol v, object expr) => expr switch
    {
        Symbol s when s.IsVariable => ReferenceEquals(s, v),
        Cons c => Occurs(v, c.Car) || Occurs(v, c.Cdr),
        _ => false,
    };

    // COMPOSE-SUBSTITUTIONS: apply sub2 to values of sub1, then push each pair of sub2 onto sub1.
    static Bindings Compose(Bindings sub1, Bindings sub2)
    {
        if (sub2.IsEmpty) return sub1;
        var olds = sub1.Pairs.ToList(); // newest first
        var result = Bindings.Empty;
        for (var i = olds.Count - 1; i >= 0; i--)
            result = result.Bind(olds[i].Item1, Substitute(olds[i].Item2, sub2));
        foreach (var (v, val) in sub2.Pairs) // (dolist (pair sub2) (push pair sub1)): last sub2 pair ends at head
            result = result.Bind(v, val);
        return result;
    }

    /// <summary>REAL-APPLY-SUBSTITUTION: single-pass replacement (a bound value is not re-substituted).</summary>
    public static object Substitute(object expr, Bindings b)
    {
        if (b.IsEmpty) return expr;
        switch (expr)
        {
            case Symbol s:
                return s.IsVariable && b.TryLookup(s, out var v) ? v : s;
            case Cons c:
                var a = Substitute(c.Car, b);
                var d = Substitute(c.Cdr, b);
                return ReferenceEquals(a, c.Car) && ReferenceEquals(d, c.Cdr) ? c : new Cons(a, d);
            default:
                return expr;
        }
    }

    /// <summary>STANDARDIZE: every distinct variable (anonymous ones included, by name) maps to one fresh uninterned variable.</summary>
    public static object Standardize(object expr)
    {
        var map = new Dictionary<Symbol, Symbol>();
        return Std(expr, map);
    }

    static object Std(object expr, Dictionary<Symbol, Symbol> map)
    {
        switch (expr)
        {
            case Cons c:
                var car = Std(c.Car, map);
                var cdr = Std(c.Cdr, map);
                return new Cons(car, cdr);
            case Symbol { IsVariable: true } s:
                if (!map.TryGetValue(s, out var nv)) map[s] = nv = Fresh(s);
                return nv;
            default:
                return expr;
        }
    }

    /// <summary>UNIQUIFY-ANONYMOUS-VARIABLES: each anonymous-variable occurrence becomes its own fresh variable.</summary>
    public static object UniquifyAnonymousVariables(object expr) => expr switch
    {
        Symbol { IsAnonymousVariable: true } s => Fresh(s),
        Cons c => new Cons(UniquifyAnonymousVariables(c.Car), UniquifyAnonymousVariables(c.Cdr)),
        _ => expr,
    };

    // VARIABLE-GENSYM: uninterned, name = base + counter.
    static Symbol Fresh(Symbol baseVar) =>
        Symbol.MakeUninterned(baseVar.Name + Interlocked.Increment(ref _counter));

    public static bool IsGround(object expr) => expr switch
    {
        Symbol s => !s.IsVariable,
        Cons c => IsGround(c.Car) && IsGround(c.Cdr),
        _ => true,
    };

    public static IReadOnlyList<Symbol> Variables(object expr)
    {
        var seen = new HashSet<Symbol>();
        var list = new List<Symbol>();
        void Walk(object e)
        {
            while (true)
            {
                if (e is Cons c) { Walk(c.Car); e = c.Cdr; continue; }
                if (e is Symbol { IsVariable: true } s && seen.Add(s)) list.Add(s);
                return;
            }
        }
        Walk(expr);
        return list;
    }
}
