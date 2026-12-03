using Shop3.Syntax;

namespace Shop3.State;

/// <summary>
/// Port of SHOP3's :mixed state encoding. Atoms are grouped per predicate; a newly added atom goes to the
/// FRONT of its predicate's list, and undoing a delete re-inserts at the front. Ground membership is O(1)
/// via a hash set using Lisp EQUAL semantics. Predicate buckets are never removed (as in the Lisp
/// hash-table), which fixes the order in which <see cref="Atoms"/> reports predicates.
/// </summary>
public sealed class MixedState
{
    /// <summary>Per-predicate list stored back-to-front: the logical front is the END of <see cref="Items"/>.</summary>
    sealed class Bucket
    {
        public List<object> Items = [];
        public bool Shared; // a Candidates() snapshot references Items; clone before mutating
        public List<object> Mutable()
        {
            if (Shared) { Items = new List<object>(Items); Shared = false; }
            return Items;
        }
    }

    sealed class EqualComparer : IEqualityComparer<object>
    {
        public new bool Equals(object? a, object? b) => ReferenceEquals(a, b) || (a is not null && b is not null && Lisp.Equal(a, b));
        public int GetHashCode(object o)
        {
            var h = new HashCode();
            Hash(ref h, o);
            return h.ToHashCode();
        }
        static void Hash(ref HashCode h, object o)
        {
            while (o is Cons c)
            {
                Hash(ref h, c.Car);
                o = c.Cdr;
            }
            switch (o)
            {
                case double d: h.Add(BitConverter.DoubleToInt64Bits(d)); break;
                case float f: h.Add(BitConverter.SingleToInt32Bits(f)); break;
                default: h.Add(o); break; // Symbol: reference hash; string/integers/Ratio: value hash
            }
        }
    }

    static readonly EqualComparer Cmp = new();

    readonly HashSet<object> members = new(Cmp);
    readonly Dictionary<object, Bucket> buckets = new(Cmp);
    readonly List<object> predicateOrder = []; // first-insertion order, like the Lisp hash-table
    readonly List<(bool Added, object Atom)> journal = [];

    public MixedState(IEnumerable<object> atoms)
    {
        foreach (var a in atoms) Insert(a);
    }

    static object Predicate(object atom) => atom is Cons c ? c.Car : throw new ArgumentException("atom must be a non-empty list", nameof(atom));

    bool Insert(object atom)
    {
        if (!members.Add(atom)) return false;
        var pred = Predicate(atom);
        if (!buckets.TryGetValue(pred, out var b))
        {
            buckets[pred] = b = new Bucket();
            predicateOrder.Add(pred);
        }
        b.Mutable().Add(atom);
        return true;
    }

    bool Remove(object atom)
    {
        if (!members.Remove(atom)) return false;
        var items = buckets[Predicate(atom)].Mutable();
        for (int i = items.Count - 1; i >= 0; i--)
            if (Cmp.Equals(items[i], atom)) { items.RemoveAt(i); break; }
        return true;
    }

    public bool Contains(object atom) => members.Contains(atom);

    public void Add(object atom)
    {
        if (Insert(atom)) journal.Add((true, atom));
    }

    public void Delete(object atom)
    {
        if (Remove(atom)) journal.Add((false, atom));
    }

    /// <summary>
    /// Atoms that may match <paramref name="goal"/>. A goal whose arguments are all non-variable atoms is a
    /// membership test; otherwise every atom of the predicate, most recently added first. The result is a
    /// snapshot taken now and unaffected by later Add/Delete.
    /// </summary>
    public IEnumerable<object> Candidates(object goal)
    {
        var pred = Predicate(goal);
        bool simple = true;
        foreach (var t in Lisp.Iterate(((Cons)goal).Cdr))
            if (t is Cons || t is Symbol { IsVariable: true }) { simple = false; break; }
        if (simple) return members.Contains(goal) ? [goal] : [];
        if (!buckets.TryGetValue(pred, out var b) || b.Items.Count == 0) return [];
        b.Shared = true;
        return Reversed(b.Items);
    }

    static IEnumerable<object> Reversed(List<object> items)
    {
        for (int i = items.Count - 1; i >= 0; i--) yield return items[i];
    }

    /// <summary>Marks a point to undo back to with <see cref="RetractTo"/>.</summary>
    public int Tag() => journal.Count;

    /// <summary>Undoes every change made since <paramref name="tag"/> was taken, most recent first.</summary>
    public void RetractTo(int tag)
    {
        if (tag < 0 || tag > journal.Count) throw new ArgumentOutOfRangeException(nameof(tag));
        while (journal.Count > tag)
        {
            var (added, atom) = journal[^1];
            journal.RemoveAt(journal.Count - 1);
            if (added) Remove(atom); else Insert(atom);
        }
    }

    /// <summary>All atoms in the order of the original's state-atoms: later predicates first, each in list order.</summary>
    public IReadOnlyList<object> Atoms()
    {
        var result = new List<object>(members.Count);
        for (int p = predicateOrder.Count - 1; p >= 0; p--)
            result.AddRange(Reversed(buckets[predicateOrder[p]].Items));
        return result;
    }
}
