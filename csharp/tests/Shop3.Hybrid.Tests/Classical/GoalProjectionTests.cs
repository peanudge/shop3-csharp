using Shop3.Evaluation;
using Shop3.Hybrid.Classical;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Which ground actions could help reach the goal from here? The projection works backward from the goal's atoms,
/// binding each achiever's variables from the start state, so h_FF runs on a small grounding instead of the whole
/// domain's.
/// </summary>
public class GoalProjectionTests
{
    const string Lights = """
        (defdomain light
          ((:action turn-on
             :parameters (?l)
             :precondition (and (lamp ?l) (off ?l) (power))
             :effect (and (not (off ?l)) (on ?l)))
           (:action cut-power
             :parameters ()
             :precondition (power)
             :effect (not (power)))))
        """;

    const string Roads = """
        (defdomain roads
          ((:action drive
             :parameters (?r ?from ?to)
             :precondition (and (truck ?r) (at ?r ?from) (road ?from ?to))
             :effect (and (not (at ?r ?from)) (at ?r ?to)))
           (:action park
             :parameters (?r ?l)
             :precondition (and (truck ?r) (at ?r ?l) (lot ?l))
             :effect (parked ?r ?l))))
        """;

    sealed record Built(Grounding Projection, GrounderTests.Setup Setup, MixedState Start);

    static Grounding Build(Domain domain, Problem problem, object goal, ClassicalLimits? limits = null) =>
        BuildRack(domain, problem, goal, limits).Projection;

    static Built BuildRack(Domain domain, Problem problem, object goal, ClassicalLimits? limits = null)
    {
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        var statics = StaticAnalysis.Of(domain);
        var setup = new GrounderTests.Setup(domain, statics, new TheoremProver(domain, new Evaluator(lib.Functions)));
        var start = new MixedState(problem.State);
        return new Built(Project(setup, start, goal, limits), setup, start);
    }

    static Grounding Project(GrounderTests.Setup s, MixedState start, object goal, ClassicalLimits? limits = null) =>
        GoalProjection.Build(Grounder.Compile(s.Domain, s.Statics), s.Statics, s.Prover, start, goal,
            limits ?? ClassicalLimits.Default, () => { });

    static Grounding Project(string domain, string state, string goal) =>
        Project(GrounderTests.Load(domain), GrounderTests.State(state), SExprReader.ReadOne(goal));

    static bool IsLeaf(GroundAction a) => a.Head is Cons { Car: Symbol { Name: "LEAF" } };

    static List<string> Heads(Grounding g) => g.Actions.Select(a => SExprPrinter.Prin1(a.Head)).ToList();

    static string Atom(Grounding g, int id) => SExprPrinter.Prin1(g.Atoms.Atom(id));

    [Fact]
    public void RackLab_ProjectionIsSmall_AndContainsGoalPlace()
    {
        var g = Build(RackLab.BuildDomain(), RackLab.BuildProblem(4, 48, 2), RackLab.Goal(4, 2));
        Assert.True(g.Actions.Count(a => !IsLeaf(a)) <= 50, $"{g.Actions.Count}");
        Assert.Contains(g.Actions, a => SExprPrinter.Prin1(a.Head) == "(!PLACE-TUBE T1 R4S96 RACK4 W1)");
    }

    [Fact]
    public void RackLab_StartHeuristicFinite()
    {
        var b = BuildRack(RackLab.BuildDomain(), RackLab.BuildProblem(4, 48, 2), RackLab.Goal(4, 2));
        var g = b.Projection;
        var ids = b.Start.Atoms().Select(a => g.Atoms.TryGet(a, out var id) ? id : -1).Where(id => id >= 0);
        var s = SolverState.FromIds(ids, g.Atoms.Count);
        var goal = GoalTest.Create(RackLab.Goal(4, 2), g, b.Setup.Statics, b.Setup.Prover);

        var h = new RelaxedPlanHeuristic(g).Evaluate(s, goal);

        Assert.NotNull(h);
        Assert.True(h > 0);
    }

    [Fact]
    public void RackLab_VariableGoal_StaticLiteralBindsSlots_StartHeuristicFinite()
    {
        // t1 sits in rack7, so (tube-in t1 ?s) alone holds at the start; only together with (slot-of ?s rack8) is
        // the goal false. Proving the two jointly binds ?s to rack8's 96 slots, each a goal alternative.
        var goalFormula = RackLab.AnySlotGoal(tube: 1, rack: 8);
        var b = BuildRack(RackLab.BuildDomain(), RackLab.BuildProblem(8, 96, goalFormula), goalFormula.Sexpr);
        var g = b.Projection;
        var ids = b.Start.Atoms().Select(a => g.Atoms.TryGet(a, out var id) ? id : -1).Where(id => id >= 0);
        var s = SolverState.FromIds(ids, g.Atoms.Count);
        var goal = GoalTest.Create(goalFormula.Sexpr, g, b.Setup.Statics, b.Setup.Prover);

        var h = new RelaxedPlanHeuristic(g).Evaluate(s, goal);

        Assert.Equal(96, goal.Conjunctions.Count);
        Assert.Contains(g.Actions, a => SExprPrinter.Prin1(a.Head) == "(!PLACE-TUBE T1 R8S1 RACK8 W1)");
        Assert.NotNull(h);
        Assert.True(h > 0);
    }

    [Fact]
    public void NonGroundGoal_TrueOnlyLiteralByLiteral_SeedsJointlyBoundAtoms()
    {
        // (at r1 ?l) holds (at a) and (lot ?l) holds (b), but not for the same ?l: the goal is false, and the
        // static (lot ?l) binds ?l to b, so (at r1 b) is the subgoal.
        var g = Project(Roads, "((truck r1) (at r1 a) (road a b) (lot b))", "(and (at r1 ?l) (lot ?l))");

        Assert.Contains("(!DRIVE R1 A B)", Heads(g));
    }

    [Fact]
    public void AtomTrueAtStartWithoutAchiever_GetsLeaf()
    {
        var g = Project(Lights, "((lamp l1) (off l1) (power))", "(on l1)");

        Assert.Contains("(!TURN-ON L1)", Heads(g));
        var leaf = Assert.Single(g.Actions, a => SExprPrinter.Prin1(a.Head) == "(LEAF (POWER))");
        Assert.Empty(leaf.Pre);
        Assert.Equal("(POWER)", Atom(g, Assert.Single(leaf.Add)));
        Assert.Equal(999, leaf.OperatorOrder);
        // An atom with an achiever gets no leaf.
        Assert.DoesNotContain("(LEAF (ON L1))", Heads(g));
    }

    [Fact]
    public void NonGroundGoal_SeedsProjection()
    {
        // (parked r1 ?where) holds for no ?where at the start, so it seeds the projection as a pattern:
        // parking needs a lot, only b is one, and getting r1 to b needs a drive.
        var g = Project(Roads, "((truck r1) (at r1 a) (road a b) (lot b))", "(parked r1 ?where)");

        Assert.Contains("(!PARK R1 B)", Heads(g));
        Assert.Contains("(!DRIVE R1 A B)", Heads(g));
    }

    [Fact]
    public void NonGroundGoal_AlreadyTrue_SeedsNothing()
    {
        var g = Project(Roads, "((truck r1) (at r1 a) (road a b) (lot b))", "(at r1 ?where)");

        Assert.DoesNotContain(g.Actions, a => !IsLeaf(a));
    }

    [Fact]
    public void ForallGoal_SeedsGroundBodies()
    {
        var g = Project(Lights, "((lamp l1) (lamp l2) (off l1) (off l2) (power))", "(forall (?l) (lamp ?l) (on ?l))");

        Assert.Contains("(!TURN-ON L1)", Heads(g));
        Assert.Contains("(!TURN-ON L2)", Heads(g));
    }

    [Fact]
    public void Achiever_Fields_PreIsDynamicPositives_AddIsPlainAdds_NoNegOrDel()
    {
        var g = Project(Lights, "((lamp l1) (off l1) (power))", "(on l1)");
        var a = Assert.Single(g.Actions, x => SExprPrinter.Prin1(x.Head) == "(!TURN-ON L1)");

        Assert.Equal(["(OFF L1)", "(POWER)"], a.Pre.Select(id => Atom(g, id)).Order(StringComparer.Ordinal));
        Assert.Equal(["(ON L1)"], a.Add.Select(id => Atom(g, id)));
        Assert.Empty(a.Neg);
        Assert.Empty(a.Del);
        var s = GrounderTests.Load(Lights);
        var turnOn = Grounder.Compile(s.Domain, s.Statics).Single(o => SExprPrinter.Prin1(((Cons)o.Head).Car) == "!TURN-ON");
        Assert.Equal(turnOn.Order, a.OperatorOrder);
    }

    [Fact]
    public void Closure_HoldsStartAndProjectionAtoms()
    {
        var g = Project(Lights, "((lamp l1) (off l1) (power))", "(on l1)");

        Assert.True(g.Closure.Contains(SExprReader.ReadOne("(lamp l1)")));
        Assert.True(g.Closure.Contains(SExprReader.ReadOne("(on l1)")));
    }

    [Fact]
    public void UncompilableGoal_Throws()
    {
        var e = Assert.Throws<ClassicalSolverException>(() =>
            Project(Lights, "((lamp l1) (off l1) (power))", "(eval (< 1 2))"));
        Assert.StartsWith("the goal cannot be grounded:", e.Message);
    }

    [Fact]
    public void TooManyProjectionActions_Throws()
    {
        var e = Assert.Throws<ClassicalSolverException>(() =>
            Build(RackLab.BuildDomain(), RackLab.BuildProblem(2, 24, 2), RackLab.Goal(2, 2),
                ClassicalLimits.Default with { MaxProjectionActions = 1 }));
        Assert.Equal("the goal projection has more than 1 actions (ClassicalLimits)", e.Message);
    }

    static Grounding ProjectPickLab(Problem problem, object goal)
    {
        var domain = PickLab.BuildDomain();
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        var statics = StaticAnalysis.Of(domain);
        var prover = new TheoremProver(domain, new Evaluator(lib.Functions));
        return GoalProjection.Build(Grounder.Compile(domain, statics), statics, prover, new MixedState(problem.State), goal,
            ClassicalLimits.Default, () => { });
    }

    [Fact]
    public void Achiever_PlaceThatReachesTheTarget_IsNotSkipped()
    {
        // w1 sits in z1n2, which reaches z1n4. The achiever's (location w1 ?from) holds for z1n2 and completes, so it is
        // not skipped: the projection has one !pick of w1 into z1n4, not one from every nest that reaches z1n4 (ADR-030
        // keeps ADR-027's skip, decided once per binding of the bound dynamic literals).
        var problem = PickLab.BuildProblem(2, 6, 3, [(1, PickLab.Nest(1, 4))]);
        var g = ProjectPickLab(problem, Shop3.Building.Dsl.Fact("location", "w1", PickLab.Nest(1, 4)).Sexpr);
        var picks = Heads(g).Where(h => h.StartsWith("(!PICK W1 ", StringComparison.Ordinal)).ToList();
        Assert.Equal(["(!PICK W1 Z1N2 Z1N4 TIPRACK TIP-NEST TIPRACK TIP-NEST)"], picks);
    }

    [Fact]
    public void CheckLimits_CalledPerSubgoal()
    {
        var s = GrounderTests.Load(Lights);
        int calls = 0;
        GoalProjection.Build(Grounder.Compile(s.Domain, s.Statics), s.Statics, s.Prover,
            GrounderTests.State("((lamp l1) (lamp l2) (off l1) (off l2) (power))"),
            SExprReader.ReadOne("(and (on l1) (on l2))"), ClassicalLimits.Default, () => calls++);

        Assert.Equal(2, calls);
    }

    [Fact]
    public void SolverState_FromIds_HasExactlyThoseIds()
    {
        var s = SolverState.FromIds([0, 65, 3], 70);

        Assert.True(s.Has(0));
        Assert.True(s.Has(3));
        Assert.True(s.Has(65));
        Assert.False(s.Has(1));
        Assert.False(s.Has(64));
    }

    [Fact]
    public void Limits_NewDefaults()
    {
        Assert.Equal(200_000, ClassicalLimits.Default.MaxProjectionActions);
        Assert.Equal(20_000, ClassicalLimits.Default.MaxReachabilityAtoms);
    }
}
