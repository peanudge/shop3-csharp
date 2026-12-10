using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>The action orderings (design spec, "휴리스틱"): GoalCount prefers actions that leave fewer unmet conjuncts.</summary>
public class OrderingTests
{
    // ActionOrdering orders the depth-first path's action candidates; the classical solver (the default) ignores it.
    static readonly HybridOptions Defaults = new() { GoalSearch = GoalSearch.DepthFirst };

    const string Text = """
        (defdomain light
          ((:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))
           (:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))))
        (defproblem p light
          ((on lamp3) (off lamp1))
          ((:goal (and (on lamp1) (on lamp3)))))
        """;

    static string[] FirstPlan(ActionOrdering ordering, string text = Text)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        var r = new HybridShop3Library(lib).FindPlans(
            lib.LastProblem!, null, Defaults with { ActionOrdering = ordering });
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

    [Fact] public void GoalCount_NonAndGoal_PrefersAchievingAction()
    {
        // (on lamp1) is not an `and`: an action scores 0 when the goal holds after it, else 1. !turn-off lamp3 comes
        // first in definition order but scores 1; !turn-on lamp1 scores 0.
        const string text = """
            (defdomain light
              ((:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))
               (:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))))
            (defproblem p light
              ((on lamp3) (off lamp1))
              ((:goal (on lamp1))))
            """;
        Assert.Equal(["(!TURN-ON LAMP1)"], FirstPlan(ActionOrdering.GoalCount, text));
        var def = FirstPlan(ActionOrdering.DefinitionOrder, text);
        Assert.True(def.Length > 1);
        Assert.Equal("(!TURN-OFF LAMP3)", def[0]);
    }

    [Fact] public void GoalCount_Tie_KeepsDefinitionOrder()
    {
        // Both actions achieve the goal (score 0): the one defined first comes first, under either ordering.
        const string text = """
            (defdomain light
              ((:operator (!turn-on-b ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!turn-on-a ?l) ((off ?l)) ((off ?l)) ((on ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """;
        Assert.Equal(["(!TURN-ON-B LAMP1)"], FirstPlan(ActionOrdering.GoalCount, text));
        Assert.Equal(["(!TURN-ON-B LAMP1)"], FirstPlan(ActionOrdering.DefinitionOrder, text));
    }

    // RelaxedPlan (h_FF, ADR-019): the action after which the relaxed plan to the goal is shortest comes first.
    const string Broken = """
        (defdomain light
          ((:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))
           (:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!repair ?l) ((broken ?l)) ((broken ?l)) ((off ?l)))))
        (defproblem p light
          ((on lamp1) (off lamp3) (broken lamp2))
          ((:goal (and (on lamp1) (on lamp2)))))
        """;

    [Fact] public void RelaxedPlan_PrefersIndirectProgress()
    {
        // Definition order turns lamp1 off first; h_FF sees !repair lamp2 as the only action that shortens the plan.
        Assert.Equal(["(!REPAIR LAMP2)", "(!TURN-ON LAMP2)"], FirstPlan(ActionOrdering.RelaxedPlan, Broken));
        Assert.Equal("(!TURN-OFF LAMP1)", FirstPlan(ActionOrdering.DefinitionOrder, Broken)[0]);
    }

    [Fact] public void RelaxedPlan_Deterministic() =>
        Assert.Equal(FirstPlan(ActionOrdering.RelaxedPlan, Broken), FirstPlan(ActionOrdering.RelaxedPlan, Broken));

    [Fact] public void RelaxedPlan_WorksWithoutPruning()
    {
        var lib = new Shop3Library();
        lib.LoadText(Broken);
        var r = new HybridShop3Library(lib).FindPlans(lib.LastProblem!, null,
            Defaults with { ActionOrdering = ActionOrdering.RelaxedPlan, PruneUnreachableGoals = false });
        Assert.Equal(["(!REPAIR LAMP2)", "(!TURN-ON LAMP2)"], r.Plans[0].Steps.Select(s => SExprPrinter.Prin1(s.Action)));
    }

    [Fact] public void RelaxedPlan_AvoidsInterferenceDetour()
    {
        // The getting-started sample's TwoLamps: definition order turns lamp1 off again while pursuing (on lamp2).
        const string text = """
            (defdomain hybrid-lights
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))
               (:operator (!repair ?l) ((broken ?l)) ((broken ?l)) ((off ?l)))
               (:method (:goal (on ?l)) switch-on ((off ?l)) ((!turn-on ?l)))))
            (defproblem p hybrid-lights
              ((off lamp1) (broken lamp2))
              ((:goal (on lamp1)) (:goal (on lamp2))))
            """;
        Assert.Equal(["(!TURN-ON LAMP1)", "(!TURN-OFF LAMP1)", "(!REPAIR LAMP2)", "(!TURN-ON LAMP2)"],
            FirstPlan(ActionOrdering.DefinitionOrder, text));
        Assert.Equal(["(!TURN-ON LAMP1)", "(!REPAIR LAMP2)", "(!TURN-ON LAMP2)"], FirstPlan(ActionOrdering.RelaxedPlan, text));
    }

    [Fact] public void RelaxedPlan_BlindToDeletes_TieKeepsDefinitionOrder()
    {
        // docs/hybrid.md 7장 both: after either action the relaxed plan has one action, so definition order decides.
        const string text = """
            (defdomain room
              ((:operator (!lay-carpet) () () ((carpeted)))
               (:operator (!paint-wall) () ((carpeted)) ((painted)))))
            (defproblem both room () ((:goal (and (carpeted) (painted)))))
            """;
        Assert.Equal(["(!LAY-CARPET)", "(!PAINT-WALL)", "(!LAY-CARPET)"], FirstPlan(ActionOrdering.RelaxedPlan, text));
    }
}
