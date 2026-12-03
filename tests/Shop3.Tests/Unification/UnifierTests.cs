using Shop3.Syntax;
using Shop3.Unification;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Unification;

public class UnifierTests
{
    [Fact] public void UnifiesNested()
    {
        var b = Unifier.Unify(R("(at ?x (box ?y))"), R("(at r1 (box b2))"), Bindings.Empty)!;
        Assert.Equal("(AT R1 (BOX B2))", P(Unifier.Substitute(R("(at ?x (box ?y))"), b)));
    }
    [Fact] public void FailsOnConflict() => Assert.Null(Unifier.Unify(R("(p ?x ?x)"), R("(p a b)"), Bindings.Empty));
    [Fact] public void DottedTail()
    {
        var b = Unifier.Unify(R("(?g . ?rest)"), R("(a b c)"), Bindings.Empty)!;
        Assert.Equal("(B C)", P(Unifier.Substitute(R("?rest"), b)));
    }
    [Fact] public void Standardize_SameNameSameFreshVar_IncludingAnonymous()
    {
        var items = Lisp.Iterate(Unifier.Standardize(R("(p ?x ?x ?_ ?_)"))).ToArray();
        Assert.Same(items[1], items[2]); Assert.Same(items[3], items[4]);
        Assert.NotSame(R("?x"), items[1]);
        var fresh = (Symbol)items[1];
        Assert.True(fresh.IsVariable);
        Assert.False(ReferenceEquals(fresh, Symbol.Intern(fresh.Name)));
    }
    [Fact] public void UniquifyAnonymousVariables_EachOccurrenceDistinct()
    {
        var items = Lisp.Iterate(Unifier.UniquifyAnonymousVariables(R("(p ?_ ?_ ?y)"))).ToArray();
        Assert.NotSame(items[1], items[2]);
        Assert.True(((Symbol)items[1]).IsAnonymousVariable);
        Assert.Same(R("?y"), items[3]);
    }
    [Fact] public void Unify_PairsOrderMatchesLisp()
    {
        var b = Unifier.Unify(R("(p ?x ?y)"), R("(p a b)"), Bindings.Empty)!;
        Assert.Equal("?X=A ?Y=B", string.Join(" ", b.Pairs.Select(p => p.Item1.Name + "=" + P(p.Item2))));
    }
    [Fact] public void TwoVariables_FirstBoundToSecond()
    {
        var b = Unifier.Unify(R("?x"), R("?y"), Bindings.Empty)!;
        Assert.Equal("?Y", P(Unifier.Substitute(R("?x"), b)));
    }
    [Fact] public void ChainsAcrossListElements()
    {
        var b = Unifier.Unify(R("(p ?x ?y)"), R("(p ?y a)"), Bindings.Empty)!;
        Assert.Equal("(P A A)", P(Unifier.Substitute(R("(p ?x ?y)"), b)));
    }
    [Fact] public void RespectsExistingBindings()
    {
        var b0 = Bindings.Empty.Bind(Symbol.Intern("?X"), Symbol.Intern("A"));
        Assert.Null(Unifier.Unify(R("?x"), R("b"), b0));
        Assert.NotNull(Unifier.Unify(R("?x"), R("a"), b0));
    }
    [Fact] public void NilAndEmptyList() => Assert.NotNull(Unifier.Unify(R("nil"), R("()"), Bindings.Empty));
    [Fact] public void OccursCheckFails() => Assert.Null(Unifier.Unify(R("?x"), R("(f ?x)"), Bindings.Empty));
    [Fact] public void GroundAndVariables()
    {
        Assert.True(Unifier.IsGround(R("(a (b c))")));
        Assert.False(Unifier.IsGround(R("(a (b ?c))")));
        Assert.Equal(new[] { "?Y", "?X" }, Unifier.Variables(R("(p ?y (q ?x ?y))")).Select(v => v.Name));
    }
}
