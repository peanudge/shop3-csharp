using Shop3.Hybrid.Classical;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>Which predicates never change while planning (they play the role of PDDL types)?</summary>
public class StaticAnalysisTests
{
    const string Text = """
        (defdomain d
          ((:operator (!move ?x ?from ?to) ((at ?x ?from) (connected ?from ?to)) ((at ?x ?from)) ((at ?x ?to)))
           (:operator (!paint-all) () () ((forall (?r) ((room ?r)) ((painted ?r)))))
           (:- (place ?p) ((room ?p)))
           (:- (occupied ?p) ((at ?x ?p)))
           (:- (quiet ?p) ((room ?p) (not (noisy ?p))))))
        """;

    static StaticAnalysis Analyze()
    {
        var lib = new Shop3Library();
        lib.LoadText(Text);
        return StaticAnalysis.Of(lib.LastDomain!);
    }

    static Symbol P(string name) => Symbol.Intern(name);

    [Fact]
    public void OperatorEffectPredicates_AreDynamic()
    {
        var a = Analyze();
        Assert.False(a.IsStatic(P("AT")));
        Assert.False(a.IsStatic(P("PAINTED")));
    }

    [Fact]
    public void PredicatesOnlyInPreconditionsOrState_AreStatic()
    {
        var a = Analyze();
        Assert.True(a.IsStatic(P("CONNECTED")));
        Assert.True(a.IsStatic(P("ROOM")));
    }

    [Fact]
    public void AxiomOverStaticPredicates_IsStaticAxiom()
    {
        var a = Analyze();
        Assert.True(a.IsStaticAxiom(P("PLACE")));
        Assert.True(a.IsStatic(P("PLACE")));
    }

    [Fact]
    public void AxiomOverDynamicPredicate_IsNotStatic()
    {
        var a = Analyze();
        Assert.False(a.IsStaticAxiom(P("OCCUPIED")));
        Assert.False(a.IsStatic(P("OCCUPIED")));
    }

    [Fact]
    public void NonMonotoneAxiom_IsNotStaticAxiom()
    {
        Assert.False(Analyze().IsStaticAxiom(P("QUIET")));
    }
}
