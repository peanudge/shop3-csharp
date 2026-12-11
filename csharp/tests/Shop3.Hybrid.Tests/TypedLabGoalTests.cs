using Shop3.Building;
using Shop3.Evaluation;
using Shop3.Hybrid.Classical;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using static Shop3.Building.Dsl;
using static Shop3.Hybrid.Building.HybridDsl;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// ADR-026 end to end: a lab domain written only with builder types (TypeHierarchy, typed Var, Objects) and action
/// schemas, solved from a goal task by classical search (no goal method).
/// <para>
/// World: an arm moves a plate along shelf1 - inc1 - washer1 - reader1. A plate must be washed at a washer, then read
/// at a reader, then put back on the shelf. Types: location ⊃ storage, instrument ⊃ (incubator, washer, reader);
/// arm; plate. Only the types say which instrument can wash or read: every location is reachable.
/// </para>
/// </summary>
public class TypedLabGoalTests
{
    sealed class LabTypes
    {
        public readonly TypeHierarchy Hierarchy = new();
        public readonly TypeSpec Location, Storage, Instrument, Incubator, Washer, Reader, Arm, Plate;

        public LabTypes()
        {
            Location = Hierarchy.Type("location");
            Storage = Hierarchy.Type("storage", parent: Location);
            Instrument = Hierarchy.Type("instrument", parent: Location);
            Incubator = Hierarchy.Type("incubator", parent: Instrument);
            Washer = Hierarchy.Type("washer", parent: Instrument);
            Reader = Hierarchy.Type("reader", parent: Instrument);
            Arm = Hierarchy.Type("arm");
            Plate = Hierarchy.Type("plate");
        }
    }

    static Domain BuildDomain(LabTypes t)
    {
        var arm = Var("arm", t.Arm);
        var from = Var("from", t.Location);
        var to = Var("to", t.Location);
        var at = Var("at", t.Location);
        var plate = Var("plate", t.Plate);
        var washer = Var("washer", t.Washer);
        var reader = Var("reader", t.Reader);

        return new DomainBuilder("lab-plates")
            .Types(t.Hierarchy)
            .Action(
                head: Task("!move-arm", arm, from, to),
                pre: And(
                    Fact("arm-at", arm, from),
                    Fact("adjacent", from, to)),
                delete: [Fact("arm-at", arm, from)],
                add: [Fact("arm-at", arm, to)])
            .Action(
                head: Task("!pick", arm, plate, at),
                pre: And(
                    Fact("arm-at", arm, at),
                    Fact("plate-at", plate, at),
                    Fact("free", arm)),
                delete: [Fact("plate-at", plate, at), Fact("free", arm)],
                add: [Fact("holding", arm, plate)])
            .Action(
                head: Task("!place", arm, plate, at),
                pre: And(
                    Fact("holding", arm, plate),
                    Fact("arm-at", arm, at)),
                delete: [Fact("holding", arm, plate)],
                add: [Fact("plate-at", plate, at), Fact("free", arm)])
            .Action(
                head: Task("!wash", plate, washer),
                pre: Fact("plate-at", plate, washer),
                add: [Fact("washed", plate)])
            .Action(
                head: Task("!read", plate, reader),
                pre: And(
                    Fact("plate-at", plate, reader),
                    Fact("washed", plate)),
                add: [Fact("measured", plate)])
            .Build();
    }

    /// <summary>One plate on shelf1; the goal: plate1 measured and back on shelf1. <paramref name="readerType"/> is reader1's type.</summary>
    static Problem Measure(LabTypes t, TypeSpec readerType)
    {
        string[] line = ["shelf1", "inc1", "washer1", "reader1"];
        var adjacent = line.Zip(line.Skip(1))
            .SelectMany(p => new[] { Fact("adjacent", p.First, p.Second), Fact("adjacent", p.Second, p.First) })
            .ToArray();
        return new ProblemBuilder("measure-plate1", "lab-plates")
            .Types(t.Hierarchy)
            .Objects(
                ("arm1", t.Arm),
                ("plate1", t.Plate),
                ("shelf1", t.Storage),
                ("inc1", t.Incubator),
                ("washer1", t.Washer),
                ("reader1", readerType))
            .Facts(
                Fact("arm-at", "arm1", "shelf1"),
                Fact("free", "arm1"),
                Fact("plate-at", "plate1", "shelf1"))
            .Facts(adjacent)
            .Tasks(Goal(And(
                Fact("measured", "plate1"),
                Fact("plate-at", "plate1", "shelf1"))))
            .Build();
    }

    static PlanResult Solve(Domain domain, Problem problem)
    {
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        return new HybridShop3Library(lib).FindPlans(
            problem,
            options: new PlanOptions { CollectState = true, PlanTree = true, TimeLimit = TimeSpan.FromSeconds(30) },
            hybrid: new HybridOptions { MaxStepsPerGoal = 50 });
    }

    static List<string> Steps(PlanResult r) => [.. r.Plans[0].Steps.Select(s => SExprPrinter.Prin1(s.Action))];

    [Fact]
    public void GoalTask_SolvedByClassicalSearch_FinalStateMeetsGoal()
    {
        var t = new LabTypes();
        var domain = BuildDomain(t);
        var result = Solve(domain, Measure(t, t.Reader));

        Assert.False(result.TimedOut);
        Assert.NotEmpty(result.Plans);
        var steps = Steps(result);
        Assert.Contains("(!WASH PLATE1 WASHER1)", steps);
        Assert.Contains("(!READ PLATE1 READER1)", steps);
        Assert.True(steps.IndexOf("(!WASH PLATE1 WASHER1)") < steps.IndexOf("(!READ PLATE1 READER1)"), "washed before read");
        Assert.Equal("(!PLACE ARM1 PLATE1 SHELF1)", steps[^1]);

        var finalState = result.FinalStates![0].Select(a => SExprPrinter.Prin1(a)).ToHashSet();
        Assert.Contains("(MEASURED PLATE1)", finalState);
        Assert.Contains("(PLATE-AT PLATE1 SHELF1)", finalState);
        Assert.Contains("GOAL-PLAN", SExprPrinter.Prin1(result.Trees![0]));

        // Only declared actions are used, as goal tasks require.
        foreach (var name in steps.Select(s => s[1..s.IndexOf(' ')]))
            Assert.Equal(OperatorKind.Action, domain.Operators[Symbol.Intern(name)].Kind);
    }

    [Fact]
    public void Plan_ReplaysWithThePlainPlanner()
    {
        // Independent check: the plain HTN planner, given the plan's steps as tasks, must apply every one of them
        // (each precondition, type atoms included, holds when the step runs).
        var t = new LabTypes();
        var domain = BuildDomain(t);
        var goalProblem = Measure(t, t.Reader);
        var steps = Solve(domain, goalProblem).Plans[0].Steps;

        var replay = new ProblemBuilder("replay", "lab-plates")
            .Types(t.Hierarchy)
            .Tasks([.. steps.Select(s => new TaskExpr(s.Action))])
            .Build() with { State = goalProblem.State };
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        var replayed = lib.FindPlans(replay);

        Assert.NotEmpty(replayed.Plans);
        Assert.Equal(steps.Select(s => SExprPrinter.Prin1(s.Action)), replayed.Plans[0].Steps.Select(s => SExprPrinter.Prin1(s.Action)));
    }

    [Fact]
    public void TypeAtoms_ComeFirst_FromTypedHeads()
    {
        var domain = BuildDomain(new LabTypes());
        string Pre(string op) => SExprPrinter.Prin1(domain.Operators[Symbol.Intern(op)].Precondition);

        Assert.Equal("((ARM ?ARM) (LOCATION ?FROM) (LOCATION ?TO) (ARM-AT ?ARM ?FROM) (ADJACENT ?FROM ?TO))", Pre("!MOVE-ARM"));
        Assert.Equal("((PLATE ?PLATE) (WASHER ?WASHER) (PLATE-AT ?PLATE ?WASHER))", Pre("!WASH"));
        Assert.Equal("((PLATE ?PLATE) (READER ?READER) (PLATE-AT ?PLATE ?READER) (WASHED ?PLATE))", Pre("!READ"));
    }

    [Fact]
    public void Types_NarrowGrounding_ToTheRightInstruments()
    {
        // plate1 can reach every location, so without types !wash and !read would ground at all four.
        var t = new LabTypes();
        var domain = BuildDomain(t);
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        var statics = StaticAnalysis.Of(domain);
        var prover = new TheoremProver(domain, new Evaluator(lib.Functions));
        var state = new MixedState([.. Measure(t, t.Reader).State]);

        var g = Grounder.Ground(Grounder.Compile(domain, statics), statics, prover, state, ClassicalLimits.Default, () => { });
        List<string> Grounded(string op) =>
            [.. g.Actions.Select(a => SExprPrinter.Prin1(a.Head)).Where(h => h.StartsWith("(" + op + " ", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

        Assert.Equal(["(!WASH PLATE1 WASHER1)"], Grounded("!WASH"));
        Assert.Equal(["(!READ PLATE1 READER1)"], Grounded("!READ"));
        Assert.Equal(6, Grounded("!MOVE-ARM").Count); // three adjacent pairs, both ways
        Assert.Equal(4, Grounded("!PICK").Count);     // one plate × four locations (incubator and storage included: both are locations)
    }

    [Fact]
    public void ReaderOfWrongType_NoPlan_NotAnError()
    {
        // reader1 registered as an incubator: no reader exists, so the goal is unreachable. Not an error.
        var t = new LabTypes();
        var result = Solve(BuildDomain(t), Measure(t, t.Incubator));

        Assert.False(result.TimedOut);
        Assert.Empty(result.Plans);
    }
}
