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
    /// Validates a domain or problem document (a top-level <c>"problem"</c> key makes it a problem) through the same
    /// stages as <see cref="ReadDomain"/> / <see cref="ReadProblem"/> — JSON syntax, schema, C# cross-check, conversion,
    /// and for a domain the parser (<c>DomainParser</c>) — without throwing: every error and warning comes back in the
    /// result, a parser error as a diagnostic at its item path (<c>operators[2]</c>). Each stage runs only when the
    /// previous one found no error (a schema error leaves out the cross-check's errors and warnings). A valid domain
    /// document's parsed <see cref="JsonValidationResult.Domain"/> is returned too.
    /// </summary>
    /// <param name="json">The document text.</param>
    /// <param name="functions">Registry to check a domain's declared <c>functions</c> against and to parse calls with;
    /// <c>null</c> skips the registration check and parses with a placeholder for each declared function.</param>
    /// <param name="domain">Domain to check a problem against (its <c>domain</c> name, task names and arities);
    /// <c>null</c> skips that check.</param>
    public static JsonValidationResult Validate(string json, FunctionRegistry? functions = null, Domain? domain = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        var staged = Stages(json, expected: null, functions, domain, Parse.Validate);
        return new(staged.Errors, staged.Warnings) { Domain = staged.Domain };
    }
}
