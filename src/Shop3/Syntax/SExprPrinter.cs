using System.Globalization;
using System.Text;

namespace Shop3.Syntax;

/// <summary>Prints S-expressions exactly as SBCL <c>princ</c> with <c>*print-pretty*</c> nil.</summary>
public static class SExprPrinter
{
    public static string Print(object x)
    {
        var sb = new StringBuilder();
        Write(sb, x, false, false);
        return sb.ToString();
    }

    /// <summary>
    /// Prints as <c>prin1</c>: like <see cref="Print"/>, but keywords keep their colon and strings are quoted. With
    /// <paramref name="gensymPrefix"/>, uninterned symbols get SBCL's <c>#:</c> prefix (<c>*print-gensym*</c> t).
    /// </summary>
    public static string Prin1(object x, bool gensymPrefix = false)
    {
        var sb = new StringBuilder();
        Write(sb, x, true, gensymPrefix);
        return sb.ToString();
    }

    static void Write(StringBuilder sb, object x, bool prin1, bool gensymPrefix)
    {
        switch (x)
        {
            case Cons c:
                sb.Append('(');
                Write(sb, c.Car, prin1, gensymPrefix);
                object rest = c.Cdr;
                while (rest is Cons n)
                {
                    sb.Append(' ');
                    Write(sb, n.Car, prin1, gensymPrefix);
                    rest = n.Cdr;
                }
                if (!Lisp.IsNil(rest))
                {
                    sb.Append(" . ");
                    Write(sb, rest, prin1, gensymPrefix);
                }
                sb.Append(')');
                break;
            case Symbol s:
                // princ omits the package prefix, so keywords print without ':' (SBCL: (princ :kw) => KW).
                if (prin1 && s.IsKeyword) sb.Append(':');
                else if (prin1 && gensymPrefix && !s.IsInterned && !ReferenceEquals(s, Symbol.ShopInop)) sb.Append("#:");
                sb.Append(s.Name);
                break;
            case string str:
                if (prin1) sb.Append('"').Append(str.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"');
                else sb.Append(str);
                break;
            case float f:
                sb.Append(FormatFloat(f, false));
                break;
            case double d:
                sb.Append(FormatFloat(d, true));
                break;
            default:
                sb.Append(Convert.ToString(x, CultureInfo.InvariantCulture));
                break;
        }
    }

    /// <summary>SBCL float printing: fixed for 1e-3 &lt;= |x| &lt; 1e7, else scientific; "d" marker for doubles.</summary>
    static string FormatFloat(double v, bool isDouble)
    {
        string marker = isDouble ? "d" : "e";
        if (double.IsNaN(v) || double.IsInfinity(v)) return v.ToString(CultureInfo.InvariantCulture);
        bool neg = double.IsNegative(v);
        string sign = neg ? "-" : "";
        if (v == 0) return sign + (isDouble ? "0.0d0" : "0.0");

        string r = isDouble
            ? Math.Abs(v).ToString("R", CultureInfo.InvariantCulture)
            : Math.Abs((float)v).ToString("R", CultureInfo.InvariantCulture);
        // Decompose to digits and k such that value = 0.DIGITS x 10^k.
        int exp = 0;
        int e = r.IndexOfAny(['E', 'e']);
        if (e >= 0)
        {
            exp = int.Parse(r[(e + 1)..], CultureInfo.InvariantCulture);
            r = r[..e];
        }
        int dot = r.IndexOf('.');
        string digits = dot >= 0 ? r.Remove(dot, 1) : r;
        int k = (dot >= 0 ? dot : r.Length) + exp;
        int lead = digits.Length - digits.TrimStart('0').Length;
        digits = digits[lead..].TrimEnd('0');
        k -= lead;
        if (digits.Length == 0) digits = "0";

        int sci = k - 1; // decimal exponent of the leading digit
        if (sci >= -3 && sci <= 6)
        {
            string body;
            if (k <= 0) body = "0." + new string('0', -k) + digits;
            else if (k >= digits.Length) body = digits + new string('0', k - digits.Length) + ".0";
            else body = digits[..k] + "." + digits[k..];
            return sign + body + (isDouble ? "d0" : "");
        }
        string frac = digits.Length > 1 ? digits[1..] : "0";
        return sign + digits[0] + "." + frac + marker + sci.ToString(CultureInfo.InvariantCulture);
    }
}
