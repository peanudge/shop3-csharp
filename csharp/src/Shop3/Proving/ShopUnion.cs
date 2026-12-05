using Shop3.Syntax;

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
}
