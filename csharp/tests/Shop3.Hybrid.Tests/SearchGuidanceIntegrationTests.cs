using System.Diagnostics;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// ADR-019's pruning and RelaxedPlan ordering together with the planner's search options: the plans found never
/// change with pruning, OptimizeCost still finds the cheapest plan, plan trees and final states, <c>:unordered</c>,
/// time limit and cancellation while the relaxed analysis is in use, and concurrent calls.
/// </summary>
public class SearchGuidanceIntegrationTests
{
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    static readonly HybridOptions[] Variants =
    [
        new() { PruneUnreachableGoals = false },
        new(),
        new() { ActionOrdering = ActionOrdering.GoalCount },
        new() { ActionOrdering = ActionOrdering.RelaxedPlan },
        new() { ActionOrdering = ActionOrdering.RelaxedPlan, PruneUnreachableGoals = false },
    ];

    /// <summary>Every hybrid scenario of the test suite, by (text, problem name).</summary>
    public static TheoryData<string, string> Scenarios => new()
    {
        { IntegrationTests.BrokenLamp, "broken-lamp-problem" },
        { IntegrationTests.PlugInOrBattery, "plug-in-or-battery-problem" },
        { DocsExamplesTests.LightsLisp, "two-lamps" },
        { DocsExamplesTests.RoomLisp, "carpet-first" },
        { DocsExamplesTests.RoomLisp, "paint-first" },
        { DocsExamplesTests.RoomLisp, "both" },
        { DocsExamplesTests.RoomLisp + DocsExamplesTests.RoomAndMethodLisp, "both" },
        { Unreachable, "p" },
        { BlockedByDeletes(3), "p" },
    };

    const string Unreachable = """
        (defdomain light
          ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))))
        (defproblem p light
          ((off lamp1) (off lamp2))
          ((:goal (on lamp1)) (:goal (and (on lamp2) (powered house)))))
        """;

    /// <summary>
    /// A goal the relaxation reaches but the real search does not: (on lamp1) and (off lamp1) at once. Pruning cannot
    /// cut it, so the search runs through every on/off state of the lamps.
    /// </summary>
    static string BlockedByDeletes(int lamps)
    {
        var names = Enumerable.Range(1, lamps).Select(i => $"lamp{i}").ToArray();
        return $$"""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))))
            (defproblem p light
              ({{string.Join(" ", names.Select(l => $"(off {l})"))}})
              ((:goal (and {{string.Join(" ", names.Select(l => $"(on {l})"))}} (off lamp1)))))
            """;
    }

    static (HybridShop3Library Hybrid, Shop3Library Library) Load(string text)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return (new HybridShop3Library(lib), lib);
    }

    static string[] Steps(PlanResult r, int plan = 0) =>
        [.. r.Plans[plan].Steps.Select(s => SExprPrinter.Prin1(s.Action))];

    static string Everything(PlanResult r) =>
        PlanFormatter.FormatOracle(r) + "\n" +
        string.Join("\n", r.FinalStates!.Select(s => string.Join(" ", s.Select(a => SExprPrinter.Prin1(a)))));

    [Theory, MemberData(nameof(Scenarios))]
    public void Pruning_SamePlansTreesAndStates(string text, string problem)
    {
        var (hybrid, lib) = Load(text);
        foreach (var ordering in new[] { ActionOrdering.DefinitionOrder, ActionOrdering.GoalCount, ActionOrdering.RelaxedPlan })
        {
            string Run(bool prune)
            {
                var r = hybrid.FindPlans(lib.GetProblem(problem),
                    new PlanOptions { Which = Which.All, PlanTree = true, CollectState = true, TimeLimit = Guard },
                    new HybridOptions { ActionOrdering = ordering, PruneUnreachableGoals = prune });
                Assert.False(r.TimedOut);
                return Everything(r);
            }
            Assert.Equal(Run(prune: false), Run(prune: true));
        }
    }

    [Theory, MemberData(nameof(Scenarios))]
    public void EveryVariant_PlansSatisfyGoals_SameCheapestCost(string text, string problem)
    {
        // With OptimizeCost every variant finds a plan of the same lowest cost (or none), whatever order it tries.
        var (hybrid, lib) = Load(text);
        var costs = Variants.Select(v =>
        {
            var r = hybrid.FindPlans(lib.GetProblem(problem), new PlanOptions { OptimizeCost = true, TimeLimit = Guard }, v);
            Assert.False(r.TimedOut);
            return r.Plans.Count == 0 ? "none" : SExprPrinter.Prin1(r.Plans[0].Cost);
        }).ToArray();
        Assert.All(costs, c => Assert.Equal(costs[0], c));
    }

    [Fact] public void OptimizeCost_RelaxedPlan_PrefersShortButFindsCheapest()
    {
        // RelaxedPlan tries the one-step !teleport (cost 10) first; branch and bound still ends with the cheaper walk.
        var (hybrid, lib) = Load("""
            (defdomain trip
              ((:operator (!walk ?a ?b) ((at ?a) (road ?a ?b)) ((at ?a)) ((at ?b)) 1)
               (:operator (!teleport ?a) ((at ?a)) ((at ?a)) ((at goal)) 10)))
            (defproblem p trip
              ((at home) (road home mid) (road mid goal))
              ((:goal (at goal))))
            """);
        var hybridOptions = new HybridOptions { ActionOrdering = ActionOrdering.RelaxedPlan };
        var first = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { TimeLimit = Guard }, hybridOptions);
        Assert.Equal(["(!TELEPORT HOME)"], Steps(first));

        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { OptimizeCost = true, TimeLimit = Guard }, hybridOptions);
        Assert.Equal(["(!WALK HOME MID)", "(!WALK MID GOAL)"], Steps(r));
        Assert.Equal("2", SExprPrinter.Prin1(r.Plans[0].Cost));
    }

    [Fact] public void PlanTree_RelaxedPlan_Labels()
    {
        var (hybrid, lib) = Load(DocsExamplesTests.LightsLisp);
        var r = hybrid.FindPlans(lib.GetProblem("two-lamps"),
            new PlanOptions { PlanTree = true, CollectState = true, TimeLimit = Guard },
            new HybridOptions { ActionOrdering = ActionOrdering.RelaxedPlan });
        var tree = SExprPrinter.Prin1(Assert.Single(r.Trees!));
        Assert.Contains("GOAL-ACTION", tree);
        Assert.DoesNotContain("GOAL-HOLDS", tree);
        var atoms = Assert.Single(r.FinalStates!).Select(a => SExprPrinter.Prin1(a)).ToList();
        Assert.Contains("(ON LAMP1)", atoms);
        Assert.Contains("(ON LAMP2)", atoms);
    }

    [Fact] public void Unordered_UnreachableGoal_NoPlan()
    {
        var (hybrid, lib) = Load("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!open-door) () () ((door-open)))))
            (defproblem p light
              ((off lamp1))
              ((:unordered (:goal (on missing)) (!open-door))))
            """);
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, TimeLimit = Guard }, new HybridOptions());
        Assert.False(r.TimedOut);
        Assert.Empty(r.Plans);
    }

    [Fact] public void Unordered_GoalReachableOnlyAfterSibling_NotPruned()
    {
        // (powered) comes only from the sibling task's internal operator, which is never an action. Tried before the
        // sibling, the goal is still relaxed-reachable (every operator counts), so it is not pruned there either.
        var (hybrid, lib) = Load("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l) (powered)) ((off ?l)) ((on ?l)))
               (:operator (!!plug-in) () () ((powered)))))
            (defproblem p light
              ((off lamp1))
              ((:unordered (:goal (on lamp1)) (!!plug-in))))
            """);
        foreach (var v in Variants)
        {
            var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, TimeLimit = Guard }, v);
            Assert.Equal([["(!!PLUG-IN)", "(!TURN-ON LAMP1)"]], r.Plans.Select(p => p.Steps.Select(s => SExprPrinter.Prin1(s.Action)).ToArray()));
        }
    }

    [Theory]
    [InlineData(ActionOrdering.DefinitionOrder)]
    [InlineData(ActionOrdering.RelaxedPlan)]
    public void TimeLimit_WhileAnalysisInUse(ActionOrdering ordering)
    {
        var (hybrid, lib) = Load(BlockedByDeletes(24));
        var sw = Stopwatch.StartNew();
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { TimeLimit = TimeSpan.FromMilliseconds(200) },
            new HybridOptions { ActionOrdering = ordering, MaxStepsPerGoal = 50 });
        sw.Stop();
        Assert.True(r.TimedOut);
        Assert.Empty(r.Plans);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"elapsed {sw.Elapsed}");
    }

    [Theory]
    [InlineData(ActionOrdering.DefinitionOrder)]
    [InlineData(ActionOrdering.RelaxedPlan)]
    public void Cancellation_WhileAnalysisInUse(ActionOrdering ordering)
    {
        var (hybrid, lib) = Load(BlockedByDeletes(24));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var sw = Stopwatch.StartNew();
        Assert.ThrowsAny<OperationCanceledException>(() => hybrid.FindPlans(lib.LastProblem!, null,
            new HybridOptions { ActionOrdering = ordering, MaxStepsPerGoal = 50 }, cts.Token));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"elapsed {sw.Elapsed}");
    }

    [Fact] public void Concurrent_SameResultsAsSequential()
    {
        var (hybrid, lib) = Load(IntegrationTests.BrokenLamp + IntegrationTests.PlugInOrBattery + Unreachable.Replace("defproblem p", "defproblem unreachable"));
        string[] problems = ["broken-lamp-problem", "plug-in-or-battery-problem", "unreachable"];
        var cases = problems.SelectMany(p => Variants.Select(v => (Problem: p, Hybrid: v))).ToArray();
        string Run((string Problem, HybridOptions Hybrid) c) =>
            Everything(hybrid.FindPlans(lib.GetProblem(c.Problem),
                new PlanOptions { Which = Which.All, PlanTree = true, CollectState = true, TimeLimit = Guard }, c.Hybrid));

        var expected = cases.Select(Run).ToArray();
        var work = Enumerable.Range(0, 90).Select(i => i % cases.Length).ToArray();
        var actual = new string[work.Length];
        Parallel.For(0, work.Length, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i => actual[i] = Run(cases[work[i]]));

        for (int i = 0; i < work.Length; i++) Assert.Equal(expected[work[i]], actual[i]);
    }

    // ADR-020: with 10,000 bindings of (!pair ?a ?b) the prover used to spend seconds in repeated shop-union between
    // limit checks (about 3 s here, 25 s with 200 objects); the linear union keeps the whole analysis short.
    [Fact]
    public void TimeLimit_HeavyAnalysis_Responsive()
    {
        var objects = string.Join(" ", Enumerable.Range(0, 100).Select(i => $"(n o{i})"));
        var (hybrid, lib) = Load($$"""
            (defdomain d ((:operator (!pair ?a ?b) ((n ?a) (n ?b)) () ((p ?a ?b)))))
            (defproblem p d ({{objects}}) ((:goal (q))))
            """);
        var sw = Stopwatch.StartNew();
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { TimeLimit = TimeSpan.FromMilliseconds(200) },
            new HybridOptions { Operators = [] });
        sw.Stop();
        Assert.Empty(r.Plans);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), $"elapsed {sw.Elapsed}");
    }
}
