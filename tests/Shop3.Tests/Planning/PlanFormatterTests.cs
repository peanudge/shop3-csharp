using Shop3.Planning;

namespace Shop3.Tests.Planning;

public class PlanFormatterTests
{
    static PlanStep Step(string text, object cost) => new(TestPaths.R(text), cost);

    [Fact] public void FormatOracle_MatchesExpectedLayout()
    {
        var plan = new Plan([Step("(!drop banjo)", 1L), Step("(!pickup kiwi)", 1L)], 2L);
        var result = new PlanResult([plan], TimeSpan.Zero, false, null, null);
        var expected = File.ReadAllText(TestPaths.Repo("tests/fixtures/toy/basic.first.expected"));
        Assert.Equal(expected, PlanFormatter.FormatOracle(result));
    }

    [Fact] public void FormatOracle_OmitsInopAndRenumbers_PrintsTreesAndFloatCosts()
    {
        var plan = new Plan([Step("(!!inop)", 0L), Step("(!a :k \"s\")", 1.5f), Step("(!!other 1)", 2L)], 3.5f);
        var result = new PlanResult([plan], TimeSpan.Zero, false, [TestPaths.R("((a (b)))")], null);
        Assert.Equal("PLANS 1\nPLAN 1 COST 3.50\n  1: (!A K s): 1.50\n  2: (!!OTHER 1): 2.00\nTREE ((A (B)))\nEND\n",
            PlanFormatter.FormatOracle(result));
    }

    [Fact] public void FormatPlanSh_HasSeparators()
    {
        var plan = new Plan([Step("(!drop banjo)", 1L)], 1L);
        var sep = new string('=', 70);
        Assert.Equal($"{sep}\n  1: (!DROP BANJO): 1.00\n{sep}\n", PlanFormatter.FormatPlanSh(plan));
    }
}
