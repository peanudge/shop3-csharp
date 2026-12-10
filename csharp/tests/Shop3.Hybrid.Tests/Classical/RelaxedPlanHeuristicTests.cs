using Shop3.Evaluation;
using Shop3.Hybrid.Classical;
using Shop3.Hybrid.Heuristics;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// How many actions does the delete relaxation need to reach the goal? The counter-based h_FF over ground actions
/// must agree with the lifted <see cref="RelaxedAnalysis"/> on the light domain.
/// </summary>
public class RelaxedPlanHeuristicTests
{
    const string Lights = """
        (defdomain light
          ((:operator (!turn-on ?l) ((lamp ?l) (off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!turn-off ?l) ((lamp ?l) (on ?l)) ((on ?l)) ((off ?l)))
           (:operator (!repair ?l) ((lamp ?l) (broken ?l)) ((broken ?l)) ((off ?l)))))
        """;

    static int? Ground(string state, string goal)
    {
        var s = GrounderTests.Load(Lights);
        var m = GrounderTests.State($"((lamp lamp1) (lamp lamp2) {state[1..]}");
        var g = GrounderTests.GroundOk(s, m);
        var t = GoalTest.TryCreate(SExprReader.ReadOne(goal), g, s.Statics, s.Prover, out _)!;
        var init = SolverState.From(m, g, s.Statics)!;
        return new RelaxedPlanHeuristic(g).Evaluate(init, t);
    }

    static int? Lifted(string state, string goal)
    {
        var lib = new Shop3Library();
        lib.LoadText(Lights);
        var prover = new TheoremProver(lib.LastDomain!, new Evaluator(lib.Functions));
        var atoms = Lisp.Iterate(SExprReader.ReadOne($"((lamp lamp1) (lamp lamp2) {state[1..]}")).ToList();
        return new RelaxedAnalysis(lib.LastDomain!).Estimate(prover, new MixedState(atoms), SExprReader.ReadOne(goal)).PlanLength;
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

    [Theory]
    [InlineData("((on lamp1))", "(on lamp1)")]
    [InlineData("((off lamp1))", "(on lamp1)")]
    [InlineData("((broken lamp2))", "(on lamp2)")]
    [InlineData("((off lamp1) (broken lamp2))", "(and (on lamp1) (on lamp2))")]
    public void AgreesWithLiftedAnalysis(string state, string goal) =>
        Assert.Equal(Lifted(state, goal), Ground(state, goal));
}
