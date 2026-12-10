using System.Diagnostics;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// Goal tasks together with the planner's search options (design spec, "검증 — 추가"): time limit, cancellation,
/// concurrent calls on one library, <c>OptimizeCost</c>, <c>Which.All</c>, <c>:unordered</c> and the plan tree.
/// </summary>
public class IntegrationTests
{
    static readonly HybridOptions Defaults = new();
    static readonly HybridOptions DepthFirst = new() { GoalSearch = GoalSearch.DepthFirst };
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    static (HybridShop3Library Hybrid, Shop3Library Library) Load(string text)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return (new HybridShop3Library(lib), lib);
    }

    static string[] Steps(PlanResult r, int plan = 0) =>
        [.. r.Plans[plan].Steps.Select(s => SExprPrinter.Prin1(s.Action))];

    // Scenario 1 (design spec, "hybrid 시나리오"): no goal method, a broken lamp, one `and` goal.
    internal const string BrokenLamp = """
        (defdomain broken-lamp
          ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!repair ?l) ((broken ?l)) ((broken ?l)) ((off ?l)))
           (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))))
        (defproblem broken-lamp-problem broken-lamp
          ((off lamp1) (broken lamp2) (on lamp3))
          ((:goal (and (on lamp1) (on lamp2) (on lamp3)))))
        """;

    // Scenario 6: the later task fails after !plug-in, so the planner backtracks to the battery route.
    internal const string PlugInOrBattery = """
        (defdomain plug-in-or-battery
          ((:operator (!plug-in ?l) ((outlet-free) (off ?l)) ((outlet-free) (off ?l)) ((on ?l)))
           (:operator (!fetch-battery) () () ((have-battery)))
           (:operator (!use-battery ?l) ((have-battery) (off ?l)) ((have-battery) (off ?l)) ((on ?l)))
           (:operator (!charge-phone) ((outlet-free)) () ((phone-charged)))))
        (defproblem plug-in-or-battery-problem plug-in-or-battery
          ((off lamp1) (outlet-free))
          ((:goal (on lamp1)) (!charge-phone)))
        """;

    [Fact] public void TimeLimit_ReturnsTimedOut()
    {
        // 24 lamps and no operator adds (powered house): the goal is unreachable, and with 50 steps per goal and no
        // pruning (which would prove it at once, ADR-019) the search over on/off states does not end within the limit.
        var lamps = Enumerable.Range(1, 24).Select(i => $"lamp{i}").ToArray();
        var (hybrid, lib) = Load($$"""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))))
            (defproblem p light
              ({{string.Join(" ", lamps.Select(l => $"(off {l})"))}})
              ((:goal (and {{string.Join(" ", lamps.Select(l => $"(on {l})"))}} (powered house)))))
            """);
        var sw = Stopwatch.StartNew();
        var r = hybrid.FindPlans(
            lib.LastProblem!,
            new PlanOptions { TimeLimit = TimeSpan.FromMilliseconds(200) },
            // Depth-first: the classical solver (the default) proves the goal unreachable at once (h = infinity).
            DepthFirst with { MaxStepsPerGoal = 50, PruneUnreachableGoals = false });
        sw.Stop();
        Assert.True(r.TimedOut);
        Assert.Empty(r.Plans);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"elapsed {sw.Elapsed}");
    }

    [Fact] public void Cancellation_Throws()
    {
        var (hybrid, lib) = Load(BrokenLamp);
        Assert.ThrowsAny<OperationCanceledException>(() =>
            hybrid.FindPlans(lib.LastProblem!, null, Defaults, new CancellationToken(true)));
    }

    [Fact] public void Concurrent_SameResultsAsSequential()
    {
        var (hybrid, lib) = Load(BrokenLamp + PlugInOrBattery);
        (string Problem, Which Which)[] cases =
        [
            ("broken-lamp-problem", Which.First),
            ("plug-in-or-battery-problem", Which.First),
            ("broken-lamp-problem", Which.All),
            ("plug-in-or-battery-problem", Which.All),
        ];
        string Run((string Problem, Which Which) c) =>
            PlanFormatter.FormatOracle(hybrid.FindPlans(
                lib.GetProblem(c.Problem), new PlanOptions { Which = c.Which, PlanTree = true, TimeLimit = Guard }, Defaults));

        var expected = cases.Select(Run).ToArray();
        var work = Enumerable.Range(0, 64).Select(i => i % cases.Length).ToArray();
        var actual = new string[work.Length];
        Parallel.For(0, work.Length, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i => actual[i] = Run(cases[work[i]]));

        for (int i = 0; i < work.Length; i++) Assert.Equal(expected[work[i]], actual[i]);
    }

    [Fact] public void OptimizeCost_Works()
    {
        // !turn-on-expensive comes first in definition order, so without OptimizeCost the first plan costs 5.
        // Depth-first: the classical solver (the default) ignores OptimizeCost (ADR-022), see the next test.
        var (hybrid, lib) = Load("""
            (defdomain light
              ((:operator (!turn-on-expensive ?l) ((off ?l)) ((off ?l)) ((on ?l)) 5)
               (:operator (!turn-on-cheap ?l) ((off ?l)) ((off ?l)) ((on ?l)) 1)))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """);
        var first = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { TimeLimit = Guard }, DepthFirst);
        Assert.Equal(["(!TURN-ON-EXPENSIVE LAMP1)"], Steps(first));

        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { OptimizeCost = true, TimeLimit = Guard }, DepthFirst);
        Assert.False(r.TimedOut);
        var plan = Assert.Single(r.Plans);
        Assert.Equal(["(!TURN-ON-CHEAP LAMP1)"], Steps(r));
        Assert.Equal("1", SExprPrinter.Prin1(plan.Cost));
    }

    [Fact] public void OptimizeCost_Classical_IgnoresCost()
    {
        // The classical solver counts actions, not cost, and gives one plan per goal state (ADR-022, user decision):
        // both operators reach the same goal state, so only the first one found is a candidate.
        var (hybrid, lib) = Load("""
            (defdomain light
              ((:operator (!turn-on-expensive ?l) ((off ?l)) ((off ?l)) ((on ?l)) 5)
               (:operator (!turn-on-cheap ?l) ((off ?l)) ((off ?l)) ((on ?l)) 1)))
            (defproblem p light
              ((off lamp1))
              ((:goal (on lamp1))))
            """);
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { OptimizeCost = true, TimeLimit = Guard }, Defaults);
        Assert.Equal(["(!TURN-ON-EXPENSIVE LAMP1)"], Steps(r));
    }

    [Fact] public void WhichAll_Finite()
    {
        var (hybrid, lib) = Load(BrokenLamp);
        var r = hybrid.FindPlans(
            lib.LastProblem!, new PlanOptions { Which = Which.All, CollectState = true, TimeLimit = Guard }, Defaults);
        Assert.False(r.TimedOut);
        Assert.NotEmpty(r.Plans);
        Assert.Equal(r.Plans.Count, r.FinalStates!.Count);
        foreach (var state in r.FinalStates)
        {
            var atoms = state.Select(a => SExprPrinter.Prin1(a)).ToList();
            Assert.Contains("(ON LAMP1)", atoms);
            Assert.Contains("(ON LAMP2)", atoms);
            Assert.Contains("(ON LAMP3)", atoms);
        }
    }

    [Fact] public void GoalInUnordered()
    {
        var (hybrid, lib) = Load("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!open-door) () () ((door-open)))))
            (defproblem p light
              ((off lamp1))
              ((:unordered (:goal (on lamp1)) (!open-door))))
            """);
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { CollectState = true, TimeLimit = Guard }, Defaults);
        var steps = Steps(r);
        Assert.Equal(2, steps.Length);
        Assert.Contains("(!TURN-ON LAMP1)", steps);
        Assert.Contains("(!OPEN-DOOR)", steps);
        var atoms = Assert.Single(r.FinalStates!).Select(a => SExprPrinter.Prin1(a)).ToList();
        Assert.Contains("(ON LAMP1)", atoms);
        Assert.Contains("(DOOR-OPEN)", atoms);
    }

    [Fact] public void PlanTree_Labels()
    {
        // A goal that already holds is reduced to nothing (GOAL-HOLDS). Plan-tree extraction drops such a reduction,
        // as Lisp does for a method with no subtasks: inside a method the goal shows as a leaf without a label
        // ((:GOAL …) NIL NIL) — the re-posted (:goal (on lamp1)) after !turn-on, and (:goal (on lamp2)) — and GOAL-HOLDS
        // is nowhere in the tree. The goal achieved by an action is labeled GOAL-ACTION on the depth-first path
        // (pinned here); the classical solver (the default) labels its plan GOAL-PLAN.
        var (hybrid, lib) = Load("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:method (light-both)
                 both
                 ()
                 ((:goal (on lamp1)) (:goal (on lamp2))))))
            (defproblem p light
              ((off lamp1) (on lamp2))
              ((light-both)))
            """);
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { PlanTree = true, TimeLimit = Guard }, DepthFirst);
        Assert.Equal(["(!TURN-ON LAMP1)"], Steps(r));
        var tree = SExprPrinter.Prin1(Assert.Single(r.Trees!));
        Assert.Equal(
            "(((LIGHT-BOTH) BOTH (((:GOAL (ON LAMP1)) GOAL-ACTION ((1.0 (!TURN-ON LAMP1) 0) ((:GOAL (ON LAMP1)) NIL NIL))) "
            + "((:GOAL (ON LAMP2)) NIL NIL))))",
            tree);
        Assert.DoesNotContain("GOAL-HOLDS", tree);
    }
}
