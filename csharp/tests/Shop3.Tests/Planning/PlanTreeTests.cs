using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Planning;

/// <summary>
/// <c>:plan-tree</c>, <c>:collect-state</c> and <c>:explanation</c> (Task 17). Tree texts are pinned by the oracle
/// fixtures (tests/fixtures/**/*tree*.options); these tests cover the API shape.
/// </summary>
public class PlanTreeTests
{
    static PlanResult RunDelivery(PlanOptions options)
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo("tests/fixtures/getting-started/delivery.lisp"));
        return lib.FindPlans(lib.LastProblem!, options);
    }

    static string ExpectedLine(string expectedFile, string prefix) =>
        File.ReadAllLines(Repo(expectedFile)).Single(l => l.StartsWith(prefix, StringComparison.Ordinal));

    [Fact] public void Delivery_TreeShape()
    {
        var r = RunDelivery(new PlanOptions { PlanTree = true });
        var tree = Assert.Single(r.Trees!);
        Assert.Equal(ExpectedLine("tests/fixtures/getting-started/delivery.tree.expected", "TREE "),
            "TREE " + P(PlanFormatter.NormalizeGenerated(tree)));
    }

    [Fact] public void Delivery_RawTree_KeepsLabels()
    {
        var r = RunDelivery(new PlanOptions { PlanTree = true });
        var text = P(r.Trees![0]);
        Assert.StartsWith("(((DELIVER-ALL) NEXT (((DELIVER LETTER LAB) METH-DELIVER", text);
        Assert.Contains("((GO-TO R1 OFFICE) ONE-STEP ((1.0 (!MOVE R1 HALL OFFICE) 0)))", text);
        Assert.EndsWith("((DELIVER-ALL) NIL NIL))))))", text);
    }

    [Fact] public void NormalizeGenerated_NumbersUninternedSymbolsInOrder()
    {
        var g1 = Symbol.MakeUninterned("METH-X12");
        var g2 = Symbol.MakeUninterned("?Y7");
        var tree = Lisp.List(Lisp.List(Symbol.Intern("A"), g2), g1, g2, Symbol.Intern("METH-X12"));
        Assert.Equal("((A #:?Y/G1) #:METH-X/G2 #:?Y/G1 METH-X12)", P(PlanFormatter.NormalizeGenerated(tree)));
        var inop = Lisp.List(Symbol.ShopInop, Symbol.MakeUninterned("9LIVES"));
        Assert.Equal("(!!INOP #:/G1)", P(PlanFormatter.NormalizeGenerated(inop)));
    }

    [Fact] public void CollectState_ReturnsFinalAtoms()
    {
        var r = RunDelivery(new PlanOptions { CollectState = true });
        Assert.Null(r.Trees);
        var state = Assert.Single(r.FinalStates!);
        // SBCL: (state-atoms (first states)) of (find-plans 'morning-mail :collect-state t), in this order.
        Assert.Equal(
            "(DESTINATION PARCEL OFFICE) (DESTINATION LETTER LAB) (CONNECTED KITCHEN HALL) (CONNECTED HALL KITCHEN) "
            + "(CONNECTED LAB HALL) (CONNECTED HALL LAB) (CONNECTED OFFICE HALL) (CONNECTED HALL OFFICE) (HAND-EMPTY R1) "
            + "(AT PARCEL OFFICE) (AT R1 OFFICE) (AT LETTER LAB) (ROBOT R1)",
            string.Join(" ", state.Select(P)));
    }

    [Fact] public void PlanTree_ImpliesCollectState()
    {
        var r = RunDelivery(new PlanOptions { PlanTree = true });
        Assert.Single(r.FinalStates!);
    }

    [Fact] public void NoOptions_NoTreesNoStates_NoTreeLine()
    {
        var r = RunDelivery(new PlanOptions());
        Assert.Null(r.Trees);
        Assert.Null(r.FinalStates);
        Assert.DoesNotContain("TREE", PlanFormatter.FormatOracle(r));
    }

    [Fact] public void Explanation_AnnotatesOperatorHead()
    {
        var r = RunDelivery(new PlanOptions { Explanation = true });
        Assert.Equal("(!MOVE (?ROBOT R1) (?FROM HALL) (?TO OFFICE) EXPLANATION (AND (AT R1 HALL) (CONNECTED HALL OFFICE)))",
            P(r.Plans[0].Steps[0].Action));
        Assert.Equal("(!MOVE (?ROBOT R1) (?FROM HALL) (?TO OFFICE) :EXPLANATION (AND (AT R1 HALL) (CONNECTED HALL OFFICE)))",
            SExprPrinter.Prin1(r.Plans[0].Steps[0].Action));
    }

    // SBCL: (find-plans 'p-backtrack-unordered :which :all :plan-tree t) signals INDEX-TOO-LARGE-ERROR in
    // STRIP-TREE-TAGS: every task is primitive, so the forest is empty (NIL), which it takes for a complex node.
    [Fact] public void OnlyPrimitiveTopTasks_ErrorsAsInSbcl()
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo("tests/fixtures/examples/protection-test.lisp"));
        var e = Assert.Throws<ShopPlanningException>(() =>
            lib.FindPlans("p-backtrack-unordered", new PlanOptions { Which = Which.All, PlanTree = true }));
        Assert.Equal("The index 0 is too large for a list of length 0. "
            + "(SBCL's STRIP-TREE-TAGS fails on an empty plan tree: no plan step comes from a nonprimitive task.)", e.Message);
    }

    // Same SBCL error for an empty plan: tests/fixtures/tests/misc.lisp's method reduces to no subtasks.
    [Fact] public void EmptyPlan_WithPlanTree_ErrorsAsInSbcl()
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo("tests/fixtures/tests/misc.lisp"));
        var e = Assert.Throws<ShopPlanningException>(() =>
            lib.FindPlans("check-bad-backtrack-domain", new PlanOptions { Which = Which.All, PlanTree = true }));
        Assert.StartsWith("The index 0 is too large for a list of length 0.", e.Message);
    }

    [Fact] public void AllOptimizeCost_WithPlanTree_KeepsEqualCostPlans()
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo("tests/fixtures/toy/optimize.lisp"));
        var opts = new PlanOptions { Which = Which.All, OptimizeCost = true };
        Assert.Single(lib.FindPlans("p-200-both", opts).Plans); // the dump-higher-cost-plans! quirk
        var r = lib.FindPlans("p-200-both", opts with { PlanTree = true });
        Assert.Equal(2, r.Plans.Count);
        Assert.Equal(2, r.Trees!.Count);
        Assert.Equal(2, r.FinalStates!.Count);
    }
}
