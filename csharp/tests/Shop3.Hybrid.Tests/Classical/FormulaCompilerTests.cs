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
        var atom = Assert.Single(c.Positive);
        Assert.StartsWith("(AT A ?P", SExprPrinter.Print(atom).ToUpperInvariant()); // the variable is renamed to stay local
        Assert.Single(Vars(atom));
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

    static string Or10(string v) => "(or " + string.Join(" ", Enumerable.Range(0, 10).Select(i => $"(at {v} p{i})")) + ")";

    static IEnumerable<Symbol> Vars(object atom) =>
        Lisp.Iterate(atom).OfType<Symbol>().Where(x => x.IsVariable);

    [Fact]
    public void SiblingExists_GetDistinctVariables()
    {
        Assert.True(Compile("(and (exists (?p) ((at a ?p))) (exists (?p) ((at b ?p))))", out var dnf));
        var c = Assert.Single(dnf);
        Assert.Equal(2, c.Positive.SelectMany(Vars).Distinct().Count());
    }

    [Fact]
    public void ExistsInOrBranches_GetDistinctVariables()
    {
        Assert.True(Compile("(and (or (exists (?p) ((at a ?p))) (room r1)) (exists (?p) ((at b ?p))))", out var dnf));
        Assert.Equal(2, dnf.Count);
        var first = dnf[0].Positive.SelectMany(Vars).ToList();
        Assert.Equal(2, first.Distinct().Count());
    }

    [Fact]
    public void ExistsWithBounds_FourElementForm()
    {
        Assert.True(Compile("(exists (?p) ((room ?p)) ((at a ?p)))", out var dnf));
        var c = Assert.Single(dnf);
        Assert.Equal(2, c.Positive.Count);
        Assert.Single(c.Positive.SelectMany(Vars).Distinct());
    }

    [Fact]
    public void CapBoundary_ExactlyMaxAccepted()
    {
        Assert.True(Compile($"(and {Or10("a")} {Or10("b")} {Or10("c")})", out var dnf));
        Assert.Equal(1000, dnf.Count);
    }

    [Fact]
    public void CapBoundary_OneMoreFactorRejected() =>
        Assert.False(Compile($"(and {Or10("a")} {Or10("b")} {Or10("c")} (or (room r1) (room r2)))", out _));

    [Fact]
    public void NotOfStaticAxiomAtom_Accepted()
    {
        Assert.True(Compile("(not (place p1))", out var dnf));
        Assert.Single(Assert.Single(dnf).Negative);
    }

    [Fact]
    public void NotOfDynamicAxiomAtom_Rejected() => Assert.False(Compile("(not (occupied p1))", out _));

    [Fact]
    public void ForallWithOrBody_Rejected() =>
        Assert.False(Compile("(forall (?r) ((room ?r)) ((or (painted ?r) (at a ?r))))", out _));

    [Fact]
    public void ForallWithStaticAxiomBounds_Accepted() =>
        Assert.True(Compile("(forall (?r) ((place ?r)) ((painted ?r)))", out _));

    [Fact]
    public void ForallInsideAnd_WithOtherLiteral()
    {
        Assert.True(Compile("(and (at a p1) (forall (?r) ((room ?r)) ((painted ?r))))", out var dnf));
        var c = Assert.Single(dnf);
        Assert.Single(c.Positive);
        Assert.Single(c.Foralls);
    }

    [Fact]
    public void UnsafeNegative_Rejected() => Assert.False(Compile("(not (at a ?p))", out _));

    [Fact]
    public void NegativeBoundByPositive_Accepted() => Assert.True(Compile("(and (at b ?p) (not (at a ?p)))", out _));

    [Fact]
    public void UnsafeNegativeInExists_Rejected() => Assert.False(Compile("(exists (?p) ((not (at a ?p))))", out _));

    [Fact]
    public void UnsafeNegativeInForallBody_Rejected() =>
        Assert.False(Compile("(forall (?r) ((room ?r)) ((not (at a ?q))))", out _));

    [Fact]
    public void NegativeInForallBody_BoundByForallVar_Accepted() =>
        Assert.True(Compile("(forall (?r) ((room ?r)) ((not (painted ?r))))", out _));

    [Fact]
    public void NegativeBeforeItsBindingPositive_Rejected() =>
        // The prover proves NOT left to right with the bindings made so far: here ?p is still unbound.
        Assert.False(Compile("(and (not (painted ?p)) (room ?p))", out _));

    [Fact]
    public void NegativeAfterItsBindingPositive_Accepted() =>
        Assert.True(Compile("(and (room ?p) (not (painted ?p)))", out _));

    [Fact]
    public void NegativeAfterOrThatBindsInEveryBranch_Accepted() =>
        Assert.True(Compile("(and (or (room ?p) (at a ?p)) (not (painted ?p)))", out _));

    [Fact]
    public void NegativeBeforeOrThatBinds_Rejected() =>
        Assert.False(Compile("(and (not (painted ?p)) (or (room ?p) (at a ?p)))", out _));

    [Fact]
    public void NegativeBeforeItsBindingPositiveInForallBody_Rejected() =>
        Assert.False(Compile("(forall (?r) ((room ?r)) ((not (at ?r ?q)) (at a ?q)))", out _));

    [Fact]
    public void NegativeBoundByHeadVariable_AcceptedOnlyWhenPassed()
    {
        var formula = SExprReader.ReadOne("(not (painted ?h))");
        Assert.True(FormulaCompiler.TryToDnf(formula, Statics, out _, new HashSet<Symbol> { Symbol.Intern("?H") }));
        Assert.False(FormulaCompiler.TryToDnf(formula, Statics, out _));
    }

    [Fact]
    public void VariableHeadAtom_Rejected() => Assert.False(Compile("(?p a)", out _));
}
