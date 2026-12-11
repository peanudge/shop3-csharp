using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Facts indexed per predicate and per (predicate, argument position, value), for <see cref="IndexedJoin"/> (ADR-033).
/// The static facts are indexed once per <c>Plans</c> call; a node's dynamic facts once per expansion. Lists keep the
/// order the facts were added in, so the join's answers come in a fixed order.
/// </summary>
internal sealed class FactIndex
{
    readonly Dictionary<Symbol, List<object[]>> byPredicate = [];
    readonly Dictionary<(Symbol Predicate, int Position, object Value), List<object[]>> byArgument = new(KeyComparer.Instance);

    static readonly List<object[]> None = [];

    public void Add(Symbol predicate, object[] arguments)
    {
        if (!byPredicate.TryGetValue(predicate, out var all)) byPredicate[predicate] = all = [];
        all.Add(arguments);
        for (int i = 0; i < arguments.Length; i++)
        {
            var key = (predicate, i, arguments[i]);
            if (!byArgument.TryGetValue(key, out var list)) byArgument[key] = list = [];
            list.Add(arguments);
        }
    }

    public List<object[]> All(Symbol predicate) => byPredicate.TryGetValue(predicate, out var all) ? all : None;

    public List<object[]> With(Symbol predicate, int position, object value) =>
        byArgument.TryGetValue((predicate, position, value), out var list) ? list : None;

    /// <summary>A ground atom's predicate and arguments; null when it is not a predicate applied to arguments.</summary>
    public static (Symbol Predicate, object[] Arguments)? Split(object atom) =>
        atom is Cons { Car: Symbol p } c ? (p, Lisp.Iterate(c.Cdr).ToArray()) : null;

    sealed class KeyComparer : IEqualityComparer<(Symbol Predicate, int Position, object Value)>
    {
        public static readonly KeyComparer Instance = new();

        public bool Equals((Symbol Predicate, int Position, object Value) a, (Symbol Predicate, int Position, object Value) b) =>
            ReferenceEquals(a.Predicate, b.Predicate) && a.Position == b.Position && LispEqualComparer.Instance.Equals(a.Value, b.Value);

        public int GetHashCode((Symbol Predicate, int Position, object Value) k) =>
            HashCode.Combine(k.Predicate, k.Position, LispEqualComparer.Instance.GetHashCode(k.Value));
    }
}

/// <summary>
/// A conjunction of positive atoms, compiled to be joined against two <see cref="FactIndex"/>es, one for the static
/// predicates and one for the dynamic (ADR-033): lifted successors prove a precondition's positive atoms this way
/// instead of with the prover. Each atom in turn looks up the facts that have the value of its most selective fixed
/// argument (a constant, or a variable bound by an atom before it), or all its predicate's facts when none is fixed, and
/// binds its free variables from each. The atoms are joined in the order given, a <see cref="JoinOrder"/> costed for an
/// index (<see cref="JoinStats.Indexed"/>). Answers come depth first in fact order, so they are deterministic.
/// <para>
/// Only plain facts compile (<see cref="TryCompile"/>): an atom of an axiom predicate, or an argument that is a list
/// with a variable in it, keeps the conjunction on the prover. Negatives, FORALLs and the full precondition are left to
/// <c>OperatorApplication.Apply</c>, which proves the ground precondition again for each answer, as it did before.
/// </para>
/// </summary>
internal sealed class IndexedJoin
{
    /// <summary>One argument: a constant, or the slot of a variable.</summary>
    readonly record struct Argument(int Slot, object? Constant);

    sealed record Step(Symbol Predicate, bool Static, Argument[] Arguments);

    readonly Step[] steps;
    readonly Symbol[] variables;

    IndexedJoin(Step[] steps, Symbol[] variables)
    {
        this.steps = steps;
        this.variables = variables;
    }

    /// <summary>
    /// <paramref name="ordered"/> (a conjunction's positive atoms, in join order) compiled; null when an atom is not a
    /// plain fact pattern, so the conjunction must be proved by the prover.
    /// </summary>
    public static IndexedJoin? TryCompile(IReadOnlyList<object> ordered, StaticAnalysis statics)
    {
        var slots = new Dictionary<Symbol, int>();
        var steps = new Step[ordered.Count];
        for (int i = 0; i < ordered.Count; i++)
        {
            if (ordered[i] is not Cons { Car: Symbol { IsVariable: false, IsKeyword: false } predicate } atom
                || statics.IsAxiom(predicate))
                return null;
            var arguments = new List<Argument>();
            foreach (var a in Lisp.Iterate(atom.Cdr))
            {
                if (a is Symbol { IsVariable: true } v)
                {
                    if (!slots.TryGetValue(v, out var slot)) slots[v] = slot = slots.Count;
                    arguments.Add(new Argument(slot, null));
                }
                else if (a is Cons && !Unifier.IsGround(a)) return null;
                else arguments.Add(new Argument(-1, a));
            }
            steps[i] = new Step(predicate, statics.IsStatic(predicate), [.. arguments]);
        }
        var variables = new Symbol[slots.Count];
        foreach (var (v, slot) in slots) variables[slot] = v;
        return new IndexedJoin(steps, variables);
    }

    /// <summary>Every binding of the conjunction's variables that the facts satisfy, in join order.</summary>
    public IReadOnlyList<Bindings> Satisfiers(FactIndex statics, FactIndex dynamics)
    {
        var result = new List<Bindings>();
        var values = new object?[variables.Length];
        Join(0);
        return result;

        void Join(int i)
        {
            if (i == steps.Length)
            {
                var b = Bindings.Empty;
                for (int v = variables.Length - 1; v >= 0; v--) b = b.Bind(variables[v], values[v]!);
                result.Add(b);
                return;
            }
            var step = steps[i];
            var index = step.Static ? statics : dynamics;
            var arguments = step.Arguments;

            // The fewest facts: those with the value of the most selective fixed position, else all of them.
            List<object[]>? candidates = null;
            for (int p = 0; p < arguments.Length; p++)
            {
                var value = Fixed(arguments[p], values);
                if (value is null) continue;
                var list = index.With(step.Predicate, p, value);
                if (candidates is null || list.Count < candidates.Count) candidates = list;
                if (candidates.Count == 0) return;
            }
            candidates ??= index.All(step.Predicate);

            Span<int> bound = stackalloc int[arguments.Length];
            foreach (var fact in candidates)
            {
                if (fact.Length != arguments.Length) continue;
                int n = 0;
                bool match = true;
                for (int p = 0; p < arguments.Length && match; p++)
                {
                    var a = arguments[p];
                    var value = a.Slot < 0 ? a.Constant : values[a.Slot];
                    if (value is not null) match = LispEqualComparer.Instance.Equals(value, fact[p]);
                    else
                    {
                        values[a.Slot] = fact[p];
                        bound[n++] = a.Slot;
                    }
                }
                if (match) Join(i + 1);
                for (int k = 0; k < n; k++) values[bound[k]] = null;
            }
        }
    }

    static object? Fixed(Argument a, object?[] values) => a.Slot < 0 ? a.Constant : values[a.Slot];
}
