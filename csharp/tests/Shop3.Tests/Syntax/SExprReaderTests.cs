using Shop3.Syntax;

namespace Shop3.Tests.Syntax;

public class SExprReaderTests
{
    [Fact] public void ReadsDottedAndQuote() =>
        Assert.Equal("((?G . ?REST) (QUOTE X))", SExprPrinter.Print(SExprReader.ReadOne("((?g . ?rest) 'x)")));

    [Fact] public void ReadsNumbers()
    {
        Assert.IsType<long>(SExprReader.ReadOne("12"));
        Assert.IsType<float>(SExprReader.ReadOne(".1"));
        Assert.IsType<float>(SExprReader.ReadOne("1e3"));
        Assert.IsType<float>(SExprReader.ReadOne("1.5f0"));
        Assert.IsType<double>(SExprReader.ReadOne("1.5d0"));
        Assert.Equal(new Ratio(1, 3), SExprReader.ReadOne("1/3"));
        Assert.Equal(-5L, SExprReader.ReadOne("-5"));
        Assert.Equal(2L, SExprReader.ReadOne("4/2"));
        Assert.IsType<System.Numerics.BigInteger>(SExprReader.ReadOne("123456789012345678901234567890"));
    }

    [Fact] public void DropsPackagePrefix() => Assert.Same(Symbol.Intern("FOO"), SExprReader.ReadOne("shop-user::foo"));
    [Fact] public void DropsSinglePackagePrefix() => Assert.Same(Symbol.Intern("FOO"), SExprReader.ReadOne("shop:foo"));
    [Fact] public void KeywordIsDistinct() => Assert.True(((Symbol)SExprReader.ReadOne(":first")).IsKeyword);
    [Fact] public void BarsKeepCase() => Assert.Same(Symbol.Intern("Foo"), SExprReader.ReadOne("|Foo|"));
    [Fact] public void NilReads()
    {
        Assert.Same(Symbol.Nil, SExprReader.ReadOne("()"));
        Assert.Same(Symbol.Nil, SExprReader.ReadOne("nil"));
    }

    [Fact] public void ReaderMacros()
    {
        Assert.Equal("(BACKQUOTE (A (UNQUOTE B) (UNQUOTE-SPLICING C)))", SExprPrinter.Print(SExprReader.ReadOne("`(a ,b ,@c)")));
        Assert.Equal("(FUNCTION F)", SExprPrinter.Print(SExprReader.ReadOne("#'f")));
    }

    [Fact] public void CommentsAndStrings()
    {
        var forms = SExprReader.ReadAll("; hi\n(a #| x #| nested |# y |# b) \"q\\\"r\" ; tail");
        Assert.Equal(2, forms.Count);
        Assert.Equal("(A B)", SExprPrinter.Print(forms[0]));
        Assert.Equal("q\"r", forms[1]);
    }

    [Fact] public void ReadTimeEval_Rejected() => Assert.Throws<ReaderException>(() => SExprReader.ReadAll("#.(foo)"));
    [Fact] public void UnbalancedRejected()
    {
        var e = Assert.Throws<ReaderException>(() => SExprReader.ReadAll("(a\n b"));
        Assert.Contains("end of file", e.Message);
        Assert.Throws<ReaderException>(() => SExprReader.ReadAll(")"));
    }

    [Fact] public void RecordsLine()
    {
        var forms = SExprReader.ReadAll("\n\n(defdomain x ())", "d.lisp");
        Assert.True(SourcePositions.TryGet(forms[0], out var pos) && pos.Line == 3 && pos.File == "d.lisp");
    }

    [Fact] public void RoundTripsDeliveryFixture()
    {
        var text = File.ReadAllText(TestPaths.Repo("../docs/getting-started/delivery.lisp"));
        Assert.Equal(3, SExprReader.ReadAll(text).Count); // in-package, defdomain, defproblem
    }
}
