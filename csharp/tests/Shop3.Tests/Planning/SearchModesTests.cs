using System.Diagnostics;
using Shop3.Evaluation;
using Shop3.Planning;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Planning;

/// <summary>
/// Search modes and limits (Task 15). Plan contents for the deterministic modes are pinned by the oracle fixtures
/// (tests/fixtures, Shop3.OracleTests); these tests cover what the oracle cannot: wall-clock limits, cancellation,
/// the seeded <c>:random</c> mode, and a few API-level checks.
/// </summary>
public class SearchModesTests
{
    // One cheap plan, then 10^10 dead ends: never finishes without a limit.
    const string EndlessAfterOnePlan = """
        (defdomain endless (
          (:operator (!pick ?x) () () ())
          (:operator (!fail) ((never)) () ())
          (:method (top) () ((!pick done)))
          (:method (top) () ((choose) (choose) (choose) (choose) (choose) (choose) (choose) (choose) (choose) (choose) (!fail)))
          (:method (choose) ((n ?x)) ((!pick ?x)))))
        (defproblem endless-p endless
          ((n 0) (n 1) (n 2) (n 3) (n 4) (n 5) (n 6) (n 7) (n 8) (n 9)) ((top)))
        """;

    // A single precondition proof of 10^8 failing branches: one prover call far longer than any test timeout.
    const string OneLongProof = """
        (defdomain long-proof (
          (:operator (!pick ?x) () () ())
          (:method (top) ((n ?a) (n ?b) (n ?c) (n ?d) (n ?e) (n ?f) (n ?g) (n ?h) (never)) ((!pick ?a)))))
        (defproblem long-proof-p long-proof
          ((n 0) (n 1) (n 2) (n 3) (n 4) (n 5) (n 6) (n 7) (n 8) (n 9)) ((top)))
        """;

    static Shop3Library LoadText(string text)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return lib;
    }

    static Shop3Library LoadFile(string relPath)
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo(relPath));
        return lib;
    }

    static string Show(Plan plan) => string.Join(" ", plan.Steps.Select(s => P(s.Action)));

    [Fact] public void TimeLimit_ReturnsFoundSoFar_AndFlags()
    {
        var lib = LoadText(EndlessAfterOnePlan);
        var r = lib.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, TimeLimit = TimeSpan.FromMilliseconds(200) });
        Assert.True(r.TimedOut);
        var plan = Assert.Single(r.Plans);
        Assert.Equal("(!PICK DONE)", Show(plan));
        Assert.True(r.Elapsed < TimeSpan.FromSeconds(5), $"elapsed {r.Elapsed}");
    }

    [Fact] public void TimeLimit_IsCheckedInsideOneLongProverCall()
    {
        var lib = LoadText(OneLongProof);
        var sw = Stopwatch.StartNew();
        var r = lib.FindPlans(lib.LastProblem!, new PlanOptions { TimeLimit = TimeSpan.FromMilliseconds(200) });
        sw.Stop();
        Assert.True(r.TimedOut);
        Assert.Empty(r.Plans);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"elapsed {sw.Elapsed}");
    }

    [Fact] public void TimeLimit_IdSearch_StopsAndFlags()
    {
        var lib = LoadText(EndlessAfterOnePlan.Replace("((!pick done))", "((!fail))"));
        var r = lib.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.IdAll, TimeLimit = TimeSpan.FromMilliseconds(200) });
        Assert.True(r.TimedOut);
        Assert.Empty(r.Plans);
        Assert.True(r.Elapsed < TimeSpan.FromSeconds(5), $"elapsed {r.Elapsed}");
    }

    [Fact] public void NoTimeLimit_NotTimedOut()
    {
        var r = LoadFile("tests/fixtures/getting-started/delivery.lisp").FindPlans("morning-mail", new PlanOptions { Which = Which.All });
        Assert.False(r.TimedOut);
        Assert.Equal(2, r.Plans.Count);
    }

    [Theory]
    [InlineData(Which.First)]
    [InlineData(Which.All)]
    [InlineData(Which.Shallowest)]
    [InlineData(Which.IdFirst)]
    [InlineData(Which.Random)]
    public void Cancellation_Throws(Which which)
    {
        var lib = LoadFile("tests/fixtures/getting-started/delivery.lisp");
        Assert.ThrowsAny<OperationCanceledException>(() =>
            lib.FindPlans(lib.LastProblem!, new PlanOptions { Which = which }, new CancellationToken(true)));
    }

    [Fact] public void Cancellation_DuringSearch_Throws()
    {
        var lib = LoadText(EndlessAfterOnePlan);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        var sw = Stopwatch.StartNew();
        Assert.ThrowsAny<OperationCanceledException>(() => lib.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All }, cts.Token));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"elapsed {sw.Elapsed}");
    }

    [Fact] public void Cancellation_InsideOneLongProverCall_Throws()
    {
        var lib = LoadText(OneLongProof);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        var sw = Stopwatch.StartNew();
        Assert.ThrowsAny<OperationCanceledException>(() => lib.FindPlans(lib.LastProblem!, null, cts.Token));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"elapsed {sw.Elapsed}");
    }

    static string[] AllPlans(Shop3Library lib, string problem) =>
        [.. lib.FindPlans(problem, new PlanOptions { Which = Which.All }).Plans.Select(Show)];

    [Fact] public void Random_SameSeedSameResult()
    {
        var lib = LoadFile("tests/fixtures/toy/ordering.lisp");
        var valid = AllPlans(lib, "p3");
        Assert.Equal(9, valid.Length);
        var seen = new HashSet<string>();
        for (int seed = 0; seed < 20; seed++)
        {
            var options = new PlanOptions { Which = Which.Random, RandomSeed = seed, PlanNumLimit = 2 };
            var a = lib.FindPlans("p3", options).Plans.Select(Show).ToArray();
            var b = lib.FindPlans("p3", options).Plans.Select(Show).ToArray();
            Assert.Equal(a, b);
            Assert.Equal(2, a.Length);
            Assert.All(a, p => Assert.Contains(p, valid));
            seen.UnionWith(a);
        }
        Assert.True(seen.Count > 2, $"20 seeds reached only {seen.Count} distinct plans");
    }

    // (:random goal) in a precondition draws from the same options-driven generator.
    [Fact] public void RandomQuery_UsesOptionsSeed()
    {
        var lib = LoadText("""
            (defdomain rq ((:operator (!pick ?x) () () ())
                           (:method (top) (:random (n ?x)) ((!pick ?x)))))
            (defproblem rq-p rq ((n 0) (n 1) (n 2) (n 3) (n 4) (n 5) (n 6) (n 7) (n 8) (n 9)) ((top)))
            """);
        var picks = new HashSet<string>();
        for (int seed = 0; seed < 20; seed++)
        {
            var options = new PlanOptions { RandomSeed = seed };
            var a = Show(Assert.Single(lib.FindPlans("rq-p", options).Plans));
            Assert.Equal(a, Show(Assert.Single(lib.FindPlans("rq-p", options).Plans)));
            Assert.Matches(@"^\(!PICK [0-9]\)$", a);
            picks.Add(a);
        }
        Assert.True(picks.Count > 1, "every seed picked the same fact");
    }

    // Oracle (scripts/lisp/run.sh): delivery :which :all with :depth-cutoff 19 -> no plan, 20 -> only the
    // 9-step plan (cost 9.0), 21 and above -> both plans.
    [Theory]
    [InlineData(19, new string[] { })]
    [InlineData(20, new[] { "9.00" })]
    [InlineData(21, new[] { "11.00", "9.00" })]
    public void DepthCutoff_PrunesDeepPlans(int cutoff, string[] costs)
    {
        var r = LoadFile("tests/fixtures/getting-started/delivery.lisp")
            .FindPlans("morning-mail", new PlanOptions { Which = Which.All, DepthCutoff = cutoff });
        Assert.Equal(costs, r.Plans.Select(p => Numbers.FormatCost(p.Cost)).ToArray());
    }

    // Oracle: (find-plans 'morning-mail :tasks '(:ordered (:task deliver letter office))) -> 3 steps, cost 3.0.
    [Fact] public void Tasks_OverrideProblemTasks()
    {
        var r = LoadFile("tests/fixtures/getting-started/delivery.lisp")
            .FindPlans("morning-mail", new PlanOptions { Tasks = R("(:ordered (:task deliver letter office))") });
        Assert.Equal("(!MOVE R1 HALL OFFICE) (!PICK-UP R1 LETTER OFFICE) (!DROP R1 LETTER OFFICE)", Show(Assert.Single(r.Plans)));
    }

    // Oracle: :which :id-first on delivery finds no plan (state changes leak across iterations; ID ends at depth 7).
    [Fact] public void IdFirst_Delivery_FindsNoPlan_AsInLisp()
    {
        var r = LoadFile("tests/fixtures/getting-started/delivery.lisp").FindPlans("morning-mail", new PlanOptions { Which = Which.IdFirst });
        Assert.Empty(r.Plans);
        Assert.False(r.TimedOut);
        Assert.Equal(50, r.Expansions);   // Lisp Totals line: 50 expansions, 113 inferences
        Assert.Equal(113, r.Inferences);
    }
}
