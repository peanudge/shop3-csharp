using Shop3.Evaluation;
using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Planning;

/// <summary>
/// Planner core (:which :first). Every expected plan below was produced by the Lisp oracle
/// (scripts/lisp/plan.sh or scripts/lisp/run.sh, SBCL, SHOP3 4.3.1) before the C# code existed.
/// </summary>
public class PlannerTests
{
    static PlanResult RunFile(string relPath, PlanOptions? options = null)
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo(relPath));
        return lib.FindPlans(lib.LastProblem!, options);
    }

    static PlanResult RunText(string text, PlanOptions? options = null)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return lib.FindPlans(lib.LastProblem!, options);
    }

    static string[] Steps(PlanResult r, int plan = 0) => [.. r.Plans[plan].Steps.Select(s => P(s.Action))];

    static string[] StepCosts(PlanResult r, int plan = 0) => [.. r.Plans[plan].Steps.Select(s => Numbers.FormatCost(s.Cost))];

    [Fact] public void Basic_SwapBanjoKiwi()
    {
        var r = RunFile("tests/fixtures/toy/basic.lisp");
        Assert.Single(r.Plans);
        Assert.Equal(["(!DROP BANJO)", "(!PICKUP KIWI)"], Steps(r));
        Assert.Equal("2.00", Numbers.FormatCost(r.Plans[0].Cost));
        Assert.False(r.TimedOut);
    }

    [Fact] public void Delivery_First_MatchesOracleFixture()
    {
        var r = RunFile("tests/fixtures/getting-started/delivery.lisp");
        Assert.Equal(File.ReadAllText(Repo("tests/fixtures/getting-started/delivery.first.expected")), PlanFormatter.FormatOracle(r));
    }

    // plan.sh on delivery.lisp with (destination letter roof): "plan: no plan for MORNING-MAIL".
    [Fact] public void NoPlan_EmptyPlans()
    {
        var text = File.ReadAllText(Repo("tests/fixtures/getting-started/delivery.lisp"))
            .Replace("(destination letter lab)", "(destination letter roof)");
        var r = RunText(text);
        Assert.Empty(r.Plans);
        Assert.False(r.TimedOut);
    }

    [Fact] public void FindPlans_TwiceOnSameLibrary_SameResult()
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo("tests/fixtures/getting-started/delivery.lisp"));
        var first = PlanFormatter.FormatOracle(lib.FindPlans(lib.LastProblem!));
        var second = PlanFormatter.FormatOracle(lib.FindPlans(lib.LastProblem!));
        Assert.Equal(first, second);
        Assert.Contains("PLANS 1\n", first);
    }

    // delivery's go-to "already-there" and deliver-all "done" branches have empty nets, i.e. (!!inop).
    // Final review C1: a reused Planner returned 2 plans on its second Run (per-run state was never reset).
    [Fact] public void Planner_SecondRun_Throws()
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo("tests/fixtures/getting-started/delivery.lisp"));
        var planner = new Planner(lib.LastDomain!, new Evaluator(lib.Functions), new PlanOptions(), default);
        Assert.Single(planner.Run(lib.LastProblem!).Plans);
        Assert.Throws<InvalidOperationException>(() => planner.Run(lib.LastProblem!));
    }

    // Final review C2, the reviewer's probe: scripts/lisp/plan.sh prints "plan: The variable #:?TOX579 is unbound."
    // for both domains (an unbound variable in a cost, and in an EVAL precondition).
    [Theory]
    [InlineData("(:operator (!go ?x) () () () (list ?tox))")]
    [InlineData("(:operator (!go ?x) ((eval (eq ?tox '?tox))) () ())")]
    public void UnboundVariableInLispExpression_Throws(string op)
    {
        var ex = Assert.Throws<ShopEvaluationException>(() => RunText(
            $"(defdomain tox ({op} (:method (run ?x) () ((!go ?x))))) (defproblem p tox () ((run a)))"));
        Assert.Contains("unbound variable: ?TOX", ex.Message);
    }

    [Fact] public void Inop_IsStrippedFromPlanSteps()
    {
        var r = RunFile("tests/fixtures/getting-started/delivery.lisp");
        Assert.DoesNotContain(r.Plans[0].Steps, s => s.Operator.Name == "!!INOP");
        Assert.Equal(11, r.Plans[0].Steps.Count);
    }

    // run.sh: (find-plans 'empty-p) => (NIL): one plan with no steps.
    [Fact] public void EmptyTaskList_OnePlanWithNoSteps()
    {
        var r = RunText("(defdomain costs ((:operator (!sym) () () () 'foo))) (defproblem empty-p () ())");
        Assert.Single(r.Plans);
        Assert.Empty(r.Plans[0].Steps);
        Assert.Equal("0.00", Numbers.FormatCost(r.Plans[0].Cost));
    }

    // run.sh: COSTS (((!SYM) 1 (!NUM 3) 3 (!!MARK) 0)) — non-number cost becomes 1; other !! operators stay.
    [Fact] public void Costs_NonNumberIsOne_VariableCostEvaluated_InternalOperatorKept()
    {
        var r = RunText("""
            (defdomain costs (
              (:operator (!sym) () () () 'foo)
              (:operator (!num ?n) () () () ?n)
              (:operator (!!mark) () () () 0)
              (:method (top) () ((!sym) (!num 3) (!!mark)))))
            (defproblem costs-p costs () ((top)))
            """);
        Assert.Equal(["(!SYM)", "(!NUM 3)", "(!!MARK)"], Steps(r));
        Assert.Equal(["1.00", "3.00", "0.00"], StepCosts(r));
        Assert.Equal(1L, r.Plans[0].Steps[0].Cost);
        Assert.Equal(4L, r.Plans[0].Cost);
    }

    // plan.sh shop3/examples/toy/test-immediate.lisp (problem test-immediate-2): (!!OP2) (!!OP1).
    [Fact] public void ImmediateTasks_InternalOperators_FromUpstreamExample()
    {
        var r = RunFile("../shop3/examples/toy/test-immediate.lisp");
        Assert.Equal(["(!!OP2)", "(!!OP1)"], Steps(r));
    }

    // plan.sh shop3/examples/toy/test-force-immediate.lisp: the :unordered reduction is split per first task.
    [Fact] public void ForceImmediate_UnorderedSplit_FromUpstreamExample()
    {
        var r = RunFile("../shop3/examples/toy/test-force-immediate.lisp");
        Assert.Equal(["(!A1)", "(!C1)", "(!A2)", "(!C2)", "(!B1)", "(!D1)"], Steps(r));
    }

    // run.sh: MUT => NIL. The Lisp COMPOSE-SUBSTITUTIONS mutates binding cells in place: (pick a) binds the
    // self-bound ?x of TOP's unifier to A, so (pick b) is later tried on (pick a) and fails.
    [Fact] public void ComposeMutatesSharedBindings_AsInLisp()
    {
        var r = RunText("""
            (defdomain mut (
              (:operator (!ok ?v) () () ())
              (:operator (!never) ((impossible)) () ())
              (:method (top) ((or (p ?x) (q))) ((pick ?x)))
              (:method (pick a) () ((!never)))
              (:method (pick b) () ((!ok b)))))
            (defproblem mut-p mut ((q)) ((top)))
            """);
        Assert.Empty(r.Plans);
    }

    // run.sh: MUT2 => (((!OK B) 1.0)): with no self-binding in TOP's unifier, backtracking reaches (pick b).
    [Fact] public void BacktrackingOverMethods_WithoutSharedBinding_FindsSecondMethod()
    {
        var r = RunText("""
            (defdomain mut2 (
              (:operator (!ok ?v) () () ())
              (:operator (!never) ((impossible)) () ())
              (:method (top) () ((pick ?x)))
              (:method (pick a) () ((!never)))
              (:method (pick b) () ((!ok b)))))
            (defproblem mut2-p mut2 ((q)) ((top)))
            """);
        Assert.Equal(["(!OK B)"], Steps(r));
        Assert.Equal(1.0f, r.Plans[0].Steps[0].Cost);
    }

    // Ledger 132, mut3 (shadowing). plan.sh: (!OK A) (!SHOW A). PICK's first method binds the cell of TOP's self-bound
    // ?x (through PICK's own, shadowing ?x) to A and then fails; the mutation survives backtracking, so the second
    // method plans (!OK A), not (!OK ?X), and the sibling task (inner ?x) sees A too.
    [Fact] public void ComposeMutation_ThroughShadowingVariable_SurvivesBacktracking()
    {
        var r = RunText("""
            (defdomain mut3b (
              (:operator (!ok ?v) () () ())
              (:operator (!show ?v) () () ())
              (:operator (!never) ((impossible)) () ())
              (:method (top) ((or (p ?x) (q))) ((pick ?x) (inner ?x)))
              (:method (pick ?x) () ((bind ?x) (!never)))
              (:method (pick ?x) () ((!ok ?x)))
              (:method (bind a) () ())
              (:method (inner ?x) () ((!show ?x)))))
            (defproblem mut3b-p mut3b ((q)) ((top)))
            """);
        Assert.Equal(["(!OK A)", "(!SHOW A)"], Steps(r));
    }

    // Ledger 132, mut4 (operator side). plan.sh: (!SHOW ?X568). An operator head unification (!take a) does not
    // rewrite the cell of TOP's self-bound ?x: after backtracking, the second CHOOSE method still sees ?x unbound.
    [Fact] public void OperatorUnification_DoesNotMutateAncestorCells()
    {
        var r = RunText("""
            (defdomain mut4 (
              (:operator (!take a) () () ())
              (:operator (!show ?y) () () ())
              (:operator (!never) ((impossible)) () ())
              (:method (top) ((or (p ?x) (q))) ((choose ?x)))
              (:method (choose ?z) () ((!take ?z) (!never)))
              (:method (choose ?z) () ((!show ?z)))))
            (defproblem mut4-p mut4 ((q)) ((top)))
            """);
        Assert.Matches(@"^\(!SHOW \?X\d+\)$", Assert.Single(Steps(r)));
    }

    // run.sh: "No method definition for task UNDEFINED-TASK" / "No operator for task (:TASK !UNDEFINED-OP)".
    [Fact] public void MissingMethodOrOperator_Throws()
    {
        var lib = new Shop3Library();
        lib.LoadText("(defdomain costs ((:operator (!sym) () () () 'foo))) (defproblem nm () ((undefined-task))) (defproblem no () ((!undefined-op)))");
        Assert.Contains("UNDEFINED-TASK", Assert.Throws<ShopPlanningException>(() => lib.FindPlans("nm")).Message);
        Assert.Contains("!UNDEFINED-OP", Assert.Throws<ShopPlanningException>(() => lib.FindPlans("no")).Message);
    }

    // sort.lisp p4 (method D): (assign ?key (cons ?val ?x)) evaluates (cons preferred 1); SBCL signals
    // "The variable SHOP3-USER::PREFERRED is unbound", so the case has no oracle fixture (only p5, D-FIXED, does).
    [Fact] public void SortP4_UnquotedSymbolInAssign_Throws()
    {
        var lib = new Shop3Library();
        lib.Functions.Register("test-compare", (Func<object, object, bool>)((_, _) => false));
        lib.LoadFile(Repo("tests/fixtures/toy/sort.lisp"));
        var ex = Assert.ThrowsAny<Exception>(() => lib.FindPlans("p4"));
        Assert.Contains("PREFERRED", ex.Message);
    }

    // find-plans :domain (shop3.lisp:186-195) wins over the problem's domain and the last defined one;
    // shop3/tests/sort-by-tests.lisp solves one domain-less problem with two domains this way.
    [Fact] public void DomainOption_OverridesProblemAndLastDomain()
    {
        var lib = new Shop3Library();
        lib.LoadText("""
            (defdomain low ((:method (pick) (:sort-by ?v (alt ?x ?v)) (!take ?x)) (:op (!take ?x))))
            (defdomain high ((:method (pick) (:sort-by ?v #'> (alt ?x ?v)) (!take ?x)) (:op (!take ?x))))
            (defproblem p ((alt a 1) (alt b 2)) (pick))
            (defproblem named high ((alt a 1) (alt b 2)) (pick))
            """);
        Assert.Equal(["(!TAKE B)"], Steps(lib.FindPlans("p")));
        var o = PlanOptions.FromPlist(R("(:domain low)"), out _);
        Assert.Equal("LOW", o.Domain);
        Assert.Equal(["(!TAKE A)"], Steps(lib.FindPlans("p", o)));
        Assert.Equal(["(!TAKE A)"], Steps(lib.FindPlans("named", o)));
        Assert.Throws<KeyNotFoundException>(() => lib.FindPlans("p", new PlanOptions { Domain = "nosuch" }));
    }

    // shop3/tests/arity-tests.lisp: SBCL signals TASK-ARITY-MISMATCH for (method bar) against (method ?_x ?_y) and for
    // (!has-an-arg) against (!has-an-arg ?_x); these two problems have no oracle fixture (tests/fixtures/tests/arity.lisp).
    [Theory]
    [InlineData("arity-mismatch", "method head")]
    [InlineData("arity-mismatch-op", "operator head")]
    public void ArityTests_Mismatch_Throws(string problem, string what)
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo("tests/fixtures/tests/arity.lisp"));
        var ex = Assert.Throws<ShopPlanningException>(() => lib.FindPlans(problem, new PlanOptions { Domain = "arity-test-domain" }));
        Assert.Contains("task arity mismatch", ex.Message);
        Assert.Contains(what, ex.Message);
    }

    // Ledger 161 (final review M2): a cost bound is :optimize-cost <number>; a bound without OptimizeCost was half
    // applied (filtering plans, but no branch-and-bound), a combination the Lisp plist cannot express.
    [Fact] public void CostBoundWithoutOptimizeCost_Throws()
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo("tests/fixtures/getting-started/delivery.lisp"));
        var ex = Assert.Throws<ArgumentException>(() => lib.FindPlans(lib.LastProblem!, new PlanOptions { CostBound = 10L }));
        Assert.Contains("OptimizeCost", ex.Message);
        Assert.Throws<ArgumentException>(() => lib.FindPlans(lib.LastProblem!, new PlanOptions { OptimizeCost = true, CostBound = "ten" }));
        Assert.Single(lib.FindPlans(lib.LastProblem!, new PlanOptions { OptimizeCost = true, CostBound = 10L }).Plans);
    }

    [Fact] public void CancelledToken_Throws()
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo("tests/fixtures/toy/basic.lisp"));
        Assert.ThrowsAny<OperationCanceledException>(() => lib.FindPlans(lib.LastProblem!, null, new CancellationToken(true)));
    }

    // force-immediate-reduction: the three examples in the Lisp comment (task-reductions.lisp:383-406).
    [Theory]
    [InlineData("(:ordered (:task a) (:task b))", "((:ordered (:task :immediate a) (:task b)))")]
    [InlineData("(:unordered (:task x) (:task y))", "((:unordered (:task :immediate x) (:task y)) (:unordered (:task x) (:task :immediate y)))")]
    [InlineData("(:unordered (:ordered (:task a) (:task b)) (:ordered (:task x) (:task y)))",
        "((:unordered (:ordered (:task :immediate a) (:task b)) (:ordered (:task x) (:task y))) (:unordered (:ordered (:task a) (:task b)) (:ordered (:task :immediate x) (:task y))))")]
    [InlineData("(:unordered (:ordered (:task a) (:task b)) (:ordered (:task :immediate x) (:task y)))",
        "((:unordered (:ordered (:task a) (:task b)) (:ordered (:task :immediate x) (:task y))))")]
    public void ForceImmediateReduction_LispExamples(string reduction, string expected) =>
        Assert.Equal(SExprPrinter.Prin1(R(expected)), SExprPrinter.Prin1(TaskReduction.ForceImmediateReduction(R(reduction))));

    [Fact] public void FormatOracle_StepsComeFromEngine_NoFormatterFilter()
    {
        // The formatter no longer drops !!INOP: stripping is the engine's job (strip-NOPs, search.lisp:320).
        var plan = new Plan([new PlanStep(R("(!!inop)"), 0L)], 0L);
        Assert.Contains("(!!INOP)", PlanFormatter.FormatOracle(new PlanResult([plan], TimeSpan.Zero, false, null, null)));
    }
}
