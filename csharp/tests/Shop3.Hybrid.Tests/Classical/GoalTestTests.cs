using Shop3.Hybrid.Classical;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>Does this state achieve the goal? Variables are existential; an unreachable atom makes the goal unreachable.</summary>
public class GoalTestTests
{
    static (GoalTest, SolverState, Grounding) Make(string goal)
    {
        var s = GrounderTests.Load(GrounderTests.Delivery);
        var g = SmallGrounding.Delivery(s, GrounderTests.State(GrounderTests.DeliveryState));
        var t = GoalTest.Create(SExprReader.ReadOne(goal), g, s.Statics, s.Prover);
        return (t, SolverState.From(GrounderTests.State(GrounderTests.DeliveryState), g, s.Statics)!, g);
    }

    [Fact]
    public void GoalTest_ExistentialVariable()
    {
        var (t, init, _) = Make("((at r1 ?where))");
        Assert.True(t.IsSatisfied(init));

        var (t2, init2, _) = Make("((at p1 c))");
        Assert.False(t2.IsSatisfied(init2));
    }

    [Fact]
    public void GoalTest_Disjunction()
    {
        var (t, init, g) = Make("(or (at r1 c) (holding r1 p1))");
        Assert.Equal(2, t.Conjunctions.Count);
        Assert.False(t.IsSatisfied(init));
        var move = g.Actions.First(a => SExprPrinter.Prin1(a.Head) == "(!MOVE R1 B C)");
        var atB = init.Apply(g.Actions.First(a => SExprPrinter.Prin1(a.Head) == "(!MOVE R1 A B)"));
        Assert.True(t.IsSatisfied(atB.Apply(move)));
    }

    [Fact]
    public void GoalTest_UnknownPositiveAtom_Unreachable()
    {
        var (t, init, _) = Make("((at r1 nowhere))");
        Assert.Empty(t.Conjunctions);
        Assert.False(t.IsSatisfied(init));
    }

    [Fact]
    public void GoalTest_UnknownNegativeAtom_TriviallyTrue()
    {
        var (t, init, _) = Make("((at r1 a) (not (at r1 nowhere)))");
        Assert.True(t.IsSatisfied(init));
        Assert.Empty(Assert.Single(t.Conjunctions).Neg);
    }

    [Fact]
    public void GoalTest_NegativeKnownAtom_Blocks()
    {
        var (t, init, _) = Make("((at r1 a) (not (at r1 b)))");
        Assert.True(t.IsSatisfied(init));
        var (t2, init2, _) = Make("((at r1 a) (not (at r1 a)))");
        Assert.False(t2.IsSatisfied(init2));
    }

    [Fact]
    public void GoalTest_Setof_Throws()
    {
        var e = Assert.Throws<ClassicalSolverException>(() => Make("(setof ?x (at r1 ?x) ?all)"));
        Assert.Contains("cannot be grounded", e.Message);
    }

    [Fact]
    public void GoalTest_StaticAtomHolds_Satisfied()
    {
        var (t, init, _) = Make("(and (robot r1) (at r1 a))");
        Assert.True(t.IsSatisfied(init));
    }

    [Fact]
    public void GoalTest_StaticAtomFails_Unreachable()
    {
        var (t, init, _) = Make("(and (robot r9) (at r1 a))");
        Assert.Empty(t.Conjunctions);
        Assert.False(t.IsSatisfied(init));
    }

    [Fact]
    public void GoalTest_ForallOverStaticBounds()
    {
        var (t, init, _) = Make("(forall (?r) ((robot ?r)) ((at ?r a)))");
        Assert.True(t.IsSatisfied(init));
        var (t2, init2, _) = Make("(forall (?r) ((robot ?r)) ((at ?r b)))");
        Assert.False(t2.IsSatisfied(init2));
    }

    [Fact]
    public void GoalTest_NilGoal_SatisfiedEverywhere()
    {
        var (t, init, g) = Make("()");
        Assert.True(t.IsSatisfied(init));
        Assert.True(t.IsSatisfied(init.Apply(g.Actions[0])));
    }

    [Fact]
    public void GoalTest_OnlyGroundNegative()
    {
        var (t, init, _) = Make("((not (at r1 b)))");
        Assert.True(t.IsSatisfied(init));
        var (t2, init2, _) = Make("((not (at r1 a)))");
        Assert.False(t2.IsSatisfied(init2));
    }

    [Fact]
    public void GoalTest_TooManyConjunctions_Throws()
    {
        var ors = string.Join(" ", Enumerable.Repeat("(or (at r1 a) (at r1 b))", 10)); // 2^10 > 1000
        var e = Assert.Throws<ClassicalSolverException>(() => Make($"(and {ors})"));
        Assert.Contains("more than 1000", e.Message);
    }

    [Fact]
    public void GoalTest_NegativeVariableUnbound_Throws()
    {
        Assert.Throws<ClassicalSolverException>(() => Make("((not (at r1 ?x)))"));
    }
}
