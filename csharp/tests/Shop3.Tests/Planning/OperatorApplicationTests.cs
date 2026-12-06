using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Planning;

/// <summary>
/// APPLY-OPERATOR effects and protections (task-reductions.lisp:68-254, protections.lisp:62-112). Every expected
/// plan and error message below was produced by SBCL (SHOP3 4.3.1) through scripts/lisp/run.sh or
/// scripts/oracle/generate.sh; the fixture files are the ones under tests/fixtures/examples.
/// </summary>
public class OperatorApplicationTests
{
    static Shop3Library Load(string relPath)
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo(relPath));
        return lib;
    }

    static PlanResult Run(string relPath, string problem, Which which = Which.First)
    {
        var lib = Load(relPath);
        return lib.FindPlans(lib.GetProblem(problem), new PlanOptions { Which = which });
    }

    static PlanResult RunText(string text, Which which = Which.First)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return lib.FindPlans(lib.LastProblem!, new PlanOptions { Which = which });
    }

    static string[][] AllSteps(PlanResult r) => [.. r.Plans.Select(p => p.Steps.Select(s => P(s.Action)).ToArray())];

    const string Protections = "tests/fixtures/examples/protection-test.lisp";
    const string Effects = "tests/fixtures/examples/effects.lisp";

    // ---- protections ----

    [Fact] public void ProtectionViolation_BacktracksToOtherPlan()
    {
        // (toggle)'s first method deletes the protected (prop); the second deletes and re-adds it.
        Assert.Equal([["(!POSITIVE-OP)", "(!ADD-PROTECT)", "(!REFRESH)", "(!REMOVE-PROTECT)"]],
            AllSteps(Run(Protections, "p-backtrack-method", Which.All)));
        // Unordered: (!negative-op) first violates; its delete is retracted and the other order is found.
        Assert.Equal([["(!ADD-PROTECT)", "(!REMOVE-PROTECT)", "(!NEGATIVE-OP)"]],
            AllSteps(Run(Protections, "p-backtrack-unordered", Which.All)));
        // Protections carry the operator's bindings: ?x = B (first answer) is protected, then (!leave b) violates.
        Assert.Equal([["(!PROTECT-AT A)", "(!LEAVE B)", "(!UNPROTECT-AT A)"]],
            AllSteps(Run(Protections, "p-backtrack-bindings")));
    }

    [Fact] public void ProtectionViolation_NoPlan()
    {
        Assert.Empty(Run(Protections, "p-violation", Which.All).Plans);
        Assert.Empty(Run(Protections, "p-neg-violation", Which.All).Plans);
        Assert.Single(Run(Protections, "p-add-remove").Plans);
        Assert.Single(Run(Protections, "p-neg-add-remove").Plans);
    }

    [Fact] public void Protections_AreReferenceCounted()
    {
        Assert.Empty(Run(Protections, "p-count-twice-once", Which.All).Plans);
        Assert.Equal(6, Run(Protections, "p-count-twice-twice").Plans[0].Steps.Count);
        Assert.Empty(Run(Protections, "p-neg-count-twice-once", Which.All).Plans);
        Assert.Equal(5, Run(Protections, "p-neg-count-twice-twice").Plans[0].Steps.Count);
        // deleting a protection that is not there leaves the count at 0
        Assert.Equal([["(!REMOVE-PROTECT)", "(!NEGATIVE-OP)"]], AllSteps(Run(Protections, "p-remove-unprotected")));
    }

    [Fact] public void Protection_CheckedAfterAdds_DeleteAndReAddIsAllowed() =>
        Assert.Equal([["(!POSITIVE-OP)", "(!ADD-PROTECT)", "(!REFRESH)", "(!REMOVE-PROTECT)"]],
            AllSteps(Run(Protections, "p-refresh")));

    // SBCL: "Adding a protection (PROTECTION (PROP)) that is violated in state."
    [Fact] public void AddingViolatedProtection_Throws()
    {
        var text = File.ReadAllText(Repo(Protections)) + "\n(defproblem e1 protection-test-domain () ((!add-protect)))";
        var e = Assert.Throws<ShopPlanningException>(() => RunText(text));
        Assert.Equal("Adding a protection (PROTECTION (PROP)) that is violated in state.", e.Message);
        text = File.ReadAllText(Repo(Protections)) + "\n(defproblem e2 protection-test-domain ((prop)) ((!add-neg-protect)))";
        e = Assert.Throws<ShopPlanningException>(() => RunText(text));
        Assert.Equal("Adding a protection (PROTECTION (NOT (PROP))) that is violated in state.", e.Message);
    }

    /// <summary>The protection-test.lisp unit scenarios, on APPLY-OPERATOR itself.</summary>
    [Fact] public void Apply_ReturnsProtections_AndRetractsOnViolation()
    {
        var lib = Load(Protections);
        var domain = lib.GetDomain("protection-test-domain");
        var prover = new TheoremProver(domain, new Evaluator(lib.Functions));
        var state = new MixedState([]);
        AppliedOperator? Apply(string op, ProtectionList p) =>
            OperatorApplication.Apply(prover, state, R($"({op})"), domain.Operators[Symbol.Intern(op.ToUpperInvariant())], null, p);

        Assert.NotNull(Apply("!positive-op", ProtectionList.Empty));
        var once = Apply("!add-protect", ProtectionList.Empty)!;
        Assert.Equal("((PROP) 1)", Show(once.Protections));
        var twice = Apply("!add-protect", once.Protections)!;
        Assert.Equal("((PROP) 2)", Show(twice.Protections));
        var back = Apply("!remove-protect", twice.Protections)!;
        Assert.Equal("((PROP) 1)", Show(back.Protections));

        int before = state.Tag();
        Assert.Null(Apply("!negative-op", back.Protections)); // violation: FAIL, and the delete is undone
        Assert.True(state.Contains(R("(prop)")));
        Assert.Equal(before, state.Tag());

        var none = Apply("!remove-protect", back.Protections)!;
        Assert.Equal("", Show(none.Protections));
        Assert.NotNull(Apply("!negative-op", none.Protections));
        Assert.False(state.Contains(R("(prop)")));
    }

    static string Show(ProtectionList p) => string.Join(" ", p.Entries.Select(e => $"({P(e.Atom)} {e.Count})"));

    // ---- effect forms ----

    [Fact] public void ForallEffect_DeletesAllMatches()
    {
        // (!clear-all t) deletes (on a t) and (on b t) and adds (clear a), (clear b): both reductions of (sweep t)
        // succeed, and the later (!check a) (!check b) both hold.
        Assert.Equal(
            [["(!CLEAR-ALL T)", "(!CHECK A)", "(!REPORT A T)", "(!CHECK A)", "(!CHECK B)"],
             ["(!CLEAR-ALL T)", "(!CHECK B)", "(!REPORT B T)", "(!CHECK A)", "(!CHECK B)"]],
            AllSteps(Run(Effects, "p-forall", Which.All)));
        Assert.Equal([["(!CLEAR-ALL T)"]], AllSteps(Run(Effects, "p-forall-none")));
    }

    [Fact] public void FailToken_IsSkipped() =>
        Assert.Equal([["(!WITH-FAIL K)", "(!NEED-NEW K)"]], AllSteps(Run(Effects, "p-fail-token")));

    [Fact] public void VariableAddList_AddsBoundList()
    {
        Assert.Equal([["(!!ASSERT ((CLEAR Z) (OTHER Z)))", "(!CHECK Z)"]], AllSteps(Run(Effects, "p-assert")));
        Assert.Empty(Run(Effects, "p-assert-retract", Which.All).Plans); // a variable-valued delete list undoes it
    }

    // SBCL: "Attempting to add non-ground literal (P ?Y) to state."
    [Fact] public void NonGroundAdd_Throws()
    {
        var e = Assert.Throws<ShopPlanningException>(() => RunText(
            "(defdomain nonground ((:operator (!bad ?x) () () ((p ?x))))) (defproblem e nonground () ((!bad ?y)))"));
        Assert.Equal("Attempting to add non-ground literal (P ?Y) to state.", e.Message);
    }

    // axiom-else-bug.lisp's this-should-work-if-patch-is-ok: the add list (bad-axiom 22) is a list of two non-lists;
    // SBCL: "The value BAD-AXIOM is not of type LIST" from PROCESS-ADD-LIST.
    [Fact] public void NonListEffect_Throws()
    {
        var text = File.ReadAllText(Repo("tests/fixtures/examples/axiom-else-bug.lisp")) + "\n(defproblem zz nil (test-patch))";
        var e = Assert.Throws<ShopPlanningException>(() => RunText(text));
        Assert.StartsWith("The value BAD-AXIOM is not of type LIST", e.Message);
    }

    // NIL in an effect list is the atom (NIL) of the :mixed state (tests/fixtures/examples/nil-effects.lisp).
    // SBCL: p-set => ((!SET NIL) 1.0 (!DEL-NIL) 1.0); the literal ((p) nil) add list => p-add plans.
    [Fact] public void NilEffectEntries_AreTheAtomNilNil()
    {
        const string F = "tests/fixtures/examples/nil-effects.lisp";
        Assert.Equal([["(!SET NIL)", "(!DEL-NIL)"]], AllSteps(Run(F, "p-set")));
        Assert.Equal([["(!ADD-NIL)", "(!DEL-NIL)", "(!CHK)"]], AllSteps(Run(F, "p-add")));
        Assert.Equal([["(!ADD-NIL)", "(!HAS-NIL)"]], AllSteps(Run(F, "p-has-added")));
        Assert.Empty(Run(F, "p-has-none", Which.All).Plans);
        Assert.Empty(Run(F, "p-has-deleted", Which.All).Plans);
        Assert.Empty(Run(F, "p-no-added", Which.All).Plans);
        Assert.Equal([["(!NO-NIL)"]], AllSteps(Run(F, "p-undo")));  // the backtracked add of NIL is undone
        // NIL in a delete list with nothing stored is a no-op
        Assert.Equal([["(!DEL-NIL)"]], AllSteps(RunText(File.ReadAllText(Repo(F)) + "\n(defproblem zz nil-eff () ((!del-nil)))")));
    }

    // Both sides signal an error for axiom-else-bug's two unplannable problems (original names). SBCL:
    //   TESTING-CHECK-CONSTRAINT        => TYPE-ERROR: The value :UNBOUND is not of type REAL when binding SB-KERNEL::N1
    //   THIS-SHOULD-WORK-IF-PATCH-IS-OK => TYPE-ERROR: The value BAD-AXIOM is not of type LIST
    [Fact] public void AxiomElseBug_TestingCheckConstraint_ErrorsAsInSbcl()
    {
        var e = Assert.Throws<ShopEvaluationException>(() => Run("tests/fixtures/examples/axiom-else-bug.lisp", "testing-check-constraint"));
        Assert.Equal("not a number: UNBOUND", e.Message);
    }

    [Fact] public void AxiomElseBug_ThisShouldWorkIfPatchIsOk_ErrorsAsInSbcl()
    {
        var e = Assert.Throws<ShopPlanningException>(() => Run("tests/fixtures/examples/axiom-else-bug.lisp", "this-should-work-if-patch-is-ok"));
        Assert.Equal("The value BAD-AXIOM is not of type LIST (in effect list (BAD-AXIOM 22))", e.Message);
    }

    // upstream axiom-else-bug.lisp's (eval error "...") names the free symbol ERROR: rejected at load, with a position.
    [Fact] public void UnsupportedBareSymbol_ReportsFileAndLine()
    {
        var path = Repo("../shop3/examples/axiom-else-bug.lisp");
        var e = Assert.Throws<UnsupportedLispException>(() => new Shop3Library().LoadFile(path));
        Assert.Equal(Path.GetFullPath(path), e.File);
        // items are parsed last to first (parse-domain-items), so the labeled-precondition axiom is reported
        Assert.Equal(63, e.Line); // branch2 ( (eval error "should not have reached this branch!") )
    }

    // ---- internal operators ----

    [Fact] public void InternalOperators_KeptInPlan_InopStripped()
    {
        Assert.Equal([["(!!NOTE A)", "(!USE A)"]], AllSteps(RunText(
            "(defdomain internal ((:operator (!!note ?x) () () ((noted ?x))) (:operator (!use ?x) ((noted ?x)) () ())" +
            " (:method (go ?x) () ((!!note ?x) (!use ?x))))) (defproblem p-internal internal () ((go a)))")));
        // SHOP3's own !!inop (empty task nets) never reaches a plan.
        var delivery = Load("tests/fixtures/getting-started/delivery.lisp");
        var r = delivery.FindPlans(delivery.LastProblem!);
        Assert.DoesNotContain(r.Plans[0].Steps, s => s.Operator.Name == "!!INOP");
    }

    /// <summary>
    /// A domain's own <c>(!!inop)</c> is SHOP-USER::!!INOP, not SHOP::!!INOP: kept in the plan, with its cost, and
    /// not immediate (search.lisp:433). SBCL's first plan for unord-p ends with "7: (!!INOP): 0.00".
    /// </summary>
    [Fact] public void UserWrittenInop_IsAnOrdinaryInternalOperator()
    {
        var r = Run("tests/fixtures/examples/user-inop.lisp", "unord-p");
        Assert.Equal([["(!PUT E)", "(!PUT A)", "(!PUT C)", "(!PUT B)", "(!MARK C)", "(!NEED A B)", "(!!INOP)"]], AllSteps(r));
        Assert.Equal("7.00", Numbers.FormatCost(r.Plans[0].Cost));
        Assert.Equal(40, Run("tests/fixtures/examples/user-inop.lisp", "unord-p", Which.All).Plans.Count);
    }

    [Fact] public void ShopInop_IsNotTheReadersInop()
    {
        Assert.NotSame(Symbol.Intern("!!INOP"), Symbol.ShopInop);
        Assert.Equal("!!INOP", Symbol.ShopInop.Name);
        var d = Load("tests/fixtures/examples/user-inop.lisp").GetDomain("unord");
        Assert.True(d.Operators.ContainsKey(Symbol.ShopInop));          // pushed by defdomain
        Assert.True(d.Operators.ContainsKey(Symbol.Intern("!!INOP"))); // the domain's own
    }
}
