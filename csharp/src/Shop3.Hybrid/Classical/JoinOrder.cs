using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// In which order are a conjunction's positive atoms proved against a state (ADR-030)? The order that the cost model
/// below says does the least work, chosen from the variables bound so far, as a database picks a join order.
/// <para>
/// The model follows how the prover reads <see cref="MixedState"/>: an atom whose arguments are all bound is one hash
/// lookup; any other atom scans every fact of its predicate. Proving atom <c>a</c> under <c>r</c> bindings costs
/// <c>r</c> (a check) or <c>r × (1 + n)</c> (a scan), where <c>n</c> is the predicate's fact count, and leaves
/// <c>r × n × Π 1/d</c> bindings, the product over the argument positions fixed when <c>a</c> is proved (a constant or
/// a bound variable) of one over the number of distinct values <c>d</c> at that position (<see cref="JoinStats"/>).
/// Lifted successors join against <see cref="IndexedJoin"/> instead, which reads only the facts with the value at the
/// most selective fixed position: there a lookup costs <c>r × (1 + n / d)</c>, a scan only when no position is fixed
/// (<see cref="JoinStats.Indexed"/>, ADR-032). The order minimises the summed cost over all orders (dynamic programming over the subsets of atoms proved).
/// </para>
/// <para>
/// So two dynamic atoms that share no variable, such as <c>(location ?l ?from)</c> and <c>(occupied ?to false)</c>,
/// are multiplied only when that is cheaper than the alternatives the store offers, and a large static relation such
/// as <c>(slot-of ?s ?r)</c> is scanned once per binding only when nothing cheaper binds its variables. On equal cost
/// a dynamic atom comes first, then the order the author wrote.
/// </para>
/// </summary>
internal static class JoinOrder
{
    /// <summary>Above this many atoms the order is chosen greedily, one atom at a time, instead of over all subsets.</summary>
    const int MaxExact = 14;

    /// <summary>
    /// The atoms of <paramref name="positives"/> in join order, with the variables in <paramref name="bound"/> taken as
    /// bound before the first atom (an achiever's variables bound by its add effect). <paramref name="stats"/> are the
    /// fact counts of the state the atoms are proved against (<see cref="JoinStats.Uniform"/> when null). The result
    /// depends only on its arguments, so callers may compute it once and keep it.
    /// </summary>
    public static IReadOnlyList<object> Order(IReadOnlyList<object> positives, StaticAnalysis statics,
        JoinStats? stats = null, IEnumerable<Symbol>? bound = null)
    {
        if (positives.Count < 2) return positives;
        var literals = new JoinLiterals(positives, statics, stats ?? JoinStats.Uniform);
        var known = bound is null ? new HashSet<Symbol>() : new HashSet<Symbol>(bound);
        var done = new bool[positives.Count];
        var result = new object[positives.Count];
        for (int k = 0; k < result.Length; k++)
        {
            int next = literals.Next(done, known.Contains);
            done[next] = true;
            result[k] = positives[next];
            known.UnionWith(literals.Variables[next]);
        }
        return result;
    }

    /// <summary>The distinct variables of <paramref name="atom"/>, in order of first appearance.</summary>
    public static Symbol[] Variables(object atom)
    {
        var result = new List<Symbol>();
        Collect(atom, result);
        return [.. result];
    }

    static void Collect(object x, List<Symbol> result)
    {
        while (true)
        {
            switch (x)
            {
                case Symbol { IsVariable: true } v:
                    if (!result.Contains(v)) result.Add(v);
                    return;
                case Cons c:
                    Collect(c.Car, result);
                    x = c.Cdr;
                    continue;
                default:
                    return;
            }
        }
    }

    /// <summary>
    /// A conjunction's positive atoms prepared for <see cref="Next"/>, which picks the atom to prove next. The answers
    /// are memoised by (atoms done, variables bound), so a caller that binds as it goes, such as the goal projection,
    /// pays for each choice once.
    /// <para>
    /// With <c>boundDynamicFirst</c> (the goal projection), a dynamic atom with a bound variable, or none, is proved
    /// before anything else, in the order written; the cost model orders only the rest. The projection skips a dynamic
    /// atom that no start answer carries to a complete binding, and the skip is decided once per binding of the atoms
    /// before it. Proving the dynamic atom as soon as it is bound keeps that decision as coarse as ADR-027 made it: in
    /// <c>!pick</c>, the labware's place is skipped only when it reaches the target from none of its places, not once
    /// for every place that reaches the target (which made the projection five times larger).
    /// </para>
    /// </summary>
    internal sealed class JoinLiterals
    {
        public object[] Atoms { get; }
        public Symbol[][] Variables { get; }
        public bool[] Dynamic { get; }

        readonly Estimate[] estimates;
        readonly Symbol[] allVariables;
        readonly Dictionary<(int Done, ulong Bound), int> memo = [];

        readonly bool boundDynamicFirst;

        public JoinLiterals(IReadOnlyList<object> positives, StaticAnalysis statics, JoinStats stats,
            bool boundDynamicFirst = false)
        {
            this.boundDynamicFirst = boundDynamicFirst;
            Atoms = [.. positives];
            Variables = [.. positives.Select(JoinOrder.Variables)];
            Dynamic = [.. positives.Select(a => IsDynamic(a, statics))];
            estimates = [.. positives.Select(a => stats.Of(a, statics))];
            allVariables = [.. Variables.SelectMany(v => v).Distinct()];
        }

        /// <summary>
        /// The index of the atom to prove next among those not <paramref name="done"/>, given which variables
        /// <paramref name="isBound"/>: the first atom of the cheapest order of the rest. -1 when all are done.
        /// </summary>
        public int Next(bool[] done, Func<Symbol, bool> isBound)
        {
            int n = Atoms.Length;
            int doneMask = 0;
            for (int i = 0; i < n; i++)
                if (done[i]) doneMask |= 1 << i;
            if (doneMask == (1 << n) - 1) return -1;
            if (boundDynamicFirst)
                for (int i = 0; i < n; i++)
                    if (!done[i] && Dynamic[i] && (Variables[i].Length == 0 || Variables[i].Any(isBound))) return i;
            ulong boundMask = 0;
            bool memoable = n <= MaxExact && allVariables.Length <= 64;
            for (int v = 0; v < allVariables.Length; v++)
                if (isBound(allVariables[v]) && v < 64) boundMask |= 1UL << v;
            if (memoable && memo.TryGetValue((doneMask, boundMask), out var cached)) return cached;
            var bound = new HashSet<Symbol>(allVariables.Where(isBound));
            int result = n <= MaxExact ? Exact(doneMask, bound) : Greedy(done, bound);
            if (memoable) memo[(doneMask, boundMask)] = result;
            return result;
        }

        /// <summary>Over the subsets of the atoms still to prove: the least total cost, keeping the first atom.</summary>
        int Exact(int doneMask, HashSet<Symbol> bound)
        {
            int n = Atoms.Length;
            int full = (1 << n) - 1;
            var cost = new double[1 << n];
            var rows = new double[1 << n];
            var first = new int[1 << n];
            Array.Fill(cost, double.PositiveInfinity);
            cost[doneMask] = 0;
            rows[doneMask] = 1;
            first[doneMask] = -1;
            var known = new HashSet<Symbol>();
            for (int s = doneMask; s <= full; s++)
            {
                if ((s & doneMask) != doneMask || double.IsPositiveInfinity(cost[s])) continue;
                known.Clear();
                known.UnionWith(bound);
                for (int i = 0; i < n; i++)
                    if ((s & (1 << i)) != 0 && (doneMask & (1 << i)) == 0) known.UnionWith(Variables[i]);
                foreach (int i in Candidates())
                {
                    if ((s & (1 << i)) != 0) continue;
                    var (step, fanout) = estimates[i].Prove(Variables[i], known);
                    int t = s | (1 << i);
                    double c = cost[s] + rows[s] * step;
                    if (c < cost[t] * (1 - 1e-9))
                    {
                        cost[t] = c;
                        rows[t] = rows[s] * fanout;
                        first[t] = first[s] < 0 ? i : first[s];
                    }
                }
            }
            return first[full];
        }

        /// <summary>One atom at a time: the cheapest step now, then the fewest bindings left.</summary>
        int Greedy(bool[] done, HashSet<Symbol> bound)
        {
            int best = -1;
            (double Step, double Fanout) bestCost = default;
            foreach (int i in Candidates())
            {
                if (done[i]) continue;
                var c = estimates[i].Prove(Variables[i], bound);
                if (best < 0 || c.Step + c.Fanout < (bestCost.Step + bestCost.Fanout) * (1 - 1e-9))
                {
                    best = i;
                    bestCost = c;
                }
            }
            return best;
        }

        /// <summary>The atoms in tie-break order: dynamic first, then as written.</summary>
        IEnumerable<int> Candidates()
        {
            for (int i = 0; i < Atoms.Length; i++)
                if (Dynamic[i]) yield return i;
            for (int i = 0; i < Atoms.Length; i++)
                if (!Dynamic[i]) yield return i;
        }
    }

    public static bool IsDynamic(object atom, StaticAnalysis statics) =>
        atom is Cons { Car: Symbol predicate } && !statics.IsStatic(predicate);
}

/// <summary>
/// What <see cref="JoinOrder"/> estimates of one atom: its predicate's fact count and, per argument, whether it is a
/// constant, the variable there, and the distinct values the facts have at that position.
/// </summary>
internal sealed record Estimate(double Count, object[] Arguments, double[] Distinct, bool Indexed = false)
{
    /// <summary>The cost per binding of proving the atom with <paramref name="bound"/> variables, and the bindings per binding it leaves.</summary>
    public (double Step, double Fanout) Prove(Symbol[] variables, HashSet<Symbol> bound)
    {
        bool ground = true;
        foreach (var v in variables)
            if (!bound.Contains(v)) { ground = false; break; }
        double fanout = Count, read = Count;
        for (int p = 0; p < Arguments.Length; p++)
            if (Fixed(Arguments[p], bound))
            {
                fanout /= Distinct[p];
                read = Math.Min(read, Count / Distinct[p]);
            }
        if (ground) return (1, Math.Min(1, fanout));
        return (1 + (Indexed ? read : Count), fanout);
    }

    static bool Fixed(object argument, HashSet<Symbol> bound) => argument switch
    {
        Symbol { IsVariable: true } v => bound.Contains(v),
        Cons c => JoinOrder.Variables(c).All(bound.Contains),
        _ => true,
    };
}

/// <summary>
/// The fact counts <see cref="JoinOrder"/> reads: per predicate, how many facts a state has and how many distinct
/// values each argument position takes. Taken once from the state the search starts in; the static predicates never
/// change, and the dynamic ones change little in a step. A predicate defined by an axiom, or any predicate in
/// <see cref="Uniform"/>, gets <see cref="UnknownCount"/> facts with <see cref="UnknownDistinct"/> values per position.
/// </summary>
internal sealed class JoinStats
{
    const double UnknownCount = 100, UnknownDistinct = 10;

    readonly Dictionary<Symbol, (int Count, int[] Distinct)>? table;
    readonly bool indexed;

    JoinStats(Dictionary<Symbol, (int, int[])>? table, bool indexed = false)
    {
        this.table = table;
        this.indexed = indexed;
    }

    /// <summary>The same fact counts, costed for <see cref="IndexedJoin"/>'s argument index instead of a scan (ADR-032).</summary>
    public JoinStats Indexed() => new(table, indexed: true);

    /// <summary>Every predicate alike: then the order is checks, then atoms with more fixed arguments, then the rest.</summary>
    public static JoinStats Uniform { get; } = new(null);

    public static JoinStats Of(MixedState state)
    {
        var values = new Dictionary<Symbol, (int Count, List<HashSet<object>> Positions)>();
        foreach (var atom in state.Atoms())
        {
            if (atom is not Cons { Car: Symbol p } c) continue;
            if (!values.TryGetValue(p, out var entry)) entry = (0, []);
            int i = 0;
            foreach (var argument in Lisp.Iterate(c.Cdr))
            {
                if (entry.Positions.Count == i) entry.Positions.Add(new HashSet<object>(LispEqualComparer.Instance));
                entry.Positions[i++].Add(argument);
            }
            values[p] = (entry.Count + 1, entry.Positions);
        }
        return new JoinStats(values.ToDictionary(e => e.Key, e => (e.Value.Count, e.Value.Positions.Select(h => h.Count).ToArray())));
    }

    public Estimate Of(object atom, StaticAnalysis statics)
    {
        var arguments = atom is Cons c ? Lisp.Iterate(c.Cdr).ToArray() : [];
        var distinct = new double[arguments.Length];
        if (table is null || atom is not Cons { Car: Symbol p } || statics.IsAxiom(p))
        {
            Array.Fill(distinct, UnknownDistinct);
            return new Estimate(UnknownCount, arguments, distinct, indexed);
        }
        if (!table.TryGetValue(p, out var entry)) entry = (0, []);
        for (int i = 0; i < distinct.Length; i++)
            distinct[i] = Math.Max(1, i < entry.Distinct.Length ? entry.Distinct[i] : 1);
        // At least one fact: a dynamic predicate with none at the start gains some during the search, and an order
        // chosen as if it stayed empty would leave the rest of the conjunction unordered.
        return new Estimate(Math.Max(1, entry.Count), arguments, distinct, indexed);
    }
}
