using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;

namespace Shop3.Json;

/// <summary>
/// Stage 1 of JSON validation (spec §5.1): evaluates a document against the embedded JSON Schema (draft 2020-12,
/// JsonSchema.Net) and turns the failures into <see cref="JsonDiagnostic"/>s at the most specific JSON location.
/// The format rules live in the schema files, except the integer-literal range (see <see cref="CheckIntegerRange"/>).
/// </summary>
internal static class SchemaValidator
{
    const string FalseSchemaMessage = "All values fail against the false schema";

    sealed class LoadedSchema(string text)
    {
        public string Text { get; } = text;
        public JsonSchema Schema { get; } = JsonSchema.FromText(text);
        public JsonNode Node { get; } = JsonNode.Parse(text)!;
    }

    static readonly Lazy<LoadedSchema> Domain = new(() => new(ReadResource("shop3-domain.schema.json")));
    static readonly Lazy<LoadedSchema> Problem = new(() => new(ReadResource("shop3-problem.schema.json")));
    static readonly Lazy<string> Plan = new(() => ReadResource("shop3-plan.schema.json"));

    public static string DomainSchemaText => Domain.Value.Text;
    public static string ProblemSchemaText => Problem.Value.Text;
    public static string PlanSchemaText => Plan.Value;

    /// <summary>Every schema violation in <paramref name="doc"/>, empty when the document matches its schema.</summary>
    public static IReadOnlyList<JsonDiagnostic> Check(JsonNode doc, bool isProblem)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var loaded = isProblem ? Problem.Value : Domain.Value;
        var instance = JsonSerializer.SerializeToElement(doc);
        var outOfRange = new List<JsonDiagnostic>();
        CheckIntegerRange(instance, "", outOfRange);
        if (loaded.Schema.Evaluate(instance, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid) return outOfRange;

        var results = loaded.Schema.Evaluate(instance, new EvaluationOptions { OutputFormat = OutputFormat.Hierarchical });
        var found = new List<(string Pointer, string Message)>();
        new Collector(loaded.Node, found).Failing(results);
        if (found.Count == 0) found.Add(("", "the document does not match the schema"));

        var seen = new HashSet<(string, string)>();
        var diagnostics = new List<JsonDiagnostic>();
        foreach (var (pointer, message) in found)
            if (seen.Add((pointer, message))) diagnostics.Add(new(ToPath(Segments(pointer), doc), message));
        diagnostics.AddRange(outOfRange);
        return diagnostics;
    }

    /// <summary>
    /// The one format rule outside the schema files: spec §4.1 makes a number literal without '.', 'e' or 'E' an
    /// integer (a Lisp <c>long</c>) and any other literal a single-float. JSON Schema sees only values, not literals
    /// (<c>1e30</c> and <c>1000000000000000000000000000000</c> are the same integer to it), so the schemas just say
    /// <c>number</c> and the <c>long</c> range of integer literals is checked here, on the raw token text.
    /// </summary>
    static void CheckIntegerRange(JsonElement element, string path, List<JsonDiagnostic> output)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
                var raw = element.GetRawText();
                if (raw.IndexOfAny(['.', 'e', 'E']) < 0 && !element.TryGetInt64(out _))
                    output.Add(new(path, $"integer {raw} is out of range (a 64-bit integer, -9223372036854775808 to 9223372036854775807); use a decimal for large numbers"));
                break;
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject()) CheckIntegerRange(property.Value, JsonDoc.Child(path, property.Name), output);
                break;
            case JsonValueKind.Array:
                var i = 0;
                foreach (var item in element.EnumerateArray()) CheckIntegerRange(item, JsonDoc.Index(path, i++), output);
                break;
        }
    }

    static string ReadResource(string fileName)
    {
        var name = "Shop3.Json.Schemas." + fileName;
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"embedded resource {name} is missing");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Walks the hierarchical output and reports each failing leaf: a failing node none of whose sub-evaluations
    /// explains the failure. <c>if</c> results are skipped and a <c>not</c> whose subschema matched is the culprit.
    /// The schemas dispatch with <c>if</c>/<c>then</c> and single-key <c>properties</c> instead of <c>anyOf</c>/<c>oneOf</c>,
    /// so every failing leaf is a real error at the most specific location (no failed alternatives to filter).
    /// </summary>
    sealed class Collector(JsonNode schema, List<(string Pointer, string Message)> output)
    {
        public void Failing(EvaluationResults node)
        {
            var before = output.Count;
            if (node.Errors is { Count: > 0 } errors) Report(node, errors.Values);

            foreach (var child in node.Details ?? [])
            {
                var keyword = KeywordOf(Segments(child.EvaluationPath.ToString()));
                if (keyword == "if") continue;
                if (keyword == "not")
                {
                    if (child.IsValid) output.Add((child.InstanceLocation.ToString(), NotMessage(node, child)));
                    continue;
                }
                if (!child.IsValid) Failing(child);
            }

            if (output.Count == before)
                output.Add((node.InstanceLocation.ToString(), Description(Fragment(node)) ?? "the value does not match the schema"));
        }

        void Report(EvaluationResults node, IEnumerable<string> messages)
        {
            var pointer = node.InstanceLocation.ToString();
            var instanceSegments = Segments(pointer);
            var evalSegments = Segments(node.EvaluationPath.ToString());
            var builtin = string.Join("; ", messages);

            // A key that additionalProperties: false rejects: report at the object, naming the key and the allowed keys.
            if (evalSegments.Count > 0 && evalSegments[^1] is "additionalProperties" or "unevaluatedProperties"
                && builtin == FalseSchemaMessage && instanceSegments.Count > 0)
            {
                var objectSchema = Resolve(DropLast(Fragment(node)));
                var allowed = (objectSchema?["properties"] as JsonObject)?.Select(p => p.Key).ToList();
                var message = $"unknown key '{instanceSegments[^1]}'" + (allowed is { Count: > 0 } ? $"; allowed keys: {string.Join(", ", allowed)}" : "");
                output.Add((Pointer(instanceSegments.Take(instanceSegments.Count - 1)), message));
                return;
            }

            var description = Description(Fragment(node));
            var text = builtin == FalseSchemaMessage && description is not null ? description
                : description is null ? builtin : $"{builtin}; expected {description}";
            output.Add(KeyContext(pointer, evalSegments, text));
        }

        string NotMessage(EvaluationResults parent, EvaluationResults not) =>
            Resolve(Fragment(parent))?["not"]?["description"]?.GetValue<string>()
            ?? Description(Fragment(not))
            ?? "the value has a form that is not allowed here";

        // The keyword that produced a sub-evaluation: the last evaluation-path segment, unless that segment is a
        // property name under "properties" (a key named "not" is not the not keyword).
        static string KeywordOf(List<string> evalPath) =>
            evalPath.Count == 0 ? ""
            : evalPath.Count >= 2 && evalPath[^2] is "properties" or "patternProperties" or "dependentSchemas" ? ""
            : evalPath[^1];

        // Under propertyNames the instance location is the key itself: report at the object and name the key.
        static (string, string) KeyContext(string pointer, List<string> evalSegments, string message)
        {
            if (!evalSegments.Contains("propertyNames")) return (pointer, message);
            var segments = Segments(pointer);
            return segments.Count == 0 ? (pointer, message)
                : (Pointer(segments.Take(segments.Count - 1)), $"key '{segments[^1]}': {message}");
        }

        // JsonSchema.Net 8 garbles SchemaLocation below a $ref target: it repeats the target's name as extra segments
        // (#/$defs/callShape/then/callShape/propertyNames/callShape for #/$defs/callShape/then/propertyNames). The
        // location only feeds the "expected ..." text of a message, so drop the repeats and resolve best-effort.
        static string Fragment(EvaluationResults node)
        {
            var segments = Segments(Uri.UnescapeDataString(node.SchemaLocation.Fragment.TrimStart('#')));
            if (segments.Count >= 2)
                segments = [segments[0], segments[1], .. segments.Skip(2).Where(s => s != segments[1])];
            return Pointer(segments);
        }

        static string DropLast(string fragment)
        {
            var cut = fragment.LastIndexOf('/');
            return cut < 0 ? "" : fragment[..cut];
        }

        string? Description(string fragment) => Resolve(fragment)?["description"]?.GetValue<string>();

        // JsonSchema.Net 8 appends a stray instance segment to SchemaLocation under items/unevaluatedItems/not
        // (e.g. "#/$defs/x/not/v"); when the exact pointer does not resolve, retry without its last segment.
        JsonObject? Resolve(string fragment) => ResolveExact(fragment) ?? ResolveExact(DropLast(fragment));

        JsonObject? ResolveExact(string fragment)
        {
            JsonNode? node = schema;
            foreach (var segment in Segments(fragment))
            {
                node = node switch
                {
                    JsonObject o => o[segment],
                    JsonArray a when int.TryParse(segment, out var i) && i >= 0 && i < a.Count => a[i],
                    _ => null,
                };
                if (node is null) return null;
            }
            return node as JsonObject;
        }
    }

    static List<string> Segments(string pointer) =>
        pointer.Length == 0 ? [] : [.. pointer.TrimStart('/').Split('/').Select(s => s.Replace("~1", "/").Replace("~0", "~"))];

    static string Pointer(IEnumerable<string> segments) =>
        string.Concat(segments.Select(s => "/" + s.Replace("~", "~0").Replace("/", "~1")));

    /// <summary>JSON Pointer segments to the spec's path form <c>methods[1].pre[0]</c>; arrays are told from objects by the document.</summary>
    static string ToPath(List<string> segments, JsonNode? node)
    {
        var path = new System.Text.StringBuilder();
        foreach (var segment in segments)
        {
            if (node is JsonArray array && int.TryParse(segment, out var index))
            {
                path.Append('[').Append(index).Append(']');
                node = index >= 0 && index < array.Count ? array[index] : null;
            }
            else
            {
                if (path.Length > 0) path.Append('.');
                path.Append(segment);
                node = node is JsonObject o ? o[segment] : null;
            }
        }
        return path.ToString();
    }
}
