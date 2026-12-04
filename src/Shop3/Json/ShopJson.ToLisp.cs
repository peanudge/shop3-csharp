using Shop3.Syntax;

namespace Shop3.Json;

public static partial class ShopJson
{
    /// <summary>
    /// Converts a domain or problem document (a top-level <c>"problem"</c> key makes it a problem) to SHOP3 text: one
    /// <c>(DEFDOMAIN (name options...) (items...))</c> or <c>(DEFPROBLEM name [domain] (facts...) tasks)</c> form,
    /// printed as Lisp <c>prin1</c> would (keywords keep their colon, strings are quoted), so the original SHOP3 and
    /// <see cref="SExprReader"/> read it back to the same structure. The document is validated first; errors throw
    /// <see cref="JsonFormatException"/>. Function registration is not checked (no registry is given).
    /// </summary>
    public static string ToLisp(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var form = ToForm(json, expected: null, functions: null, domain: null, warnings: null);
        return SExprPrinter.Prin1(form);
    }
}
