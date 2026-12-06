using System.Text.Json.Nodes;
using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Parsing;
using Shop3.Syntax;

namespace Shop3.Json;

public static partial class ShopJson
{
    /// <summary>
    /// Reads a domain document: schema validation, the C# cross-check (spec §5.2), conversion, then the existing
    /// <c>DomainParser</c>. Malformed JSON, schema errors and cross-check errors throw <see cref="JsonFormatException"/>
    /// with every error of the failing stage; parser errors (<see cref="DomainParseException"/>,
    /// <see cref="UnsupportedLispException"/>) keep their type, with the JSON item path (<c>operators[2]: ...</c>)
    /// prefixed to the message. All three derive from <see cref="Shop3Exception"/>.
    /// </summary>
    /// <remarks>
    /// <paramref name="functions"/> is used only while loading: the cross-check requires every name in the document's
    /// <c>functions</c> to be registered in it, and the parser checks calls against it. The returned domain does not
    /// keep it. Functions called at plan time are looked up in <see cref="Shop3Library.Functions"/>, so register them
    /// there and usually pass <c>library.Functions</c> here.
    /// </remarks>
    /// <param name="json">The document text (a problem document is rejected at path <c>""</c>).</param>
    /// <param name="functions">Registry to check the declared C# functions against; <c>null</c> skips the registration
    /// check, and the parser then checks calls against an empty registry, so a document declaring <c>functions</c>
    /// needs a registry that has them.</param>
    /// <param name="warnings">Receives the cross-check's warnings (spec §5.2), when given; they are added even when the
    /// document is then rejected.</param>
    public static Domain ReadDomain(string json, FunctionRegistry? functions = null, IList<JsonDiagnostic>? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        var staged = Stages(json, expected: false, functions, domain: null, Parse.Read);
        if (warnings is not null) foreach (var w in staged.Warnings) warnings.Add(w);
        if (staged.ParseError is { } parseError) throw parseError;
        if (staged.Errors.Count > 0) throw new JsonFormatException(staged.Errors);
        return staged.Domain!;
    }

    /// <summary>
    /// Reads a problem document. The problem's domain name is the document's <c>domain</c>, or empty when absent (the
    /// library then uses its last defined domain). A domain document is rejected at path <c>""</c>. Errors throw
    /// <see cref="JsonFormatException"/> with every error of the failing stage.
    /// </summary>
    /// <param name="json">The document text.</param>
    /// <param name="domain">Domain to check the problem against (spec §5.2): the document's <c>domain</c>, when present,
    /// must be its name (case-insensitively), and the task names and argument counts must match it; <c>null</c> skips
    /// these checks.</param>
    /// <param name="warnings">Receives non-fatal findings, when given.</param>
    public static Problem ReadProblem(string json, Domain? domain = null, IList<JsonDiagnostic>? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        return ProblemParser.Parse(ToForm(json, expected: true, domain, warnings));
    }

    /// <summary>
    /// The validate-then-convert path of <see cref="ReadProblem"/> and <see cref="ToLisp"/> (no parser stage): runs
    /// <see cref="Stages"/>, appends its warnings to <paramref name="warnings"/> (when given, even if the document is
    /// then rejected), and throws <see cref="JsonFormatException"/> with every error found.
    /// </summary>
    static object ToForm(string json, bool? expected, Domain? domain, IList<JsonDiagnostic>? warnings)
    {
        var staged = Stages(json, expected, functions: null, domain, Parse.None);
        if (warnings is not null) foreach (var w in staged.Warnings) warnings.Add(w);
        if (staged.Errors.Count > 0) throw new JsonFormatException(staged.Errors);
        return staged.Form!;
    }

    /// <summary>Whether <see cref="Stages"/> runs stage 3 (<c>DomainParser</c>) on a domain document, and with which registry.</summary>
    enum Parse
    {
        /// <summary>Stop after conversion (<see cref="ToLisp"/>, problems).</summary>
        None,
        /// <summary><see cref="ReadDomain"/>: the given registry, or an empty one.</summary>
        Read,
        /// <summary><see cref="Validate"/>: the given registry, or placeholders for the declared <c>functions</c>.</summary>
        Validate,
    }

    /// <param name="ParseError">The stage-3 exception (item path prefixed), which <see cref="ReadDomain"/> rethrows; its
    /// diagnostic is also in <paramref name="Errors"/>.</param>
    sealed record Staged(object? Form, Domain? Domain, Shop3Exception? ParseError, List<JsonDiagnostic> Errors, List<JsonDiagnostic> Warnings);

    /// <summary>
    /// The one validation pipeline of the public API, which never throws for a bad document: parse, check the document
    /// kind (<paramref name="expected"/>: <c>true</c> problem, <c>false</c> domain, <c>null</c> either), the schema
    /// stage (§5.1), the C# cross-check (§5.2: <paramref name="functions"/> for a domain, <paramref name="domain"/> for a
    /// problem), conversion, then for a domain document the parser stage (§5.3, per <paramref name="parse"/>), whose
    /// error becomes a diagnostic at the JSON item path. Each stage runs only when the previous one found no error;
    /// the cross-check's warnings are kept either way.
    /// </summary>
    static Staged Stages(string json, bool? expected, FunctionRegistry? functions, Domain? domain, Parse parse)
    {
        var errors = new List<JsonDiagnostic>();
        var warnings = new List<JsonDiagnostic>();
        JsonNode doc;
        try { doc = JsonDoc.Parse(json); }
        catch (JsonFormatException e) { return new(null, null, null, [.. e.Errors], warnings); }

        var isProblem = JsonDoc.IsProblem(doc);
        if (expected is { } want && want != isProblem)
        {
            errors.Add(new JsonDiagnostic("", want
                ? "expected a problem document (a top-level \"problem\" key), found a domain document"
                : "expected a domain document, found a problem document (it has a top-level \"problem\" key)"));
            return new(null, null, null, errors, warnings);
        }

        errors.AddRange(SchemaValidator.Check(doc, isProblem));
        if (errors.Count > 0) return new(null, null, null, errors, warnings);

        if (isProblem) CrossCheck.Problem(doc, domain, errors, warnings);
        else CrossCheck.Domain(doc, functions, errors, warnings);
        if (errors.Count > 0) return new(null, null, null, errors, warnings);

        object form;
        try { form = isProblem ? JsonToSexpr.Problem(doc) : JsonToSexpr.Domain(doc); }
        catch (JsonFormatException e)
        {
            errors.AddRange(e.Errors);
            return new(null, null, null, errors, warnings);
        }
        if (isProblem || parse == Parse.None) return new(form, null, null, errors, warnings);

        var evaluator = new Evaluator(functions ?? (parse == Parse.Validate ? Placeholders(doc) : new FunctionRegistry()));
        try { return new(form, DomainParser.Parse(form, evaluator), null, errors, warnings); }
        catch (Exception e) when (e is DomainParseException or UnsupportedLispException)
        {
            var (path, message) = JsonItemOf(e, form, doc, evaluator);
            errors.Add(new JsonDiagnostic(path, message));
            Shop3Exception located = path.Length == 0 ? (Shop3Exception)e
                : e is UnsupportedLispException ? new UnsupportedLispException($"{path}: {message}", null, 0)
                : new DomainParseException($"{path}: {message}", null, 0);
            return new(form, null, located, errors, warnings);
        }
    }

    /// <summary>A registry with a placeholder for each name of the document's <c>functions</c> (never called: Validate only parses).</summary>
    static FunctionRegistry Placeholders(JsonNode doc)
    {
        var registry = new FunctionRegistry();
        if (doc["functions"] is JsonArray names)
            foreach (var n in names)
                if (n?.GetValue<string>() is { } name)
                    registry.Register(name, (LispFunction)(_ => throw new ShopEvaluationException($"function '{name}' is a validation placeholder")));
        return registry;
    }

    /// <summary>
    /// Attributes a parser error to a JSON item by re-parsing the defdomain items one at a time (as
    /// <c>DomainBuilder.WithItemContext</c> does); items are operators, then methods, then axioms. Returns the item path
    /// and the item's error message, or path <c>""</c> and the original message for errors that need several items
    /// (duplicates).
    /// </summary>
    static (string Path, string Message) JsonItemOf(Exception original, object form, JsonNode doc, Evaluator evaluator)
    {
        var parts = Lisp.Iterate(form).ToList();  // DEFDOMAIN, header, items
        var header = parts[1];
        var o = doc.AsObject();
        var groups = new[] { "operators", "methods", "axioms" };
        var paths = groups.SelectMany(g => Enumerable.Range(0, (o[g] as JsonArray)?.Count ?? 0).Select(i => JsonDoc.Index(g, i))).ToList();
        var k = 0;
        foreach (var item in Lisp.Iterate(parts[2]))
        {
            var path = paths[k++];
            try { DomainParser.Parse(Lisp.List(parts[0], header, Lisp.List(item)), evaluator); }
            catch (Exception probe) when (probe is DomainParseException or UnsupportedLispException)
            {
                return (path, probe.Message);
            }
        }
        return ("", original.Message);
    }
}
