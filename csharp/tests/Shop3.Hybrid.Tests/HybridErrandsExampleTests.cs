using GettingStarted.Examples;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// <c>samples/GettingStarted/Examples/HybridErrandsExample.cs</c>: goal tasks given one after another are each solved from
/// the state the previous one left, and the final state meets every goal.
/// </summary>
public class HybridErrandsExampleTests
{
    static PlanResult Solve(Problem problem)
    {
        var lib = new Shop3Library();
        lib.AddDomain(HybridErrandsExample.BuildDomain());
        return new HybridShop3Library(lib).FindPlans(
            problem,
            options: new PlanOptions { CollectState = true, TimeLimit = TimeSpan.FromSeconds(30) },
            hybrid: new HybridOptions { MaxStepsPerGoal = 20 }); // the plan length asserted below depends on the cap (ADR-028)
    }

    static readonly string[] Goals = ["(AT CUP OFFICE)", "(AT LAPTOP KITCHEN)", "(AT MAIL LAB)", "(AT R1 DOCK)"];

    static string[] Steps(PlanResult r) => [.. r.Plans[0].Steps.Select(s => SExprPrinter.Prin1(s.Action))];

    [Fact]
    public void Errands_SolvedInOrder_FinalStateMeetsEveryGoal()
    {
        var result = Solve(HybridErrandsExample.Errands());

        Assert.NotEmpty(result.Plans);
        var steps = Steps(result);
        Assert.Equal(25, steps.Length);
        // Each errand ends with its report, in the order the problem gives them.
        Assert.Equal(
            ["(!REPORT CUP OFFICE)", "(!REPORT LAPTOP KITCHEN)", "(!REPORT MAIL LAB)"],
            steps.Where(s => s.StartsWith("(!REPORT")));
        // The laptop errand starts where the cup errand left the robot (office), not at the dock.
        int afterCup = Array.IndexOf(steps, "(!REPORT CUP OFFICE)") + 1;
        Assert.Equal("(!MOVE R1 OFFICE LAB)", steps[afterCup]);
        // The plan ends with the return to the dock: the closing (:goal (and ...)) already held and added no step
        // (GOAL-HOLDS; the plan tree drops such an empty reduction, so the steps show it).
        Assert.Equal("(!MOVE R1 HALL DOCK)", steps[^1]);

        var finalState = result.FinalStates![0].Select(a => SExprPrinter.Prin1(a)).ToHashSet();
        Assert.All(Goals, g => Assert.Contains(g, finalState));
    }

    [Fact]
    public void AllAtOnce_ClassicalSearchPicksOrder_ShorterThanErrands()
    {
        var result = Solve(HybridErrandsExample.AllAtOnce());

        Assert.NotEmpty(result.Plans);
        var steps = Steps(result);
        Assert.Equal(16, steps.Length);
        Assert.DoesNotContain(steps, s => s.StartsWith("(!REPORT")); // an operator is never a goal-task action
        var finalState = result.FinalStates![0].Select(a => SExprPrinter.Prin1(a)).ToHashSet();
        Assert.All(Goals, g => Assert.Contains(g, finalState));
    }
}
