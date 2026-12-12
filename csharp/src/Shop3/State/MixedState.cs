using Shop3.Evaluation;
using Shop3.Syntax;

namespace Shop3.State;

/// <summary>
/// Port of SHOP3's :mixed state encoding. Atoms are grouped per predicate; a newly added atom goes to the
/// FRONT of its predicate's list, and undoing a delete re-inserts at the front. Ground membership is O(1)
/// via a hash set using Lisp EQUAL semantics. Predicate buckets are never removed (as in the Lisp
/// hash-table), which fixes the order in which <see cref="Atoms"/> reports predicates.
/// ADR-038 adds an argument index, so <see cref="Candidates"/> looks up a goal's bound argument instead of scanning
/// the predicate.
/// </summary>
internal sealed class MixedState
{
    /// <summary>Per-predicate list stored back-to-front: the logical front is the END of <see cref="Items"/>.</summary>
    sealed class Bucket
    {
        public List<object> Items = [];
        public bool Shared; // a Candidates() snapshot references Items; clone before mutating
        public int Unindexed; // predicate buckets only: atoms the argument index cannot answer for (ADR-038)
        public List<object> Mutable()
        {
            if (Shared) { Items = new List<object>(Items); Shared = false; }
            return Items;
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

    static readonly LispEqualComparer Cmp = LispEqualComparer.Instance;

    readonly HashSet<object> members = new(Cmp);
    // The Lisp insert-atom is (pushnew ... :test equalp): an atom equalp to a stored one is NOT stored,
    // although atom-in-state-p / remove-atom use EQUAL. Mirror both.
    readonly HashSet<object> equalpMembers = new(new EqualPComparer());
    readonly Dictionary<object, Bucket> buckets = new(Cmp);
    readonly List<object> predicateOrder = []; // first-insertion order, like the Lisp hash-table
    readonly List<(bool Added, object Atom)> journal = [];

    // ADR-038: (predicate, argument position, argument) -> the predicate's atoms with that argument at that
    // position. Each list gets the same back-to-front inserts and removes as its predicate's bucket, so it is the bucket
    // filtered with its order kept, and the prover's answers keep their order.
    readonly record struct IndexKey(object Predicate, int Position, object Argument);

    sealed class IndexKeyComparer : IEqualityComparer<IndexKey>
    {
        public static readonly IndexKeyComparer Instance = new();
        public bool Equals(IndexKey a, IndexKey b) =>
            a.Position == b.Position && Cmp.Equals(a.Predicate, b.Predicate) && Cmp.Equals(a.Argument, b.Argument);
        public int GetHashCode(IndexKey k) => HashCode.Combine(Cmp.GetHashCode(k.Predicate), k.Position, Cmp.GetHashCode(k.Argument));
    }

    readonly Dictionary<IndexKey, Bucket> index = new(IndexKeyComparer.Instance);

    // An atom the index can answer for: a proper list with no variable argument. Any other atom (a variable argument, a
    // variable or dotted tail) can match a goal whatever the goal's bound arguments are, so its predicate is scanned.
    static bool Indexable(object atom)
    {
        var t = ((Cons)atom).Cdr;
        for (; t is Cons c; t = c.Cdr)
            if (c.Car is Symbol { IsVariable: true }) return false;
        return Lisp.IsNil(t);
    }

    void IndexAdd(object atom, Bucket bucket)
    {
        if (!Indexable(atom)) { bucket.Unindexed++; return; }
        var pred = ((Cons)atom).Car;
        var pos = 0;
        for (var t = ((Cons)atom).Cdr; t is Cons c; t = c.Cdr, pos++)
        {
            var key = new IndexKey(pred, pos, c.Car);
            if (!index.TryGetValue(key, out var list)) index[key] = list = new Bucket();
            list.Mutable().Add(atom);
        }
    }

    void IndexRemove(object atom, Bucket bucket)
    {
        if (!Indexable(atom)) { bucket.Unindexed--; return; }
        var pred = ((Cons)atom).Car;
        var pos = 0;
        for (var t = ((Cons)atom).Cdr; t is Cons c; t = c.Cdr, pos++)
            RemoveLast(index[new IndexKey(pred, pos, c.Car)].Mutable(), atom);
    }

    static void RemoveLast(List<object> items, object atom)
    {
        for (int i = items.Count - 1; i >= 0; i--)
            if (Cmp.Equals(items[i], atom)) { items.RemoveAt(i); break; }
    }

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
        IndexAdd(atom, b);
        return true;
    }

    bool Remove(object atom)
    {
        if (!members.Remove(atom)) return false;
        equalpMembers.Remove(atom);
        var b = buckets[Predicate(atom)];
        RemoveLast(b.Mutable(), atom);
        IndexRemove(atom, b);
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
    /// membership test; otherwise every atom of the predicate, most recently added first. ADR-038: a goal with
    /// a bound (non-variable, non-list) argument gets only the predicate's atoms with that argument at that position,
    /// from the shortest such list, in the same order. The result is a snapshot taken now and unaffected by later
    /// Add/Delete (copy-on-write: the first mutation of that list after this call copies it, O(list size); creating
    /// the snapshot itself is O(1)).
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
        if (b.Unindexed == 0)
        {
            var pos = 0;
            Bucket? shortest = null;
            for (var t = ((Cons)goal).Cdr; t is Cons c; t = c.Cdr, pos++)
            {
                if (c.Car is Cons || c.Car is Symbol { IsVariable: true }) continue;
                if (!index.TryGetValue(new IndexKey(pred, pos, c.Car), out var list) || list.Items.Count == 0) return [];
                if (shortest is null || list.Items.Count < shortest.Items.Count) shortest = list;
            }
            if (shortest is not null) b = shortest;
        }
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

    /// <summary>
    /// The atoms of <paramref name="fluents"/>' predicates, those planning can change (ADR-041), in the order of
    /// <see cref="Atoms()"/>. A new list each call, unaffected by later changes to the state. It copies only those
    /// atoms: the atoms of every other predicate stay as the problem started them, so a caller that keeps a copy of the
    /// state after every step takes them once, with <see cref="StaticAtoms"/>.
    /// </summary>
    public IReadOnlyList<object> FluentAtoms(FluentPredicates fluents) => Atoms(fluents.Contains);

    /// <summary>
    /// The atoms of every predicate not in <paramref name="fluents"/>, in the order of <see cref="Atoms()"/>. Together
    /// with <see cref="FluentAtoms"/> they are <see cref="Atoms()"/>.
    /// </summary>
    public IReadOnlyList<object> StaticAtoms(FluentPredicates fluents) => Atoms(p => !fluents.Contains(p));

    IReadOnlyList<object> Atoms(Func<object, bool> predicate)
    {
        var result = new List<object>();
        for (int p = predicateOrder.Count - 1; p >= 0; p--)
            if (predicate(predicateOrder[p])) result.AddRange(Reversed(buckets[predicateOrder[p]].Items));
        return result;
    }
}
