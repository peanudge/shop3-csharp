using Shop3.Evaluation;
using Shop3.Model;

namespace Shop3.Json;

/// <summary>
/// Reads SHOP3 domains and problems written in the JSON domain language (spec
/// <c>docs/superpowers/specs/2026-12-04-json-front-end-design.md</c>, ADR-008). Documents are validated in stages:
/// the JSON Schema (<see cref="DomainSchema"/>, <see cref="ProblemSchema"/>), then a C# cross-check, then the
/// existing parser. Errors carry JSON paths such as <c>methods[1].branches[0].pre[1]</c>.
/// </summary>
public static partial class ShopJson
{
    /// <summary>The JSON Schema (draft 2020-12) of a domain document, as embedded in the library.</summary>
    public static string DomainSchema => SchemaValidator.DomainSchemaText;

    /// <summary>The JSON Schema (draft 2020-12) of a problem document, as embedded in the library.</summary>
    public static string ProblemSchema => SchemaValidator.ProblemSchemaText;

    /// <summary>
    /// Validates a domain or problem document (a top-level <c>"problem"</c> key makes it a problem) without throwing:
    /// malformed JSON and schema violations come back as <see cref="JsonValidationResult.Errors"/>.
    /// </summary>
    /// <param name="json">The document text.</param>
    /// <param name="functions">Registry to check a domain's declared <c>functions</c> against; <c>null</c> skips that check.</param>
    /// <param name="domain">Domain to check a problem's tasks against; <c>null</c> skips that check.</param>
    public static JsonValidationResult Validate(string json, FunctionRegistry? functions = null, Domain? domain = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            var doc = JsonDoc.Parse(json);
            return new(SchemaValidator.Check(doc, JsonDoc.IsProblem(doc)), []);
        }
        catch (JsonFormatException e)
        {
            return new(e.Errors, []);
        }
    }
}
