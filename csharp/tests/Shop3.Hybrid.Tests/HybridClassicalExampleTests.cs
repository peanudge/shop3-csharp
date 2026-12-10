using GettingStarted.Examples;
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
    }
}
