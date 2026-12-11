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

    static StaticAnalysis Analyze(string text = Text)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return StaticAnalysis.Of(lib.LastDomain!);
    }

    static Symbol P(string name) => Symbol.Intern(name);

    [Theory]
    [InlineData("(:operator (!!assert ?g) () () ?g)")]
    [InlineData("(:operator (!!retract ?g) () ?g ())")]
    [InlineData("(:operator (!!assert-one ?g) () () (?g))")]
    [InlineData("(:operator (!!set ?p ?x) () () ((?p ?x)))")]
    [InlineData("(:operator (!!assert-all ?g) () () ((forall (?r) ((room ?r)) ?g)))")]
    public void VariableEffect_MakesEveryPredicateDynamic(string op)
    {
        // An effect given by a variable can change any predicate, so none can be treated as fixed.
        var a = Analyze($"(defdomain d ({op} (:- (place ?p) ((room ?p)))))");
        Assert.False(a.IsStatic(P("ROOM")));
        Assert.False(a.IsStatic(P("CONNECTED")));
        Assert.False(a.IsStaticAxiom(P("PLACE")));
    }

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

    [Fact]
    public void AxiomHeadAlsoChangedByOperator_IsNotStaticAxiom()
    {
        var a = Analyze("""
            (defdomain d
              ((:operator (!mark ?x) () () ((p ?x)))
               (:- (p ?x) ((room ?x)))))
            """);
        Assert.False(a.IsStatic(P("P")));
        Assert.False(a.IsStaticAxiom(P("P")));
    }

    [Fact]
    public void AxiomOverDynamicAxiom_BothAreNotStatic()
    {
        var a = Analyze("""
            (defdomain d
              ((:operator (!go ?x) () () ((at ?x)))
               (:- (a ?x) ((at ?x)))
               (:- (b ?x) ((a ?x)))))
            """);
        Assert.False(a.IsStaticAxiom(P("A")));
        Assert.False(a.IsStaticAxiom(P("B")));
    }

    [Fact]
    public void StaticAxiomOverStaticAxiom_BothAreStatic()
    {
        var a = Analyze("""
            (defdomain d
              ((:operator (!go ?x) () () ((at ?x)))
               (:- (place ?x) ((location ?x)))
               (:- (location ?x) ((room ?x)))))
            """);
        Assert.True(a.IsStaticAxiom(P("PLACE")));
        Assert.True(a.IsStaticAxiom(P("LOCATION")));
    }

    [Fact]
    public void CycleOverStaticPredicates_StaysStatic()
    {
        var a = Analyze("""
            (defdomain d
              ((:operator (!go ?x) () () ((at ?x)))
               (:- (a ?x) ((room ?x)))
               (:- (a ?x) ((b ?x)))
               (:- (b ?x) ((a ?x)))))
            """);
        Assert.True(a.IsStaticAxiom(P("A")));
        Assert.True(a.IsStaticAxiom(P("B")));
    }

    [Fact]
    public void CycleTouchingChangingPredicate_BothAreDynamic()
    {
        var a = Analyze("""
            (defdomain d
              ((:operator (!go ?x) () () ((at ?x)))
               (:- (a ?x) ((b ?x)))
               (:- (b ?x) ((a ?x)))
               (:- (b ?x) ((at ?x)))))
            """);
        Assert.False(a.IsStaticAxiom(P("A")));
        Assert.False(a.IsStaticAxiom(P("B")));
    }

    [Fact]
    public void ProtectionEntry_DoesNotMakePredicateDynamic()
    {
        var a = Analyze("""
            (defdomain d
              ((:operator (!go ?x) () () ((at ?x) (:protection (guarded ?x))))))
            """);
        Assert.True(a.IsStatic(P("GUARDED")));
        Assert.False(a.IsStatic(P("AT")));
    }
}
