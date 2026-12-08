using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>The action orderings (design spec, "휴리스틱"): GoalCount prefers actions that leave fewer unmet conjuncts.</summary>
public class OrderingTests
{
    const string Text = """
        (defdomain light
          ((:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))
           (:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))))
        (defproblem p light
          ((on lamp3) (off lamp1))
          ((:goal (and (on lamp1) (on lamp3)))))
        """;

    static string[] FirstPlan(ActionOrdering ordering)
    {
        var lib = new Shop3Library();
        lib.LoadText(Text);
        var r = new HybridShop3Library(lib).FindPlans(
            lib.LastProblem!, null, new HybridOptions { Enabled = true, ActionOrdering = ordering });
        return [.. r.Plans[0].Steps.Select(s => SExprPrinter.Prin1(s.Action))];
    }

    [Fact] public void GoalCount_PrefersProgress()
    {
        Assert.Equal(["(!TURN-ON LAMP1)"], FirstPlan(ActionOrdering.GoalCount));
        var def = FirstPlan(ActionOrdering.DefinitionOrder);
        Assert.True(def.Length > 1);
        Assert.Equal("(!TURN-OFF LAMP3)", def[0]);
    }

    [Fact] public void GoalCount_Deterministic() =>
        Assert.Equal(FirstPlan(ActionOrdering.GoalCount), FirstPlan(ActionOrdering.GoalCount));
}
