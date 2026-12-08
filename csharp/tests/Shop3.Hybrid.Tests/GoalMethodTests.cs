using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// Goal tasks <c>(:goal g)</c>, rules 1–2 of the design: a goal that already holds is done (one <c>GOAL-HOLDS</c>
/// candidate per satisfier), otherwise the domain's goal methods apply and the goal is posted again after their
/// subtasks.
/// </summary>
public class GoalMethodTests
{
    static readonly HybridOptions On = new() { Enabled = true };

    // No action candidates: only the goal methods can achieve a goal.
    static readonly HybridOptions MethodsOnly = On with { Operators = [] };

    static PlanResult Run(string text, PlanOptions? options = null, HybridOptions? hybrid = null)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return new HybridShop3Library(lib).FindPlans(lib.LastProblem!, options, hybrid ?? On);
    }

    static object Read(string text) => SExprReader.ReadOne(text);

    static string[] Steps(PlanResult r, int plan = 0) =>
        [.. r.Plans[plan].Steps.Select(s => SExprPrinter.Prin1(s.Action))];

    [Fact] public void GoalAlreadyTrue_EmptyPlan()
    {
        var r = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))))
            (defproblem p light
              ((on lamp1))
              ((:goal (on lamp1))))
            """);
        var plan = Assert.Single(r.Plans);
        Assert.Empty(plan.Steps);
    }

    [Fact] public void GoalVariable_EachSatisfierIsABacktrackPoint()
    {
        // (on ?x) holds for lamp1 first; !paint-check fails for lamp1, so the planner backtracks to ?x = lamp2.
        var r = Run("""
            (defdomain light
              ((:operator (!paint-check ?x) ((red ?x)) () ())))
            (defproblem p light
              ((on lamp1) (on lamp2) (red lamp2))
              ((:goal (on ?x)) (!paint-check ?x)))
            """);
        Assert.Equal(["(!PAINT-CHECK LAMP2)"], Steps(r));
    }

    [Fact] public void GoalMethod_Used()
    {
        var r = Run("""
            (defdomain light
              ((:operator (!turn-on-carefully ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:method (:goal (on ?l))
                 ((off ?l))
                 ((!turn-on-carefully ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """);
        Assert.Equal(["(!TURN-ON-CAREFULLY LAMP1)"], Steps(r));
    }

    [Fact] public void GoalMethod_RePostsGoal_CheckedAfterSubtasks()
    {
        var r = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:method (:goal (on ?l))
                 switch-on
                 ((off ?l))
                 ((!turn-on ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """, new PlanOptions { PlanTree = true });
        Assert.Equal(["(!TURN-ON LAMP1)"], Steps(r));
        // The goal method's reduction is its subtasks followed by the goal posted again: both are children of the
        // goal node, with the method's branch label. The re-posted goal held, so it was reduced to GOAL-HOLDS's empty
        // net, (:ordered (:task !!inop)); tree extraction drops SHOP3's !!inop, so the node has no children and no label.
        Assert.Equal(
            "(((:GOAL (ON LAMP1)) SWITCH-ON ((1.0 (!TURN-ON LAMP1) 0) ((:GOAL (ON LAMP1)) NIL NIL))))",
            SExprPrinter.Prin1(Assert.Single(r.Trees!)));
    }

    [Fact] public void GoalMethod_RePostedGoalNotYetTrue_Fails()
    {
        // Without the re-post the plan would be (!unplug lamp1). With it, (on lamp1) is checked again after the
        // subtasks: it does not hold and the method no longer applies, so there is no plan.
        var r = Run("""
            (defdomain light
              ((:operator (!unplug ?l) ((off ?l)) ((off ?l)) ((unplugged ?l)))
               (:method (:goal (on ?l))
                 ((off ?l))
                 ((!unplug ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """);
        Assert.Empty(r.Plans);
    }

    [Fact] public void AtomGoalMethod_NotUsedForAndGoal()
    {
        // The atom goal method's precondition holds for both lamps, so a head that wrongly matched the `and` goal
        // would produce a plan. The `and` goal is one unit (rule 5) and no goal method has it as head: no plan.
        // Actions are off here; GoalActionTests.AndGoal_NotSplit_SolvedByActions checks the same with them on.
        var r = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:method (:goal (on ?l))
                 atom-only
                 ((off ?l))
                 ((!turn-on ?l)))))
            (defproblem p light
              ((off lamp1) (off lamp2))
              ((:goal (and (on lamp1) (on lamp2)))))
            """, hybrid: MethodsOnly);
        Assert.Empty(r.Plans);
    }

    [Fact] public void AndGoalMethod_UsedForWholeGoal()
    {
        var r = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:method (:goal (and (on ?a) (on ?b)))
                 ((off ?a) (off ?b))
                 ((!turn-on ?b) (!turn-on ?a)))))
            (defproblem p light
              ((off lamp1) (off lamp2))
              ((:goal (and (on lamp1) (on lamp2)))))
            """);
        Assert.Equal(["(!TURN-ON LAMP2)", "(!TURN-ON LAMP1)"], Steps(r));
    }

    [Fact] public void GoalMethod_UnorderedSubtasks_Planned()
    {
        // An :unordered reduction is wrapped (see RePost_*); the subtasks still run in either order.
        var r = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!check ?l) ((on ?l)) () ((checked ?l)))
               (:method (:goal (on ?l))
                 ((off ?l))
                 (:unordered (!check ?l) (!turn-on ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """);
        Assert.Equal(["(!TURN-ON LAMP1)", "(!CHECK LAMP1)"], Steps(r));
    }

    [Fact] public void GoalMethod_EmptySubtasks_RePostedGoalFails()
    {
        // The method's net is empty, (:ordered (:task !!inop)): the goal is posted again onto it, still does not
        // hold, and the state is unchanged. The re-posted goal fails in a state its pursuit already passed, so the
        // method is not applied again. With actions off nothing else achieves (on lamp1): no plan, and the search
        // ends without a DepthCutoff (the time limit only turns a regression into a failure).
        var r = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:method (:goal (on ?l))
                 ((off ?l))
                 ())))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """, new PlanOptions { TimeLimit = TimeSpan.FromSeconds(30) }, MethodsOnly);
        Assert.False(r.TimedOut);
        Assert.Empty(r.Plans);
    }

    [Theory]
    [InlineData("(:goal)", "(:GOAL)")]
    [InlineData("(:goal (on lamp1) (on lamp2))", "(:GOAL (ON LAMP1) (ON LAMP2))")]
    public void MalformedGoalTask_Throws(string task, string printed)
    {
        var e = Assert.Throws<ShopPlanningException>(() => Run($"""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))))
            (defproblem p light
              ((on lamp1) (on lamp2))
              ({task}))
            """));
        Assert.Equal($"goal task must have exactly one goal formula: {printed}", e.Message);
    }

    // The plan tree lists a node's children in recording order, failed branches included, so it cannot show where
    // the re-posted goal sits; the reduction itself does.
    [Theory]
    [InlineData("(:ordered (:task !a) (:task !b))", "(:ORDERED (:TASK !A) (:TASK !B) (:TASK :GOAL (ON LAMP1)))")]
    [InlineData("(:unordered (:task !a) (:task !b))", "(:ORDERED (:UNORDERED (:TASK !A) (:TASK !B)) (:TASK :GOAL (ON LAMP1)))")]
    public void RePost_GoalIsTheLastTask(string reduction, string expected)
    {
        var net = Read(reduction); // already a normalized net
        Assert.Equal(expected, SExprPrinter.Prin1(Goals.GoalTaskReducer.RePost(net, Read("(on lamp1)"))));
        Assert.Equal(reduction.ToUpperInvariant(), SExprPrinter.Prin1(net)); // the reduction itself is unchanged
    }
}
