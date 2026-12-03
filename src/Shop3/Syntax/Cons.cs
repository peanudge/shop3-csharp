using System.Numerics;

namespace Shop3.Syntax;

public sealed class Cons(object car, object cdr)
{
    public object Car { get; set; } = car;
    public object Cdr { get; set; } = cdr;
}

/// <summary>Common Lisp list helpers and equality predicates.</summary>
public static class Lisp
{
    public static bool IsNil(object x) => ReferenceEquals(x, Symbol.Nil);

    public static object List(params object[] items) => ListStar([.. items, Symbol.Nil]);

    /// <summary>Like CL LIST*: the last item is the tail of the list.</summary>
    public static object ListStar(params object[] items)
    {
        if (items.Length == 0) return Symbol.Nil;
        object result = items[^1];
        for (int i = items.Length - 2; i >= 0; i--) result = new Cons(items[i], result);
        return result;
    }

    public static IEnumerable<object> Iterate(object list)
    {
        while (list is Cons c)
        {
            yield return c.Car;
            list = c.Cdr;
        }
    }

    public static int Length(object list) => Iterate(list).Count();

    /// <summary>True for NIL or a proper (nil-terminated) list.</summary>
    public static bool IsList(object x)
    {
        while (x is Cons c) x = c.Cdr;
        return IsNil(x);
    }

    public static object Reverse(object list)
    {
        object result = Symbol.Nil;
        foreach (var item in Iterate(list)) result = new Cons(item, result);
        return result;
    }

    public static bool Eql(object a, object b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (IsNumber(a) && a.GetType() == b.GetType()) return a.Equals(b);
        return false;
    }

    public static bool Equal(object a, object b)
    {
        while (true)
        {
            if (a is Cons ca && b is Cons cb)
            {
                if (!Equal(ca.Car, cb.Car)) return false;
                a = ca.Cdr;
                b = cb.Cdr;
                continue;
            }
            if (a is string sa && b is string sb) return sa == sb;
            return Eql(a, b);
        }
    }

    public static bool EqualP(object a, object b)
    {
        while (true)
        {
            if (a is Cons ca && b is Cons cb)
            {
                if (!EqualP(ca.Car, cb.Car)) return false;
                a = ca.Cdr;
                b = cb.Cdr;
                continue;
            }
            if (a is string sa && b is string sb) return string.Equals(sa, sb, StringComparison.OrdinalIgnoreCase);
            if (IsNumber(a) && IsNumber(b)) return NumericEquals(a, b);
            return Eql(a, b);
        }
    }

    static bool IsNumber(object x) => x is long or int or float or double or BigInteger;

    static bool IsIntegral(object x) => x is long or int or BigInteger;

    static BigInteger ToBig(object x) => x switch
    {
        long l => l,
        int i => i,
        BigInteger b => b,
        _ => throw new ArgumentException("not integral"),
    };

    static double ToDouble(object x) => x switch
    {
        long l => l,
        int i => i,
        float f => f,
        double d => d,
        BigInteger b => (double)b,
        _ => throw new ArgumentException("not a number"),
    };

    static bool NumericEquals(object a, object b) =>
        IsIntegral(a) && IsIntegral(b) ? ToBig(a) == ToBig(b) : ToDouble(a) == ToDouble(b);
}
