using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// The goal task's definition (ADR-021): a task refined with actions and goal methods until g is proved in the current
/// state, where g is a partial condition (any formula the prover proves), checked when the goal task ends.
/// </summary>
public class GoalSemanticsTests
{
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    const string Lights = """
        (defdomain light
          ((:action turn-on
             :parameters (?l)
             :precondition (off ?l)
             :effect (and (not (off ?l)) (on ?l)))
           (:action turn-off
             :parameters (?l)
             :precondition (on ?l)
             :effect (and (not (on ?l)) (off ?l)))))
        """;

    static PlanResult Run(string problem, Which which = Which.First)
    {
        var lib = new Shop3Library();
        lib.LoadText(Lights + "\n" + problem);
        return new HybridShop3Library(lib).FindPlans(
            lib.LastProblem!, new PlanOptions { Which = which, CollectState = true, TimeLimit = Guard }, new HybridOptions());
    }

    static string[][] SortedPlans(PlanResult r) =>
        [.. r.Plans.Select(p => p.Steps.Select(s => SExprPrinter.Prin1(s.Action)).ToArray())
            .OrderBy(steps => string.Join(" ", steps), StringComparer.Ordinal)];

    static List<string> FinalAtoms(PlanResult r) => [.. r.FinalStates![0].Select(a => SExprPrinter.Prin1(a))];

    [Fact] public void PartialCondition_OtherFactsUnconstrained()
    {
        // (off lamp2) is not in g, so g already holds: no action, and lamp2 stays off.
        var r = Run("(defproblem p light ((on lamp1) (off lamp2)) ((:goal (on lamp1))))", Which.All);
        Assert.Equal([Array.Empty<string>()], SortedPlans(r));
        Assert.Contains("(OFF LAMP2)", FinalAtoms(r));
    }

    [Fact] public void NegatedGoal_Planned()
    {
        var r = Run("(defproblem p light ((on lamp1)) ((:goal (not (on lamp1)))))", Which.All);
        Assert.Equal([["(!TURN-OFF LAMP1)"]], SortedPlans(r));
    }

    [Fact] public void DisjunctiveGoal_EitherDisjunctReached()
    {
        // The goal holds after either lamp is on, so each one-step plan ends the goal task.
        var r = Run("(defproblem p light ((off lamp1) (off lamp2)) ((:goal (or (on lamp1) (on lamp2)))))", Which.All);
        Assert.Equal([["(!TURN-ON LAMP1)"], ["(!TURN-ON LAMP2)"]], SortedPlans(r));
    }

    [Fact] public void LaterTaskBreaksGoal_PlanStillValid()
    {
        // g must hold when the goal task ends, not when the plan ends.
        var r = Run("(defproblem p light ((off lamp1)) ((:goal (on lamp1)) (!turn-off lamp1)))");
        Assert.Equal([["(!TURN-ON LAMP1)", "(!TURN-OFF LAMP1)"]], SortedPlans(r));
        Assert.Contains("(OFF LAMP1)", FinalAtoms(r));
        Assert.DoesNotContain("(ON LAMP1)", FinalAtoms(r));
    }

    [Fact] public void GoalVariable_BindingPassedToLaterTask()
    {
        // (on ?x) is reached by turning lamp1 on; the later task uses the binding ?x = lamp1.
        var r = Run("(defproblem p light ((off lamp1)) ((:goal (on ?x)) (!turn-off ?x)))");
        Assert.Equal([["(!TURN-ON LAMP1)", "(!TURN-OFF LAMP1)"]], SortedPlans(r));
    }
}
