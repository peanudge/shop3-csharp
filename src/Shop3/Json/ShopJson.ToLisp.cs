using Shop3.Syntax;

namespace Shop3.Json;

public static partial class ShopJson
{
    /// <summary>
    /// Converts a domain or problem document (a top-level <c>"problem"</c> key makes it a problem) to SHOP3 text: one
    /// <c>(DEFDOMAIN (name options...) (items...))</c> or <c>(DEFPROBLEM name [domain] (facts...) tasks)</c> form,
    /// printed as Lisp <c>prin1</c> would (keywords keep their colon, strings are quoted), so the original SHOP3 and
    /// <see cref="SExprReader"/> read it back to the same structure. The document is validated first; errors throw
    /// <see cref="JsonFormatException"/>. Function registration is not checked (no registry is given) and the parser
    /// stage does not run: the text is what the original SHOP3 would load.
    /// </summary>
    /// <param name="json">The document text.</param>
    /// <param name="warnings">Receives the cross-check's warnings (spec §5.2), when given.</param>
    public static string ToLisp(string json, IList<JsonDiagnostic>? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        var form = ToForm(json, expected: null, domain: null, warnings);
        return SExprPrinter.Prin1(form);
    }
}
