using Shop3.Evaluation;
using Shop3.Hybrid.Heuristics;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// The delete relaxation (design spec 2026-12-09, "완화 분석", ADR-019): from the problem's initial state, does the
/// relaxed state reach the goal, in how many relaxed-plan actions, and is "never" a proof?
/// </summary>
public class RelaxedAnalysisTests
{
    const string Lights = """
        (defdomain light
          ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))
           (:operator (!repair ?l) ((broken ?l)) ((broken ?l)) ((off ?l)))))
        """;

    static RelaxedEstimate Estimate(string domain, string state, string goal)
    {
        var lib = new Shop3Library();
        lib.LoadText(domain);
        var prover = new TheoremProver(lib.LastDomain!, new Evaluator(lib.Functions));
        var atoms = Lisp.Iterate(SExprReader.ReadOne(state)).ToList();
        return new RelaxedAnalysis(lib.LastDomain!).Estimate(prover, new MixedState(atoms), SExprReader.ReadOne(goal));
    }

    [Fact] public void GoalAlreadyHolds_PlanLengthZero() =>
        Assert.Equal(new RelaxedEstimate(0, false), Estimate(Lights, "((on lamp1))", "(on lamp1)"));

    [Fact] public void OneAction() =>
        Assert.Equal(new RelaxedEstimate(1, false), Estimate(Lights, "((off lamp1))", "(on lamp1)"));

    [Fact] public void IndirectAction_CountsRepair() =>
        // !repair adds (off lamp2), then !turn-on adds (on lamp2).
        Assert.Equal(new RelaxedEstimate(2, false), Estimate(Lights, "((broken lamp2))", "(on lamp2)"));

    [Fact] public void Conjunction_CountsDistinctActions() =>
        Assert.Equal(new RelaxedEstimate(3, false),
            Estimate(Lights, "((off lamp1) (broken lamp2))", "(and (on lamp1) (on lamp2))"));

    [Fact] public void NoOperatorAdds_ProvenUnreachable() =>
        Assert.Equal(new RelaxedEstimate(null, true), Estimate(Lights, "((off lamp1))", "(on missing)"));

    [Fact] public void ConjunctWithNoAchiever_ProvenUnreachable() =>
        Assert.Equal(new RelaxedEstimate(null, true),
            Estimate(Lights, "((off lamp1) (off lamp2))", "(and (on lamp1) (powered house))"));

    [Fact] public void NegatedGoal_RelaxedToTrue() =>
        // (not (on lamp1)) is false now, but the relaxation drops NOT: never a proof of unreachability.
        Assert.Equal(new RelaxedEstimate(0, false), Estimate(Lights, "((on lamp1))", "(not (on lamp1))"));

    [Fact] public void NegatedPrecondition_RelaxedToTrue()
    {
        const string domain = """
            (defdomain d
              ((:operator (!go ?x) ((place ?x) (not (blocked ?x))) () ((at ?x)))))
            """;
        // In the real state !go b is not applicable; relaxed, it is.
        Assert.Equal(new RelaxedEstimate(1, false), Estimate(domain, "((place b) (blocked b))", "(at b)"));
    }

    [Fact] public void NonMonotoneAxiom_NotAProof()
    {
        const string domain = """
            (defdomain d
              ((:operator (!touch ?x) ((free ?x)) () ((touched ?x)))
               (:- (free ?x) ((thing ?x) (not (held ?x))))))
            """;
        Assert.Equal(new RelaxedEstimate(null, false), Estimate(domain, "((thing a) (held a))", "(touched a)"));
    }

    [Fact] public void MonotoneAxiom_Proof()
    {
        const string domain = """
            (defdomain d
              ((:operator (!touch ?x) ((free ?x)) () ((touched ?x)))
               (:- (free ?x) ((thing ?x) (loose ?x)))))
            """;
        Assert.Equal(new RelaxedEstimate(null, true), Estimate(domain, "((thing a))", "(touched a)"));
        Assert.Equal(new RelaxedEstimate(1, false), Estimate(domain, "((thing a) (loose a))", "(touched a)"));
    }

    [Fact] public void NonGroundAdd_NotAProof()
    {
        // ?x is not bound by the precondition: !set may add (value anything).
        const string domain = """
            (defdomain d
              ((:operator (!set ?x) () () ((value ?x)))))
            """;
        Assert.Equal(new RelaxedEstimate(null, false), Estimate(domain, "((value 1))", "(value 2)"));
    }

    [Fact] public void ForallEffect_Expanded()
    {
        const string domain = """
            (defdomain d
              ((:operator (!light-all) () () ((forall (?l) ((lamp ?l)) ((on ?l)))))))
            """;
        Assert.Equal(new RelaxedEstimate(1, false), Estimate(domain, "((lamp a) (lamp b))", "(and (on a) (on b))"));
    }

    [Fact] public void GrowingCounter_StopsAtLimit_NotAProof()
    {
        const string domain = """
            (defdomain d
              ((:operator (!tick) ((count ?n) (assign ?m (+ ?n 1))) () ((count ?m)))))
            """;
        Assert.Equal(RelaxedEstimate.Unknown, Estimate(domain, "((count 0))", "(count -1)"));
    }

    [Fact] public void SetofGoal_Unknown()
    {
        Assert.Equal(RelaxedEstimate.Unknown, Estimate(Lights, "((off lamp1))", "(setof ?l (on ?l) ?all)"));
    }

    [Fact] public void Relax_Table()
    {
        Assert.Equal("(AND (P) (AND))", SExprPrinter.Prin1(RelaxedAnalysis.Relax(SExprReader.ReadOne("((p) (not (q)))"))!));
        Assert.Equal("(OR (AND) (P))", SExprPrinter.Prin1(RelaxedAnalysis.Relax(SExprReader.ReadOne("(or (forall (?x) ((a ?x)) ((b ?x))) (p))"))!));
        Assert.Equal("(AND (P ?X))", SExprPrinter.Prin1(RelaxedAnalysis.Relax(SExprReader.ReadOne("(:first (p ?x))"))!));
        Assert.Equal("(CALL < 1 2)", SExprPrinter.Prin1(RelaxedAnalysis.Relax(SExprReader.ReadOne("(call < 1 2)"))!));
        Assert.Null(RelaxedAnalysis.Relax(SExprReader.ReadOne("(and (p) (bagof ?x (q ?x) ?xs))")));
    }
}
