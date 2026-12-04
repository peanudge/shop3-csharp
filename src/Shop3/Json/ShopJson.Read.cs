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
    /// <c>DomainParser</c>. Schema and cross-check errors throw <see cref="JsonFormatException"/>; parser errors
    /// (<see cref="DomainParseException"/>, <see cref="UnsupportedLispException"/>) keep their type, with the JSON item
    /// path (<c>operators[2]: ...</c>) prefixed to the message.
    /// </summary>
    /// <param name="json">The document text (a problem document is rejected at path <c>""</c>).</param>
    /// <param name="functions">Registry of the C# functions the domain may call; defaults to an empty one.</param>
    /// <param name="warnings">Receives non-fatal findings, when given.</param>
    public static Domain ReadDomain(string json, FunctionRegistry? functions = null, IList<JsonDiagnostic>? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        var form = ToForm(json, expected: false, functions, domain: null, warnings, out var doc);
        var evaluator = new Evaluator(functions ?? new FunctionRegistry());
        try { return DomainParser.Parse(form, evaluator); }
        catch (Exception e) when (e is DomainParseException or UnsupportedLispException)
        {
            throw WithJsonPath(e, form, doc, evaluator);
        }
    }

    /// <summary>
    /// Reads a problem document. The problem's domain name is the document's <c>domain</c>, or empty when absent (the
    /// library then uses its last defined domain). A domain document is rejected at path <c>""</c>.
    /// </summary>
    /// <param name="json">The document text.</param>
    /// <param name="domain">Domain to check the tasks against; <c>null</c> skips that check.</param>
    /// <param name="warnings">Receives non-fatal findings, when given.</param>
    public static Problem ReadProblem(string json, Domain? domain = null, IList<JsonDiagnostic>? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        return ProblemParser.Parse(ToForm(json, expected: true, functions: null, domain, warnings, out _));
    }

    static object ToForm(string json, bool? expected, FunctionRegistry? functions, Domain? domain, IList<JsonDiagnostic>? warnings) =>
        ToForm(json, expected, functions, domain, warnings, out _);

    /// <summary>
    /// The one validate-then-convert path of the public API: parse, check the document kind (<paramref name="expected"/>:
    /// <c>true</c> problem, <c>false</c> domain, <c>null</c> either), schema stage, then conversion. The C# cross-check
    /// (spec §5.2, using <paramref name="functions"/>, <paramref name="domain"/>, <paramref name="warnings"/>) is
    /// added here, after the schema stage and before conversion.
    /// </summary>
    static object ToForm(string json, bool? expected, FunctionRegistry? functions, Domain? domain, IList<JsonDiagnostic>? warnings, out JsonNode doc)
    {
        doc = JsonDoc.Parse(json);
        var isProblem = JsonDoc.IsProblem(doc);
        if (expected is { } want && want != isProblem)
            throw new JsonFormatException([new JsonDiagnostic("", want
                ? "expected a problem document (a top-level \"problem\" key), found a domain document"
                : "expected a domain document, found a problem document (it has a top-level \"problem\" key)")]);
        var errors = SchemaValidator.Check(doc, isProblem);
        if (errors.Count > 0) throw new JsonFormatException(errors);
        // Task 4: C# cross-check (spec §5.2) goes here.
        return isProblem ? JsonToSexpr.Problem(doc) : JsonToSexpr.Domain(doc);
    }

    /// <summary>
    /// Attributes a parser error to a JSON item by re-parsing the defdomain items one at a time (as
    /// <c>DomainBuilder.WithItemContext</c> does); items are operators, then methods, then axioms. Errors that need
    /// several items (duplicates) keep their message.
    /// </summary>
    static Exception WithJsonPath(Exception original, object form, JsonNode doc, Evaluator evaluator)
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
                var message = $"{path}: {probe.Message}";
                return probe is UnsupportedLispException ? new UnsupportedLispException(message, null, 0) : new DomainParseException(message, null, 0);
            }
        }
        return original;
    }
}
