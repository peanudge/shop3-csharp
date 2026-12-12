using Shop3.Model;
using Shop3.Syntax;

namespace Shop3.State;

/// <summary>
/// Which predicates can change while a domain plans (ADR-041)? The fluent predicates are those some operator deletes
/// or adds, inside a FORALL effect too; every other predicate keeps the atoms the problem starts with. An operator
/// that deletes or adds through a variable (<c>(:operator (!!assert ?g) () () ?g)</c>) can change any predicate, and
/// then every predicate is fluent (<see cref="All"/>). Protections are not atoms and are not counted.
/// </summary>
internal sealed class FluentPredicates
{
    static readonly Symbol Forall = Symbol.Intern("FORALL"), Fail = Symbol.Intern("FAIL"), Protection = Symbol.Keyword("PROTECTION");

    readonly HashSet<object> predicates = new(LispEqualComparer.Instance);

    /// <summary>True when some operator deletes or adds through a variable: every predicate is fluent.</summary>
    public bool All { get; private set; }

    FluentPredicates(Domain domain)
    {
        foreach (var op in domain.Operators.Values)
        {
            Collect(op.Delete);
            Collect(op.Add);
        }
    }

    /// <summary>The fluent predicates of <paramref name="domain"/>'s operators.</summary>
    public static FluentPredicates Of(Domain domain) => new(domain);

    /// <summary>True when an atom of <paramref name="predicate"/> can be deleted or added while planning.</summary>
    public bool Contains(object predicate) => All || predicates.Contains(predicate);

    void Collect(object effects)
    {
        if (effects is Symbol { IsVariable: true }) { All = true; return; }
        foreach (var e in Lisp.Iterate(effects))
        {
            if (e is Symbol { IsVariable: true }) { All = true; continue; }
            if (ReferenceEquals(e, Fail) || e is not Cons c || ReferenceEquals(c.Car, Protection)) continue;
            if (ReferenceEquals(c.Car, Forall))
            {
                var parts = Lisp.Iterate(c).ToList();
                if (parts.Count > 3) Collect(parts[3]);
            }
            else if (c.Car is Symbol { IsVariable: true }) All = true;
            else predicates.Add(c.Car);
        }
    }
}
