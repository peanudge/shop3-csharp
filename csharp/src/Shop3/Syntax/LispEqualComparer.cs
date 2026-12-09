namespace Shop3.Syntax;

/// <summary>
/// EQUAL (<see cref="Lisp.Equal"/>) as an <see cref="IEqualityComparer{T}"/>: conses by structure, strings by content,
/// numbers by EQL (same type and value; a boxed int is the long the reader makes), anything else by reference. The
/// hash is consistent with it. Used for the state's atom sets (<c>MixedState</c>) and for <c>ShopUnion</c>'s
/// membership test (ADR-020).
/// </summary>
internal sealed class LispEqualComparer : IEqualityComparer<object>
{
    public static readonly LispEqualComparer Instance = new();

    LispEqualComparer() { }

    public new bool Equals(object? a, object? b) => ReferenceEquals(a, b) || (a is not null && b is not null && Lisp.Equal(a, b));
    public int GetHashCode(object o)
    {
        var h = new HashCode();
        Hash(ref h, o);
        return h.ToHashCode();
    }
    static void Hash(ref HashCode h, object o)
    {
        while (o is Cons c)
        {
            Hash(ref h, c.Car);
            o = c.Cdr;
        }
        switch (o)
        {
            case double d: h.Add(BitConverter.DoubleToInt64Bits(d)); break;
            case float f: h.Add(BitConverter.SingleToInt32Bits(f)); break;
            case int i: h.Add((long)i); break; // EQL treats int as long
            default: h.Add(o); break; // Symbol: reference hash; string/integers/Ratio: value hash
        }
    }
}
