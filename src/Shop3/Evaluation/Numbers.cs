using System.Globalization;
using System.Numerics;
using Shop3.Syntax;

namespace Shop3.Evaluation;

/// <summary>
/// Common Lisp (SBCL) numeric tower. Representations: long / BigInteger (integers, canonical:
/// anything fitting in long is long), Ratio, float (single), double.
/// </summary>
public static class Numbers
{
    public static bool IsNumber(object x) => x is long or int or BigInteger or Ratio or float or double;

    static bool IsRational(object x) => x is long or int or BigInteger or Ratio;

    static BigInteger Big(object x) => x switch
    {
        long l => l,
        int i => i,
        BigInteger b => b,
        _ => throw new ArgumentException($"not an integer: {x}"),
    };

    /// <summary>Canonical integer: long when it fits, else BigInteger.</summary>
    static object Norm(BigInteger b) => b >= long.MinValue && b <= long.MaxValue ? (object)(long)b : b;

    static object MakeRatio(BigInteger num, BigInteger den)
    {
        var r = new Ratio(num, den);
        return r.Denominator.IsOne ? Norm(r.Numerator) : r;
    }

    static (BigInteger Num, BigInteger Den) AsRational(object x) => x switch
    {
        Ratio r => (r.Numerator, r.Denominator),
        _ => (Big(x), BigInteger.One),
    };

    static void RequireNumber(object x)
    {
        if (!IsNumber(x)) throw new ArgumentException($"not a number: {x}");
    }

    /// <summary>Lisp <c>(float x)</c>: single-float.</summary>
    public static object ToFloat(object x) => ToSingle(x);

    static float ToSingle(object x) => x switch
    {
        float f => f,
        double d => (float)d,
        long l => l,
        int i => i,
        BigInteger b => (float)b,
        Ratio r => (float)((double)r.Numerator / (double)r.Denominator),
        _ => throw new ArgumentException($"not a number: {x}"),
    };

    public static double ToDouble(object x) => x switch
    {
        double d => d,
        float f => f,
        long l => l,
        int i => i,
        BigInteger b => (double)b,
        Ratio r => (double)r.Numerator / (double)r.Denominator,
        _ => throw new ArgumentException($"not a number: {x}"),
    };

    enum Kind { Rational, Single, Double }

    static Kind Contagion(object a, object b)
    {
        RequireNumber(a);
        RequireNumber(b);
        if (a is double || b is double) return Kind.Double;
        if (a is float || b is float) return Kind.Single;
        return Kind.Rational;
    }

    public static object Add(object a, object b) => Contagion(a, b) switch
    {
        Kind.Double => ToDouble(a) + ToDouble(b),
        Kind.Single => ToSingle(a) + ToSingle(b),
        _ when a is long x && b is long y => AddLong(x, y),
        _ => RatOp(a, b, (n1, d1, n2, d2) => (n1 * d2 + n2 * d1, d1 * d2)),
    };

    public static object Sub(object a, object b) => Contagion(a, b) switch
    {
        Kind.Double => ToDouble(a) - ToDouble(b),
        Kind.Single => ToSingle(a) - ToSingle(b),
        _ when a is long x && b is long y => SubLong(x, y),
        _ => RatOp(a, b, (n1, d1, n2, d2) => (n1 * d2 - n2 * d1, d1 * d2)),
    };

    public static object Mul(object a, object b) => Contagion(a, b) switch
    {
        Kind.Double => ToDouble(a) * ToDouble(b),
        Kind.Single => ToSingle(a) * ToSingle(b),
        _ => RatOp(a, b, (n1, d1, n2, d2) => (n1 * n2, d1 * d2)),
    };

    public static object Div(object a, object b)
    {
        switch (Contagion(a, b))
        {
            case Kind.Double:
                if (ToDouble(b) == 0) throw new DivideByZeroException();
                return ToDouble(a) / ToDouble(b);
            case Kind.Single:
                if (ToSingle(b) == 0) throw new DivideByZeroException();
                return ToSingle(a) / ToSingle(b);
            default:
                return RatOp(a, b, (n1, d1, n2, d2) =>
                {
                    if (n2.IsZero) throw new DivideByZeroException();
                    return (n1 * d2, d1 * n2);
                });
        }
    }

    public static object Negate(object a) => a switch
    {
        long l => l == long.MinValue ? (object)(-(BigInteger)l) : -l,
        int i => -(long)i,
        BigInteger b => Norm(-b),
        Ratio r => new Ratio(-r.Numerator, r.Denominator),
        float f => -f,
        double d => -d,
        _ => throw new ArgumentException($"not a number: {a}"),
    };

    static object AddLong(long x, long y)
    {
        long r = unchecked(x + y);
        return ((x ^ r) & (y ^ r)) < 0 ? (object)((BigInteger)x + y) : r;
    }

    static object SubLong(long x, long y)
    {
        long r = unchecked(x - y);
        return ((x ^ y) & (x ^ r)) < 0 ? (object)((BigInteger)x - y) : r;
    }

    static object RatOp(object a, object b, Func<BigInteger, BigInteger, BigInteger, BigInteger, (BigInteger, BigInteger)> op)
    {
        var (n1, d1) = AsRational(a);
        var (n2, d2) = AsRational(b);
        var (n, d) = op(n1, d1, n2, d2);
        return MakeRatio(n, d);
    }

    public static int Compare(object a, object b)
    {
        RequireNumber(a);
        RequireNumber(b);
        if (a is long la && b is long lb) return la.CompareTo(lb);
        if (a is double || b is double)
        {
            // float -> double is exact; rational vs double compared exactly below.
            if (IsRational(a) || IsRational(b)) return CompareExact(a, b);
            return ToDouble(a).CompareTo(ToDouble(b));
        }
        if (a is float fa && b is float fb) return fa.CompareTo(fb);
        return CompareExact(a, b);
    }

    public static bool NumEquals(object a, object b) => Compare(a, b) == 0;

    static int CompareExact(object a, object b)
    {
        // Non-finite floats: fall back to double comparison.
        if (a is float or double && !double.IsFinite(ToDouble(a))) return ToDouble(a).CompareTo(ToDouble(b));
        if (b is float or double && !double.IsFinite(ToDouble(b))) return ToDouble(a).CompareTo(ToDouble(b));
        var (n1, d1) = ExactRational(a);
        var (n2, d2) = ExactRational(b);
        return (n1 * d2).CompareTo(n2 * d1);
    }

    /// <summary>Exact rational value of any number (floats are converted exactly, as CL <c>rational</c>).</summary>
    static (BigInteger Num, BigInteger Den) ExactRational(object x) => x switch
    {
        float f => ExactDouble(f),
        double d => ExactDouble(d),
        _ => AsRational(x),
    };

    static (BigInteger, BigInteger) ExactDouble(double d)
    {
        long bits = BitConverter.DoubleToInt64Bits(d);
        bool neg = bits < 0;
        int exp = (int)((bits >> 52) & 0x7FF);
        long mant = bits & 0xFFFFFFFFFFFFFL;
        if (exp == 0) exp++; else mant |= 1L << 52;
        exp -= 1075;
        BigInteger num = mant;
        BigInteger den = BigInteger.One;
        if (exp > 0) num <<= exp; else den <<= -exp;
        if (neg) num = -num;
        var g = BigInteger.GreatestCommonDivisor(num, den);
        return g.IsOne || g.IsZero ? (num, den) : (num / g, den / g);
    }

    /// <summary>Lisp <c>(format nil "~,2f" x)</c>.</summary>
    public static string FormatCost(object x)
    {
        RequireNumber(x);
        // SBCL converts rationals to single-float before printing.
        if (x is Ratio) x = ToSingle(x);
        if (x is long or int or BigInteger) return Big(x).ToString(CultureInfo.InvariantCulture) + ".00";

        double d = ToDouble(x);
        bool neg = d < 0 || (d == 0 && double.IsNegative(d));
        var (en, ed) = ExactDouble(Math.Abs(d));

        // Shortest round-trip decimal (what SBCL's dragon4 produces first).
        string shortest = x is float f ? Math.Abs(f).ToString("R", CultureInfo.InvariantCulture)
                                       : Math.Abs(d).ToString("R", CultureInfo.InvariantCulture);
        var (sn, sd) = ParseDecimal(shortest);
        BigInteger scaled;
        if ((sn * 100 % sd).IsZero) scaled = sn * 100 / sd; // at most 2 fractional digits: exact
        else scaled = (2 * en * 100 + ed) / (2 * ed);       // round half up on the exact value

        var s = scaled.ToString(CultureInfo.InvariantCulture).PadLeft(3, '0');
        return (neg ? "-" : "") + s[..^2] + "." + s[^2..];
    }

    static (BigInteger Num, BigInteger Den) ParseDecimal(string s)
    {
        int exp = 0;
        int e = s.IndexOfAny(['E', 'e']);
        if (e >= 0)
        {
            exp = int.Parse(s[(e + 1)..], CultureInfo.InvariantCulture);
            s = s[..e];
        }
        int dot = s.IndexOf('.');
        if (dot >= 0)
        {
            exp -= s.Length - dot - 1;
            s = s.Remove(dot, 1);
        }
        BigInteger num = BigInteger.Parse(s, CultureInfo.InvariantCulture);
        return exp >= 0 ? (num * BigInteger.Pow(10, exp), BigInteger.One) : (num, BigInteger.Pow(10, -exp));
    }
}
