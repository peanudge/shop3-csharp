using System.Numerics;
using Shop3.Evaluation;
using Shop3.Syntax;

namespace Shop3.Tests.Evaluation;

public class NumbersTests
{
    [Fact] public void IntegerDivision_GivesRatio() => Assert.Equal(new Ratio(1, 3), Numbers.Div(1L, 3L));
    [Fact] public void ExactDivision_GivesInteger() => Assert.Equal(2L, Numbers.Div(6L, 3L));
    [Fact] public void FloatContagion() => Assert.IsType<float>(Numbers.Mul(0.1f, 200L));

    [Fact]
    public void SingleFloatCostsCompareLikeSbcl()
    {
        // SBCL: (* .1 200) => 20.0 (single), (* .2 150) => 30.0, (* .1 150) => 15.0
        Assert.Equal(20.0f, Numbers.Mul(0.1f, 200L));
        Assert.Equal(30.0f, Numbers.Mul(0.2f, 150L));
        Assert.True(Numbers.NumEquals(Numbers.Add(15.0f, Numbers.Mul(0.1f, 150L)), 30.0f));
    }

    [Fact] public void Overflow_PromotesToBigInteger() => Assert.IsType<BigInteger>(Numbers.Add(long.MaxValue, 1L));

    [Fact]
    public void BigIntegerResultFittingLong_IsCanonicalizedToLong()
    {
        var r = Numbers.Sub(Numbers.Add(long.MaxValue, 1L), 1L);
        Assert.IsType<long>(r);
        Assert.Equal(long.MaxValue, r);
    }

    [Fact] public void MulOverflow_PromotesToBigInteger() =>
        Assert.Equal(new BigInteger(long.MaxValue) * 2, Numbers.Mul(long.MaxValue, 2L));

    [Fact] public void NegateMinValue_PromotesToBigInteger() =>
        Assert.Equal(-new BigInteger(long.MinValue), Numbers.Negate(long.MinValue));

    [Fact] public void RatioArithmetic_ReducesToInteger()
    {
        var third = Numbers.Div(1L, 3L);
        var sum = Numbers.Add(third, Numbers.Div(2L, 3L));
        Assert.IsType<long>(sum);
        Assert.Equal(1L, sum);
        Assert.Equal(new Ratio(5, 6), Numbers.Add(Numbers.Div(1L, 2L), third));
        Assert.Equal(new Ratio(-1, 2), Numbers.Div(1L, -2L));
    }

    [Fact] public void RatioWithFloat_GivesFloat() => Assert.Equal(0.5f, Numbers.Mul(Numbers.Div(1L, 2L), 1.0f));
    [Fact] public void FloatWithDouble_GivesDouble() => Assert.IsType<double>(Numbers.Add(1.0f, 2.0));
    [Fact] public void DivideByZero_Throws() => Assert.Throws<DivideByZeroException>(() => Numbers.Div(1L, 0L));

    [Fact]
    public void Compare_MixedTypes()
    {
        Assert.True(Numbers.Compare(Numbers.Div(1L, 3L), 1L) < 0);
        Assert.True(Numbers.Compare(2L, 1.5f) > 0);
        Assert.Equal(0, Numbers.Compare(Numbers.Div(1L, 2L), 0.5f));
        Assert.True(Numbers.NumEquals(1L, 1.0f));
        Assert.False(Numbers.NumEquals(Numbers.Div(1L, 3L), 0.33f));
    }

    [Fact] public void IsNumber()
    {
        Assert.True(Numbers.IsNumber(1L));
        Assert.True(Numbers.IsNumber(new Ratio(1, 2)));
        Assert.True(Numbers.IsNumber(1.5f));
        Assert.False(Numbers.IsNumber("1"));
        Assert.False(Numbers.IsNumber(Symbol.Nil));
    }

    [Fact] public void ToFloatAndDouble()
    {
        Assert.IsType<float>(Numbers.ToFloat(3L));
        Assert.Equal(0.5f, Numbers.ToFloat(new Ratio(1, 2)));
        Assert.Equal(0.5, Numbers.ToDouble(new Ratio(1, 2)));
    }

    [Theory]
    [InlineData(1L, "1.00")]
    [InlineData(0.1f, "0.10")]
    [InlineData(30.0f, "30.00")]
    [InlineData(0.125f, "0.13")]
    [InlineData(0.005f, "0.00")]
    [InlineData(1.005f, "1.00")]
    [InlineData(-0.5f, "-0.50")]
    [InlineData(0.0f, "0.00")]
    [InlineData(123456789.0f, "123456790.00")]
    [InlineData(0.999f, "1.00")]
    [InlineData(123456789L, "123456790.00")]
    [InlineData(5L, "5.00")]
    [InlineData(0.1, "0.10")]
    public void FormatCost(object x, string s) => Assert.Equal(s, Numbers.FormatCost(x));

    [Fact] public void FormatCost_Ratio()
    {
        // SBCL: (format nil "~,2f" 1/3) => "0.33", 2/3 => "0.67", 3/200 => "0.01", -1/3 => "-0.33"
        Assert.Equal("0.33", Numbers.FormatCost(new Ratio(1, 3)));
        Assert.Equal("0.67", Numbers.FormatCost(new Ratio(2, 3)));
        Assert.Equal("0.01", Numbers.FormatCost(new Ratio(3, 200)));
        Assert.Equal("-0.33", Numbers.FormatCost(new Ratio(-1, 3)));
        Assert.Equal("2.50", Numbers.FormatCost(new Ratio(5, 2)));
    }

    // Lisp.Eql / EqualP integration
    [Fact] public void Eql_ZeroAndNegativeZeroDiffer()
    {
        Assert.False(Lisp.Eql(0.0f, -0.0f));
        Assert.False(Lisp.Eql(0.0, -0.0));
        Assert.True(Lisp.Eql(0.0f, 0.0f));
    }

    [Fact] public void Eql_Ratio()
    {
        Assert.True(Lisp.Eql(new Ratio(1, 3), new Ratio(2, 6)));
        Assert.False(Lisp.Eql(new Ratio(1, 3), new Ratio(1, 2)));
        Assert.False(Lisp.Eql(new Ratio(1, 2), 0.5f));
        Assert.True(Lisp.Equal(new Ratio(1, 3), new Ratio(1, 3)));
    }

    [Fact] public void EqualP_Ratio()
    {
        Assert.True(Lisp.EqualP(new Ratio(1, 2), 0.5f));
        Assert.True(Lisp.EqualP(new Ratio(1, 3), new Ratio(1, 3)));
        Assert.False(Lisp.EqualP(new Ratio(1, 3), 1L));
        Assert.True(Lisp.EqualP(0.0f, -0.0f));
    }
}
