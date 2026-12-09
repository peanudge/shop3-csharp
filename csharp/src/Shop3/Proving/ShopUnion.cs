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
    /// <summary>
    /// <see cref="Union{T}(IReadOnlyList{T}, IReadOnlyList{T}, Func{T, T, bool})"/> with <c>:test #'equal</c>, the
    /// same result in the same order. A larger <paramref name="s1"/> is hashed, so the cost is linear in the sizes of
    /// the two lists instead of their product (ADR-020): the theorem prover unions its answers once per matching fact,
    /// and with many answers the quadratic scan dominated planning and ran between time-limit checks.
    /// </summary>
    public static List<object> UnionEqual(IReadOnlyList<object> s1, IReadOnlyList<object> s2)
    {
        if (s1.Count <= LinearScanMax) return Union(s1, s2, Lisp.Equal);
        var members = new HashSet<object>(s1, LispEqualComparer.Instance);
        var result = new List<object>(s1.Count + s2.Count);
        result.AddRange(s1);
        foreach (var e2 in s2)
            if (!members.Contains(e2)) result.Add(e2);
        return result;
    }

    /// <summary>Up to this many members of <c>s1</c>, scanning is cheaper than building a hash set.</summary>
    internal const int LinearScanMax = 8;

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

/// <summary>
/// The result of a loop <c>acc = shop-union(batch, acc, :test #'equal)</c> over batches added one by one, starting
/// from an empty <c>acc</c> — the prover's answer-set-union loops (ADR-020). Repeating the union copies and scans the
/// whole accumulated list per batch, quadratic in the answers; this computes the same list, in the same order, in one
/// pass: the last batch first, then each earlier batch without the members of any later batch (duplicates inside a
/// batch are kept, as <see cref="ShopUnion.Union{T}"/> keeps those of its second argument).
/// </summary>
internal sealed class UnionAccumulator
{
    readonly List<IReadOnlyList<object>> batches = [];

    /// <summary><c>acc = shop-union(batch, acc)</c>.</summary>
    public void Add(IReadOnlyList<object> batch) => batches.Add(batch);

    public List<object> ToList()
    {
        var result = new List<object>();
        if (batches.Count == 1) { result.AddRange(batches[0]); return result; }
        var later = new HashSet<object>(LispEqualComparer.Instance);
        for (int j = batches.Count - 1; j >= 0; j--)
        {
            foreach (var e in batches[j])
                if (!later.Contains(e)) result.Add(e);
            foreach (var e in batches[j]) later.Add(e);
        }
        return result;
    }
}
