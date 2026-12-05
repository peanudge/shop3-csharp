using Shop3.Syntax;

namespace Shop3.Tests.Syntax;

public class SExprPrinterTests
{
    // Expected values verified against SBCL princ (*print-pretty* nil).
    [Theory]
    [InlineData("1.0", "1.0"), InlineData(".1", "0.1"), InlineData("15.0", "15.0"), InlineData("1.0d0", "1.0d0")]
    [InlineData("10000000.0", "1.0e7"), InlineData("9999999.0", "9999999.0"), InlineData("0.001", "0.001")]
    [InlineData("0.0001", "1.0e-4"), InlineData("1.5e10", "1.5e10"), InlineData("12345678.9", "1.2345679e7")]
    [InlineData("1.0d7", "1.0d7"), InlineData("1.0d-4", "1.0d-4"), InlineData("0.001d0", "0.001d0")]
    [InlineData("123456.789d0", "123456.789d0"), InlineData("-1.5e7", "-1.5e7"), InlineData("0.0", "0.0")]
    [InlineData("-0.0", "-0.0"), InlineData("0.0d0", "0.0d0"), InlineData("-0.5", "-0.5"), InlineData("1.5d-5", "1.5d-5")]
    public void PrintsFloatsLikeSbcl(string input, string printed) =>
        Assert.Equal(printed, SExprPrinter.Print(SExprReader.ReadOne(input)));

    [Theory]
    [InlineData("(1 . 2)", "(1 . 2)"), InlineData("(1 (2 . 3))", "(1 (2 . 3))"), InlineData("()", "NIL")]
    [InlineData("(a nil (b))", "(A NIL (B))"), InlineData("1/3", "1/3"), InlineData("(1 2 . 3)", "(1 2 . 3)")]
    [InlineData("\"a b\"", "a b"), InlineData("|Foo|", "Foo"), InlineData("(\"x\" 7)", "(x 7)")]
    public void PrintsStructure(string input, string printed) =>
        Assert.Equal(printed, SExprPrinter.Print(SExprReader.ReadOne(input)));

    [Fact] public void Keywords_PrintWithoutColon_LikePrinc() =>
        // SBCL: (princ :kw) => KW
        Assert.Equal("(KW X)", SExprPrinter.Print(SExprReader.ReadOne("(:kw x)")));

    [Fact]
    public void Prin1KeepsKeywordColonsAndQuotesStrings() =>
        Assert.Equal("(:ORDERED (:TASK A \"x\\\"y\") 1.0)", SExprPrinter.Prin1(SExprReader.ReadOne("(:ordered (:task a \"x\\\"y\") 1.0)")));
}
