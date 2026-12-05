using System.Text.Json;
using System.Text.Json.Nodes;

namespace Shop3.Json;

/// <summary>Reads JSON document text (System.Text.Json) and tells domain documents from problem documents.</summary>
internal static class JsonDoc
{
    static readonly JsonDocumentOptions Options = new() { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow };

    /// <summary>
    /// Parses the document text. Malformed JSON (or the literal <c>null</c>, which is no document) throws
    /// <see cref="JsonFormatException"/> with one root-path error whose message starts with <c>line L, column C</c>.
    /// A key repeated in one object also throws, with an error at that object's path naming the key.
    /// </summary>
    public static JsonNode Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            // JsonDocument accepts duplicate keys; JsonNode throws ArgumentException on them (possibly lazily), so
            // find them first and report them as diagnostics.
            using (var document = JsonDocument.Parse(json, Options))
            {
                var duplicates = new List<JsonDiagnostic>();
                FindDuplicateKeys(document.RootElement, "", duplicates);
                if (duplicates.Count > 0) throw new JsonFormatException(duplicates);
            }
            return JsonNode.Parse(json, documentOptions: Options)
                ?? throw new JsonFormatException([new("", "the document must be a JSON object, not null")]);
        }
        catch (JsonException e)
        {
            var line = (e.LineNumber ?? 0) + 1;
            var column = (e.BytePositionInLine ?? 0) + 1;
            throw new JsonFormatException([new("", $"line {line}, column {column}: JSON syntax error: {StripPosition(e.Message)}")]);
        }
    }

    /// <summary>Appends a property name to a path in the form <c>methods[1].pre</c> (root = empty string).</summary>
    public static string Child(string path, string name) => path.Length == 0 ? name : path + "." + name;

    /// <summary>Appends an array index to a path: <c>pre[0]</c>.</summary>
    public static string Index(string path, int index) => $"{path}[{index}]";

    static void FindDuplicateKeys(JsonElement element, string path, List<JsonDiagnostic> output)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var reported = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!seen.Add(property.Name) && reported.Add(property.Name))
                    output.Add(new(path, $"duplicate key '{property.Name}'"));
                FindDuplicateKeys(property.Value, Child(path, property.Name), output);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            var i = 0;
            foreach (var item in element.EnumerateArray()) FindDuplicateKeys(item, Index(path, i++), output);
        }
    }

    /// <summary>A document with a top-level <c>"problem"</c> key is a problem document; anything else is a domain document.</summary>
    public static bool IsProblem(JsonNode doc) => doc is JsonObject o && o.ContainsKey("problem");

    // System.Text.Json appends " Path: $ | LineNumber: 0 | BytePositionInLine: 15." — the position is reported separately.
    static string StripPosition(string message)
    {
        var cut = message.IndexOf(" Path: ", StringComparison.Ordinal);
        if (cut < 0) cut = message.IndexOf(" LineNumber: ", StringComparison.Ordinal);
        var text = cut < 0 ? message : message[..cut];
        return text.Replace(" Change the reader options.", "", StringComparison.Ordinal);
    }
}
