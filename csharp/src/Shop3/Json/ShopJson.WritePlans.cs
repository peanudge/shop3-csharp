using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Shop3.Building;
using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Json;

public static partial class ShopJson
{
    /// <summary>The JSON Schema (draft 2020-12) of the document <see cref="WritePlans"/> produces.</summary>
    public static string PlanSchema => SchemaValidator.PlanSchemaText;

    /// <summary>
    /// The plans of <paramref name="result"/> as a JSON document (ADR-009): <c>problem</c> and <c>domain</c> (when
    /// <paramref name="problem"/> is given), <c>plans</c> (each with <c>cost</c>, <c>steps</c> of
    /// <c>{action, cost}</c>, and <c>tree</c> / <c>finalState</c> when the search recorded them), <c>timedOut</c> and
    /// <c>stats</c>. Actions and facts use the problem-document notation of the JSON domain language, so an action read
    /// back with the input rules is the same Lisp value. The format is <see cref="PlanSchema"/>.
    /// </summary>
    /// <param name="result">What <see cref="Shop3Library.FindPlans(Problem, PlanOptions?, CancellationToken)"/> returned.</param>
    /// <param name="problem">The problem that was planned; <c>null</c> leaves out <c>problem</c> and <c>domain</c>.</param>
    /// <param name="indented">Indent the document (the default) or write it on one line.</param>
    public static string WritePlans(PlanResult result, Problem? problem = null, bool indented = true)
    {
        ArgumentNullException.ThrowIfNull(result);
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, Options(indented)))
        {
            w.WriteStartObject();
            if (problem is not null)
            {
                w.WriteString("problem", problem.Name.ToLowerInvariant());
                if (problem.DomainName.Length > 0) w.WriteString("domain", problem.DomainName.ToLowerInvariant());
            }
            w.WriteStartArray("plans");
            for (int n = 0; n < result.Plans.Count; n++) WritePlan(w, result, n);
            w.WriteEndArray();
            w.WriteBoolean("timedOut", result.TimedOut);
            w.WriteStartObject("stats");
            w.WriteNumber("expansions", result.Expansions);
            w.WriteNumber("inferences", result.Inferences);
            w.WriteNumber("elapsedMs", (long)Math.Round(result.Elapsed.TotalMilliseconds));
            w.WriteEndObject();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>One value in the output notation, on one line (for tests).</summary>
    internal static string WriteValue(object value)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, Options(false))) PlanJson.Value(w, value);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // Relaxed escaping: strings keep '"' as \" and non-ASCII text (e.g. Korean) as is. The output is a JSON document,
    // never embedded in HTML, so the HTML-safe escapes of the default encoder are not needed.
    static JsonWriterOptions Options(bool indented) => new() { Indented = indented, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static void WritePlan(Utf8JsonWriter w, PlanResult result, int n)
    {
        var plan = result.Plans[n];
        w.WriteStartObject();
        w.WritePropertyName("cost");
        PlanJson.Cost(w, plan.Cost);
        w.WriteStartArray("steps");
        foreach (var step in plan.Steps)
        {
            w.WriteStartObject();
            w.WritePropertyName("action");
            PlanJson.Value(w, step.Action);
            w.WritePropertyName("cost");
            PlanJson.Cost(w, step.Cost);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        if (result.Trees is { } trees && n < trees.Count)
        {
            w.WriteStartArray("tree");
            foreach (var root in Lisp.Iterate(trees[n])) PlanJson.Node(w, root);
            w.WriteEndArray();
        }
        if (result.FinalStates is { } states && n < states.Count)
        {
            w.WriteStartArray("finalState");
            foreach (var fact in states[n]) PlanJson.Value(w, fact);
            w.WriteEndArray();
        }
        w.WriteEndObject();
    }
}

/// <summary>The value notation of the plan output (spec 2026-12-05-json-plan-output-design.md, ADR-009).</summary>
static class PlanJson
{
    /// <summary>
    /// A Lisp value in the problem-document notation: symbol → lower-case string (when that reads back as the same
    /// symbol), keyword → <c>":k"</c>, variable → <c>{"var"}</c>, string → <c>{"str"}</c>, <c>long</c> → integer,
    /// single-float → number with a <c>.</c> or exponent, NIL → <c>[]</c>, proper list → array; anything else
    /// (double, ratio, big integer, dotted list, a name lower case would change) → <c>{"lisp": text}</c>.
    /// </summary>
    public static void Value(Utf8JsonWriter w, object x)
    {
        switch (x)
        {
            case Symbol s when Lisp.IsNil(s):
                w.WriteStartArray();
                w.WriteEndArray();
                return;
            case Symbol { IsVariable: true } s:
                w.WriteStartObject();
                w.WriteString("var", s.Name[1..].ToLowerInvariant());
                w.WriteEndObject();
                return;
            case Symbol s when Constant(s) is { } text:
                w.WriteStringValue(text);
                return;
            case string str:
                w.WriteStartObject();
                w.WriteString("str", str);
                w.WriteEndObject();
                return;
            case long l:
                w.WriteNumberValue(l);
                return;
            case int i:
                w.WriteNumberValue(i);
                return;
            case float f when float.IsFinite(f):
                w.WriteRawValue(Single(f));
                return;
            case Cons c when IsProperList(c):
                w.WriteStartArray();
                foreach (var item in Lisp.Iterate(c)) Value(w, item);
                w.WriteEndArray();
                return;
            default:
                w.WriteStartObject();
                w.WriteString("lisp", Escape(x));
                w.WriteEndObject();
                return;
        }
    }

    /// <summary>A cost: a plain JSON number (single-floats keep a <c>.</c> or exponent).</summary>
    public static void Cost(Utf8JsonWriter w, object cost)
    {
        switch (cost)
        {
            case long l: w.WriteNumberValue(l); break;
            case int i: w.WriteNumberValue(i); break;
            case float f when float.IsFinite(f): w.WriteRawValue(Single(f)); break;
            default:
                var d = Numbers.ToDouble(cost);
                if (!double.IsFinite(d)) throw new InvalidOperationException($"plan cost {SExprPrinter.Prin1(cost)} is not a finite number");
                w.WriteNumberValue(d);
                break;
        }
    }

    /// <summary>
    /// A plan tree node: complex <c>(task label children)</c> → <c>{task, method, children}</c> (a generated label —
    /// an uninterned symbol — or NIL gives <c>method: null</c>); primitive <c>(cost action position)</c> →
    /// <c>{step, action, cost}</c>.
    /// </summary>
    public static void Node(Utf8JsonWriter w, object node)
    {
        var parts = Lisp.Iterate(node).ToList();
        w.WriteStartObject();
        if (parts.Count == 3 && Numbers.IsNumber(parts[0]))
        {
            w.WriteNumber("step", Convert.ToInt64(parts[2], CultureInfo.InvariantCulture));
            w.WritePropertyName("action");
            Value(w, parts[1]);
            w.WritePropertyName("cost");
            Cost(w, parts[0]);
        }
        else
        {
            w.WritePropertyName("task");
            Value(w, parts[0]);
            if (parts[1] is Symbol { IsInterned: true } label && !Lisp.IsNil(label)) w.WriteString("method", label.Name.ToLowerInvariant());
            else w.WriteNull("method");
            w.WriteStartArray("children");
            foreach (var child in Lisp.Iterate(parts[2])) Node(w, child);
            w.WriteEndArray();
        }
        w.WriteEndObject();
    }

    /// <summary>
    /// The lower-case name of an interned symbol (<c>":k"</c> for a keyword) when the input rules read that text back
    /// as the same symbol: no lower-case letters in the name, no character a name may not hold, no <c>:</c> inside,
    /// and the Lisp reader reads it as a symbol (not a number or dots). Otherwise null.
    /// </summary>
    static string? Constant(Symbol s)
    {
        if (!s.IsInterned || s.Name.Length == 0 || s.Name != s.Name.ToUpperInvariant() || s.Name.Contains(':')) return null;
        var text = (s.IsKeyword ? ":" : "") + s.Name.ToLowerInvariant();
        try
        {
            var forms = SExprReader.ReadAll(text);
            if (forms.Count != 1 || !ReferenceEquals(forms[0], s)) return null;
            return ReferenceEquals(Dsl.ToSymbol(text, "name"), s) ? text : null;
        }
        catch (Exception e) when (e is ReaderException or ArgumentException) { return null; }
    }

    /// <summary>Shortest round-trip text of a single-float, with <c>.0</c> added when it has no <c>.</c> or exponent.</summary>
    static string Single(float f)
    {
        var text = f.ToString("R", CultureInfo.InvariantCulture);
        return text.IndexOfAny(['.', 'E', 'e']) < 0 ? text + ".0" : text;
    }

    static bool IsProperList(Cons c)
    {
        object rest = c;
        while (rest is Cons n) rest = n.Cdr;
        return Lisp.IsNil(rest);
    }

    /// <summary>Lisp text for the <c>{"lisp"}</c> escape; a symbol name the reader would change is written between bars.</summary>
    static string Escape(object x) => x switch
    {
        Symbol { IsInterned: true, IsKeyword: false } s => "|" + s.Name.Replace("\\", "\\\\").Replace("|", "\\|") + "|",
        Symbol { IsKeyword: true } s => ":|" + s.Name.Replace("\\", "\\\\").Replace("|", "\\|") + "|",
        _ => SExprPrinter.Prin1(x, gensymPrefix: true),
    };
}
