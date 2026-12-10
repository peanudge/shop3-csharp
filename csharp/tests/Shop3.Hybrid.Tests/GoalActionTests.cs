using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// Action candidates of goal tasks (design spec rules 2–4): when no goal method achieves <c>(:goal g)</c>, every
/// applicable action instance is a candidate, followed by the goal posted again.
/// </summary>
public class GoalActionTests
{
    static readonly HybridOptions Defaults = new();

    /// <summary>
    /// For tests of the depth-first path's own behavior (definition order, the Operators option, trial application,
    /// operators that cannot be actions). The classical path plans with declared actions only (spec 2026-12-11 §4.4);
    /// Task 5 deletes the depth-first path and these tests with it.
    /// </summary>
    static readonly HybridOptions DepthFirst = new() { GoalSearch = GoalSearch.DepthFirst };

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
          ((:%action (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:%action (!repair ?l) ((broken ?l)) ((broken ?l)) ((off ?l)))
           (:%action (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))))
        """;

    [Fact] public void NoMethod_RepairThenTurnOn()
    {
        // No goal method: !repair contributes only indirectly (it adds (off lamp2), which !turn-on needs), so the
        // candidates must not be narrowed to the operators that add a goal atom (rule 4).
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
              ((:%action (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:%action (!turn-on-carefully ?l) ((off ?l)) ((off ?l)) ((on ?l)))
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
              ((:%action (!plug-in ?l) ((outlet-free) (off ?l)) ((outlet-free) (off ?l)) ((on ?l)))
               (:%action (!fetch-battery) () () ((have-battery)))
               (:%action (!use-battery ?l) ((have-battery) (off ?l)) ((have-battery) (off ?l)) ((on ?l)))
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
              ((:%action (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!open-door) () () ((door-open)))
               (:operator (!start-meeting) ((on lamp1) (on lamp2)) () ((meeting)))
               (:method (prepare-room)
                 ()
                 ((!open-door) (:goal (and (on lamp1) (on lamp2))) (!start-meeting)))))
            (defproblem p light
              ((off lamp1) (off lamp2))
              ((prepare-room)))
            """);
        Assert.Equal(["(!OPEN-DOOR)", "(!TURN-ON LAMP1)", "(!TURN-ON LAMP2)", "(!START-MEETING)"], Steps(r));
    }

    [Theory]
    [InlineData(GoalSearch.Classical)]
    [InlineData(GoalSearch.DepthFirst)]
    public void AndGoal_NotSplit_SolvedByActions(GoalSearch search)
    {
        // The atom goal method would apply to each conjunct if the `and` goal were split (rule 5). It is not: the
        // actions achieve the whole goal and the method's branch label is nowhere in the plan tree.
        var r = Run("""
            (defdomain light
              ((:%action (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:method (:goal (on ?l))
                 atom-only
                 ((off ?l))
                 ((!turn-on ?l)))))
            (defproblem p light
              ((off lamp1) (off lamp2))
              ((:goal (and (on lamp1) (on lamp2)))))
            """, new PlanOptions { PlanTree = true, CollectState = true }, Defaults with { GoalSearch = search });
        var atoms = Assert.Single(r.FinalStates!).Select(a => SExprPrinter.Prin1(a)).ToList();
        Assert.Contains("(ON LAMP1)", atoms);
        Assert.Contains("(ON LAMP2)", atoms);
        Assert.DoesNotContain("ATOM-ONLY", SExprPrinter.Prin1(Assert.Single(r.Trees!)));
    }

    [Fact] public void DefinitionOrder_FirstDefinedOperatorFirst()
    {
        var r = Run("""
            (defdomain light
              ((:operator (!turn-on-b ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!turn-on-a ?l) ((off ?l)) ((off ?l)) ((on ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """, hybrid: DepthFirst);
        Assert.Equal(["(!TURN-ON-B LAMP1)"], Steps(r));
    }

    [Fact] public void OperatorsOption_RestrictsCandidates()
    {
        const string problem = """
            (defproblem p light
              ((off lamp1) (broken lamp2))
              ((:goal (and (on lamp1) (on lamp2)))))
            """;
        Assert.Empty(Run(LightDomain + problem, hybrid: DepthFirst with { Operators = ["!turn-on"] }).Plans);
        Assert.Equal(
            ["(!TURN-ON LAMP1)", "(!REPAIR LAMP2)", "(!TURN-ON LAMP2)"],
            Steps(Run(LightDomain + problem, hybrid: DepthFirst with { Operators = ["!turn-on", "!repair"] })));
    }

    [Fact] public void OperatorsOption_UnknownName_Throws()
    {
        var e = Assert.Throws<ArgumentException>(() => Run(LightDomain + """
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """, hybrid: Defaults with { Operators = ["!turn-on", "!nope"] }));
        Assert.Contains("!nope", e.Message);
        Assert.Equal("hybrid", e.ParamName);
    }

    [Fact] public void OperatorsOption_InternalName_Throws()
    {
        // Operators whose names start with !! are never action candidates; naming one is an error, not a no-op.
        var e = Assert.Throws<ArgumentException>(() => Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!!mark ?l) () () ((marked ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """, hybrid: Defaults with { Operators = ["!turn-on", "!!mark"] }));
        Assert.Contains("!!mark", e.Message);
        Assert.Equal("hybrid", e.ParamName);
    }

    [Fact] public void SameActionFromSeveralSatisfiers_OneCandidate()
    {
        // ?t is in the precondition only: both tools satisfy it, giving (!use lamp1) twice. It is one candidate, so
        // searching every plan finds it once.
        var r = Run("""
            (defdomain light
              ((:operator (!use ?l) ((tool ?t) (off ?l)) ((off ?l)) ((on ?l)))))
            (defproblem p light
              ((tool t1) (tool t2) (off lamp1))
              ((:goal (on lamp1))))
            """, new PlanOptions { Which = Which.All }, hybrid: DepthFirst);
        Assert.Single(r.Plans);
        Assert.Equal(["(!USE LAMP1)"], Steps(r));
    }

    [Fact] public void UnboundHeadVariable_Skipped()
    {
        // (!set ?v) has no precondition to bind ?v: it has no ground instance and is not a candidate.
        var r = Run("""
            (defdomain light
              ((:operator (!set ?v) () () ())
               (:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """, hybrid: DepthFirst);
        Assert.Equal(["(!TURN-ON LAMP1)"], Steps(r));
    }

    [Theory]
    [InlineData("((door-open) (:protection (door-open)))", "(!FLIP-SWITCH)")]
    [InlineData("((door-open))", "(!CLOSE-AND-LIGHT)")]
    public void TrialApplyFails_Skipped(string propOpenAdds, string lightAction)
    {
        // !close-and-light is the first action in definition order: without the protection it is used (second row).
        // With (door-open) protected, the trial application (no protections) still lists it, but the planner's
        // application violates the protection and fails; the next action is used instead (first row).
        var r = Run($"""
            (defdomain room
              ((:operator (!prop-open) () () {propOpenAdds})
               (:operator (!close-and-light) ((door-open)) ((door-open)) ((lit room)))
               (:operator (!flip-switch) () () ((lit room)))))
            (defproblem p room
              ()
              ((!prop-open) (:goal (lit room))))
            """, hybrid: DepthFirst);
        Assert.Equal(["(!PROP-OPEN)", lightAction], Steps(r));
    }

    [Fact] public void GoalWithAxiomAndForall()
    {
        var r = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:- (lit ?l) ((on ?l)))))
            (defproblem p light
              ((light lamp1) (light lamp2) (off lamp1) (off lamp2))
              ((:goal (forall (?l) ((light ?l)) ((lit ?l))))))
            """, hybrid: DepthFirst);
        Assert.Equal(["(!TURN-ON LAMP1)", "(!TURN-ON LAMP2)"], Steps(r));
    }
}
