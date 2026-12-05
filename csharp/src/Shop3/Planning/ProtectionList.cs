using Shop3.Syntax;

namespace Shop3.Planning;

/// <summary>One protected condition and how many active protections hold it (the Lisp <c>(protect count)</c>).</summary>
internal readonly record struct ProtectionEntry(object Atom, int Count);

/// <summary>
/// The protections list threaded through SEEK-PLANS (shop3/planning-engine/protections.lisp:62-112). Immutable, so
/// backtracking restores it for free, as the Lisp's functional list does. Entries are kept in the Lisp order: a
/// changed entry is removed and re-consed at the front.
/// </summary>
internal sealed class ProtectionList
{
    public static readonly ProtectionList Empty = new([]);

    readonly ProtectionEntry[] entries;

    ProtectionList(ProtectionEntry[] entries) => this.entries = entries;

    public IReadOnlyList<ProtectionEntry> Entries => entries;

    int IndexOf(object protect) => Array.FindIndex(entries, e => Lisp.Equal(protect, e.Atom)); // (equal protect (car d))

    ProtectionList WithFront(ProtectionEntry? front, int removeAt)
    {
        var list = new List<ProtectionEntry>(entries.Length + 1);
        if (front is { } f) list.Add(f);
        for (int i = 0; i < entries.Length; i++) if (i != removeAt) list.Add(entries[i]);
        return new ProtectionList([.. list]);
    }

    /// <summary>ADD-PROTECTION (:78): count 1 for a new condition, else one more.</summary>
    public ProtectionList Add(object protect)
    {
        int i = IndexOf(protect);
        return i < 0
            ? WithFront(new ProtectionEntry(protect, 1), -1)
            : WithFront(entries[i] with { Count = entries[i].Count + 1 }, i);
    }

    /// <summary>DELETE-PROTECTION (:97): one less; an entry at 1 is dropped; an absent condition is a no-op.</summary>
    public ProtectionList Delete(object protect)
    {
        int i = IndexOf(protect);
        if (i < 0) return this;
        return entries[i].Count == 1
            ? WithFront(null, i)
            : WithFront(entries[i] with { Count = entries[i].Count - 1 }, i);
    }
}
