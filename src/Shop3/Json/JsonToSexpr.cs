using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Shop3.Building;
using Shop3.Syntax;

namespace Shop3.Json;

/// <summary>
/// Converts a schema-valid JSON domain or problem document into the SHOP3 S-expression that <c>defdomain</c> /
/// <c>defproblem</c> text would read as (spec §4), mirroring the C# builder (<see cref="Dsl"/>,
/// <see cref="DomainBuilder"/>, <see cref="ProblemBuilder"/>). The input is assumed to have passed the schema; the
/// only errors raised here are those the schema cannot see — unreadable <c>lisp</c> text and decimals outside the
/// single-float range — as <see cref="JsonFormatException"/> at the node's JSON path.
/// </summary>
internal static class JsonToSexpr
{
    static readonly Symbol
        DefdomainS = Symbol.Intern("DEFDOMAIN"), DefproblemS = Symbol.Intern("DEFPROBLEM"),
        OperatorK = Symbol.Keyword("OPERATOR"), MethodK = Symbol.Keyword("METHOD"), AxiomK = Symbol.Keyword("-"),
        AndS = Symbol.Intern("AND"), OrS = Symbol.Intern("OR"), NotS = Symbol.Intern("NOT"), ImplyS = Symbol.Intern("IMPLY"),
        ForallS = Symbol.Intern("FORALL"), ExistsS = Symbol.Intern("EXISTS"), SetofS = Symbol.Intern("SETOF"),
        BagofS = Symbol.Intern("BAGOF"), AssignS = Symbol.Intern("ASSIGN"), AssignStarS = Symbol.Intern("ASSIGN*"),
        CallS = Symbol.Intern("CALL"), EvalS = Symbol.Intern("EVAL"), EnforceS = Symbol.Intern("ENFORCE"),
        QuoteS = Symbol.Intern("QUOTE"), FunctionS = Symbol.Intern("FUNCTION"), GreaterS = Symbol.Intern(">"),
        FirstK = Symbol.Keyword("FIRST"), SortByK = Symbol.Keyword("SORT-BY"), RandomK = Symbol.Keyword("RANDOM"),
        ExternalK = Symbol.Keyword("EXTERNAL"), OrderedK = Symbol.Keyword("ORDERED"), UnorderedK = Symbol.Keyword("UNORDERED"),
        ImmediateK = Symbol.Keyword("IMMEDIATE"), ProtectionK = Symbol.Keyword("PROTECTION"), DomainK = Symbol.Keyword("DOMAIN");

    static readonly float DefaultCost = 1.0f;

    // ---- documents ----

    /// <summary><c>(DEFDOMAIN (name opts...) (items...))</c>: operators, then methods, then axioms (§4.7).</summary>
    public static object Domain(JsonNode doc)
    {
        var o = doc.AsObject();
        var header = new List<object> { Name(o["domain"]!) };
        if (o["options"] is JsonObject options)
            foreach (var (key, value) in options)
            {
                header.Add(Symbolize(key, () => JsonDoc.Child(PathOf(options), key)));
                header.Add(Term(value!));
            }

        var items = new List<object>();
        foreach (var op in Items(o["operators"])) items.Add(Operator(op.AsObject()));
        foreach (var m in Items(o["methods"])) items.Add(Method(m.AsObject()));
        foreach (var a in Items(o["axioms"])) items.Add(Axiom(a.AsObject()));
        return Lisp.List(DefdomainS, Lisp.List([.. header]), Lisp.List([.. items]));
    }

    /// <summary>
    /// <c>(DEFPROBLEM name [domain] (facts...) tasks)</c>; the domain is left out when absent (§4.8). With a domain and
    /// no tasks the form is <c>(DEFPROBLEM (name :domain d) (facts...) NIL)</c>: <c>defproblem</c> reads a NIL fourth
    /// argument as absent, so <c>(defproblem p d facts nil)</c> would misplace the domain.
    /// </summary>
    public static object Problem(JsonNode doc)
    {
        var o = doc.AsObject();
        var name = Name(o["problem"]!);
        var facts = Lisp.List([.. Items(o["facts"]).Select(Atom)]);
        var tasks = o["tasks"] is { } t ? Net(t) : Symbol.Nil;
        if (o["domain"] is not { } domain) return Lisp.List(DefproblemS, name, facts, tasks);
        return Lisp.IsNil(tasks)
            ? Lisp.List(DefproblemS, Lisp.List(name, DomainK, Name(domain)), facts, tasks)
            : Lisp.List(DefproblemS, name, Name(domain), facts, tasks);
    }

    static object Operator(JsonObject op) => Lisp.List(
        OperatorK,
        Task(op["task"]!),
        op["pre"] is { } pre ? CondList(pre) : Symbol.Nil,
        op["delete"] is { } del ? Effects(del) : Symbol.Nil,
        op["add"] is { } add ? Effects(add) : Symbol.Nil,
        op["cost"] is { } cost ? Expr(cost) : DefaultCost);  // evaluated: task-reductions.lisp:155-157

    static object Method(JsonObject m)
    {
        var item = new List<object> { MethodK };
        if (m["id"] is { } id) item.Add(Name(id));
        item.Add(Task(m["task"]!));
        foreach (var b in Items(m["branches"]))
        {
            var branch = b.AsObject();
            if (branch["name"] is { } label) item.Add(Name(label));
            item.Add(branch["pre"] is { } pre ? CondList(pre) : Symbol.Nil);
            item.Add(branch["subtasks"] is { } subtasks ? Net(subtasks) : Symbol.Nil);
        }
        return Lisp.List([.. item]);
    }

    static object Axiom(JsonObject a)
    {
        var item = new List<object> { AxiomK, Atom(a["head"]!) };
        foreach (var b in Items(a["branches"]))
        {
            var branch = b.AsObject();
            if (branch["name"] is { } label) item.Add(Name(label));
            item.Add(branch["body"] is { } body ? CondList(body) : Symbol.Nil);
        }
        return Lisp.List([.. item]);
    }

    // ---- §4.1 terms ----

    /// <summary>
    /// A value: <c>{"var"}</c> → <c>?NAME</c>, <c>{"const"}</c> → symbol (<c>":k"</c> a keyword), <c>{"str"}</c> →
    /// string, integer → <c>long</c>, decimal → <c>float</c>, array → list (<c>[]</c> → NIL). A bare string is a
    /// constant (problem documents; the domain schema rejects it).
    /// </summary>
    public static object Term(JsonNode n)
    {
        switch (n)
        {
            case JsonArray a:
                return Lisp.List([.. a.Select(x => Term(x!))]);
            case JsonObject o when o["var"] is { } v:
                return Symbol.Intern("?" + v.GetValue<string>().ToUpperInvariant());
            case JsonObject o when o["const"] is { } c:
                return Name(c);
            case JsonObject o when o["str"] is { } s:
                return s.GetValue<string>();
            case JsonValue v when v.GetValueKind() == JsonValueKind.String:
                return Name(v);
            case JsonValue v when v.GetValueKind() == JsonValueKind.Number:
                return Number(v);
            default:
                throw Unexpected(n, "a value");
        }
    }

    /// <summary>Integer text (no <c>.</c>, <c>e</c>, <c>E</c>) → <c>long</c>; any other number → single-float, as the Lisp reader reads <c>1.5</c>.</summary>
    static object Number(JsonValue v)
    {
        var raw = v.TryGetValue<JsonElement>(out var e) ? e.GetRawText() : v.ToJsonString();
        if (raw.IndexOfAny(['.', 'e', 'E']) < 0) return long.Parse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var f = float.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture);
        if (float.IsInfinity(f))
            throw Error(v, $"decimal {raw} is outside the single-float range (write a double as {{\"lisp\": \"...d0\"}})");
        return f;
    }

    // ---- §4.2 atoms and tasks ----

    static object Atom(JsonNode n)
    {
        var a = n.AsArray();
        return new Cons(Name(a[0]!), Lisp.List([.. a.Skip(1).Select(x => Term(x!))]));
    }

    static object Task(JsonNode n)
    {
        var a = n.AsArray();
        return new Cons(Name(a[0]!), Lisp.List([.. a.Skip(1).Select(x => TaskArg(x!))]));
    }

    /// <summary>A task argument: a value, or a call — the computed argument <c>(call fn args...)</c>.</summary>
    static object TaskArg(JsonNode n) =>
        n is JsonObject o && o["call"] is { } fn ? new Cons(CallS, Application(fn, o["args"])) : Term(n);

    // ---- §4.3 conditions ----

    /// <summary>
    /// A condition list (<c>pre</c>, <c>body</c>, quantifier bounds): an array is the plain list <c>(c1 c2 ...)</c>
    /// (<c>[]</c> → NIL); a query object is <c>(:first ...)</c>, <c>(:sort-by key [#'&gt;|#'fn] (conds))</c>,
    /// <c>(:random c)</c> or <c>(:external ...)</c>, as <see cref="Dsl.First"/>, <see cref="Dsl.SortBy(Building.Expr, Building.Cond, bool)"/>,
    /// <see cref="Dsl.PickRandom"/> and <see cref="Dsl.External"/> write them.
    /// </summary>
    public static object CondList(JsonNode n)
    {
        if (n is JsonArray a) return Lisp.List([.. a.Select(c => Cond(c!))]);
        var (key, value) = Single(n);
        switch (key)
        {
            case "first": return new Cons(FirstK, CondList(value));
            case "external": return new Cons(ExternalK, CondList(value));
            case "random": return Lisp.List(RandomK, Conjunction(value.AsArray()));
            case "sortBy":
                var s = value.AsObject();
                var k = Expr(s["key"]!);
                var goals = CondList(s["cond"]!);
                if (s["comparator"] is { } fn) return Lisp.List(SortByK, k, Lisp.List(FunctionS, Name(fn)), goals);
                if (s["order"]?.GetValue<string>() == "desc") return Lisp.List(SortByK, k, Lisp.List(FunctionS, GreaterS), goals);
                return Lisp.List(SortByK, k, goals);
            default:
                throw Unexpected(n, "a condition list or query object");
        }
    }

    /// <summary>The conditions of an array as one condition: none → NIL, one → itself, several → <c>(and ...)</c>.</summary>
    static object Conjunction(JsonArray a) => a.Count switch
    {
        0 => Symbol.Nil,
        1 => Cond(a[0]!),
        _ => new Cons(AndS, Lisp.List([.. a.Select(c => Cond(c!))])),
    };

    /// <summary>One condition: an atom array, or a one-key condition object (§4.3 table).</summary>
    public static object Cond(JsonNode n)
    {
        if (n is JsonArray) return Atom(n);
        var o = n.AsObject();
        if (o["call"] is { } call) return new Cons(CallS, Application(call, o["args"]));
        var (key, value) = Single(n);
        switch (key)
        {
            case "and": return new Cons(AndS, Lisp.List([.. value.AsArray().Select(c => Cond(c!))]));
            case "or": return new Cons(OrS, Lisp.List([.. value.AsArray().Select(c => Cond(c!))]));
            case "not": return Lisp.List(NotS, Cond(value));
            case "imply": return Lisp.List(ImplyS, Cond(value[0]!), Cond(value[1]!));
            case "forall": return Quantifier(ForallS, value.AsObject());
            case "exists": return Quantifier(ExistsS, value.AsObject());
            case "setOf": return Collect(SetofS, value.AsObject());
            case "bagOf": return Collect(BagofS, value.AsObject());
            case "assign": return Lisp.List(AssignS, Term(value["var"]!), Expr(value["value"]!));
            case "assignEach": return Lisp.List(AssignStarS, Term(value["var"]!), Expr(value["value"]!));
            case "eval": return Lisp.List(EvalS, Expr(value));
            case "enforce":
                // ENFORCE applies ERROR to its arguments unevaluated, so they are written as they are.
                return new Cons(EnforceS, new Cons(Cond(value["cond"]!), Lisp.List([.. value["error"]!.AsArray().Select(x => Datum(x!))])));
            case "lisp": return ReadLisp(value);
            default: throw Unexpected(n, "a condition");
        }
    }

    static object Quantifier(Symbol head, JsonObject q) =>
        Lisp.List(head, Term(q["vars"]!), CondList(q["bounds"]!), CondList(q["cond"]!));

    static object Collect(Symbol head, JsonObject c) =>
        Lisp.List(head, Term(c["term"]!), Cond(c["cond"]!), Term(c["result"]!));

    // ---- §4.4 effects ----

    /// <summary>An effect list (atoms, <c>(:protection c)</c>, <c>(forall (vars) bounds (atoms))</c>, lisp), or <c>{"var"}</c> → the whole list <c>?g</c>.</summary>
    public static object Effects(JsonNode n)
    {
        if (n is JsonObject) return Term(n);
        return Lisp.List([.. n.AsArray().Select(e => Effect(e!))]);
    }

    static object Effect(JsonNode n)
    {
        if (n is JsonArray) return Atom(n);
        var (key, value) = Single(n);
        switch (key)
        {
            case "protect": return Lisp.List(ProtectionK, Cond(value));
            case "forall":
                return Lisp.List(ForallS, Term(value["vars"]!), CondList(value["bounds"]!),
                    Lisp.List([.. value["effects"]!.AsArray().Select(a => Atom(a!))]));
            case "lisp": return ReadLisp(value);
            default: throw Unexpected(n, "an effect");
        }
    }

    // ---- §4.5 expressions ----

    /// <summary>
    /// An expression in a position SHOP3 evaluates — operator cost (task-reductions.lisp:155-157), <c>assign</c>
    /// (theorem-prover.lisp:591), <c>assign*</c> (:560), <c>eval</c> (:542), the <c>:sort-by</c> key (:181) — and a
    /// function argument (§4.5): constants, variables and lists are data, i.e. quoted (<c>'?r</c>); numbers,
    /// strings and keywords are written as they are; a call is <c>(fn args...)</c> and lisp text is read as is.
    /// </summary>
    public static object Expr(JsonNode n)
    {
        var x = Datum(n);
        if (n is JsonObject o && (o.ContainsKey("call") || o.ContainsKey("lisp"))) return x;
        return x is Cons or Symbol { IsKeyword: false } ? Lisp.List(QuoteS, x) : x;
    }

    /// <summary>An expression written as it is (no quoting): <c>enforce</c> error arguments, which SHOP3 does not evaluate.</summary>
    static object Datum(JsonNode n)
    {
        if (n is JsonObject o)
        {
            if (o["call"] is { } fn) return Application(fn, o["args"]);
            if (o["lisp"] is { } text) return ReadLisp(text);
        }
        return Term(n);
    }

    /// <summary><c>(fn args...)</c> with the arguments under the §4.5 data rule (<see cref="Expr"/>).</summary>
    static object Application(JsonNode fn, JsonNode? args) =>
        new Cons(Name(fn), Lisp.List([.. Items(args).Select(Expr)]));

    // ---- §4.6 task networks ----

    /// <summary>
    /// A task list (method subtasks, problem tasks): a single <c>ordered</c>/<c>unordered</c> object is the whole
    /// net, otherwise the plain list of tasks (<c>[]</c> → NIL); <c>{"lisp"}</c> replaces the net (method subtasks).
    /// </summary>
    public static object Net(JsonNode n)
    {
        if (n is JsonObject o) return ReadLisp(o["lisp"]!);
        var a = n.AsArray();
        if (a.Count == 1 && a[0] is JsonObject single && (single.ContainsKey("ordered") || single.ContainsKey("unordered")))
            return NetItem(single);
        return NetItems(a);
    }

    static object NetItems(JsonArray a) => Lisp.List([.. a.Select(t => NetItem(t!))]);

    static object NetItem(JsonNode n)
    {
        if (n is JsonArray) return Task(n);
        var (key, value) = Single(n);
        return key switch
        {
            "ordered" => new Cons(OrderedK, NetItems(value.AsArray())),
            "unordered" => new Cons(UnorderedK, NetItems(value.AsArray())),
            "immediate" => new Cons(ImmediateK, Task(value)),
            _ => throw Unexpected(n, "a task or task network"),
        };
    }

    // ---- helpers ----

    static Symbol Name(JsonNode n) => Symbolize(n.GetValue<string>(), () => PathOf(n));

    /// <summary><see cref="Dsl.ToSymbol"/>, with its rejection reported as a <see cref="JsonFormatException"/> at the path.</summary>
    static Symbol Symbolize(string text, Func<string> path)
    {
        try { return Dsl.ToSymbol(text, "name"); }
        catch (ArgumentException e) { throw new JsonFormatException([new(path(), e.Message)]); }
    }

    static IEnumerable<JsonNode> Items(JsonNode? n) => n is JsonArray a ? a.Select(x => x!) : [];

    static (string Key, JsonNode Value) Single(JsonNode n)
    {
        if (n is JsonObject o && o.Count == 1)
        {
            var (key, value) = o.First();
            if (value is not null) return (key, value);
        }
        throw Unexpected(n, "an object with one key");
    }

    /// <summary>The <c>lisp</c> escape: exactly one form of SHOP3 text.</summary>
    static object ReadLisp(JsonNode n)
    {
        var text = n.GetValue<string>();
        IReadOnlyList<object> forms;
        try { forms = SExprReader.ReadAll(text); }
        catch (ReaderException e) { throw Error(n, $"Lisp text is not readable: {e.Message}"); }
        if (forms.Count != 1) throw Error(n, $"Lisp text must contain exactly one form, found {forms.Count}");
        return forms[0];
    }

    static JsonFormatException Error(JsonNode n, string message) => new([new(PathOf(n), message)]);

    // The schema rules these out; reaching one means the document skipped validation.
    static JsonFormatException Unexpected(JsonNode? n, string what) =>
        new([new(n is null ? "" : PathOf(n), $"expected {what} (validate the document against the schema first)")]);

    /// <summary>The node's location as a diagnostic path: <c>$.a[0]['b c']</c> → <c>a[0].b c</c>.</summary>
    internal static string PathOf(JsonNode n)
    {
        var p = n.GetPath();
        var sb = new StringBuilder();
        for (int i = p.StartsWith('$') ? 1 : 0; i < p.Length;)
        {
            if (p[i] == '.')
            {
                int end = i + 1;
                while (end < p.Length && p[end] is not ('.' or '[')) end++;
                if (sb.Length > 0) sb.Append('.');
                sb.Append(p, i + 1, end - i - 1);
                i = end;
            }
            else if (p[i] == '[' && i + 1 < p.Length && p[i + 1] == '\'')
            {
                int end = p.IndexOf("']", i + 2, StringComparison.Ordinal);
                if (end < 0) end = p.Length;
                if (sb.Length > 0) sb.Append('.');
                sb.Append(p, i + 2, end - i - 2);
                i = Math.Min(end + 2, p.Length);
            }
            else
            {
                int end = p.IndexOf(']', i);
                end = end < 0 ? p.Length : end + 1;
                sb.Append(p, i, end - i);
                i = end;
            }
        }
        return sb.ToString();
    }
}
