using Shop3.Hybrid.Classical;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>Can a precondition or goal be written as "one of several lists of atoms"?</summary>
public class FormulaCompilerTests
{
    const string Text = """
        (defdomain d
          ((:operator (!move ?x ?from ?to) ((at ?x ?from) (connected ?from ?to)) ((at ?x ?from)) ((at ?x ?to)))
           (:operator (!paint-all) () () ((forall (?r) ((room ?r)) ((painted ?r)))))
           (:- (place ?p) ((room ?p)))
           (:- (occupied ?p) ((at ?x ?p)))
           (:- (quiet ?p) ((room ?p) (not (noisy ?p))))))
        """;

    static readonly StaticAnalysis Statics = Analyze();

    static StaticAnalysis Analyze()
    {
        var lib = new Shop3Library();
        lib.LoadText(Text);
        return StaticAnalysis.Of(lib.LastDomain!);
    }

    static bool Compile(string formula, out IReadOnlyList<LiftedConjunction> dnf) =>
        FormulaCompiler.TryToDnf(SExprReader.ReadOne(formula), Statics, out dnf);

    [Fact]
    public void AndOfAtoms_OneConjunction()
    {
        Assert.True(Compile("(and (at a p1) (not (at b p1)))", out var dnf));
        var c = Assert.Single(dnf);
        Assert.Single(c.Positive);
        Assert.Single(c.Negative);
    }

    [Fact]
    public void OrDistributes()
    {
        Assert.True(Compile("(and (or (at a p1) (at a p2)) (room r1))", out var dnf));
        Assert.Equal(2, dnf.Count);
        Assert.All(dnf, c => Assert.Equal(2, c.Positive.Count));
    }

    [Fact]
    public void Exists_FlattensIntoConjunction()
    {
        Assert.True(Compile("(exists (?p) ((at a ?p)))", out var dnf));
        var c = Assert.Single(dnf);
        Assert.Equal("(AT A ?P)", SExprPrinter.Print(Assert.Single(c.Positive)).ToUpperInvariant());
    }

    [Fact]
    public void StaticAxiomAtom_StaysPositive()
    {
        Assert.True(Compile("(place p1)", out var dnf));
        Assert.Single(Assert.Single(dnf).Positive);
    }

    [Fact]
    public void ForallWithStaticBounds_Accepted()
    {
        Assert.True(Compile("(forall (?r) ((room ?r)) ((painted ?r)))", out var dnf));
        Assert.Single(Assert.Single(dnf).Foralls);
    }

    [Fact]
    public void ForallWithDynamicBounds_Rejected() =>
        Assert.False(Compile("(forall (?x) ((at ?x p1)) ((painted p1)))", out _));

    [Theory]
    [InlineData("(eval 1)")]
    [InlineData("(call + 1 2)")]
    [InlineData("(setof ?x (at ?x p1) ?l)")]
    [InlineData("(imply (at a p1) (at b p1))")]
    [InlineData("(not (and (at a p1) (at b p1)))")]
    [InlineData("(occupied p1)")]
    public void RejectedConstructs(string formula) => Assert.False(Compile(formula, out _));

    [Fact]
    public void NilFormula_OneEmptyConjunction()
    {
        Assert.True(FormulaCompiler.TryToDnf(Symbol.Nil, Statics, out var dnf));
        var c = Assert.Single(dnf);
        Assert.Empty(c.Positive);
        Assert.Empty(c.Negative);
        Assert.Empty(c.Foralls);
    }

    [Fact]
    public void TooManyConjunctions_Rejected()
    {
        var ors = string.Join(" ", Enumerable.Range(0, 11).Select(i => $"(or (at a p{i}) (at b p{i}))"));
        Assert.False(Compile($"(and {ors})", out _));
    }
}
