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
        foreach (var a in atoms) facts.Add(Dsl.Req(a.Sexpr, "fact"));
        return this;
    }

    /// <summary>Adds top-level tasks, done in order; a single <c>Ordered</c>/<c>Unordered</c> net is used as the whole task list.</summary>
    public ProblemBuilder Tasks(params TaskExpr[] taskList)
    {
        foreach (var t in taskList) tasks.Add(Dsl.Req(t.Sexpr, "task"));
        return this;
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
