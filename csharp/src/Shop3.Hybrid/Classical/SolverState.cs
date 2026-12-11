using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which dynamic atoms hold right now? An immutable bitset over <see cref="AtomTable"/> ids; static facts are not part
/// of it. Equal bit sets are equal states, so it can key a closed set.
/// </summary>
internal sealed class SolverState : IEquatable<SolverState>
{
    readonly ulong[] words;
    readonly int hash;

    SolverState(ulong[] words)
    {
        this.words = words;
        var h = new HashCode();
        foreach (var w in words) h.Add(w);
        hash = h.ToHashCode();
    }

    /// <summary>
    /// The dynamic atoms of <paramref name="state"/> as ids. Null when one has no id in <paramref name="g"/>: the state
    /// left the grounded closure, and the caller must ground again.
    /// </summary>
    public static SolverState? From(MixedState state, Grounding g, StaticAnalysis statics)
    {
        var words = new ulong[WordCount(g.Atoms.Count)];
        foreach (var atom in state.Atoms())
        {
            if (atom is not Cons { Car: Symbol p } || statics.IsStatic(p)) continue;
            if (!g.Atoms.TryGet(atom, out var id)) return null;
            words[id >> 6] |= 1UL << (id & 63);
        }
        return new SolverState(words);
    }

    /// <summary>The state holding exactly <paramref name="ids"/>, each below <paramref name="atomCount"/>.</summary>
    internal static SolverState FromIds(IEnumerable<int> ids, int atomCount)
    {
        var words = new ulong[WordCount(atomCount)];
        foreach (var id in ids) words[id >> 6] |= 1UL << (id & 63);
        return new SolverState(words);
    }

    static int WordCount(int atomCount) => (atomCount + 63) >> 6;

    public bool Has(int id) => (words[id >> 6] & (1UL << (id & 63))) != 0;

    public bool IsApplicable(GroundAction a)
    {
        foreach (var id in a.Pre) if (!Has(id)) return false;
        foreach (var id in a.Neg) if (Has(id)) return false;
        return true;
    }

    /// <summary>The state after the action: its deletes are removed, then its adds are added.</summary>
    public SolverState Apply(GroundAction a)
    {
        var next = (ulong[])words.Clone();
        foreach (var id in a.Del) next[id >> 6] &= ~(1UL << (id & 63));
        foreach (var id in a.Add) next[id >> 6] |= 1UL << (id & 63);
        return new SolverState(next);
    }

    public bool Equals(SolverState? other) =>
        other is not null && hash == other.hash && words.AsSpan().SequenceEqual(other.words);

    public override bool Equals(object? obj) => Equals(obj as SolverState);

    public override int GetHashCode() => hash;
}
