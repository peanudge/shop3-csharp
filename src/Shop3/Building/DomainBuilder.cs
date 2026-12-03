using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Parsing;
using Shop3.Syntax;

namespace Shop3.Building;

/// <summary>
/// Defines a domain in C#. <see cref="Build"/> assembles the <c>defdomain</c> S-expression the text would have and
/// runs it through <see cref="DomainParser"/>, so a built domain is normalized and validated exactly like a .lisp one
/// and plans identically. Items keep the order they are added in (it matters: methods are tried in order).
/// <code>
/// var (r, src, dst) = (Var("robot"), Var("src"), Var("dst"));
/// var domain = new DomainBuilder("lab")
///     .Operator(Task("!move", r, src, dst),
///         pre: And(Fact("at", r, src), Fact("connected", src, dst)),
///         delete: [Fact("at", r, src)],
///         add: [Fact("at", r, dst)])
///     .Method(Task("go", r, dst),
///         Branch("there", Fact("at", r, dst)),
///         Branch("step", Fact("at", r, src), Task("!move", r, src, dst)))
///     .Build();
/// </code>
/// </summary>
public sealed class DomainBuilder
{
    static readonly Symbol DefdomainS = Symbol.Intern("DEFDOMAIN");
    static readonly Symbol OperatorK = Symbol.Keyword("OPERATOR"), MethodK = Symbol.Keyword("METHOD"), AxiomK = Symbol.Keyword("-");
    static long lambdaCounter;

    readonly Symbol name;
    readonly List<object> options = [];
    readonly List<object> items = [];
    readonly List<(string Name, Delegate Fn)> functions = [];

    /// <summary>Starts a domain named <paramref name="name"/> (upper-cased, as the reader would).</summary>
    public DomainBuilder(string name)
    {
        this.name = Dsl.ToSymbol(name, "domain name");
        if (this.name.IsKeyword) throw new ArgumentException($"domain name '{name}' must not be a keyword", nameof(name));
    }

    /// <summary>A domain option, e.g. <c>Option(":unique-method-names", "t")</c> (the text <c>(defdomain (name :key value) ...)</c>).</summary>
    public DomainBuilder Option(string keyword, Term value)
    {
        var k = Dsl.ToSymbol(keyword, "option");
        if (!k.IsKeyword) throw new ArgumentException($"option '{keyword}' must be a keyword (start with ':')", nameof(keyword));
        options.Add(k);
        options.Add(Dsl.Req(value.Sexpr, "option value"));
        return this;
    }

    /// <summary>
    /// A named C# function for this domain, callable from <c>Call</c>/<c>Invoke</c>/<c>Function</c> like a function
    /// registered on the library. Supported types are those of <see cref="FunctionRegistry.Register(string, Delegate)"/>.
    /// </summary>
    public DomainBuilder Function(string name, Delegate fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        Dsl.ToSymbol(name, "function name");
        new FunctionRegistry().Register(name, fn); // check the signature now
        functions.Add((name, fn));
        return this;
    }

    /// <summary>
    /// <c>(:operator head pre delete add [cost])</c>. The head must be a primitive task (name starting with <c>!</c>).
    /// Omitted lists are empty; an omitted cost is SHOP3's default <c>1.0</c> (single-float).
    /// </summary>
    public DomainBuilder Operator(TaskExpr head, Cond? pre = null, Effects? delete = null, Effects? add = null, Expr? cost = null)
    {
        if (Dsl.Req(head.Sexpr, "operator head") is not Cons { Car: Symbol { IsPrimitive: true } })
            throw new ArgumentException($"operator head {SExprPrinter.Prin1(head.Sexpr)} must be a primitive task (Task(\"!name\", ...))", nameof(head));
        var item = new List<object>
        {
            OperatorK, head.Sexpr,
            pre is { } p ? Dsl.GoalList(p) : Symbol.Nil,
            delete?.Sexpr ?? Symbol.Nil,
            add?.Sexpr ?? Symbol.Nil,
        };
        if (cost is { } c) item.Add(Dsl.Req(c.Sexpr, "cost"));
        items.Add(Lisp.List([.. item]));
        return this;
    }

    /// <summary><c>(:method head branches...)</c>: ways to accomplish a compound task, tried in order.</summary>
    public DomainBuilder Method(TaskExpr head, params MethodBranchSpec[] branches) => AddMethod(null, head, branches);

    /// <summary><c>(:method id head branches...)</c>: as <see cref="Method(TaskExpr, MethodBranchSpec[])"/>, with an explicit method id.</summary>
    public DomainBuilder Method(string id, TaskExpr head, params MethodBranchSpec[] branches)
    {
        var s = Dsl.ToSymbol(id, "method id");
        if (s.IsKeyword || Lisp.IsNil(s)) throw new ArgumentException($"method id '{id}' must be a plain symbol", nameof(id));
        return AddMethod(s, head, branches);
    }

    DomainBuilder AddMethod(Symbol? id, TaskExpr head, MethodBranchSpec[] branches)
    {
        if (Dsl.Req(head.Sexpr, "method head") is not Cons { Car: Symbol { IsKeyword: false, IsPrimitive: false, IsVariable: false } })
            throw new ArgumentException($"method head {SExprPrinter.Prin1(head.Sexpr)} must be a compound task (a name without '!')", nameof(head));
        if (branches.Length == 0) throw new ArgumentException("a method needs at least one Branch(...)", nameof(branches));
        var item = new List<object> { MethodK };
        if (id is not null) item.Add(id);
        item.Add(head.Sexpr);
        foreach (var b in branches)
        {
            ArgumentNullException.ThrowIfNull(b, nameof(branches));
            if (b.Label is not null) item.Add(b.Label);
            item.Add(b.Precondition);
            item.Add(b.TaskNet);
        }
        items.Add(Lisp.List([.. item]));
        return this;
    }

    /// <summary><c>(:- head branches...)</c>: the head holds if a branch body holds (branches tried in order, first success wins).</summary>
    public DomainBuilder Axiom(Atom head, params AxiomBranchSpec[] branches)
    {
        Dsl.Req(head.Sexpr, "axiom head");
        if (branches.Length == 0) throw new ArgumentException("an axiom needs at least one AxiomBranch(...)", nameof(branches));
        var item = new List<object> { AxiomK, head.Sexpr };
        foreach (var b in branches)
        {
            ArgumentNullException.ThrowIfNull(b, nameof(branches));
            if (b.Label is not null) item.Add(b.Label);
            item.Add(b.Body);
        }
        items.Add(Lisp.List([.. item]));
        return this;
    }

    /// <summary>
    /// Builds the domain: the same <see cref="Domain"/> the parser makes from the equivalent text (same normalization
    /// and validation; errors are <see cref="DomainParseException"/>). C# lambdas are registered in
    /// <see cref="Domain.LocalFunctions"/> under process-unique names <c>%LAMBDA-n</c>, together with the
    /// <see cref="Function"/>s. Expressions are validated against those and <paramref name="functions"/> — pass the
    /// library's <see cref="Shop3Library.Functions"/> when the domain calls functions registered there (as with
    /// <see cref="Shop3Library.LoadFile"/>, unknown functions are rejected now, not at plan time). The builder can
    /// be reused; each call returns a new, independent domain.
    /// </summary>
    public Domain Build(FunctionRegistry? functions = null)
    {
        var lambdas = new Dictionary<LambdaRef, Symbol>(ReferenceEqualityComparer.Instance);
        var copied = items.Select(i => NameLambdas(i, lambdas)).ToArray();

        var validation = new FunctionRegistry { Parent = functions };
        foreach (var (n, f) in this.functions) validation.Register(n, f);
        foreach (var (l, s) in lambdas) validation.Register(s.Name, l.Fn);

        var form = Lisp.List(DefdomainS, new Cons(name, Lisp.List([.. options])), Lisp.List(copied));
        var domain = DomainParser.Parse(form, new Evaluator(validation));
        foreach (var (n, f) in this.functions) domain.LocalFunctions.Register(n, f);
        foreach (var (l, s) in lambdas) domain.LocalFunctions.Register(s.Name, l.Fn);
        return domain;
    }

    /// <summary>A fresh copy of the item with every C# lambda replaced by its <c>%LAMBDA-n</c> symbol.</summary>
    static object NameLambdas(object x, Dictionary<LambdaRef, Symbol> names)
    {
        switch (x)
        {
            case LambdaRef l:
                if (!names.TryGetValue(l, out var s))
                    names[l] = s = Symbol.Intern("%LAMBDA-" + Interlocked.Increment(ref lambdaCounter));
                return s;
            case Cons c:
                var parts = new List<object>();
                object t = c;
                for (; t is Cons n; t = n.Cdr) parts.Add(NameLambdas(n.Car, names));
                return Lisp.ListStar([.. parts, NameLambdas(t, names)]);
            default:
                return x;
        }
    }
}
