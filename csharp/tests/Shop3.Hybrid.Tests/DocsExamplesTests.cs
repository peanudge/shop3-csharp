using System.Text.RegularExpressions;
using Shop3.Building;
using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Building.Dsl;
using static Shop3.Hybrid.Building.HybridDsl;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// Every code snippet of <c>docs/hybrid.md</c>, run, with the plan the guide shows. The C# snippets are copied here by hand (not checked verbatim);
/// the <c>.lisp</c> texts and the shown outputs are constants that must also appear verbatim in the guide
/// (<see cref="Guide_ContainsSnippetsAndOutputs"/>). Change a snippet in the guide and here together.
/// </summary>
public class DocsExamplesTests
{
    // ---- docs/hybrid.md "2. 예제: 고장 난 전등" ----

    internal const string LightsLisp = """
        (defdomain lights
          ((:action turn-on
            :parameters (?light)
            :precondition (off ?light)
            :effect (and (not (off ?light)) (on ?light)))
           (:action repair
            :parameters (?light)
            :precondition (broken ?light)
            :effect (and (not (broken ?light)) (off ?light)))
           (:method (:goal (on ?light))
             switch-on
             ((off ?light))
             ((!turn-on ?light)))))
        (defproblem two-lamps lights
          ((off lamp1) (broken lamp2))
          ((:goal (on lamp1)) (:goal (on lamp2))))
        """;

    const string LightsPlan = """
        (!TURN-ON LAMP1)
        (!REPAIR LAMP2)
        (!TURN-ON LAMP2)
        """;

    // ---- docs/hybrid.md "5. 계획 트리" ----

    const string LightsTree = """
        (((:GOAL (ON LAMP1)) SWITCH-ON
           ((1.0 (!TURN-ON LAMP1) 0)
            ((:GOAL (ON LAMP1)) NIL NIL)))
         ((:GOAL (ON LAMP2)) GOAL-PLAN
           ((1.0 (!REPAIR LAMP2) 1)
            (1.0 (!TURN-ON LAMP2) 2)
            ((:GOAL (ON LAMP2)) NIL NIL))))
        """;

    // ---- docs/hybrid.md "7. 목표 간섭과 goal task 설계" ----

    internal const string RoomLisp = """
        (defdomain room
          ((:action lay-carpet
            :effect (carpeted))
           (:action paint-wall
            :effect (and (not (carpeted)) (painted)))))
        (defproblem carpet-first room () ((:goal (carpeted)) (:goal (painted))))
        (defproblem paint-first room () ((:goal (painted)) (:goal (carpeted))))
        (defproblem both room () ((:goal (and (carpeted) (painted)))))
        """;

    const string CarpetFirstPlan = "carpet-first: (!LAY-CARPET) (!PAINT-WALL)        마지막 상태 (PAINTED)";
    const string PaintFirstPlan = "paint-first:  (!PAINT-WALL) (!LAY-CARPET)        마지막 상태 (CARPETED) (PAINTED)";
    const string BothPlan = "both:         (!PAINT-WALL) (!LAY-CARPET)";
    const string BothDepthFirstPlan = "both (DepthFirst): (!LAY-CARPET) (!PAINT-WALL) (!LAY-CARPET)";
    const string BothWithMethodPlan = "both:         (!PAINT-WALL) (!LAY-CARPET)";

    internal const string RoomAndMethodLisp = """
        (:method (:goal (and (carpeted) (painted)))
          paint-then-carpet
          ()
          ((!paint-wall) (!lay-carpet)))
        """;

    static string Steps(PlanResult r) =>
        string.Join(" ", r.Plans[0].Steps.Select(s => SExprPrinter.Prin1(s.Action)));

    static string FinalState(PlanResult r) =>
        string.Join(" ", r.FinalStates![0].Select(a => SExprPrinter.Prin1(a)));

    static string OneLine(string text) => Regex.Replace(text, @"\s+", " ").Trim();

    // docs/hybrid.md "2. 예제", C# builder version (up to and including the HybridShop3Library).
    static (HybridShop3Library Hybrid, Shop3.Model.Problem Problem) LightsBuilder()
    {
        var light = Var("light");

        var domain = new DomainBuilder("lights")
            .Action(
                head: Task("!turn-on", light),
                pre: Fact("off", light),
                delete: [Fact("off", light)],
                add: [Fact("on", light)])
            .Action(
                head: Task("!repair", light),
                pre: Fact("broken", light),
                delete: [Fact("broken", light)],
                add: [Fact("off", light)])
            .Method(
                head: Goal(Fact("on", light)),
                branches: Branch(
                    label: "switch-on",
                    precondition: Fact("off", light),
                    subtasks: Task("!turn-on", light)))
            .Build();

        var problem = new ProblemBuilder("two-lamps", "lights")
            .Facts(
                Fact("off", "lamp1"),
                Fact("broken", "lamp2"))
            .Tasks(
                Goal(Fact("on", "lamp1")),
                Goal(Fact("on", "lamp2")))
            .Build();

        var lib = new Shop3Library();
        lib.AddDomain(domain);
        var hybrid = new HybridShop3Library(lib);
        return (hybrid, problem);
    }

    [Fact] public void Lights_Builder()
    {
        var (hybrid, problem) = LightsBuilder();
        var result = hybrid.FindPlans(problem);

        Assert.Equal(OneLine(LightsPlan), Steps(result));
    }

    [Fact] public void Lights_Lisp()
    {
        var lispText = LightsLisp;
        var lib = new Shop3Library();
        lib.LoadText(lispText);
        var hybrid = new HybridShop3Library(lib);
        var result = hybrid.FindPlans(lib.GetProblem("two-lamps"));

        Assert.Equal(OneLine(LightsPlan), Steps(result));
    }

    [Fact] public void Lights_Shop3Library_Throws()
    {
        // The guide: Shop3Library does not plan goal tasks, even with a goal method (ADR-018).
        var (hybrid, problem) = LightsBuilder();
        var e = Assert.Throws<ShopPlanningException>(() => hybrid.Library.FindPlans(problem));
        Assert.Contains("needs HybridShop3Library", e.Message);
    }

    [Fact] public void Lights_PlanTree()
    {
        var (hybrid, problem) = LightsBuilder();
        var result = hybrid.FindPlans(
            problem,
            options: new PlanOptions { PlanTree = true });
        string tree = SExprPrinter.Prin1(result.Trees![0]);

        Assert.Equal(OneLine(LightsTree), tree);
    }

    [Fact] public void PlanTree_TopLevelGoalAlreadyTrue_Omitted()
    {
        // The guide: a top-level goal task that holds from the start leaves no node in the plan tree.
        var lib = new Shop3Library();
        lib.LoadText(LightsLisp + "\n(defproblem lit lights ((on lamp1) (off lamp2)) ((:goal (on lamp1)) (:goal (on lamp2))))");
        var result = new HybridShop3Library(lib).FindPlans(
            lib.GetProblem("lit"),
            options: new PlanOptions { PlanTree = true },
            hybrid: new HybridOptions());
        Assert.Equal(
            "(((:GOAL (ON LAMP2)) SWITCH-ON ((1.0 (!TURN-ON LAMP2) 0) ((:GOAL (ON LAMP2)) NIL NIL))))",
            SExprPrinter.Prin1(result.Trees![0]));
    }

    [Fact] public void Lights_Options()
    {
        var (hybrid, problem) = LightsBuilder();
        var result = hybrid.FindPlans(
            problem,
            options: new PlanOptions { Which = Which.First, TimeLimit = TimeSpan.FromSeconds(5) },
            hybrid: new HybridOptions
            {
                GoalSearch = GoalSearch.DepthFirst,
                ActionOrdering = ActionOrdering.GoalCount,
                MaxStepsPerGoal = 20,
                Operators = ["!turn-on", "!repair"],
            });

        Assert.Equal(OneLine(LightsPlan), Steps(result));
    }

    static PlanResult Room(string problemName, string text = RoomLisp, GoalSearch search = GoalSearch.Classical)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return new HybridShop3Library(lib).FindPlans(
            lib.GetProblem(problemName),
            options: new PlanOptions { CollectState = true, PlanTree = true },
            hybrid: new HybridOptions { GoalSearch = search });
    }

    static string Tree(PlanResult r) => SExprPrinter.Prin1(r.Trees![0]);

    internal static string RoomWithMethod => RoomLisp.Replace(
        "((:action lay-carpet",
        "(" + RoomAndMethodLisp + "\n   (:action lay-carpet");

    [Fact] public void Room_SplitGoals_Interfere()
    {
        var carpetFirst = Room("carpet-first");
        Assert.Equal(OneLine(CarpetFirstPlan), OneLine($"carpet-first: {Steps(carpetFirst)} 마지막 상태 {FinalState(carpetFirst)}"));
        var paintFirst = Room("paint-first");
        Assert.Equal(OneLine(PaintFirstPlan), OneLine($"paint-first: {Steps(paintFirst)} 마지막 상태 {FinalState(paintFirst)}"));
    }

    [Fact] public void Room_AndGoal_ActionsOnly()
    {
        Assert.Equal(OneLine(BothPlan), $"both: {Steps(Room("both"))}");
        // The guide: depth-first tries one action at a time and finds a longer plan first.
        Assert.Equal(OneLine(BothDepthFirstPlan), $"both (DepthFirst): {Steps(Room("both", search: GoalSearch.DepthFirst))}");
    }

    [Fact] public void Room_AndGoal_WhichAll_OnePlanPerGoalState()
    {
        // The guide (4장): Which.All gives one plan per goal state with the classical solver, more with depth-first.
        PlanResult All(GoalSearch search)
        {
            var lib = new Shop3Library();
            lib.LoadText(RoomLisp);
            return new HybridShop3Library(lib).FindPlans(
                lib.GetProblem("both"),
                options: new PlanOptions { Which = Which.All },
                hybrid: new HybridOptions { GoalSearch = search });
        }
        Assert.Single(All(GoalSearch.Classical).Plans);
        Assert.Equal(2, All(GoalSearch.DepthFirst).Plans.Count);
    }

    [Fact] public void Room_AndGoalMethod_Lisp()
    {
        Assert.Contains("paint-then-carpet", RoomWithMethod);
        var r = Room("both", RoomWithMethod);
        Assert.Equal(OneLine(BothWithMethodPlan), $"both: {Steps(r)}");
        // The guide: the method is used instead of the solver, also on the depth-first path.
        Assert.Contains("PAINT-THEN-CARPET", Tree(r));
        Assert.DoesNotContain("GOAL-PLAN", Tree(r));
        Assert.Equal(OneLine(BothWithMethodPlan), $"both: {Steps(Room("both", RoomWithMethod, GoalSearch.DepthFirst))}");
    }

    [Fact] public void Room_AndGoalMethod_Builder()
    {
        var domain = new DomainBuilder("room")
            .Action(
                head: Task("!lay-carpet"),
                add: [Fact("carpeted")])
            .Action(
                head: Task("!paint-wall"),
                delete: [Fact("carpeted")],
                add: [Fact("painted")])
            .Method(
                head: Goal(And(Fact("carpeted"), Fact("painted"))),
                branches: Branch(
                    label: "paint-then-carpet",
                    subtasks: [Task("!paint-wall"), Task("!lay-carpet")]))
            .Build();

        var problem = new ProblemBuilder("both", "room")
            .Tasks(Goal(And(Fact("carpeted"), Fact("painted"))))
            .Build();

        var lib = new Shop3Library();
        lib.AddDomain(domain);
        var result = new HybridShop3Library(lib).FindPlans(problem);

        Assert.Equal(OneLine(BothWithMethodPlan), $"both: {Steps(result)}");
    }

    [Fact] public void Room_AndGoalMethod_ConjunctOrderMatters()
    {
        // The guide: a goal method's head unifies with the goal formula as written, conjunct order included. The
        // swapped goal is solved by actions: the solver's GOAL-PLAN, not the method's branch.
        var text = RoomWithMethod + "\n(defproblem both-swapped room () ((:goal (and (painted) (carpeted)))))";
        var tree = Tree(Room("both-swapped", text));
        Assert.Contains("GOAL-PLAN", tree);
        Assert.DoesNotContain("PAINT-THEN-CARPET", tree);
    }

    [Fact] public void Guide_ContainsSnippetsAndOutputs()
    {
        var guide = File.ReadAllText(GuidePath()).ReplaceLineEndings("\n");
        foreach (var text in new[] { LightsLisp, LightsPlan, LightsTree, RoomLisp, RoomAndMethodLisp,
                     CarpetFirstPlan, PaintFirstPlan, BothPlan, BothDepthFirstPlan, BothWithMethodPlan })
            Assert.Contains(text.ReplaceLineEndings("\n"), guide);
    }

    static string GuidePath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Shop3.slnx"))) dir = dir.Parent;
        if (dir == null) throw new InvalidOperationException("Shop3.slnx not found above " + AppContext.BaseDirectory);
        return Path.Combine(dir.FullName, "docs", "hybrid.md");
    }
}
