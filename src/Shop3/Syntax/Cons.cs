using Shop3.Evaluation;

namespace Shop3.Syntax;

/// <summary>
/// A Lisp cons cell. <see cref="Car"/> and <see cref="Cdr"/> are settable, as in Lisp, but the engine treats every
/// cons it is given as immutable data: do not mutate a cons after passing it in, or one reachable from a loaded
/// <see cref="Model.Domain"/> or <see cref="Model.Problem"/> (its operators, methods, state or tasks); that changes the
/// domain or problem for every later and concurrent search. Build a new list instead (<see cref="Lisp.List"/>).
/// </summary>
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

    /// <summary>
    /// The reader's representation of a C#-built S-expression: boxed <c>int</c>, <c>short</c>, <c>sbyte</c>,
    /// <c>byte</c>, <c>ushort</c> and <c>uint</c> become <c>long</c> (the reader's integer), deep through conses. Returns
    /// <paramref name="x"/> itself when nothing changes. Applied where C# values enter the engine (final review I1).
    /// </summary>
    internal static object Canonicalize(object x)
    {
        switch (x)
        {
            case int i: return (long)i;
            case short i: return (long)i;
            case sbyte i: return (long)i;
            case byte i: return (long)i;
            case ushort i: return (long)i;
            case uint i: return (long)i;
            case Cons c:
                var a = Canonicalize(c.Car);
                var d = Canonicalize(c.Cdr);
                return ReferenceEquals(a, c.Car) && ReferenceEquals(d, c.Cdr) ? c : new Cons(a, d);
            default: return x;
        }
    }

    public static bool Eql(object a, object b)
    {
        if (ReferenceEquals(a, b)) return true;
        // A boxed int is the same Lisp integer as the long the reader makes (safety net behind Canonicalize).
        if (a is int ia) a = (long)ia;
        if (b is int ib) b = (long)ib;
        if (!IsNumber(a) || a.GetType() != b.GetType()) return false;
        return a switch
        {
            float fa => BitConverter.SingleToInt32Bits(fa) == BitConverter.SingleToInt32Bits((float)b),
            double da => BitConverter.DoubleToInt64Bits(da) == BitConverter.DoubleToInt64Bits((double)b),
            _ => a.Equals(b),
        };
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
            if (a is char ca1 && b is char cb1) return char.ToUpperInvariant(ca1) == char.ToUpperInvariant(cb1); // CHAR-EQUAL
            if (IsNumber(a) && IsNumber(b)) return Numbers.NumEquals(a, b);
            return Eql(a, b);
        }
    }

    static bool IsNumber(object x) => Numbers.IsNumber(x);
}
