using Shop3.Hybrid.Classical;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>Does this state achieve the goal? Variables are existential; an unreachable atom makes the goal unreachable.</summary>
public class GoalTestTests
{
    static (GoalTest?, FallbackReason, SolverState, Grounding) Make(string goal)
    {
        var s = GrounderTests.Load(GrounderTests.Delivery);
        var g = GrounderTests.GroundOk(s, GrounderTests.State(GrounderTests.DeliveryState));
        var t = GoalTest.TryCreate(SExprReader.ReadOne(goal), g, s.Statics, s.Prover, out var reason);
        return (t, reason, SolverState.From(GrounderTests.State(GrounderTests.DeliveryState), g, s.Statics)!, g);
    }

    [Fact]
    public void GoalTest_ExistentialVariable()
    {
        var (t, reason, init, _) = Make("((at r1 ?where))");
        Assert.Equal(FallbackReason.None, reason);
        Assert.True(t!.IsSatisfied(init));

        var (t2, _, init2, _) = Make("((at p1 c))");
        Assert.False(t2!.IsSatisfied(init2));
    }

    [Fact]
    public void GoalTest_Disjunction()
    {
        var (t, _, init, g) = Make("(or (at r1 c) (holding r1 p1))");
        Assert.Equal(2, t!.Conjunctions.Count);
        Assert.False(t.IsSatisfied(init));
        var move = g.Actions.First(a => SExprPrinter.Prin1(a.Head) == "(!MOVE R1 B C)");
        var atB = init.Apply(g.Actions.First(a => SExprPrinter.Prin1(a.Head) == "(!MOVE R1 A B)"));
        Assert.True(t.IsSatisfied(atB.Apply(move)));
    }

    [Fact]
    public void GoalTest_UnknownPositiveAtom_Unreachable()
    {
        var (t, reason, init, _) = Make("((at r1 nowhere))");
        Assert.Equal(FallbackReason.None, reason);
        Assert.Empty(t!.Conjunctions);
        Assert.False(t.IsSatisfied(init));
    }

    [Fact]
    public void GoalTest_UnknownNegativeAtom_TriviallyTrue()
    {
        var (t, _, init, _) = Make("((at r1 a) (not (at r1 nowhere)))");
        Assert.True(t!.IsSatisfied(init));
        Assert.Empty(Assert.Single(t.Conjunctions).Neg);
    }

    [Fact]
    public void GoalTest_NegativeKnownAtom_Blocks()
    {
        var (t, _, init, _) = Make("((at r1 a) (not (at r1 b)))");
        Assert.True(t!.IsSatisfied(init));
        var (t2, _, init2, _) = Make("((at r1 a) (not (at r1 a)))");
        Assert.False(t2!.IsSatisfied(init2));
    }

    [Fact]
    public void GoalTest_Setof_Fallback()
    {
        var (t, reason, _, _) = Make("(setof ?x (at r1 ?x) ?all)");
        Assert.Null(t);
        Assert.Equal(FallbackReason.GoalNotGroundable, reason);
    }

    [Fact]
    public void GoalTest_StaticAtomHolds_Satisfied()
    {
        var (t, _, init, _) = Make("(and (robot r1) (at r1 a))");
        Assert.True(t!.IsSatisfied(init));
    }

    [Fact]
    public void GoalTest_StaticAtomFails_Unreachable()
    {
        var (t, reason, init, _) = Make("(and (robot r9) (at r1 a))");
        Assert.Equal(FallbackReason.None, reason);
        Assert.Empty(t!.Conjunctions);
        Assert.False(t.IsSatisfied(init));
    }

    [Fact]
    public void GoalTest_ForallOverStaticBounds()
    {
        var (t, _, init, _) = Make("(forall (?r) ((robot ?r)) ((at ?r a)))");
        Assert.True(t!.IsSatisfied(init));
        var (t2, _, init2, _) = Make("(forall (?r) ((robot ?r)) ((at ?r b)))");
        Assert.False(t2!.IsSatisfied(init2));
    }

    [Fact]
    public void GoalTest_NilGoal_SatisfiedEverywhere()
    {
        var (t, reason, init, g) = Make("()");
        Assert.Equal(FallbackReason.None, reason);
        Assert.True(t!.IsSatisfied(init));
        Assert.True(t.IsSatisfied(init.Apply(g.Actions[0])));
    }

    [Fact]
    public void GoalTest_OnlyGroundNegative()
    {
        var (t, _, init, _) = Make("((not (at r1 b)))");
        Assert.True(t!.IsSatisfied(init));
        var (t2, _, init2, _) = Make("((not (at r1 a)))");
        Assert.False(t2!.IsSatisfied(init2));
    }

    [Fact]
    public void GoalTest_TooManyConjunctions_TooLarge()
    {
        var ors = string.Join(" ", Enumerable.Repeat("(or (at r1 a) (at r1 b))", 10)); // 2^10 > 1000
        var (t, reason, _, _) = Make($"(and {ors})");
        Assert.Null(t);
        Assert.Equal(FallbackReason.TooLarge, reason);
    }

    [Fact]
    public void GoalTest_NegativeVariableUnbound_NotGroundable()
    {
        var (t, reason, _, _) = Make("((not (at r1 ?x)))");
        Assert.Null(t);
        Assert.Equal(FallbackReason.GoalNotGroundable, reason);
    }
}
