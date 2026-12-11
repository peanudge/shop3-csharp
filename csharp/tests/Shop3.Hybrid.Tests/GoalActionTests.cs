using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// Actions in goal tasks (spec 2026-12-11 §4.4): when no goal method achieves <c>(:goal g)</c>, classical search's
/// plans over the declared actions are the candidates, each followed by the goal posted again.
/// </summary>
public class GoalActionTests
{
    static readonly HybridOptions Defaults = new();

    static PlanResult Run(string text, PlanOptions? options = null, HybridOptions? hybrid = null)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return new HybridShop3Library(lib).FindPlans(lib.LastProblem!, options, hybrid ?? Defaults);
    }

    static string[] Steps(PlanResult r, int plan = 0) =>
        [.. r.Plans[plan].Steps.Select(s => SExprPrinter.Prin1(s.Action))];

    const string LightDomain = """
        (defdomain light
          ((:action turn-on
             :parameters (?l)
             :precondition (off ?l)
             :effect (and (not (off ?l)) (on ?l)))
           (:action repair
             :parameters (?l)
             :precondition (broken ?l)
             :effect (and (not (broken ?l)) (off ?l)))
           (:action turn-off
             :parameters (?l)
             :precondition (on ?l)
             :effect (and (not (on ?l)) (off ?l)))))
        """;

    [Fact] public void NoMethod_RepairThenTurnOn()
    {
        // No goal method: !repair contributes only indirectly (it adds (off lamp2), which !turn-on needs), so the
        // actions must not be narrowed to those that add a goal atom.
        var r = Run(LightDomain + """
            (defproblem p light
              ((off lamp1) (broken lamp2) (on lamp3))
              ((:goal (and (on lamp1) (on lamp2) (on lamp3)))))
            """, new PlanOptions { CollectState = true });
        Assert.Single(r.Plans);
        var steps = Steps(r);
        var finalState = Assert.Single(r.FinalStates!).Select(a => SExprPrinter.Prin1(a)).ToList();
        Assert.Contains("(ON LAMP1)", finalState);
        Assert.Contains("(ON LAMP2)", finalState);
        Assert.Contains("(ON LAMP3)", finalState);
        Assert.True(Array.IndexOf(steps, "(!REPAIR LAMP2)") >= 0);
        Assert.True(Array.IndexOf(steps, "(!REPAIR LAMP2)") < Array.IndexOf(steps, "(!TURN-ON LAMP2)"));
    }

    [Fact] public void MethodPartial_ActionsFillTheRest()
    {
        // The goal method comes first (rule 3) and turns on lamp1 only; the re-posted goal is then achieved by an action.
        var r = Run("""
            (defdomain light
              ((:action turn-on
                 :parameters (?l)
                 :precondition (off ?l)
                 :effect (and (not (off ?l)) (on ?l)))
               (:action turn-on-carefully
                 :parameters (?l)
                 :precondition (off ?l)
                 :effect (and (not (off ?l)) (on ?l)))
               (:method (:goal (and (on lamp1) (on lamp2)))
                 partial
                 ((off lamp1))
                 ((!turn-on-carefully lamp1)))))
            (defproblem p light
              ((off lamp1) (off lamp2))
              ((:goal (and (on lamp1) (on lamp2)))))
            """);
        Assert.Equal(["(!TURN-ON-CAREFULLY LAMP1)", "(!TURN-ON LAMP2)"], Steps(r));
    }

    [Fact] public void LaterTaskFails_BacktracksToNextAction()
    {
        // !plug-in achieves the goal first, but takes the outlet !charge-phone needs: the planner backtracks into the
        // goal's action candidates and finds the battery route.
        var r = Run("""
            (defdomain light
              ((:action plug-in
                 :parameters (?l)
                 :precondition (and (outlet-free) (off ?l))
                 :effect (and (not (outlet-free)) (not (off ?l)) (on ?l)))
               (:action fetch-battery
                 :effect (have-battery))
               (:action use-battery
                 :parameters (?l)
                 :precondition (and (have-battery) (off ?l))
                 :effect (and (not (have-battery)) (not (off ?l)) (on ?l)))
               (:operator (!charge-phone) ((outlet-free)) () ((phone-charged)))))
            (defproblem p light
              ((off lamp1) (outlet-free))
              ((:goal (on lamp1)) (!charge-phone)))
            """);
        Assert.Equal(["(!FETCH-BATTERY)", "(!USE-BATTERY LAMP1)", "(!CHARGE-PHONE)"], Steps(r));
    }

    [Fact] public void GoalInsideMethod()
    {
        var r = Run("""
            (defdomain light
              ((:action turn-on
                 :parameters (?l)
                 :precondition (off ?l)
                 :effect (and (not (off ?l)) (on ?l)))
               (:operator (!open-door) () () ((door-open)))
               (:operator (!start-meeting) ((on lamp1) (on lamp2)) () ((meeting)))
               (:method (prepare-room)
                 ()
                 ((!open-door) (:goal (and (on lamp1) (on lamp2))) (!start-meeting)))))
            (defproblem p light
              ((off lamp1) (off lamp2))
              ((prepare-room)))
            """, new PlanOptions { CollectState = true });
        // ADR-027: the solver's action order is not part of the contract; its length and the goal it reaches are.
        var steps = Steps(r);
        Assert.Equal(4, steps.Length);
        Assert.Equal("(!OPEN-DOOR)", steps[0]);
        Assert.Equal("(!START-MEETING)", steps[^1]);
        var atoms = Assert.Single(r.FinalStates!).Select(a => SExprPrinter.Prin1(a)).ToList();
        Assert.Contains("(ON LAMP1)", atoms);
        Assert.Contains("(ON LAMP2)", atoms);
    }

    [Fact] public void AndGoal_NotSplit_SolvedByActions()
    {
        // The atom goal method would apply to each conjunct if the `and` goal were split (rule 5). It is not: the
        // actions achieve the whole goal and the method's branch label is nowhere in the plan tree.
        var r = Run("""
            (defdomain light
              ((:action turn-on
                 :parameters (?l)
                 :precondition (off ?l)
                 :effect (and (not (off ?l)) (on ?l)))
               (:method (:goal (on ?l))
                 atom-only
                 ((off ?l))
                 ((!turn-on ?l)))))
            (defproblem p light
              ((off lamp1) (off lamp2))
              ((:goal (and (on lamp1) (on lamp2)))))
            """, new PlanOptions { PlanTree = true, CollectState = true });
        var atoms = Assert.Single(r.FinalStates!).Select(a => SExprPrinter.Prin1(a)).ToList();
        Assert.Contains("(ON LAMP1)", atoms);
        Assert.Contains("(ON LAMP2)", atoms);
        Assert.DoesNotContain("ATOM-ONLY", SExprPrinter.Prin1(Assert.Single(r.Trees!)));
    }

    [Theory]
    [InlineData("((door-open) (:protection (door-open)))", "(!FLIP-SWITCH)")]
    [InlineData("((door-open))", "(!CLOSE-AND-LIGHT)")]
    public void PlanViolatesProtection_NextPlan(string propOpenAdds, string lightAction)
    {
        // The solver ignores protections: its first plan is !close-and-light (first in definition order), which
        // deletes (door-open). Without the protection it is used (second row). With (door-open) protected, the
        // planner's application of that plan fails, and it backtracks into the goal task for the next plan (first row).
        var r = Run($"""
            (defdomain room
              ((:operator (!prop-open) () () {propOpenAdds})
               (:action close-and-light
                 :precondition (door-open)
                 :effect (and (not (door-open)) (lit room)))
               (:action flip-switch
                 :effect (lit room))))
            (defproblem p room
              ()
              ((!prop-open) (:goal (lit room))))
            """);
        Assert.Equal(["(!PROP-OPEN)", lightAction], Steps(r));
    }

    [Fact] public void GoalWithStaticAxiomAndForall()
    {
        // The FORALL ranges over the axiom LAMP, which only static facts prove. (A goal over a dynamic axiom cannot
        // be grounded by the solver: it throws, see ActionGoalTests.)
        var r = Run("""
            (defdomain light
              ((:action turn-on
                 :parameters (?l)
                 :precondition (off ?l)
                 :effect (and (not (off ?l)) (on ?l)))
               (:- (lamp ?l) ((light ?l)))))
            (defproblem p light
              ((light lamp1) (light lamp2) (off lamp1) (off lamp2))
              ((:goal (forall (?l) ((lamp ?l)) ((on ?l))))))
            """, new PlanOptions { CollectState = true });
        // ADR-027: the solver's action order is not part of the contract; its length and the goal it reaches are.
        Assert.Equal(2, Steps(r).Length);
        var atoms = Assert.Single(r.FinalStates!).Select(a => SExprPrinter.Prin1(a)).ToList();
        Assert.Contains("(ON LAMP1)", atoms);
        Assert.Contains("(ON LAMP2)", atoms);
    }
}
