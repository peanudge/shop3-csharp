using Shop3.Syntax;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// The order in which a conjunction's positive atoms are proved against a state. Atoms of changing predicates
/// come first: they are matched against the (small) state and bind the variables. Static relations of two or more
/// arguments follow, to be looked up with those variables bound. Static unary predicates (the PDDL types) come
/// last, as cheap membership checks. Each group keeps the order the author wrote.
/// </summary>
internal static class JoinOrder
{
    public static IReadOnlyList<object> Order(IReadOnlyList<object> positives, StaticAnalysis statics)
    {
        int n = positives.Count;
        if (n < 2) return positives;
        var ranks = new int[n];
        var counts = new int[3];
        for (int i = 0; i < n; i++)
        {
            int rank = Rank(positives[i], statics);
            ranks[i] = rank;
            counts[rank]++;
        }
        var next = new[] { 0, counts[0], counts[0] + counts[1] };
        var result = new object[n];
        for (int i = 0; i < n; i++) result[next[ranks[i]]++] = positives[i];
        return result;
    }

    static int Rank(object atom, StaticAnalysis statics)
    {
        if (atom is not Cons { Car: Symbol predicate } cons || !statics.IsStatic(predicate)) return 0;
        // Arity 1 is the list length 2: the predicate and one argument.
        return cons.Cdr is Cons rest && Lisp.IsNil(rest.Cdr) ? 2 : 1;
    }
}
