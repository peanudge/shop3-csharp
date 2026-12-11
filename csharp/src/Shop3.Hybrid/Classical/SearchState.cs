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
        var result = new List<int>(ids.Length + added.Count);
        foreach (var id in ids)
            if (!Contains(deleted, id)) result.Add(id);
        foreach (var id in added) result.Add(id);
        var array = result.ToArray();
        Array.Sort(array);
        return new SearchState(Distinct(array));
    }

    static bool Contains(IReadOnlyCollection<int> items, int id)
    {
        if (items.Count == 0) return false;
        foreach (var item in items)
            if (item == id) return true;
        return false;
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
