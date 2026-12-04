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
    /// </summary>
    public static JsonNode Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json, documentOptions: Options);
        }
        catch (JsonException e)
        {
            var line = (e.LineNumber ?? 0) + 1;
            var column = (e.BytePositionInLine ?? 0) + 1;
            throw new JsonFormatException([new("", $"line {line}, column {column}: JSON syntax error: {StripPosition(e.Message)}")]);
        }
        return node ?? throw new JsonFormatException([new("", "the document must be a JSON object, not null")]);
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
