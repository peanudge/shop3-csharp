using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Proving;

/// <summary>
/// Port of <c>shop-union</c> (unify.lisp:130): the members of <c>s1</c> in order, followed by the members of
/// <c>s2</c> that are not in <c>s1</c>. Duplicates inside <c>s2</c> are kept (membership is tested against
/// <c>s1</c> only). Most Lisp call sites pass the NEW answers as <c>s1</c>, which is what puts later facts and
/// later axioms first; every C# call site must pass arguments in the same order as the Lisp line it ports.
/// </summary>
internal static class ShopUnion
{
    public static List<T> Union<T>(IReadOnlyList<T> s1, IReadOnlyList<T> s2, Func<T, T, bool> test)
    {
        var result = new List<T>(s1.Count + s2.Count);
        result.AddRange(s1);
        foreach (var e2 in s2)
        {
            bool member = false;
            foreach (var e1 in s1)
                if (test(e1, e2)) { member = true; break; }
            if (!member) result.Add(e2);
        }
        return result;
    }

    /// <summary>Union of answer lists; two answers are the same when their pairs are pairwise the same variable with EQUAL values.</summary>
    public static List<Bindings> Union(IReadOnlyList<Bindings> a, IReadOnlyList<Bindings> b) => Union(a, b, SameAnswer);

    static bool SameAnswer(Bindings x, Bindings y)
    {
        using var ex = x.Pairs.GetEnumerator();
        using var ey = y.Pairs.GetEnumerator();
        while (true)
        {
            bool hx = ex.MoveNext(), hy = ey.MoveNext();
            if (hx != hy) return false;
            if (!hx) return true;
            if (!ReferenceEquals(ex.Current.Item1, ey.Current.Item1) || !Lisp.Equal(ex.Current.Item2, ey.Current.Item2))
                return false;
        }
    }
}
