using Shop3.Model;
using Shop3.Parsing;
using Shop3.Syntax;

namespace Shop3.Building;

/// <summary>
/// Defines a problem in C#: the analogue of <c>(defproblem name domain (facts...) (tasks...))</c>.
/// <code>
/// var problem = new ProblemBuilder("move-plate", "lab")
///     .Facts(Fact("at", "plate1", "shelf"), Fact("robot-at", "r1", "home"))
///     .Tasks(Task("move-labware", "plate1", "reader"))
///     .Build();
/// </code>
/// </summary>
public sealed class ProblemBuilder
{
    readonly Symbol name;
    readonly string domainName;
    readonly List<object> facts = [];
    readonly List<object> tasks = [];
    readonly List<(Symbol Obj, TypeSpec Type)> objects = [];
    TypeHierarchy? hierarchy; // taken from the first registered object's type

    /// <summary>
    /// Starts a problem. <paramref name="domainName"/> is the domain it is solved in; empty means the domain added
    /// to the library last (as for a <c>defproblem</c> without a domain).
    /// </summary>
    public ProblemBuilder(string name, string domainName)
    {
        this.name = Dsl.ToSymbol(name, "problem name");
        ArgumentNullException.ThrowIfNull(domainName);
        this.domainName = domainName.Length == 0 ? "" : Dsl.ToSymbol(domainName, "domain name").Name;
    }

    /// <summary>Adds initial-state atoms (in order; repeated calls append).</summary>
    public ProblemBuilder Facts(params Atom[] atoms)
    {
        foreach (var a in atoms) facts.Add(NoLambda(Dsl.Req(a.Sexpr, "fact"), "facts"));
        return this;
    }

    /// <summary>
    /// Registers objects with their (most specific) type (ADR-026): each adds the fact <c>(type obj)</c>, in call
    /// order, after the facts added so far. The types are the domain's: the problem registers no hierarchy, it takes
    /// it from the types (<see cref="TypeSpec.Hierarchy"/>), and every object of one problem must use the same one.
    /// The domain's <c>(:types ...)</c> axioms make the object one of the ancestor types too. An object must be a
    /// plain symbol, registered once, with a non-null type; otherwise this throws at once and adds none of the objects.
    /// </summary>
    public ProblemBuilder Objects(params (Term Obj, TypeSpec Type)[] objects)
    {
        var added = new List<(Symbol Obj, TypeSpec Type)>();
        var h = hierarchy;
        foreach (var (o, type) in objects)
        {
            var x = Dsl.Req(o.Sexpr, "object");
            if (x is not Symbol { IsKeyword: false, IsVariable: false } obj || Lisp.IsNil(x))
                throw new ArgumentException($"object {SExprPrinter.Prin1(x)} must be a plain symbol (not a number, string, keyword or variable)", nameof(objects));
            if (type is null)
                throw new ArgumentException($"object {obj.Name} has no type", nameof(objects));
            h ??= type.Hierarchy;
            if (!h.Contains(type))
                throw new ArgumentException($"object {obj.Name} has type {type.Name}, from another TypeHierarchy than the problem's other objects", nameof(objects));
            if (this.objects.Concat(added).Any(p => ReferenceEquals(p.Obj, obj)))
                throw new ArgumentException($"object {obj.Name} is already registered", nameof(objects));
            added.Add((obj, type));
        }
        hierarchy = h;
        foreach (var (obj, type) in added)
        {
            this.objects.Add((obj, type));
            facts.Add(Lisp.List(type.Symbol, obj));
        }
        return this;
    }

    /// <summary>The objects of <paramref name="type"/> or one of its subtypes, in registration order (none before any is registered).</summary>
    public IReadOnlyList<Term> ObjectsOf(TypeSpec type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (hierarchy is null) return [];
        if (!hierarchy.Contains(type))
            throw new ArgumentException($"type {type.Name} is from another TypeHierarchy than the problem's objects", nameof(type));
        return [.. objects.Where(p => p.Type.IsUnder(type)).Select(p => new Term(p.Obj))];
    }

    /// <summary>Adds top-level tasks, done in order; a single <c>Ordered</c>/<c>Unordered</c> net is used as the whole task list.</summary>
    public ProblemBuilder Tasks(params TaskExpr[] taskList)
    {
        foreach (var t in taskList) tasks.Add(NoLambda(Dsl.Req(t.Sexpr, "task"), "tasks"));
        return this;
    }

    /// <summary>Problems are data: a C# lambda (Fn/Test) has no domain to be registered in, so it is rejected.</summary>
    static object NoLambda(object x, string where)
    {
        for (object t = x; ; )
        {
            if (t is LambdaRef) throw new ArgumentException($"C# lambdas (Fn, Test, Function) cannot be used in problem {where}; compute the value in C# and pass it as a term");
            if (t is not Cons c) return x;
            NoLambda(c.Car, where);
            t = c.Cdr;
        }
    }

    /// <summary>Builds the problem, normalizing the task list as <c>defproblem</c> does.</summary>
    public Problem Build()
    {
        object net = tasks.Count == 1 && tasks[0] is Cons { Car: Symbol { IsKeyword: true, Name: "ORDERED" or "UNORDERED" } }
            ? tasks[0]
            : Lisp.List([.. tasks]);
        return new Problem(name.Name, domainName, [.. facts], TaskNet.Normalize(net));
    }
}
