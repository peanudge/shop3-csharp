using Shop3.Model;
using Shop3.Syntax;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which predicates never change while planning? No operator deletes or adds them, and no axiom over a changing
/// predicate defines them. The classical solver treats them as PDDL types: they are fixed once, before the search.
/// </summary>
internal sealed class StaticAnalysis
{
    static readonly Symbol Forall = Symbol.Intern("FORALL"), Fail = Symbol.Intern("FAIL"),
        Protection = Symbol.Keyword("PROTECTION");

    /// <summary>Words that combine or wrap formulas; what follows them is not a predicate of its own.</summary>
    static readonly HashSet<Symbol> Connectives = new[]
    {
        "AND", "OR", "NOT", "IMPLY", "FORALL", "EXISTS", "SETOF", "BAGOF", "CALL", "EVAL", "ASSIGN", "ASSIGN*", "ENFORCE", "%CUT%",
    }.Select(Symbol.Intern).Concat([Symbol.Keyword("EXTERNAL"), Symbol.Keyword("FIRST"),
        Symbol.Keyword("SORT-BY"), Symbol.Keyword("RANDOM")]).ToHashSet();

    /// <summary>Symbols whose meaning is not monotone in the state: a bigger state can make the formula false.</summary>
    static readonly HashSet<Symbol> NonMonotone = new[]
    {
        "NOT", "IMPLY", "FORALL", "SETOF", "BAGOF", "%CUT%", "SORT-BY",
    }.Select(Symbol.Intern).Concat([Symbol.Keyword("FIRST"), Symbol.Keyword("RANDOM"), Symbol.Keyword("SORT-BY")]).ToHashSet();

    readonly HashSet<Symbol> effectPredicates = [];
    readonly HashSet<Symbol> axiomPredicates;
    readonly HashSet<Symbol> staticAxioms = [];

    /// <summary>
    /// True when some operator adds or deletes through a variable, as in <c>(:operator (!!assert ?g) () () ?g)</c>:
    /// it can change any predicate, so no predicate is fixed.
    /// </summary>
    bool variableEffects;

    StaticAnalysis(Domain domain)
    {
        foreach (var op in domain.Operators.Values)
        {
            CollectEffects(op.Delete);
            CollectEffects(op.Add);
        }
        axiomPredicates = [.. domain.AxiomPredicates];
        if (variableEffects) return;

        // Fixpoint: start from the monotone axioms, drop any that use a changing predicate or a dropped axiom.
        var used = new Dictionary<Symbol, HashSet<Symbol>>();
        foreach (var p in axiomPredicates)
        {
            var bodies = domain.AxiomsFor(p).SelectMany(a => a.Branches).Select(b => b.Body).ToList();
            // An operator that also changes the head makes it dynamic, whatever its body says.
            if (effectPredicates.Contains(p) || !bodies.All(IsMonotone)) continue;
            var preds = new HashSet<Symbol>();
            foreach (var body in bodies) Predicates(body, preds);
            used[p] = preds;
            staticAxioms.Add(p);
        }
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (var p in staticAxioms.ToList())
                if (used[p].Any(q => effectPredicates.Contains(q) || (axiomPredicates.Contains(q) && !staticAxioms.Contains(q))))
                {
                    staticAxioms.Remove(p);
                    changed = true;
                }
        }
    }

    public static StaticAnalysis Of(Domain domain) => new(domain);

    /// <summary>True when no operator changes the predicate and it is not the head of a dynamic axiom.</summary>
    public bool IsStatic(Symbol predicate) =>
        !variableEffects && !effectPredicates.Contains(predicate) && (!axiomPredicates.Contains(predicate) || staticAxioms.Contains(predicate));

    /// <summary>True when the predicate is an axiom head whose every branch is monotone and uses only static predicates.</summary>
    public bool IsStaticAxiom(Symbol predicate) => staticAxioms.Contains(predicate);

    /// <summary>True when the predicate is the head of any axiom, static or not.</summary>
    public bool IsAxiom(Symbol predicate) => axiomPredicates.Contains(predicate);

    void CollectEffects(object effects)
    {
        if (effects is Symbol { IsVariable: true }) { variableEffects = true; return; }
        foreach (var e in Lisp.Iterate(effects))
        {
            if (e is Symbol { IsVariable: true }) { variableEffects = true; continue; }
            if (ReferenceEquals(e, Fail) || e is not Cons c || ReferenceEquals(c.Car, Protection)) continue;
            if (ReferenceEquals(c.Car, Forall))
            {
                var parts = Lisp.Iterate(c).ToList();
                if (parts.Count > 3) CollectEffects(parts[3]);
            }
            else if (c.Car is Symbol { IsVariable: true }) variableEffects = true;
            else if (c.Car is Symbol s) effectPredicates.Add(s);
        }
    }

    static void Predicates(object formula, HashSet<Symbol> result)
    {
        if (formula is not Cons c) return;
        if (c.Car is Symbol s)
        {
            if (!Connectives.Contains(s)) { result.Add(s); return; }
            foreach (var g in Lisp.Iterate(c.Cdr)) Predicates(g, result);
            return;
        }
        foreach (var g in Lisp.Iterate(formula)) Predicates(g, result);
    }

    /// <summary>
    /// Conservatively, whether <paramref name="formula"/> can only become true, never false, when atoms are added:
    /// false when any non-monotone symbol appears anywhere in it.
    /// </summary>
    static bool IsMonotone(object formula) => formula switch
    {
        Symbol s => !NonMonotone.Contains(s),
        Cons c => IsMonotone(c.Car) && IsMonotone(c.Cdr),
        _ => true,
    };
}
