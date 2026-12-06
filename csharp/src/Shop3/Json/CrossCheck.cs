using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Syntax;

namespace Shop3.Json;

/// <summary>
/// The second validation stage (spec §5.2): rules the JSON Schema cannot express because they compare several places
/// of a schema-valid document or need the runtime (function registry, domain). Errors reject the document; warnings
/// do not. Names compare as SHOP3 symbols do (upper-cased). Text inside <c>{"lisp"}</c> is not checked, except that its
/// <c>?name</c> tokens count as variable occurrences for the singleton warning.
/// </summary>
internal static class CrossCheck
{
    /// <summary>
    /// Checks a domain document: duplicate operator names and method ids; called functions (<c>call</c>,
    /// <c>comparator</c>) neither callable Lisp built-ins (forbidden forms such as <c>SETF</c> do not count) nor
    /// declared in <c>functions</c>; declared functions missing from <paramref name="functions"/> (skipped when <c>null</c>); method subtasks whose name or argument count matches no
    /// operator or method head of the document. Warns about singleton variables (a method or axiom head variable is
    /// never one) and constants in heads.
    /// </summary>
    public static void Domain(JsonNode doc, FunctionRegistry? functions, List<JsonDiagnostic> errors, List<JsonDiagnostic> warnings)
    {
        var o = doc.AsObject();
        var operators = Items(o["operators"]).ToList();
        var methods = Items(o["methods"]).ToList();
        var axioms = Items(o["axioms"]).ToList();

        Duplicates(operators.Select(op => op["task"]?[0]), "operator", errors);
        Duplicates(methods.Select(m => m["id"]), "method id", errors);

        // Functions.
        var declared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in NodeItems(o["functions"]))
        {
            if (Text(f) is not { } name) continue;
            var upper = name.ToUpperInvariant();
            declared.Add(upper);
            if (functions is not null && !functions.TryGet(Symbol.Intern(upper), out _))
                errors.Add(new(Path(f), $"function '{name}' is declared but not registered in the function registry"));
        }
        CheckCalls(doc, declared, errors);

        // Task names and arities of method subtasks.
        var definitions = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        foreach (var head in operators.Select(op => op["task"]).Concat(methods.Select(m => m["task"])))
            if (head is JsonArray a && Text(a[0]) is { } name) Arities(definitions, name.ToUpperInvariant()).Add(a.Count - 1);
        foreach (var m in methods)
            foreach (var b in Items(m["branches"]))
                if (b["subtasks"] is JsonArray net) CheckNet(net, definitions, errors);

        // Warnings.
        foreach (var op in operators)
        {
            var name = HeadName(op["task"]);
            HeadConstants(op["task"], $"operator '{name}'", warnings);
            Singletons([op], $"operator '{name}'", warnings);
        }
        foreach (var m in methods)
        {
            var name = HeadName(m["task"]);
            HeadConstants(m["task"], $"method '{name}'", warnings);
            var i = 0;
            foreach (var b in Items(m["branches"]))
                Singletons([m["task"], b], $"method '{name}' (branch {i++})", warnings, exempt: m["task"]);
        }
        foreach (var a in axioms)
        {
            var name = HeadName(a["head"]);
            HeadConstants(a["head"], $"axiom '{name}'", warnings);
            var i = 0;
            foreach (var b in Items(a["branches"]))
                Singletons([a["head"], b], $"axiom '{name}' (branch {i++})", warnings, exempt: a["head"]);
        }
    }

    /// <summary>
    /// Checks a problem document against a <paramref name="domain"/>: the document's <c>domain</c>, when present, must
    /// name it (case-insensitively), and every task's name and argument count must match an operator or method head of
    /// it. Without a domain there is nothing to check.
    /// </summary>
    public static void Problem(JsonNode doc, Domain? domain, List<JsonDiagnostic> errors, List<JsonDiagnostic> warnings)
    {
        if (domain is null) return;
        // A keyword name (":kd") reads as the symbol KD, which is the name the parsed domain carries.
        if (Text(doc["domain"]) is { } named && !string.Equals(named.StartsWith(':') ? named[1..] : named, domain.Name, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(new(Path(doc["domain"]!), $"the problem names domain '{named}', but it is checked against domain '{domain.Name}'"));
            return;
        }
        if (doc["tasks"] is not JsonArray net) return;
        var definitions = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        foreach (var op in domain.Operators.Values) AddHead(definitions, op.Head);
        foreach (var task in domain.MethodTasks)
            foreach (var m in domain.MethodsFor(task)) AddHead(definitions, m.Head);
        CheckNet(net, definitions, errors);
    }

    static void AddHead(Dictionary<string, HashSet<int>> definitions, object head)
    {
        if (head is Cons { Car: Symbol name } c) Arities(definitions, name.Name).Add(Lisp.Length(c.Cdr));
    }

    static HashSet<int> Arities(Dictionary<string, HashSet<int>> definitions, string upper) =>
        definitions.TryGetValue(upper, out var set) ? set : definitions[upper] = [];

    // ---- errors ----

    static void Duplicates(IEnumerable<JsonNode?> names, string what, List<JsonDiagnostic> errors)
    {
        var first = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var n in names)
        {
            if (Text(n) is not { } name) continue;
            var path = Path(n!);
            if (!first.TryAdd(name.ToUpperInvariant(), path))
                errors.Add(new(path, $"duplicate {what} '{name}' (first defined at {first[name.ToUpperInvariant()]})"));
        }
    }

    /// <summary>Every <c>call</c> object and <c>sortBy</c> <c>comparator</c> anywhere in the document.</summary>
    static void CheckCalls(JsonNode? n, HashSet<string> declared, List<JsonDiagnostic> errors)
    {
        switch (n)
        {
            case JsonObject o:
                foreach (var (key, value) in o)
                {
                    if (key is "call" or "comparator" && Text(value) is { } fn)
                    {
                        var upper = fn.ToUpperInvariant();
                        if (!Evaluator.IsCallableName(upper) && !declared.Contains(upper))
                            errors.Add(new(Path(value!), $"function '{fn}' is neither a Lisp built-in nor declared in \"functions\""));
                    }
                    else CheckCalls(value, declared, errors);
                }
                break;
            case JsonArray a:
                foreach (var x in a) CheckCalls(x, declared, errors);
                break;
        }
    }

    /// <summary>A task list (§4.6): tasks, and the tasks inside <c>ordered</c>/<c>unordered</c>/<c>immediate</c>.</summary>
    static void CheckNet(JsonArray net, Dictionary<string, HashSet<int>> definitions, List<JsonDiagnostic> errors)
    {
        foreach (var item in net)
            switch (item)
            {
                case JsonArray task: CheckTask(task, definitions, errors); break;
                case JsonObject o when o["ordered"] is JsonArray inner: CheckNet(inner, definitions, errors); break;
                case JsonObject o when o["unordered"] is JsonArray inner: CheckNet(inner, definitions, errors); break;
                case JsonObject o when o["immediate"] is JsonArray task: CheckTask(task, definitions, errors); break;
            }
    }

    static void CheckTask(JsonArray task, Dictionary<string, HashSet<int>> definitions, List<JsonDiagnostic> errors)
    {
        if (Text(task[0]) is not { } name) return;
        var arity = task.Count - 1;
        if (!definitions.TryGetValue(name.ToUpperInvariant(), out var arities))
            errors.Add(new(Path(task), $"task '{name}' is not defined by any operator or method"));
        else if (!arities.Contains(arity))
            errors.Add(new(Path(task), $"task '{name}' has {Arguments(arity)}, but its definitions take {string.Join(" or ", arities.Order())}"));
    }

    static string Arguments(int n) => n == 1 ? "1 argument" : $"{n} arguments";

    // ---- warnings ----

    /// <summary>
    /// A head argument of an operator, method or axiom with no variable anywhere in it (a scalar, <c>{"const"}</c>,
    /// <c>{"str"}</c>, a variable-free list). A list pattern holding variables is legal destructuring and passes.
    /// </summary>
    static void HeadConstants(JsonNode? head, string owner, List<JsonDiagnostic> warnings)
    {
        if (head is not JsonArray a) return;
        for (var i = 1; i < a.Count; i++)
            if (!ContainsVar(a[i]))
                warnings.Add(new(Path(a[i]!), $"argument {i} in the head of {owner} is a constant (it contains no variable)"));
    }

    /// <summary>
    /// Variables (other than <c>_</c> and <c>_</c>-prefixed ones) occurring exactly once in the scope. A <c>?name</c>
    /// token inside <c>{"lisp"}</c> text counts as an occurrence (a variable seen only there is not reported: the text
    /// may bind it). Variables of <paramref name="exempt"/> (a method or axiom head) are never reported: a base-case
    /// branch that ignores a head argument is normal, and the head is shared by all branches.
    /// </summary>
    static void Singletons(JsonNode?[] scope, string owner, List<JsonDiagnostic> warnings, JsonNode? exempt = null)
    {
        var occurrences = new Dictionary<string, List<JsonNode>>(StringComparer.Ordinal);
        foreach (var n in scope) CollectVars(n, occurrences);
        var inLisp = new HashSet<string>(StringComparer.Ordinal);
        foreach (var n in scope) CollectLispVars(n, inLisp);
        var headVars = new Dictionary<string, List<JsonNode>>(StringComparer.Ordinal);
        if (exempt is not null) CollectVars(exempt, headVars);
        foreach (var (upper, nodes) in occurrences)
            if (nodes.Count == 1 && !upper.StartsWith('_') && !headVars.ContainsKey(upper) && !inLisp.Contains(upper))
                warnings.Add(new(Path(nodes[0]), $"variable '{VarName(nodes[0])}' occurs only once in {owner}"));
    }

    /// <summary>A <c>?name</c> token in Lisp text: '?' not inside a symbol, then symbol characters.</summary>
    static readonly Regex LispVariable = new(@"(?<![^\s()"";'`,|#\\@])\?([^\s()"";'`,|#\\]+)", RegexOptions.CultureInvariant);

    /// <summary>The upper-cased names (without '?') of the variables in the <c>{"lisp"}</c> texts under <paramref name="n"/>.</summary>
    static void CollectLispVars(JsonNode? n, HashSet<string> names)
    {
        switch (n)
        {
            case JsonObject { Count: 1 } o when Text(o["lisp"]) is { } text:
                foreach (Match m in LispVariable.Matches(text)) names.Add(m.Groups[1].Value.ToUpperInvariant());
                break;
            case JsonObject o: foreach (var (_, value) in o) CollectLispVars(value, names); break;
            case JsonArray a: foreach (var x in a) CollectLispVars(x, names); break;
        }
    }

    static bool ContainsVar(JsonNode? n) => n switch
    {
        _ when VarName(n) is not null => true,
        JsonObject o => o.Any(p => ContainsVar(p.Value)),
        JsonArray a => a.Any(ContainsVar),
        _ => false,
    };

    static void CollectVars(JsonNode? n, Dictionary<string, List<JsonNode>> occurrences)
    {
        if (VarName(n) is { } name)
        {
            var upper = name.ToUpperInvariant();
            if (!occurrences.TryGetValue(upper, out var list)) occurrences[upper] = list = [];
            list.Add(n!);
            return;
        }
        switch (n)
        {
            case JsonObject o: foreach (var (_, value) in o) CollectVars(value, occurrences); break;
            case JsonArray a: foreach (var x in a) CollectVars(x, occurrences); break;
        }
    }

    // ---- helpers ----

    /// <summary>The name of a <c>{"var": name}</c> node (the one-key object; <c>assign</c>'s <c>var</c> holds an object, not a name).</summary>
    static string? VarName(JsonNode? n) => n is JsonObject { Count: 1 } o && Text(o["var"]) is { } name ? name : null;

    static string HeadName(JsonNode? head) => head is JsonArray a && Text(a[0]) is { } name ? name : "?";

    static string? Text(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;

    static string Path(JsonNode n) => JsonToSexpr.PathOf(n);

    static IEnumerable<JsonObject> Items(JsonNode? n) =>
        n is JsonArray a ? a.OfType<JsonObject>() : [];

    static IEnumerable<JsonNode> NodeItems(JsonNode? n) => n is JsonArray a ? a.OfType<JsonNode>() : [];
}
