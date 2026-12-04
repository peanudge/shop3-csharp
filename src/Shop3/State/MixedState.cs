using Shop3.Evaluation;
using Shop3.Syntax;

namespace Shop3.State;

/// <summary>
/// Port of SHOP3's :mixed state encoding. Atoms are grouped per predicate; a newly added atom goes to the
/// FRONT of its predicate's list, and undoing a delete re-inserts at the front. Ground membership is O(1)
/// via a hash set using Lisp EQUAL semantics. Predicate buckets are never removed (as in the Lisp
/// hash-table), which fixes the order in which <see cref="Atoms"/> reports predicates.
/// </summary>
internal sealed class MixedState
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
                case int i: h.Add((long)i); break; // EQL treats int as long
                default: h.Add(o); break; // Symbol: reference hash; string/integers/Ratio: value hash
            }
        }
    }

    /// <summary>EQUALP-consistent comparer: case-insensitive strings/chars, numbers by value (1, 1.0, 2/2 collide).</summary>
    sealed class EqualPComparer : IEqualityComparer<object>
    {
        public new bool Equals(object? a, object? b) => ReferenceEquals(a, b) || (a is not null && b is not null && Lisp.EqualP(a, b));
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
                case string s: h.Add(s, StringComparer.OrdinalIgnoreCase); break;
                case char ch: h.Add(char.ToUpperInvariant(ch)); break;
                case var n when Numbers.IsNumber(n): h.Add(Numbers.ToDouble(n)); break;
                default: h.Add(o); break;
            }
        }
    }

    static readonly EqualComparer Cmp = new();

    readonly HashSet<object> members = new(Cmp);
    // The Lisp insert-atom is (pushnew ... :test equalp): an atom equalp to a stored one is NOT stored,
    // although atom-in-state-p / remove-atom use EQUAL. Mirror both.
    readonly HashSet<object> equalpMembers = new(new EqualPComparer());
    readonly Dictionary<object, Bucket> buckets = new(Cmp);
    readonly List<object> predicateOrder = []; // first-insertion order, like the Lisp hash-table
    readonly List<(bool Added, object Atom)> journal = [];

    public MixedState(IEnumerable<object> atoms)
    {
        foreach (var a in atoms) Insert(Canonical(a));
    }

    /// <summary>
    /// The Lisp stores an atom as its REST under its FIRST (insert-atom, state-utils.lisp:244), and
    /// <c>(first nil)</c> = <c>(rest nil)</c> = NIL, so the atom NIL is the atom (NIL): adding either makes both
    /// true, deleting either removes it, and state-atoms reports it as (NIL).
    /// </summary>
    static object Canonical(object atom) => Lisp.IsNil(atom) ? new Cons(Symbol.Nil, Symbol.Nil) : atom;

    static object Predicate(object atom) => atom is Cons c ? c.Car : throw new ArgumentException("atom must be a non-empty list", nameof(atom));

    bool Insert(object atom)
    {
        if (equalpMembers.Contains(atom)) return false;
        members.Add(atom);
        equalpMembers.Add(atom);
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
        equalpMembers.Remove(atom);
        var items = buckets[Predicate(atom)].Mutable();
        for (int i = items.Count - 1; i >= 0; i--)
            if (Cmp.Equals(items[i], atom)) { items.RemoveAt(i); break; }
        return true;
    }

    public bool Contains(object atom) => members.Contains(Canonical(atom));

    /// <summary>
    /// No-op if an EQUAL atom is present. As in the Lisp, an atom that is merely EQUALP to a stored one
    /// (e.g. "ab" vs "Ab", 1 vs 1.0) is journaled but not stored; undoing it removes nothing.
    /// </summary>
    public void Add(object atom)
    {
        atom = Canonical(atom);
        if (members.Contains(atom)) return;
        Insert(atom);
        journal.Add((true, atom));
    }

    public void Delete(object atom)
    {
        atom = Canonical(atom);
        if (Remove(atom)) journal.Add((false, atom));
    }

    /// <summary>
    /// Atoms that may match <paramref name="goal"/>. A goal whose arguments are all non-variable atoms is a
    /// membership test; otherwise every atom of the predicate, most recently added first. The result is a
    /// snapshot taken now and unaffected by later Add/Delete (copy-on-write: the first mutation of that
    /// predicate's bucket after this call copies it, O(bucket size); creating the snapshot itself is O(1)).
    /// </summary>
    public IEnumerable<object> Candidates(object goal)
    {
        // goal NIL: (atom-in-state-p nil st) looks for the stored (NIL); the answer is (list goal).
        if (Lisp.IsNil(goal)) return Contains(goal) ? [goal] : [];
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

    /// <summary>
    /// Marks a point to undo back to with <see cref="RetractTo"/>. A tag taken after an earlier retract point
    /// becomes invalid once that point is retracted (a stale tag is then a silent no-op). The change journal
    /// grows until retracted.
    /// </summary>
    public int Tag() => journal.Count;

    /// <summary>
    /// Undoes every change made since <paramref name="tag"/> was taken, most recent first. Tags newer than an
    /// already-retracted point are stale; retracting them does nothing.
    /// </summary>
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
