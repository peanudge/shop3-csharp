using Shop3.Building;
using Shop3.Planning;
using Xunit.Sdk;
using static Shop3.Building.Dsl;

namespace Shop3.Scenarios;

/// <summary>What a failing scenario reports.</summary>
public class ScenarioAssertTests
{
    static PlanningScenario Swap(IReadOnlyList<IReadOnlyList<string>> expected)
    {
        var a = Var("a");
        var domain = new DomainBuilder("swap")
            .Operator(Task("!pickup", a), add: [Fact("have", a)])
            .Operator(Task("!drop", a), pre: Fact("have", a), delete: [Fact("have", a)])
            .Build();
        var problem = new ProblemBuilder("p", "swap")
            .Facts(Fact("have", "banjo"))
            .Tasks(Task("!drop", "banjo"), Task("!pickup", "kiwi"))
            .Build();
        return new("swap", domain, problem, new PlanOptions(), expected);
    }

    [Fact]
    public void WrongStep_NamesFirstDifferingStep_AndShowsActualPlan()
    {
        var e = Assert.Throws<XunitException>(() => ScenarioAssert.Solves(Swap([["(!DROP BANJO)", "(!PICKUP BANJO)"]])));
        Assert.Contains("Scenario 'swap': plan 1 differs at step 2:", e.Message);
        Assert.Contains("  expected: (!PICKUP BANJO)\n  actual:   (!PICKUP KIWI)", e.Message);
        Assert.Contains("Actual plans:\n  plan 1, cost 2.00:\n     1. \"(!DROP BANJO)\",\n     2. \"(!PICKUP KIWI)\",", e.Message);
    }

    [Fact]
    public void MissingStep_IsReported()
    {
        var e = Assert.Throws<XunitException>(() => ScenarioAssert.Solves(Swap([["(!DROP BANJO)"]])));
        Assert.Contains("plan 1 differs at step 2:\n  expected: (no step: the expected plan has 1 steps)\n  actual:   (!PICKUP KIWI)", e.Message);
    }

    [Fact]
    public void ExpectedNoPlan_ButFoundOne()
    {
        var e = Assert.Throws<XunitException>(() => ScenarioAssert.Solves(Swap([])));
        Assert.Contains("expected no plan, but the planner found 1 plan", e.Message);
    }

    [Fact]
    public void OracleFileMismatch_ShowsLineDiff()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "PLANS 1\nPLAN 1 COST 3.00\n  1: (!DROP BANJO): 1.00\n  2: (!PICKUP KIWI): 1.00\nEND\n");
            var s = Swap([["(!DROP BANJO)", "(!PICKUP KIWI)"]]) with { OracleExpectedPath = file };
            var e = Assert.Throws<XunitException>(() => ScenarioAssert.Solves(s));
            Assert.Contains("- PLAN 1 COST 3.00\n+ PLAN 1 COST 2.00", e.Message);
        }
        finally { File.Delete(file); }
    }
}
