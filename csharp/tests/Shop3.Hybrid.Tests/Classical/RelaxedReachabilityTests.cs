using Shop3.Evaluation;
using Shop3.Hybrid.Classical;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Can the goal be reached at all? The delete-relaxed check grows the reachable atoms layer by layer from the start
/// state and answers reachable, unreachable, or unknown when the atom budget runs out.
/// </summary>
public class RelaxedReachabilityTests
{
    const string Lights = """
        (defdomain light
          ((:action turn-on
             :parameters (?l)
             :precondition (and (lamp ?l) (off ?l))
             :effect (and (not (off ?l)) (on ?l)))
           (:action repair
             :parameters (?l)
             :precondition (and (lamp ?l) (broken ?l))
             :effect (and (not (broken ?l)) (off ?l)))))
        """;

    const string LightsState = "((lamp l1) (lamp l2) (lamp l3) (off l1) (broken l2))";

    static Reachability Check(GrounderTests.Setup s, MixedState start, object goal, ClassicalLimits? limits = null,
        Action? checkLimits = null, bool indexedJoin = true)
    {
        Assert.True(FormulaCompiler.TryToDnf(goal, s.Statics, out var dnf));
        return RelaxedReachability.Check(Grounder.Compile(s.Domain, s.Statics), s.Statics, s.Prover, start, dnf,
            limits ?? ClassicalLimits.Default, checkLimits ?? (() => { }), indexedJoin: indexedJoin);
    }

    static GrounderTests.Setup Setup(Domain domain)
    {
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        return new GrounderTests.Setup(domain, StaticAnalysis.Of(domain), new TheoremProver(domain, new Evaluator(lib.Functions)));
    }

    /// <summary>The verdict with the indexed join (ADR-033), asserted equal to the prover's at the same budget.</summary>
    static Reachability CheckBoth(GrounderTests.Setup s, MixedState start, object goal, ClassicalLimits limits)
    {
        var indexed = Check(s, start, goal, limits);
        Assert.Equal(Check(s, start, goal, limits, indexedJoin: false), indexed);
        return indexed;
    }

    static Reachability Check(string domain, string state, string goal) =>
        Check(GrounderTests.Load(domain), GrounderTests.State(state), SExprReader.ReadOne(goal));

    static Reachability CheckRack(int racks, int tubes, int goalTubes, ClassicalLimits? limits = null)
    {
        var domain = RackLab.BuildDomain();
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        var setup = new GrounderTests.Setup(domain, StaticAnalysis.Of(domain),
            new TheoremProver(domain, new Evaluator(lib.Functions)));
        return Check(setup, new MixedState(RackLab.BuildProblem(racks, tubes, goalTubes).State),
            RackLab.Goal(racks, goalTubes), limits);
    }

    [Fact]
    public void RackLab_VariableGoal_BoundByStaticLiteral_ReachableWithinSmallBudget()
    {
        // The goal layer's full join adds about 18,000 atoms (every held tube into every free slot); the lookahead,
        // applied per binding of (slot-of ?s rack8), answers before that layer.
        var domain = RackLab.BuildDomain();
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        var setup = new GrounderTests.Setup(domain, StaticAnalysis.Of(domain),
            new TheoremProver(domain, new Evaluator(lib.Functions)));
        var goal = RackLab.AnySlotGoal(tube: 1, rack: 8);

        var verdict = Check(setup, new MixedState(RackLab.BuildProblem(8, 96, goal).State), goal.Sexpr,
            ClassicalLimits.Default with { MaxReachabilityAtoms = 1_000 });

        Assert.Equal(Reachability.Reachable, verdict);
    }

    [Fact]
    public void RepairThenTurnOn_Reachable() =>
        Assert.Equal(Reachability.Reachable, Check(Lights, LightsState, "(on l2)"));

    [Fact]
    public void NoActionAchieves_Unreachable() =>
        Assert.Equal(Reachability.Unreachable, Check(Lights, LightsState, "(on l3)"));

    [Fact]
    public void OrGoal_OneBranchReachable_Reachable() =>
        Assert.Equal(Reachability.Reachable, Check(Lights, LightsState, "(or (on l3) (on l2))"));

    [Fact]
    public void ForallEffectAtoms_Counted()
    {
        const string domain = """
            (defdomain d
              ((:action all-on
                 :precondition (switch)
                 :effect (forall (?l - lamp) (on ?l)))))
            """;
        Assert.Equal(Reachability.Reachable,
            Check(domain, "((lamp l1) (lamp l2) (switch))", "(and (on l1) (on l2))"));
        Assert.Equal(Reachability.Unreachable,
            Check(domain, "((lamp l1) (lamp l2))", "(and (on l1) (on l2))"));
    }

    [Fact]
    public void BudgetExceeded_Unknown_NoException() =>
        Assert.Equal(Reachability.Unknown,
            CheckRack(4, 48, 2, ClassicalLimits.Default with { MaxReachabilityAtoms = 10 }));

    [Fact]
    public void CheckLimitsThrows_Propagates() =>
        Assert.Throws<OperationCanceledException>(() => Check(GrounderTests.Load(Lights),
            GrounderTests.State(LightsState), SExprReader.ReadOne("(on l2)"),
            checkLimits: () => throw new OperationCanceledException()));

    [Fact]
    public void RackLab_TwoRacks_ReachableWithinDefaultBudget() =>
        Assert.Equal(Reachability.Reachable, CheckRack(2, 24, 2));

    [Fact]
    public void VariableGoal_ReachedAtLayerEnd() =>
        Assert.Equal(Reachability.Reachable, Check(Lights, "((lamp l2) (broken l2))", "(on ?l)"));

    [Fact]
    public void RackLab_GoalLayerJoinSkipped_ReachableWithinSmallBudget() =>
        // The layer that places tubes would add thousands of atoms; the lookahead answers before it runs.
        Assert.Equal(Reachability.Reachable,
            CheckRack(4, 48, 2, ClassicalLimits.Default with { MaxReachabilityAtoms = 200 }));

    [Theory]
    // w1 is a tip rack on z1n2.
    [InlineData(1, 1, 4, "Reachable")]   // to a tip nest of its own zone
    [InlineData(1, 3, 2, "Reachable")]   // through the transfer nests, to the last zone
    [InlineData(1, 2, 3, "Unreachable")] // a tip rack never fits a plate nest
    public void PickLab_IndexedJoin_SameVerdictAsTheProver_AtEveryBudget(int labware, int zone, int nest, string expected)
    {
        var setup = Setup(PickLab.BuildDomain());
        var problem = PickLab.BuildProblem(3, 5, 6, [(labware, PickLab.Nest(zone, nest))]);
        var goal = SExprReader.ReadOne($"(location w{labware} {PickLab.Nest(zone, nest)})");

        Assert.Equal(Enum.Parse<Reachability>(expected), CheckBoth(setup, new MixedState(problem.State), goal, ClassicalLimits.Default));
        // A budget that runs out turns any verdict into Unknown at the same layer, whatever order the satisfiers come in.
        foreach (var budget in new[] { 1, 5, 20, 50, 100, 200 })
            CheckBoth(setup, new MixedState(problem.State), goal, ClassicalLimits.Default with { MaxReachabilityAtoms = budget });
    }

    [Fact]
    public void RackLab_IndexedJoin_SameVerdictAsTheProver_AtEveryBudget()
    {
        // The rack lab's types are axioms: its conjunctions stay on the prover, beside those that compile.
        var setup = Setup(RackLab.BuildDomain());
        var start = new MixedState(RackLab.BuildProblem(4, 48, 2).State);
        foreach (var budget in new[] { 10, 100, 200, 1_000, ClassicalLimits.Default.MaxReachabilityAtoms })
            CheckBoth(setup, start, RackLab.Goal(4, 2), ClassicalLimits.Default with { MaxReachabilityAtoms = budget });
    }
}
