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
    TypeHierarchy? hierarchy;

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
    /// The type hierarchy the objects' types come from (ADR-026); the same one the domain registers. Call it once,
    /// before <see cref="Objects"/>.
    /// </summary>
    public ProblemBuilder Types(TypeHierarchy types)
    {
        ArgumentNullException.ThrowIfNull(types);
        if (hierarchy is not null) throw new ArgumentException("Types was already called for this problem", nameof(types));
        hierarchy = types;
        return this;
    }

    /// <summary>
    /// Registers objects with their (most specific) type: each adds the fact <c>(type obj)</c>, in call order, after
    /// the facts added so far. The domain's <c>(:types ...)</c> axioms make the object one of the ancestor types too.
    /// An object must be a plain symbol, registered once, with a type of the hierarchy given to <see cref="Types"/>;
    /// otherwise this throws at once and adds none of the objects.
    /// </summary>
    public ProblemBuilder Objects(params (Term Obj, TypeSpec Type)[] objects)
    {
        var added = new List<(Symbol Obj, TypeSpec Type)>();
        foreach (var (o, type) in objects)
        {
            var x = Dsl.Req(o.Sexpr, "object");
            if (x is not Symbol { IsKeyword: false, IsVariable: false } obj || Lisp.IsNil(x))
                throw new ArgumentException($"object {SExprPrinter.Prin1(x)} must be a plain symbol (not a number, string, keyword or variable)", nameof(objects));
            if (hierarchy is null)
                throw new ArgumentException($"object {obj.Name}: call Types(...) before Objects(...)", nameof(objects));
            if (type is null)
                throw new ArgumentException($"object {obj.Name} has no type", nameof(objects));
            if (!hierarchy.Contains(type))
                throw new ArgumentException($"object {obj.Name} has type {type.Name}, which belongs to another TypeHierarchy than the one given to Types(...)", nameof(objects));
            if (this.objects.Concat(added).Any(p => ReferenceEquals(p.Obj, obj)))
                throw new ArgumentException($"object {obj.Name} is already registered", nameof(objects));
            added.Add((obj, type));
        }
        foreach (var (obj, type) in added)
        {
            this.objects.Add((obj, type));
            facts.Add(Lisp.List(type.Symbol, obj));
        }
        return this;
    }

    /// <summary>The objects of <paramref name="type"/> or one of its subtypes, in registration order.</summary>
    public IReadOnlyList<Term> ObjectsOf(TypeSpec type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (hierarchy is null || !hierarchy.Contains(type))
            throw new ArgumentException($"type {type.Name} is not in the hierarchy given to Types(...)", nameof(type));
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
