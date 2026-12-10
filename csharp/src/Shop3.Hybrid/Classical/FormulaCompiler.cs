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

    /// <summary>Hands out variable names that no formula written by a user can contain.</summary>
    sealed class Fresh
    {
        int count;
        public Symbol Next(Symbol v) => Symbol.Intern($"{v.Name}~{++count}");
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
    /// "Not" means no solution exists, so a variable seen only under "not" would be read differently once grounded.
    /// Safe means every variable of a negative atom also occurs in a positive atom (or is already bound).
    /// </summary>
    static bool IsSafe(LiftedConjunction c, IEnumerable<Symbol> alreadyBound)
    {
        var bound = alreadyBound.Concat(c.Positive.SelectMany(VariablesOf)).ToHashSet();
        return c.Negative.All(n => VariablesOf(n).All(bound.Contains));
    }

    public static bool TryToDnf(object formula, StaticAnalysis statics, out IReadOnlyList<LiftedConjunction> dnf)
    {
        try
        {
            var result = Compile(formula, statics, new Fresh());
            if (result is not null && result.All(c => IsSafe(c, []))) { dnf = result; return true; }
        }
        catch (TooBig) { }
        dnf = [];
        return false;
    }

    static List<LiftedConjunction>? Compile(object formula, StaticAnalysis statics, Fresh fresh)
    {
        if (Lisp.IsNil(formula)) return [LiftedConjunction.Empty];
        if (formula is not Cons c) return null;
        if (Lisp.IsList(c.Car)) return CompileAnd(c, statics, fresh); // a list of goals is an implicit AND
        if (c.Car is not Symbol s) return null;
        if (ReferenceEquals(s, And)) return CompileAnd(c.Cdr, statics, fresh);
        if (ReferenceEquals(s, Or))
        {
            var all = new List<LiftedConjunction>();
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
            return [new([], [parts[1]], [])];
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
        return IsGroundableAtom(c, statics) ? [new([c], [], [])] : null;
    }

    static List<LiftedConjunction>? CompileAnd(object goals, StaticAnalysis statics, Fresh fresh)
    {
        var acc = new List<LiftedConjunction> { LiftedConjunction.Empty };
        foreach (var g in Lisp.Iterate(goals))
        {
            var part = Compile(g, statics, fresh);
            if (part is null) return null;
            if ((long)acc.Count * part.Count > ClassicalLimits.MaxGoalConjunctions) throw new TooBig();
            acc = [.. acc.SelectMany(a => part.Select(a.And))];
        }
        return acc;
    }

    static List<LiftedConjunction>? CompileForall(Cons c, StaticAnalysis statics, Fresh fresh)
    {
        var parts = Lisp.Iterate(c).ToList();
        if (parts.Count != 4) return null;
        var bounds = Compile(parts[2], statics, fresh);
        if (bounds is not [{ Negative: [], Foralls: [] } b] || !b.Positive.All(a => IsStaticAtom(a, statics))) return null;
        var body = Compile(parts[3], statics, fresh);
        if (body is not [var one]) return null;
        var bound = Lisp.Iterate(parts[1]).OfType<Symbol>().Where(v => v.IsVariable).ToHashSet();
        foreach (var a in b.Positive) bound.UnionWith(VariablesOf(a));
        if (!IsSafe(one, bound)) return null;
        return [new([], [], [new StaticForall(parts[1], parts[2], one)])];
    }

    static bool IsStaticAtom(object atom, StaticAnalysis statics) =>
        atom is Cons { Car: Symbol p } && (statics.IsStaticAxiom(p) || (!statics.IsAxiom(p) && statics.IsStatic(p)));

    /// <summary>A plain atom, or an atom of a static axiom. An atom of a dynamic axiom cannot be grounded.</summary>
    static bool IsGroundableAtom(object atom, StaticAnalysis statics) =>
        atom is Cons { Car: Symbol { IsVariable: false } p } && !Rejected.Contains(p) && !ReferenceEquals(p, And) && !ReferenceEquals(p, Or)
        && !ReferenceEquals(p, Not) && !ReferenceEquals(p, Exists) && !ReferenceEquals(p, Forall)
        && (!statics.IsAxiom(p) || statics.IsStaticAxiom(p));
}
