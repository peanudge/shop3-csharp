using Shop3.Evaluation;
using Shop3.Hybrid.Goals;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// The classical solver against an oracle over every hybrid scenario of the test suite: does each plan end in a state
/// where the goals hold, is a plan found exactly when one is expected, and does no goal posted again after a
/// <c>GOAL-PLAN</c> turn out false? Also goals that fail inside methods, <c>:unordered</c> siblings, and concurrent
/// calls.
/// </summary>
public class ClassicalScenarioTests
{
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    /// <summary>
    /// (text, problem name, a formula every plan's final state satisfies, whether a plan exists). The formula is what
    /// holds when the plan ends, not every goal task's goal: a later task may break an earlier goal (ADR-021), as in
    /// carpet-first. <c>ExpectPlan</c> is fixed: it is what depth-first search over the same actions found before it
    /// was removed (spec 2026-12-11 §4.6), so the oracle is never checked on an empty result by accident.
    /// </summary>
    static readonly (string Text, string Problem, string FinalGoal, bool ExpectPlan)[] Scenarios =
    [
        (IntegrationTests.BrokenLamp, "broken-lamp-problem", "(and (on lamp1) (on lamp2) (on lamp3))", true),
        (IntegrationTests.PlugInOrBattery, "plug-in-or-battery-problem", "(and (on lamp1) (phone-charged))", true),
        (DocsExamplesTests.LightsLisp, "two-lamps", "(and (on lamp1) (on lamp2))", true),
        (DocsExamplesTests.RoomLisp, "carpet-first", "(painted)", true),
        (DocsExamplesTests.RoomLisp, "paint-first", "(carpeted)", true),
        (DocsExamplesTests.RoomLisp, "both", "(and (carpeted) (painted))", true),
        (DocsExamplesTests.RoomWithMethod, "both", "(and (carpeted) (painted))", true),
        (Unreachable, "p", "(on lamp1)", false),
        (BlockedByDeletes(3), "p", "(off lamp1)", false),
        (IrreversibleDetour(3), "p", "(on lamp1)", true),
        (InnerGoalUnreachable_NextMethod, "p", "(on lamp1)", true),
        (GoalMethodInnerGoalUnreachable, "p", "(on lamp1)", true),
        (NonGroundAdd, "p", "(value 2)", true),
    ];

    public static TheoryData<string, string, string, bool> ScenarioData
    {
        get
        {
            var data = new TheoryData<string, string, string, bool>();
            foreach (var (text, problem, finalGoal, expectPlan) in Scenarios) data.Add(text, problem, finalGoal, expectPlan);
            return data;
        }
    }

    /// <summary>No action adds (powered house).</summary>
    const string Unreachable = """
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
          ((:goal (on lamp1)) (:goal (and (on lamp2) (powered house)))))
        """;

    /// <summary>
    /// A goal the delete relaxation reaches but the real search does not: (on lamp1) and (off lamp1) at once. The
    /// solver searches every on/off state of the lamps before it runs out of plans.
    /// </summary>
    static string BlockedByDeletes(int lamps)
    {
        var names = Enumerable.Range(1, lamps).Select(i => $"lamp{i}").ToArray();
        return $$"""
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
              ({{string.Join(" ", names.Select(l => $"(off {l})"))}})
              ((:goal (and {{string.Join(" ", names.Select(l => $"(on {l})"))}} (off lamp1)))))
            """;
    }

    /// <summary>
    /// !smash, first in definition order, makes (on lamp1) unreachable for good; the switches are reversible and
    /// irrelevant to the goal.
    /// </summary>
    static string IrreversibleDetour(int switches)
    {
        var names = Enumerable.Range(1, switches).Select(i => $"s{i}");
        return $$"""
            (defdomain lab
              ((:action smash
                 :parameters (?l)
                 :precondition (off ?l)
                 :effect (and (not (off ?l)) (smashed ?l)))
               (:action turn-on
                 :parameters (?l)
                 :precondition (off ?l)
                 :effect (and (not (off ?l)) (on ?l)))
               (:action flip-up
                 :parameters (?s)
                 :precondition (down ?s)
                 :effect (and (not (down ?s)) (up ?s)))
               (:action flip-down
                 :parameters (?s)
                 :precondition (up ?s)
                 :effect (and (not (up ?s)) (down ?s)))))
            (defproblem p lab
              ((off lamp1) {{string.Join(" ", names.Select(s => $"(down {s})"))}})
              ((:goal (on lamp1))))
            """;
    }

    /// <summary>
    /// A goal inside an ordinary method is unreachable (no action adds (powered relay)): the method fails and the
    /// planner backtracks to the next method for the same task.
    /// </summary>
    const string InnerGoalUnreachable_NextMethod = """
        (defdomain lab
          ((:action turn-on
             :parameters (?l)
             :precondition (off ?l)
             :effect (and (not (off ?l)) (on ?l)))
           (:action turn-off
             :parameters (?l)
             :precondition (on ?l)
             :effect (and (not (on ?l)) (off ?l)))
           (:method (light-room) via-relay () ((:goal (powered relay)) (!turn-on lamp1)))
           (:method (light-room) via-switch () ((:goal (on lamp1))))))
        (defproblem p lab
          ((off lamp1))
          ((light-room)))
        """;

    /// <summary>
    /// A goal method whose subtasks hold an unreachable goal: the method's reduction fails, and the outer goal is
    /// solved by the actions (rules 2–3).
    /// </summary>
    const string GoalMethodInnerGoalUnreachable = """
        (defdomain lab
          ((:action turn-on
             :parameters (?l)
             :precondition (off ?l)
             :effect (and (not (off ?l)) (on ?l)))
           (:action turn-off
             :parameters (?l)
             :precondition (on ?l)
             :effect (and (not (on ?l)) (off ?l)))
           (:method (:goal (on ?l)) via-relay ((off ?l)) ((:goal (powered relay)) (!turn-on ?l)))))
        (defproblem p lab
          ((off lamp1))
          ((:goal (on lamp1))))
        """;

    /// <summary>
    /// !set's add (value ?x) is not bound by its precondition, so it cannot be an action (R2) and stays an operator;
    /// the goal method binds it.
    /// </summary>
    const string NonGroundAdd = """
        (defdomain d
          ((:operator (!set ?x) () () ((value ?x)))
           (:method (:goal (value ?v)) write ((not (value ?v))) ((!set ?v)))))
        (defproblem p d
          ((value 1))
          ((:goal (value 2))))
        """;

    static (HybridShop3Library Hybrid, Shop3Library Library) Load(string text)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return (new HybridShop3Library(lib), lib);
    }

    static string[][] SortedPlans(PlanResult r) =>
        [.. r.Plans.Select(p => p.Steps.Select(s => SExprPrinter.Prin1(s.Action)).ToArray())
            .OrderBy(steps => string.Join(" ", steps), StringComparer.Ordinal)];

    /// <summary>Does <paramref name="formula"/> hold in <paramref name="atoms"/>? Proved as a goal task proves it.</summary>
    static bool Holds(Shop3Library lib, IReadOnlyList<object> atoms, string formula) =>
        new TheoremProver(lib.LastDomain!, new Evaluator(lib.Functions))
            .FindSatisfiers(SExprReader.ReadOne(formula), new MixedState(atoms), Bindings.Empty, justOne: true).Count > 0;

    [Theory, MemberData(nameof(ScenarioData))]
    public void Classical_PlansSatisfyGoals_NoFalsePlanRePost(string text, string problem, string finalGoal, bool expectPlan)
    {
        // Every plan ends in a state where finalGoal holds. Costs are not compared: the solver ignores operator cost.
        // A goal posted again after a GOAL-PLAN is false only when the planner and the solver disagree on the plan's
        // effects (or an :unordered sibling broke it, which none of these scenarios has), so none is.
        var (_, lib) = Load(text);
        var reducer = new GoalTaskReducer(new HybridOptions());
        var all = lib.FindPlans(lib.GetProblem(problem),
            new PlanOptions { Which = Which.All, CollectState = true, TimeLimit = Guard, TaskReducer = reducer });
        Assert.False(all.TimedOut);
        Assert.Equal(expectPlan, all.Plans.Count > 0);
        Assert.All(all.FinalStates!, state => Assert.True(Holds(lib, state, finalGoal),
            $"{finalGoal} does not hold in {string.Join(" ", state.Select(a => SExprPrinter.Prin1(a)))}"));
        Assert.Equal(0, reducer.FalsePlanRePosts);
    }

    [Fact] public void InnerGoalUnreachable_BacktracksToNextMethod()
    {
        var (hybrid, lib) = Load(InnerGoalUnreachable_NextMethod);
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, CollectState = true, TimeLimit = Guard });
        Assert.Equal([["(!TURN-ON LAMP1)"]], SortedPlans(r));
        Assert.Contains("(ON LAMP1)", r.FinalStates![0].Select(a => SExprPrinter.Prin1(a)));
    }

    [Fact] public void GoalMethodInnerGoalUnreachable_SolvedByActions()
    {
        var (hybrid, lib) = Load(GoalMethodInnerGoalUnreachable);
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, CollectState = true, TimeLimit = Guard });
        Assert.Equal([["(!TURN-ON LAMP1)"]], SortedPlans(r));
        Assert.Contains("(ON LAMP1)", r.FinalStates![0].Select(a => SExprPrinter.Prin1(a)));
    }

    [Fact] public void GoalMethodInnerGoalUnreachable_PlanTree()
    {
        // The plan tree of a goal method whose inner goal fails, then the solver's GOAL-PLAN. The failed method's node
        // stays, the solver's action and the posted-again goals are listed under it, and no GOAL-PLAN label shows: the
        // Lisp original's plan-tree rules, reproduced on purpose (failed reductions are not undone, the label comes
        // from the first child; src/Shop3/Planning/PlanTree.cs, tests/fixtures/toy/tree-quirks.lisp; docs/hybrid.md 6장).
        var (hybrid, lib) = Load(GoalMethodInnerGoalUnreachable);
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { PlanTree = true, TimeLimit = Guard });
        Assert.Equal(
            "(((:GOAL (ON LAMP1)) VIA-RELAY (((:GOAL (POWERED RELAY)) NIL NIL) ((:GOAL (ON LAMP1)) NIL NIL) "
            + "(1.0 (!TURN-ON LAMP1) 0) ((:GOAL (ON LAMP1)) NIL NIL))))",
            SExprPrinter.Prin1(r.Trees![0]));
    }

    [Fact] public void Cancellation_MidSearch_Throws()
    {
        // 2^24 on/off states: the solver is still searching when the token cancels, and stops within the check interval.
        var (hybrid, lib) = Load(BlockedByDeletes(24));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.ThrowsAny<OperationCanceledException>(() =>
            hybrid.FindPlans(lib.LastProblem!, null, new HybridOptions { MaxStepsPerGoal = 50 }, cts.Token));
        sw.Stop();
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"elapsed {sw.Elapsed}");
    }

    [Fact] public void Unordered_UnreachableGoal_NoPlan()
    {
        var (hybrid, lib) = Load("""
            (defdomain light
              ((:action turn-on
                 :parameters (?l)
                 :precondition (off ?l)
                 :effect (and (not (off ?l)) (on ?l)))
               (:operator (!open-door) () () ((door-open)))))
            (defproblem p light
              ((off lamp1))
              ((:unordered (:goal (on missing)) (!open-door))))
            """);
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, TimeLimit = Guard });
        Assert.False(r.TimedOut);
        Assert.Empty(r.Plans);
    }

    [Fact] public void Unordered_GoalReachableOnlyAfterSibling()
    {
        // (powered) comes only from the sibling task's internal operator, which is never an action. Tried before the
        // sibling, the goal has no plan; after it, !turn-on reaches it.
        var (hybrid, lib) = Load("""
            (defdomain light
              ((:action turn-on
                 :parameters (?l)
                 :precondition (and (off ?l) (powered))
                 :effect (and (not (off ?l)) (on ?l)))
               (:operator (!!plug-in) () () ((powered)))))
            (defproblem p light
              ((off lamp1))
              ((:unordered (:goal (on lamp1)) (!!plug-in))))
            """);
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, TimeLimit = Guard });
        Assert.Equal([["(!!PLUG-IN)", "(!TURN-ON LAMP1)"]], r.Plans.Select(p => p.Steps.Select(s => SExprPrinter.Prin1(s.Action)).ToArray()));
    }

    [Fact] public void Concurrent_SameResultsAsSequential()
    {
        var (hybrid, lib) = Load(IntegrationTests.BrokenLamp + IntegrationTests.PlugInOrBattery
            + Unreachable.Replace("defproblem p", "defproblem unreachable"));
        string[] problems = ["broken-lamp-problem", "plug-in-or-battery-problem", "unreachable"];
        string Run(string problem)
        {
            var r = hybrid.FindPlans(lib.GetProblem(problem),
                new PlanOptions { Which = Which.All, PlanTree = true, CollectState = true, TimeLimit = Guard });
            return PlanFormatter.FormatOracle(r) + "\n"
                + string.Join("\n", r.FinalStates!.Select(s => string.Join(" ", s.Select(a => SExprPrinter.Prin1(a)))));
        }

        var expected = problems.Select(Run).ToArray();
        var work = Enumerable.Range(0, 90).Select(i => i % problems.Length).ToArray();
        var actual = new string[work.Length];
        Parallel.For(0, work.Length, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i => actual[i] = Run(problems[work[i]]));

        for (int i = 0; i < work.Length; i++) Assert.Equal(expected[work[i]], actual[i]);
    }
}
