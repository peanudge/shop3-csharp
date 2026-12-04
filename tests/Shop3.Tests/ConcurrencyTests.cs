using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests;

/// <summary>
/// Final review I4: the documented contract on <see cref="Shop3Library"/> is that FindPlans may run concurrently on one
/// loaded library (same domain, same problem). Every run must give the result a sequential run gives.
/// </summary>
public class ConcurrencyTests
{
    [Fact] public void FindPlans_ConcurrentOnOneLibrary_SameResultsAsSequential()
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo("tests/fixtures/toy/optimize.lisp"));
        lib.LoadFile(Repo("tests/fixtures/connectives/connectives.lisp"));
        lib.LoadFile(Repo("tests/fixtures/getting-started/delivery.lisp"));
        (string Problem, string Options)[] cases =
        [
            ("p-200-both", "(:which :all :optimize-cost t :plan-tree t)"),
            ("p-150-both", "(:which :id-all)"),
            ("p-connectives", "(:which :all :plan-tree t)"),
            ("morning-mail", "(:which :all :collect-state t)"),
        ];
        string Run((string Problem, string Options) c) =>
            PlanFormatter.FormatOracle(lib.FindPlans(c.Problem, PlanOptions.FromPlist(SExprReader.ReadOne(c.Options), out _)));

        var expected = cases.Select(Run).ToArray();
        var work = Enumerable.Range(0, 64).Select(i => i % cases.Length).ToArray();
        var actual = new string[work.Length];
        Parallel.For(0, work.Length, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i => actual[i] = Run(cases[work[i]]));

        for (int i = 0; i < work.Length; i++) Assert.Equal(expected[work[i]], actual[i]);
    }
}
