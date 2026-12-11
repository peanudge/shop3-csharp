using Shop3.Hybrid.Classical;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// How many actions does the delete relaxation need to reach the goal? The counter-based h_FF over ground actions, on
/// the light domain.
/// </summary>
public class RelaxedPlanHeuristicTests
{
    const string Lights = """
        (defdomain light
          ((:action turn-on
             :parameters (?l)
             :precondition (and (lamp ?l) (off ?l))
             :effect (and (not (off ?l)) (on ?l)))
           (:action turn-off
             :parameters (?l)
             :precondition (and (lamp ?l) (on ?l))
             :effect (and (not (on ?l)) (off ?l)))
           (:action repair
             :parameters (?l)
             :precondition (and (lamp ?l) (broken ?l))
             :effect (and (not (broken ?l)) (off ?l)))))
        """;

    static int? Ground(string state, string goal)
    {
        var s = GrounderTests.Load(Lights);
        var m = GrounderTests.State($"((lamp lamp1) (lamp lamp2) {state[1..]}");
        var g = GrounderTests.GroundOk(s, m);
        var t = GoalTest.Create(SExprReader.ReadOne(goal), g, s.Statics, s.Prover);
        var init = SolverState.From(m, g, s.Statics)!;
        return new RelaxedPlanHeuristic(g).Evaluate(init, t);
    }

    [Fact] public void GoalHolds_Zero() => Assert.Equal(0, Ground("((on lamp1))", "(on lamp1)"));

    [Fact] public void OneAction() => Assert.Equal(1, Ground("((off lamp1))", "(on lamp1)"));

    [Fact] public void Indirect_CountsRepair() => Assert.Equal(2, Ground("((broken lamp2))", "(on lamp2)"));

    [Fact]
    public void Conjunction_DistinctActions() =>
        Assert.Equal(3, Ground("((off lamp1) (broken lamp2))", "(and (on lamp1) (on lamp2))"));

    [Fact] public void Unreachable_Null() => Assert.Null(Ground("((off lamp1))", "(on missing)"));

    [Fact]
    public void Disjunction_PicksCheaperConjunction() =>
        Assert.Equal(1, Ground("((off lamp1) (broken lamp2))", "(or (on lamp2) (on lamp1))"));
}
