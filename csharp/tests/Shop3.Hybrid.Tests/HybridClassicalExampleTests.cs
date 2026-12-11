using GettingStarted.Examples;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// <c>samples/GettingStarted/Examples/HybridClassicalExample.cs</c>: the deliveries are solved, and the final state meets
/// the goal.
/// </summary>
public class HybridClassicalExampleTests
{
    static PlanResult Solve(int packages = 2, int rooms = 4)
    {
        var lib = new Shop3Library();
        lib.AddDomain(HybridClassicalExample.BuildDomain());
        return new HybridShop3Library(lib).FindPlans(
            HybridClassicalExample.Deliver(packages, rooms),
            options: new PlanOptions { CollectState = true, PlanTree = true, TimeLimit = TimeSpan.FromSeconds(30) },
            hybrid: HybridClassicalExample.Options());
    }

    [Fact]
    public void SmallInstance_FinalStateMeetsGoal()
    {
        var result = Solve();

        Assert.NotEmpty(result.Plans);
        var finalState = result.FinalStates![0].Select(a => SExprPrinter.Prin1(a)).ToHashSet();
        foreach (var goal in HybridClassicalExample.GoalAtoms(packages: 2, rooms: 4))
            Assert.Contains(goal, finalState);
        Assert.Contains("GOAL-PLAN", SExprPrinter.Prin1(result.Trees![0]));
    }

    [Fact]
    public void MediumInstance_FinalStateMeetsGoal()
    {
        // The benchmark's headline size.
        var result = Solve(packages: 4, rooms: 8);

        Assert.False(result.TimedOut);
        Assert.NotEmpty(result.Plans);
        var finalState = result.FinalStates![0].Select(a => SExprPrinter.Prin1(a)).ToHashSet();
        foreach (var goal in HybridClassicalExample.GoalAtoms(packages: 4, rooms: 8))
            Assert.Contains(goal, finalState);
        Assert.Contains("GOAL-PLAN", SExprPrinter.Prin1(result.Trees![0]));
    }

    [Fact]
    public void MoveAsOperator_NoPlan()
    {
        // The header: with !move an operator instead of an action, the solver cannot move the robot, so no plan.
        var domain = HybridClassicalExample.BuildDomain();
        var move = domain.Operators.Single(o => o.Key.Name == "!MOVE");
        domain.AddOperator(move.Key, move.Value with { Kind = OperatorKind.Operator });
        var lib = new Shop3Library();
        lib.AddDomain(domain);

        var result = new HybridShop3Library(lib).FindPlans(
            HybridClassicalExample.Deliver(packages: 2, rooms: 4),
            options: new PlanOptions { TimeLimit = TimeSpan.FromSeconds(30) },
            hybrid: HybridClassicalExample.Options());

        Assert.False(result.TimedOut);
        Assert.Empty(result.Plans);
    }

    [Fact]
    public void Example_OperatorsAreActions()
    {
        // The solver plans with declared actions only: every movement operator of the example is an action.
        var operators = HybridClassicalExample.BuildDomain().Operators;
        foreach (var name in new[] { "!MOVE", "!PICK", "!DROP" })
            Assert.Equal(OperatorKind.Action, operators.Single(o => o.Key.Name == name).Value.Kind);
    }

}
