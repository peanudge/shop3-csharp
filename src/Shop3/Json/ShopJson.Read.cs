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
    /// prefixed to the message.
    /// </summary>
    /// <remarks>
    /// <paramref name="functions"/> is used only while loading: the cross-check requires every name in the document's
    /// <c>functions</c> to be registered in it, and the parser checks calls against it. The returned domain does not
    /// keep it. Functions called at plan time are looked up in <see cref="Shop3Library.Functions"/>, so register them
    /// there and usually pass <c>library.Functions</c> here.
    /// </remarks>
    /// <param name="json">The document text (a problem document is rejected at path <c>""</c>).</param>
    /// <param name="functions">Registry to check the declared C# functions against; <c>null</c> skips the registration
    /// check (the parser then checks calls against an empty registry).</param>
    /// <param name="warnings">Receives the cross-check's warnings (spec §5.2), when given; they are added even when the
    /// document is then rejected.</param>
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
    /// library then uses its last defined domain). A domain document is rejected at path <c>""</c>. Errors throw
    /// <see cref="JsonFormatException"/> with every error of the failing stage.
    /// </summary>
    /// <param name="json">The document text.</param>
    /// <param name="domain">Domain to check the task names and argument counts against (spec §5.2); <c>null</c> skips
    /// that check.</param>
    /// <param name="warnings">Receives non-fatal findings, when given.</param>
    public static Problem ReadProblem(string json, Domain? domain = null, IList<JsonDiagnostic>? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        return ProblemParser.Parse(ToForm(json, expected: true, functions: null, domain, warnings, out _));
    }

    static object ToForm(string json, bool? expected, FunctionRegistry? functions, Domain? domain, IList<JsonDiagnostic>? warnings) =>
        ToForm(json, expected, functions, domain, warnings, out _);

    /// <summary>
    /// The validate-then-convert path of <see cref="ReadDomain"/>, <see cref="ReadProblem"/> and <see cref="ToLisp"/>:
    /// runs <see cref="Stages"/>, appends its warnings to <paramref name="warnings"/> (when given, even if the document
    /// is then rejected), and throws <see cref="JsonFormatException"/> with every error found.
    /// </summary>
    static object ToForm(string json, bool? expected, FunctionRegistry? functions, Domain? domain, IList<JsonDiagnostic>? warnings, out JsonNode doc)
    {
        var staged = Stages(json, expected, functions, domain);
        if (warnings is not null) foreach (var w in staged.Warnings) warnings.Add(w);
        if (staged.Errors.Count > 0) throw new JsonFormatException(staged.Errors);
        doc = staged.Doc!;
        return staged.Form!;
    }

    sealed record Staged(JsonNode? Doc, object? Form, List<JsonDiagnostic> Errors, List<JsonDiagnostic> Warnings);

    /// <summary>
    /// The one validation pipeline of the public API, which never throws for a bad document: parse, check the document
    /// kind (<paramref name="expected"/>: <c>true</c> problem, <c>false</c> domain, <c>null</c> either), the schema
    /// stage (§5.1), the C# cross-check (§5.2: <paramref name="functions"/> for a domain, <paramref name="domain"/> for a
    /// problem), then conversion. Each stage runs only when the previous one found no error; the cross-check's
    /// warnings are kept either way.
    /// </summary>
    static Staged Stages(string json, bool? expected, FunctionRegistry? functions, Domain? domain)
    {
        var errors = new List<JsonDiagnostic>();
        var warnings = new List<JsonDiagnostic>();
        JsonNode doc;
        try { doc = JsonDoc.Parse(json); }
        catch (JsonFormatException e) { return new(null, null, [.. e.Errors], warnings); }

        var isProblem = JsonDoc.IsProblem(doc);
        if (expected is { } want && want != isProblem)
        {
            errors.Add(new JsonDiagnostic("", want
                ? "expected a problem document (a top-level \"problem\" key), found a domain document"
                : "expected a domain document, found a problem document (it has a top-level \"problem\" key)"));
            return new(doc, null, errors, warnings);
        }

        errors.AddRange(SchemaValidator.Check(doc, isProblem));
        if (errors.Count > 0) return new(doc, null, errors, warnings);

        if (isProblem) CrossCheck.Problem(doc, domain, errors, warnings);
        else CrossCheck.Domain(doc, functions, errors, warnings);
        if (errors.Count > 0) return new(doc, null, errors, warnings);

        try { return new(doc, isProblem ? JsonToSexpr.Problem(doc) : JsonToSexpr.Domain(doc), errors, warnings); }
        catch (JsonFormatException e)
        {
            errors.AddRange(e.Errors);
            return new(doc, null, errors, warnings);
        }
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
