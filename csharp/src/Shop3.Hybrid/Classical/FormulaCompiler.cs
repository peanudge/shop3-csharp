using Shop3.Syntax;

namespace Shop3.Hybrid.Classical;

/// <summary>A forall whose bounds are static: grounded once, it becomes a fixed set of conjunctions.</summary>
internal sealed record StaticForall(object Vars, object Bounds, LiftedConjunction Body);

/// <summary>Atoms that must all hold. Atoms may still contain variables; grounding binds them later.</summary>
internal sealed record LiftedConjunction(
    IReadOnlyList<object> Positive, IReadOnlyList<object> Negative, IReadOnlyList<StaticForall> Foralls)
{
    public static readonly LiftedConjunction Empty = new([], [], []);

    internal LiftedConjunction And(LiftedConjunction other) => new(
        [.. Positive, .. other.Positive], [.. Negative, .. other.Negative], [.. Foralls, .. other.Foralls]);
}

/// <summary>
/// Can this formula be written as "one of several lists of atoms"? Turns a precondition or goal into lifted DNF,
/// or says no when it uses something the classical solver cannot ground.
/// </summary>
internal static class FormulaCompiler
{
    static readonly Symbol And = Symbol.Intern("AND"), Or = Symbol.Intern("OR"), Not = Symbol.Intern("NOT"),
        Forall = Symbol.Intern("FORALL"), Exists = Symbol.Intern("EXISTS");

    static readonly HashSet<Symbol> Rejected = new[]
    {
        "EVAL", "CALL", "ASSIGN", "ASSIGN*", "SETOF", "BAGOF", "ENFORCE", "IMPLY", "%CUT%", "SORT-BY",
    }.Select(Symbol.Intern).Concat([Symbol.Keyword("EXTERNAL"), Symbol.Keyword("FIRST"),
        Symbol.Keyword("SORT-BY"), Symbol.Keyword("RANDOM")]).ToHashSet();

    sealed class TooBig : Exception;

    /// <summary>
    /// Hands out new variables for exists variables. Uninterned, as <c>Unifier.Fresh</c> makes them: distinct from every
    /// symbol a user formula contains, whatever its name, and kept out of the process-wide intern table.
    /// </summary>
    sealed class Fresh
    {
        int count;
        public Symbol Next(Symbol v) => Symbol.MakeUninterned($"{v.Name}~{++count}");
    }

    static object Rename(object x, Dictionary<Symbol, Symbol> map) => x switch
    {
        Symbol s when map.TryGetValue(s, out var r) => r,
        Cons c => new Cons(Rename(c.Car, map), Rename(c.Cdr, map)),
        _ => x,
    };

    static IEnumerable<Symbol> VariablesOf(object x) => x switch
    {
        Symbol { IsVariable: true } s => [s],
        Cons c => VariablesOf(c.Car).Concat(VariablesOf(c.Cdr)),
        _ => [],
    };

    /// <summary>
    /// A conjunction, with the variables that must already be bound when the prover reaches it. The prover proves NOT
    /// left to right as negation as failure, with only the bindings made so far: a variable of a negative atom that
    /// no earlier positive atom binds would be read as "no value at all", not "this value". So every variable of a
    /// negative atom must be bound before it, by the caller (an operator's head) or by an earlier positive atom.
    /// </summary>
    sealed record Part(LiftedConjunction Conjunction, IReadOnlySet<Symbol> Needs)
    {
        public static readonly Part Empty = new(LiftedConjunction.Empty, new HashSet<Symbol>());

        /// <summary>This part, then <paramref name="next"/>: this part's positive atoms bind some of what it needs.</summary>
        public Part Then(Part next)
        {
            var needs = new HashSet<Symbol>(Needs);
            var binds = Conjunction.Positive.SelectMany(VariablesOf).ToHashSet();
            needs.UnionWith(next.Needs.Where(v => !binds.Contains(v)));
            return new(Conjunction.And(next.Conjunction), needs);
        }
    }

    /// <summary>
    /// The formula as lifted DNF, or false when it cannot be grounded. <paramref name="bound"/>: variables bound before
    /// the formula is proved (an operator's head variables, which the task binds); none for a goal.
    /// </summary>
    public static bool TryToDnf(object formula, StaticAnalysis statics, out IReadOnlyList<LiftedConjunction> dnf,
        IReadOnlySet<Symbol>? bound = null) =>
        TryToDnf(formula, statics, out dnf, out _, bound);

    /// <summary>
    /// As above; <paramref name="tooLarge"/> tells a formula whose DNF exceeds
    /// <see cref="ClassicalLimits.MaxGoalConjunctions"/> from one that cannot be grounded at all.
    /// </summary>
    public static bool TryToDnf(object formula, StaticAnalysis statics, out IReadOnlyList<LiftedConjunction> dnf,
        out bool tooLarge, IReadOnlySet<Symbol>? bound = null)
    {
        tooLarge = false;
        try
        {
            var result = Compile(formula, statics, new Fresh());
            if (result is not null && result.All(p => p.Needs.All(v => bound?.Contains(v) == true)))
            {
                dnf = [.. result.Select(p => p.Conjunction)];
                return true;
            }
        }
        catch (TooBig) { tooLarge = true; }
        dnf = [];
        return false;
    }

    static List<Part>? Compile(object formula, StaticAnalysis statics, Fresh fresh)
    {
        if (Lisp.IsNil(formula)) return [Part.Empty];
        if (formula is not Cons c) return null;
        if (Lisp.IsList(c.Car)) return CompileAnd(c, statics, fresh); // a list of goals is an implicit AND
        if (c.Car is not Symbol s) return null;
        if (ReferenceEquals(s, And)) return CompileAnd(c.Cdr, statics, fresh);
        if (ReferenceEquals(s, Or))
        {
            var all = new List<Part>();
            foreach (var g in Lisp.Iterate(c.Cdr))
            {
                var part = Compile(g, statics, fresh);
                if (part is null) return null;
                all.AddRange(part);
                if (all.Count > ClassicalLimits.MaxGoalConjunctions) throw new TooBig();
            }
            return all;
        }
        if (ReferenceEquals(s, Not))
        {
            var parts = Lisp.Iterate(c).ToList();
            if (parts.Count != 2 || !IsGroundableAtom(parts[1], statics)) return null;
            return [new(new([], [parts[1]], []), VariablesOf(parts[1]).ToHashSet())];
        }
        if (ReferenceEquals(s, Exists))
        {
            // (exists vars conditions) or (exists vars bounds conditions): the variables just stay free.
            var parts = Lisp.Iterate(c).ToList();
            if (parts.Count is not (3 or 4)) return null;
            // Each exists is local: its variables get fresh names, so sibling exists never share them.
            var map = Lisp.Iterate(parts[1]).OfType<Symbol>().Where(v => v.IsVariable)
                .ToDictionary(v => v, v => fresh.Next(v));
            var conditions = parts.Skip(2).Select(x => Rename(x, map)).ToArray();
            return CompileAnd(Lisp.List(conditions), statics, fresh);
        }
        if (ReferenceEquals(s, Forall)) return CompileForall(c, statics, fresh);
        if (Rejected.Contains(s)) return null;
        return IsGroundableAtom(c, statics) ? [new(new([c], [], []), new HashSet<Symbol>())] : null;
    }

    /// <summary>Distributes in source order, so each conjunction keeps its literals in the order the prover meets them.</summary>
    static List<Part>? CompileAnd(object goals, StaticAnalysis statics, Fresh fresh)
    {
        var acc = new List<Part> { Part.Empty };
        foreach (var g in Lisp.Iterate(goals))
        {
            var part = Compile(g, statics, fresh);
            if (part is null) return null;
            if ((long)acc.Count * part.Count > ClassicalLimits.MaxGoalConjunctions) throw new TooBig();
            acc = [.. acc.SelectMany(a => part.Select(a.Then))];
        }
        return acc;
    }

    static List<Part>? CompileForall(Cons c, StaticAnalysis statics, Fresh fresh)
    {
        var parts = Lisp.Iterate(c).ToList();
        if (parts.Count != 4) return null;
        var bounds = Compile(parts[2], statics, fresh);
        if (bounds is not [{ Conjunction: { Negative: [], Foralls: [] } b }] || !b.Positive.All(a => IsStaticAtom(a, statics)))
            return null;
        var body = Compile(parts[3], statics, fresh);
        if (body is not [var one]) return null;
        // The body is proved once per binding of the forall variables and the bounds: what it still needs, the
        // literals before the forall must bind.
        var bound = Lisp.Iterate(parts[1]).OfType<Symbol>().Where(v => v.IsVariable).ToHashSet();
        foreach (var a in b.Positive) bound.UnionWith(VariablesOf(a));
        var needs = one.Needs.Where(v => !bound.Contains(v)).ToHashSet();
        return [new(new([], [], [new StaticForall(parts[1], parts[2], one.Conjunction)]), needs)];
    }

    static bool IsStaticAtom(object atom, StaticAnalysis statics) =>
        atom is Cons { Car: Symbol p } && (statics.IsStaticAxiom(p) || (!statics.IsAxiom(p) && statics.IsStatic(p)));

    /// <summary>A plain atom, or an atom of a static axiom. An atom of a dynamic axiom cannot be grounded.</summary>
    static bool IsGroundableAtom(object atom, StaticAnalysis statics) =>
        atom is Cons { Car: Symbol { IsVariable: false } p } && !Rejected.Contains(p) && !ReferenceEquals(p, And) && !ReferenceEquals(p, Or)
        && !ReferenceEquals(p, Not) && !ReferenceEquals(p, Exists) && !ReferenceEquals(p, Forall)
        && (!statics.IsAxiom(p) || statics.IsStaticAxiom(p));
}
