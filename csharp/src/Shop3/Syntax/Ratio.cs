using System.Numerics;

namespace Shop3.Syntax;

/// <summary>
/// A Common Lisp ratio: always normalized (gcd 1, positive denominator).
/// Numbers never produces a Ratio with denominator 1; it returns an integer instead.
/// </summary>
public readonly struct Ratio : IEquatable<Ratio>
{
    public BigInteger Numerator { get; }
    public BigInteger Denominator { get; }

    public Ratio(BigInteger num, BigInteger den)
    {
        if (den.IsZero) throw new DivideByZeroException();
        if (den.Sign < 0) { num = -num; den = -den; }
        var g = BigInteger.GreatestCommonDivisor(num, den);
        if (!g.IsOne) { num /= g; den /= g; }
        Numerator = num;
        Denominator = den;
    }

    public bool Equals(Ratio other) => Numerator == other.Numerator && Denominator == other.Denominator;
    public override bool Equals(object? obj) => obj is Ratio r && Equals(r);
    public override int GetHashCode() => HashCode.Combine(Numerator, Denominator);
    public override string ToString() => $"{Numerator}/{Denominator}";
}
