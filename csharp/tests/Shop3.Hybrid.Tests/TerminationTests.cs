using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// The goal reducer ends its search ("종료 보장"): a re-posted goal fails on a state its pursuit already passed, and a
/// pursuit uses at most <c>MaxStepsPerGoal</c> refinements (each action of a solver plan counts).
/// Every run has a time limit, so a regression fails (TimedOut) instead of hanging.
/// </summary>
public class TerminationTests
{
    static readonly HybridOptions Defaults = new();
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    static PlanResult Run(string text, Which which = Which.First, HybridOptions? hybrid = null)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        var r = new HybridShop3Library(lib).FindPlans(
            lib.LastProblem!, new PlanOptions { Which = which, TimeLimit = Guard }, hybrid ?? Defaults);
        Assert.False(r.TimedOut, "the search did not terminate within the guard time");
        return r;
    }

    static string[] Steps(PlanResult r, int plan = 0) =>
        [.. r.Plans[plan].Steps.Select(s => SExprPrinter.Prin1(s.Action))];

    [Fact] public void Unreachable_NoPlan_Finite()
    {
        var r = Run("""
            (defdomain light
              ((:action turn-on
                 :parameters (?l)
                 :precondition (off ?l)
                 :effect (and (not (off ?l)) (on ?l)))
               (:action turn-off
                 :parameters (?l)
                 :precondition (on ?l)
                 :effect (and (not (on ?l)) (off ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp9))))
            """);
        Assert.Empty(r.Plans);
    }

    [Theory]
    [InlineData(Which.First)]
    [InlineData(Which.All)]
    public void NoToggleLoop(Which which)
    {
        // No action adds (powered house): !turn-on then !turn-off would only return to the start state.
        var r = Run("""
            (defdomain light
              ((:action turn-on
                 :parameters (?l)
                 :precondition (off ?l)
                 :effect (and (not (off ?l)) (on ?l)))
               (:action turn-off
                 :parameters (?l)
                 :precondition (on ?l)
                 :effect (and (not (on ?l)) (off ?l)))))
            (defproblem p light
              ((off lamp1) (off lamp2))
              ((:goal (and (on lamp1) (powered house)))))
            """, which);
        Assert.Empty(r.Plans);
    }

    [Theory]
    [InlineData(Which.First)]
    [InlineData(Which.All)]
    public void ProgresslessGoalMethod_Terminates(Which which)
    {
        // idle leaves the state as it was; to-b and to-a move a → b → a. None achieves (on lamp1), no DepthCutoff.
        var r = Run("""
            (defdomain light
              ((:operator (!noop) () () ())
               (:operator (!go-b) ((at a)) ((at a)) ((at b)))
               (:operator (!go-a) ((at b)) ((at b)) ((at a)))
               (:method (:goal (on ?l))
                 idle
                 ()
                 ((!noop)))
               (:method (:goal (on ?l))
                 to-b
                 ((at a))
                 ((!go-b)))
               (:method (:goal (on ?l))
                 to-a
                 ((at b))
                 ((!go-a)))))
            (defproblem p light
              ((at a))
              ((:goal (on lamp1))))
            """, which);
        Assert.Empty(r.Plans);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void StepCap_Respected(int maxSteps, bool planned)
    {
        var r = Run("""
            (defdomain light
              ((:action turn-on
                 :parameters (?l)
                 :precondition (off ?l)
                 :effect (and (not (off ?l)) (on ?l)))))
            (defproblem p light
              ((off lamp1) (off lamp2) (off lamp3))
              ((:goal (and (on lamp1) (on lamp2) (on lamp3)))))
            """, hybrid: Defaults with { MaxStepsPerGoal = maxSteps });
        Assert.Equal(planned, r.Plans.Count > 0);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void StepCap_CountsGoalMethods(int maxSteps, bool planned)
    {
        // No actions (only an operator): the goal method turns on one lamp per application, so the goal needs three of them.
        var r = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:method (:goal (and (on lamp1) (on lamp2) (on lamp3)))
                 one-more
                 ((off ?l))
                 ((!turn-on ?l)))))
            (defproblem p light
              ((off lamp1) (off lamp2) (off lamp3))
              ((:goal (and (on lamp1) (on lamp2) (on lamp3)))))
            """, hybrid: Defaults with { MaxStepsPerGoal = maxSteps });
        Assert.Equal(planned, r.Plans.Count > 0);
    }

    [Fact] public void SameGoalTwice_FreshPursuit()
    {
        // The second goal task starts in the first pursuit's start state: it is a new pursuit, so that state is not
        // "already passed" for it.
        var r = Run("""
            (defdomain light
              ((:action turn-on
                 :parameters (?l)
                 :precondition (off ?l)
                 :effect (and (not (off ?l)) (on ?l)))
               (:action turn-off
                 :parameters (?l)
                 :precondition (on ?l)
                 :effect (and (not (on ?l)) (off ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1)) (!turn-off lamp1) (:goal (on lamp1))))
            """);
        Assert.Equal(["(!TURN-ON LAMP1)", "(!TURN-OFF LAMP1)", "(!TURN-ON LAMP1)"], Steps(r));
    }
}
