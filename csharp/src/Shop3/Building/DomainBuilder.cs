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
    static readonly Symbol OperatorK = Symbol.Keyword("OPERATOR"), MethodK = Symbol.Keyword("METHOD"), ActionK = Symbol.Keyword("%ACTION"), AxiomK = Symbol.Keyword("-");
    static long lambdaCounter;
    /// <summary>Where <see cref="Types"/> was called: <see cref="Build"/> puts the <c>(:types ...)</c> item here.</summary>
    static readonly object TypesSlot = new();

    readonly Symbol name;
    readonly List<object> options = [];
    readonly List<object> items = [];
    readonly List<(string Name, Delegate Fn)> functions = [];
    readonly List<(Symbol Var, TypeSpec Type, string Where)> typeUses = [];
    TypeHierarchy? hierarchy;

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
    /// Registers the whole type hierarchy (ADR-026): adds the item <c>(:types sub - parent ... root ...)</c>, whose
    /// axioms make an object of a subtype also one of its ancestors. Every type of a typed <see cref="Dsl.Var(string, TypeSpec)"/>
    /// used in this domain must belong to <paramref name="types"/>; <see cref="Build"/> checks it. Call it once.
    /// </summary>
    public DomainBuilder Types(TypeHierarchy types)
    {
        ArgumentNullException.ThrowIfNull(types);
        if (hierarchy is not null) throw new ArgumentException("Types was already called for this domain: register one TypeHierarchy holding every type", nameof(types));
        hierarchy = types;
        items.Add(TypesSlot); // filled in by Build(), so types made after this call get their axioms too
        return this;
    }

    /// <summary>
    /// Adds <paramref name="item"/> and records its typed head variables for <see cref="Build"/>'s check. Only items
    /// actually added are recorded: a call rejected before this point leaves nothing behind.
    /// </summary>
    void AddItem(object item, TaskExpr head, string kind)
    {
        items.Add(item);
        foreach (var (v, t) in head.ParamTypes) typeUses.Add((v, t, $"{kind} {SExprPrinter.Prin1(head.Sexpr)}"));
    }

    /// <summary>
    /// A named C# function for this domain, callable from <c>Call</c>/<c>Invoke</c>/<c>Function</c> like a function
    /// registered on the library. Supported types are those of <see cref="FunctionRegistry.Register(string, Delegate)"/>.
    /// Names of Lisp built-ins (<c>max</c>, <c>+</c>, <c>list</c>, ...) and <c>%LAMBDA-</c> names are rejected: the
    /// evaluator would never call such a function.
    /// </summary>
    public DomainBuilder Function(string name, Delegate fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        var sym = Dsl.ToSymbol(name, "function name");
        if (sym.IsKeyword || Evaluator.IsReservedName(sym.Name))
            throw new ArgumentException($"function name '{name}' is a Lisp built-in or special form; a C# function by that name would never be called", nameof(name));
        if (sym.Name.StartsWith("%LAMBDA-", StringComparison.Ordinal))
            throw new ArgumentException($"function name '{name}' is reserved for builder lambdas", nameof(name));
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
            TypeAtoms.Prepend(pre is { } p ? Dsl.GoalList(p) : Symbol.Nil, head.ParamTypes),
            delete?.Sexpr ?? Symbol.Nil,
            add?.Sexpr ?? Symbol.Nil,
        };
        if (cost is { } c) item.Add(Dsl.Req(c.Sexpr, "cost"));
        AddItem(Lisp.List([.. item]), head, "operator");
        return this;
    }

    /// <summary>
    /// An ActionSchema: an operator of kind <see cref="OperatorKind.Action"/>, shaped like <see cref="Operator"/>. The head
    /// arguments are all variables, the parameters. Types are atoms in <paramref name="pre"/>, e.g. <c>Fact("truck", t)</c>.
    /// The ActionSchema rules (every variable of the effects is a parameter, every parameter is bound by an atom of
    /// <paramref name="pre"/>, no <c>eval</c>/<c>call</c>/... in it) are checked here: a violation throws <see cref="ArgumentException"/>.
    /// </summary>
    public DomainBuilder Action(TaskExpr head, Cond? pre = null, Effects? delete = null, Effects? add = null, Expr? cost = null)
    {
        if (Dsl.Req(head.Sexpr, "action head") is not Cons { Car: Symbol { IsPrimitive: true } })
            throw new ArgumentException($"action head {SExprPrinter.Prin1(head.Sexpr)} must be a primitive task (Task(\"!name\", ...))", nameof(head));
        object preList = TypeAtoms.Prepend(pre is { } p ? Dsl.GoalList(p) : Symbol.Nil, head.ParamTypes);
        object delList = delete?.Sexpr ?? Symbol.Nil, addList = add?.Sexpr ?? Symbol.Nil;
        try
        {
            PddlAction.CheckActionRules(head.Sexpr, preList, delList, addList, cost?.Sexpr);
        }
        catch (PddlAction.RuleViolation e)
        {
            throw new ArgumentException($"action {SExprPrinter.Prin1(head.Sexpr)}: {e.Message}", nameof(head), e);
        }
        var item = new List<object> { ActionK, head.Sexpr, preList, delList, addList };
        if (cost is { } c) item.Add(Dsl.Req(c.Sexpr, "cost"));
        AddItem(Lisp.List([.. item]), head, "action");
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

    /// <summary>
    /// <c>(:method head pre subtasks)</c>: a method with one branch, written without <see cref="Dsl.Branch(Cond, TaskExpr[])"/>.
    /// Several methods for the same task are alternatives tried in order; unlike branches, a later one is not limited to
    /// "when the earlier ones fail", so write that into its <paramref name="precondition"/> when it is meant.
    /// Use <see cref="Dsl.Always"/> for no precondition.
    /// </summary>
    public DomainBuilder Method(TaskExpr head, Cond precondition, params TaskExpr[] subtasks) =>
        AddMethod(null, head, [Dsl.Branch(precondition, subtasks)]);

    /// <summary><c>(:method id head pre subtasks)</c>: as <see cref="Method(TaskExpr, Cond, TaskExpr[])"/>, with an explicit method id.</summary>
    public DomainBuilder Method(string id, TaskExpr head, Cond precondition, params TaskExpr[] subtasks) =>
        Method(id, head, Dsl.Branch(precondition, subtasks));

    DomainBuilder AddMethod(Symbol? id, TaskExpr head, MethodBranchSpec[] branches)
    {
        if (Dsl.Req(head.Sexpr, "method head") is not Cons { Car: Symbol { IsPrimitive: false, IsVariable: false } })
            throw new ArgumentException($"method head {SExprPrinter.Prin1(head.Sexpr)} must be a compound task (a name without '!')", nameof(head));
        if (branches.Length == 0) throw new ArgumentException("a method needs at least one Branch(...)", nameof(branches));
        var item = new List<object> { MethodK };
        if (id is not null) item.Add(id);
        item.Add(head.Sexpr);
        foreach (var b in branches)
        {
            ArgumentNullException.ThrowIfNull(b, nameof(branches));
            if (b.Label is not null) item.Add(b.Label);
            item.Add(TypeAtoms.Prepend(b.Precondition, head.ParamTypes));
            item.Add(b.TaskNet);
        }
        AddItem(Lisp.List([.. item]), head, "method");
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
    /// and validation; errors are <see cref="DomainParseException"/> or <see cref="UnsupportedLispException"/>,
    /// naming the offending operator/method/axiom). C# lambdas are registered in <see cref="Domain.LocalFunctions"/>
    /// under process-unique names <c>%LAMBDA-n</c>, together with the <see cref="Function"/>s; the registry is then
    /// read-only. Expressions are validated against those and <paramref name="functions"/> — pass the library's
    /// <see cref="Shop3Library.Functions"/> when the domain calls functions registered there (as with
    /// <see cref="Shop3Library.LoadFile"/>, unknown functions are rejected now, not at plan time). An exception a
    /// lambda throws while planning (including an argument it cannot take) becomes a
    /// <see cref="ShopEvaluationException"/> naming the lambda's source line and the item it is in. The builder can
    /// be reused; each call returns a new, independent domain.
    /// <para>Limitation: <c>%LAMBDA-n</c> symbols are interned and never released, so building domains with
    /// lambdas in a loop grows the symbol table by one symbol per lambda per build.</para>
    /// </summary>
    public Domain Build(FunctionRegistry? functions = null)
    {
        CheckTypes();
        var current = items
            .Select(i => ReferenceEquals(i, TypesSlot) ? TypeAtoms.TypesItem(hierarchy!) : i)
            .Where(i => i is Cons);
        var lambdas = new Dictionary<LambdaRef, (Symbol Name, string Item)>(ReferenceEqualityComparer.Instance);
        var copied = current.Select(i => NameLambdas(i, lambdas, Describe(i))).ToArray();

        var local = new List<(string Name, LispFunction Fn)>();
        foreach (var (n, f) in this.functions) local.Add((n, Wrap(n, f)));
        foreach (var (l, (s, item)) in lambdas) local.Add((s.Name, WrapLambda(s.Name, l, item)));

        var validation = new FunctionRegistry { Parent = functions };
        foreach (var (n, f) in local) validation.Register(n, f);
        var evaluator = new Evaluator(validation);

        var form = Lisp.List(DefdomainS, new Cons(name, Lisp.List([.. options])), Lisp.List(copied));
        Domain domain;
        try { domain = DomainParser.Parse(form, evaluator); }
        catch (Exception e) when (e is DomainParseException or UnsupportedLispException)
        {
            throw WithItemContext(e, copied, evaluator);
        }
        foreach (var (n, f) in local) domain.LocalFunctions.Register(n, f);
        domain.LocalFunctions.Freeze();
        return domain;
    }

    /// <summary>Every type a typed variable uses belongs to the hierarchy given to <see cref="Types"/> (ADR-026).</summary>
    void CheckTypes()
    {
        var quantified = items.SelectMany(i => TypeAtoms.QuantifierTypesIn(i)
            .Select(q => (q.Var, q.Type, Where: $"{SExprPrinter.Prin1(q.Form.Car).ToLowerInvariant()} {SExprPrinter.Prin1(Lisp.Iterate(q.Form).ElementAt(1))} in {Describe(i)}")));
        foreach (var (v, t, where) in typeUses.Concat(quantified))
        {
            if (hierarchy is null)
                throw new ArgumentException($"{where}: variable {v.Name} has type {t.Name}, but Types(...) was not called for domain {name.Name}");
            if (!hierarchy.Contains(t))
                throw new ArgumentException($"{where}: variable {v.Name} has type {t.Name}, which belongs to another TypeHierarchy than the one given to Types(...)");
        }
    }

    static LispFunction Wrap(string name, Delegate fn)
    {
        var r = new FunctionRegistry();
        r.Register(name, fn);
        r.TryGet(Symbol.Intern(name.ToUpperInvariant()), out var f);
        return f;
    }

    /// <summary>The lambda as a Lisp function whose failures name where it was written and used.</summary>
    static LispFunction WrapLambda(string name, LambdaRef l, string item)
    {
        var inner = Wrap(name, l.Fn);
        return args =>
        {
            try { return inner(args); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                throw new ShopEvaluationException($"C# lambda at {l.Location} (in {item}): {e.Message}", e);
            }
        };
    }

    /// <summary>"operator (!MOVE ?R ?A ?B)", "method (GO ?R ?X)", "axiom (NEAR ?A ?B)".</summary>
    static string Describe(object item)
    {
        var parts = Lisp.Iterate(item).ToList();
        if (parts[0] is Symbol { Name: "TYPES", IsKeyword: true }) return "types item";
        var kind = ReferenceEquals(parts[0], OperatorK) ? "operator" : ReferenceEquals(parts[0], ActionK) ? "action" : ReferenceEquals(parts[0], MethodK) ? "method" : "axiom";
        var head = parts.Skip(1).FirstOrDefault(p => p is Cons) ?? Symbol.Nil;
        return $"{kind} {SExprPrinter.Prin1(head)}";
    }

    /// <summary>
    /// Built items have no source positions, so a parse/validation error is attributed by re-parsing each item on its
    /// own; the first that fails names the item. Errors that need several items (duplicates) keep their message.
    /// </summary>
    static Exception WithItemContext(Exception e, object[] copied, Evaluator evaluator)
    {
        foreach (var item in copied)
        {
            try { DomainParser.Parse(Lisp.List(DefdomainS, Symbol.Intern("PROBE"), Lisp.List(item)), evaluator); }
            catch (Exception probe) when (probe is DomainParseException or UnsupportedLispException)
            {
                var message = $"{probe.Message} (in {Describe(item)})";
                return probe is UnsupportedLispException ? new UnsupportedLispException(message, null, 0) : new DomainParseException(message, null, 0);
            }
        }
        return e;
    }

    /// <summary>A fresh copy of the item with every C# lambda replaced by its <c>%LAMBDA-n</c> symbol.</summary>
    static object NameLambdas(object x, Dictionary<LambdaRef, (Symbol Name, string Item)> names, string item)
    {
        switch (x)
        {
            case LambdaRef l:
                if (!names.TryGetValue(l, out var entry))
                    names[l] = entry = (Symbol.Intern("%LAMBDA-" + Interlocked.Increment(ref lambdaCounter)), item);
                return entry.Name;
            case Cons c:
                var parts = new List<object>();
                object t = c;
                for (; t is Cons n; t = n.Cdr) parts.Add(NameLambdas(n.Car, names, item));
                return Lisp.ListStar([.. parts, NameLambdas(t, names, item)]);
            default:
                return x;
        }
    }
}
