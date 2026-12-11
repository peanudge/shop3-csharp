namespace Shop3.Hybrid.Classical;

/// <summary>A search state: the set of dynamic atom ids that hold, kept sorted so equal sets compare equal.</summary>
internal sealed class SearchState : IEquatable<SearchState>
{
    readonly int[] ids;
    readonly int hash;

    SearchState(int[] sortedDistinct)
    {
        ids = sortedDistinct;
        var h = new HashCode();
        foreach (var id in sortedDistinct) h.Add(id);
        hash = h.ToHashCode();
    }

    public IReadOnlyList<int> Ids => ids;

    public static SearchState From(IEnumerable<int> source)
    {
        var array = source.ToArray();
        Array.Sort(array);
        return new SearchState(Distinct(array));
    }

    /// <summary>The state after an action: deletes apply first, then adds, so an atom both deleted and added stays.</summary>
    public SearchState With(IReadOnlyCollection<int> deleted, IReadOnlyCollection<int> added)
    {
        // The delta is a handful of ids: sort the adds, then merge them into the kept ids in one pass.
        ReadOnlySpan<int> dels = deleted switch
        {
            int[] array => array,
            List<int> list => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list),
            _ => deleted.ToArray(),
        };
        var adds = added.Count == 0 ? [] : added.ToArray();
        if (adds.Length > 1) Array.Sort(adds);
        var result = new int[ids.Length + adds.Length];
        int n = 0, j = 0;
        foreach (var id in ids)
        {
            if (dels.Contains(id)) continue;
            while (j < adds.Length && adds[j] < id) Append(adds[j++]);
            Append(id);
        }
        while (j < adds.Length) Append(adds[j++]);
        if (n < result.Length) Array.Resize(ref result, n);
        return new SearchState(result);

        void Append(int id)
        {
            if (n == 0 || result[n - 1] != id) result[n++] = id;
        }
    }

    static int[] Distinct(int[] sorted)
    {
        int count = 0;
        for (int i = 0; i < sorted.Length; i++)
            if (i == 0 || sorted[i] != sorted[i - 1]) sorted[count++] = sorted[i];
        if (count == sorted.Length) return sorted;
        Array.Resize(ref sorted, count);
        return sorted;
    }

    public bool Equals(SearchState? other) =>
        other is not null && hash == other.hash && ids.AsSpan().SequenceEqual(other.ids);

    public override bool Equals(object? obj) => Equals(obj as SearchState);

    public override int GetHashCode() => hash;
}
