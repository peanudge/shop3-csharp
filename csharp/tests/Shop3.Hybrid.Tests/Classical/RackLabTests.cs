using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>The synthetic rack lab fixture has the intended shape and the current solver solves its smallest instance.</summary>
public class RackLabTests
{
    [Fact]
    public void RackLab_TwoRacks_Shape()
    {
        var p = RackLab.BuildProblem(racks: 2, tubes: 24, goalTubes: 2);
        var state = p.State.Select(a => SExprPrinter.Prin1(a)).ToHashSet();

        Assert.Contains("(TUBE-IN T1 R1S1)", state);
        Assert.Contains("(SLOT-FREE R2S96)", state);
        Assert.Contains("(RACK-AT RACK2 S2)", state);
        Assert.Equal("(AND (TUBE-IN T1 R2S96) (TUBE-IN T2 R2S95))", SExprPrinter.Prin1(RackLab.Goal(2, 2)));
    }

    [Fact]
    public void RackLab_TwoRacks_SolvedByCurrentSolver()
    {
        var lib = new Shop3Library();
        lib.AddDomain(RackLab.BuildDomain());

        var r = new HybridShop3Library(lib).FindPlans(RackLab.BuildProblem(2, 24, 2));

        Assert.Equal(8, r.Plans[0].Steps.Count);
    }
}
