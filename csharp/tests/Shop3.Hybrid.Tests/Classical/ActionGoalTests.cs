using Shop3.Hybrid.Classical;
using Shop3.Hybrid.Goals;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Which actions may a goal task plan with (spec 2026-12-11 §4.4)? Only the domain's declared actions
/// (<c>:action</c>), through classical search. An <c>:operator</c> is never a goal-task action, and a goal or action
/// the solver cannot handle throws instead of falling back.
/// </summary>
public class ActionGoalTests
{
    static PlanResult Run(string text, PlanOptions? options = null, GoalTaskReducer? reducer = null)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return lib.FindPlans(lib.LastProblem!,
            (options ?? new PlanOptions()) with { TaskReducer = reducer ?? new GoalTaskReducer(new HybridOptions()) });
    }

    static string[] Steps(PlanResult r, int plan = 0) =>
        [.. r.Plans[plan].Steps.Select(s => SExprPrinter.Prin1(s.Action))];

    const string MoveOrTeleport = """
        (defdomain robot
          ((:action move
            :parameters (?r ?from ?to)
            :precondition (and (robot ?r) (at ?r ?from) (road ?from ?to))
            :effect (and (not (at ?r ?from)) (at ?r ?to)))
           (:operator (!teleport ?r ?to) ((robot ?r) (spot ?to) (at ?r ?from)) ((at ?r ?from)) ((at ?r ?to)))))
        """;

    [Fact] public void OnlyActionsUsed()
    {
        var r = Run(MoveOrTeleport + """
            (defproblem p robot
              ((robot r1) (spot a) (spot b) (spot c) (at r1 a) (road a b) (road b c))
              ((:goal (at r1 c))))
            """, new PlanOptions { Which = Which.All });
        Assert.NotEmpty(r.Plans);
        Assert.All(r.Plans, p => Assert.All(p.Steps,
            s => Assert.StartsWith("(!MOVE ", SExprPrinter.Prin1(s.Action))));
        Assert.Equal(["(!MOVE R1 A B)", "(!MOVE R1 B C)"], Steps(r));
    }

    [Fact] public void OperatorOnlyPath_NoPlan()
    {
        // No road leads to c: only !teleport could get there, and an operator is not a goal-task action.
        var r = Run(MoveOrTeleport + """
            (defproblem p robot
              ((robot r1) (spot a) (spot b) (spot c) (at r1 a) (road a b))
              ((:goal (at r1 c))))
            """);
        Assert.Empty(r.Plans);
        Assert.False(r.TimedOut);
    }

    [Fact] public void FactAssertedBetweenGoals_IsSeenBySolver()
    {
        // (open c) arrives through !!assert after the first goal task has grounded the actions. The solver must not
        // treat OPEN as a fixed fact, or it reuses the first grounding and wrongly finds the second goal unreachable.
        var r = Run("""
            (defdomain doors
              ((:action move
                :parameters (?r ?from ?to)
                :precondition (and (robot ?r) (at ?r ?from) (road ?from ?to) (open ?to))
                :effect (and (not (at ?r ?from)) (at ?r ?to)))
               (:operator (!!assert ?g) () () ?g)
               (:method (tour)
                 ()
                 ((:goal (at r1 b)) (!!assert ((open c))) (:goal (at r1 c))))))
            (defproblem p doors
              ((robot r1) (at r1 a) (road a b) (road b c) (open b))
              ((tour)))
            """);
        Assert.Equal(["(!MOVE R1 A B)", "(!!ASSERT ((OPEN C)))", "(!MOVE R1 B C)"], Steps(r));
    }

    [Fact] public void NoActions_GoalMethodStillSolves()
    {
        var r = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:method (:goal (on ?l)) ((off ?l)) ((!turn-on ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """);
        Assert.Equal(["(!TURN-ON LAMP1)"], Steps(r));
    }

    [Fact] public void NoActions_NoMethod_NoPlan()
    {
        var r = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """);
        Assert.Empty(r.Plans);
    }

    const string Lights = """
        (defdomain light
          ((:action turn-on
            :parameters (?l)
            :precondition (and (lamp ?l) (off ?l))
            :effect (and (not (off ?l)) (on ?l)))))
        """;

    [Fact] public void GoalWithEval_Throws()
    {
        // The goal is false (GOAL-HOLDS does not apply), and the solver cannot ground eval.
        var e = Assert.Throws<ShopPlanningException>(() => Run(Lights + """
            (defproblem p light
              ((lamp lamp1) (off lamp1))
              ((:goal (eval (> 0 1)))))
            """));
        Assert.Contains("(EVAL (> 0 1))", e.Message);
    }

    [Fact] public void TooLarge_Throws()
    {
        var reducer = new GoalTaskReducer(new HybridOptions()) { Limits = ClassicalLimits.Default with { MaxProjectionActions = 1 } };
        var e = Assert.Throws<ShopPlanningException>(() => Run(Lights + """
            (defproblem p light
              ((lamp l1) (off l1) (lamp l2) (off l2) (lamp l3) (off l3))
              ((:goal (on l3))))
            """, reducer: reducer));
        Assert.Contains("(ON L3)", e.Message);
    }

    [Fact] public void TooManyAtoms_Throws()
    {
        // The search meets more dynamic atoms than allowed: the limit, checked at each expansion, names the goal.
        var reducer = new GoalTaskReducer(new HybridOptions()) { Limits = ClassicalLimits.Default with { MaxDynamicAtoms = 1 } };
        var e = Assert.Throws<ShopPlanningException>(() => Run(Lights + """
            (defproblem p light
              ((lamp l1) (off l1) (lamp l2) (off l2) (lamp l3) (off l3))
              ((:goal (on l3))))
            """, reducer: reducer));
        Assert.Contains("(ON L3)", e.Message);
        Assert.Contains("dynamic atoms", e.Message);
    }

    [Fact] public void ActionWithDynamicAxiom_Throws()
    {
        // LIT is defined over ON, which !turn-on adds: a dynamic axiom the solver cannot ground (R3b).
        var e = Assert.Throws<ShopPlanningException>(() => Run("""
            (defdomain light
              ((:- (lit ?l) ((on ?l)))
               (:action turn-on
                :parameters (?l)
                :precondition (and (lamp ?l) (not (lit ?l)))
                :effect (on ?l))))
            (defproblem p light
              ((lamp lamp1))
              ((:goal (on lamp1))))
            """));
        Assert.Contains("(ON LAMP1)", e.Message);
        Assert.Contains("LIT", e.Message);
    }

    [Fact] public void ActionWithUnboundNegation_Throws()
    {
        // ?b is bound by EXISTS (R1 allows it) but only occurs under NOT: no positive atom fixes it before the
        // negation, so the solver cannot compile the action (R4). docs/hybrid.md 5장 gives this example.
        var e = Assert.Throws<ShopPlanningException>(() => Run("""
            (defdomain light
              ((:action turn-on
                :parameters (?l)
                :precondition (and (lamp ?l) (exists (?b) (not (broken ?b))))
                :effect (on ?l))))
            (defproblem p light
              ((lamp lamp1))
              ((:goal (on lamp1))))
            """));
        Assert.Contains("(ON LAMP1)", e.Message);
        Assert.Contains("!TURN-ON", e.Message);
    }

    [Fact] public void ActionWithDynamicAxiom_GoalAlreadyHolds_Throws()
    {
        // The goal holds at once, so GOAL-HOLDS would need no action; the solver is still set up at the first goal
        // task, and the action it cannot compile is reported there (spec 2026-12-11 §4.3 R3b).
        var e = Assert.Throws<ShopPlanningException>(() => Run("""
            (defdomain light
              ((:- (lit ?l) ((on ?l)))
               (:action turn-on
                :parameters (?l)
                :precondition (and (lamp ?l) (not (lit ?l)))
                :effect (on ?l))))
            (defproblem p light
              ((lamp lamp1) (on lamp1))
              ((:goal (on lamp1))))
            """));
        Assert.Contains("(ON LAMP1)", e.Message);
        Assert.Contains("LIT", e.Message);
    }

    [Fact] public void TypedHierarchy_Solves()
    {
        var r = Run("""
            (defdomain walk
              ((:types room hallway - place)
               (:action move
                :parameters (?from ?to - place)
                :precondition (and (at ?from) (connected ?from ?to))
                :effect (and (not (at ?from)) (at ?to)))))
            (defproblem p walk
              ((room r1) (hallway h1) (room r2) (at r1) (connected r1 h1) (connected h1 r2))
              ((:goal (at r2))))
            """, new PlanOptions { PlanTree = true });
        Assert.Equal(["(!MOVE R1 H1)", "(!MOVE H1 R2)"], Steps(r));
        Assert.Contains("GOAL-PLAN", SExprPrinter.Prin1(Assert.Single(r.Trees!)));
    }
}
