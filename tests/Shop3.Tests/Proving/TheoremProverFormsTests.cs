using Shop3.Evaluation;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Proving;

// Every expected answer list below was observed by running the same query through
// shop3.theorem-prover:find-satisfiers in SBCL against a :mixed state (oracle script:
// theorem-prover-forms-oracle.lisp next to this file; the oracle label is quoted in each comment).
public class TheoremProverFormsTests
{
    static TheoremProver Prover()
    {
        var lib = new Shop3Library();
        lib.LoadText("(defdomain (tpf-empty) ())");
        return new TheoremProver(lib.GetDomain("TPF-EMPTY"), new Evaluator(lib.Functions));
    }

    static MixedState State(string atoms) => new(Lisp.Iterate(R(atoms)));

    static string Show(IReadOnlyList<Bindings> answers) =>
        answers.Count == 0 ? "NIL"
        : "(" + string.Join(" ", answers.Select(b =>
            b.IsEmpty ? "NIL" : "(" + string.Join(" ", b.Pairs.Select(p => ShowPair(p.Item1, p.Item2))) + ")")) + ")";

    // Prints a (VAR . VAL) cons as Lisp does: a list value prints as (?L 1 2), not (?L . (1 2)).
    static string ShowPair(Symbol v, object val) => SExprPrinter.Prin1(new Cons(v, val));

    static string Solve(string atoms, string goal, bool justOne = false) =>
        Show(Prover().FindSatisfiers(R(goal), State(atoms), Bindings.Empty, justOne));

    [Fact] public void Forall_AllBoundsSatisfy()
    {
        const string g = "(forall (?x) ((p ?x)) ((q ?x)))";
        // FORALL contributes no variables (EXTRACT-VARIABLES skips it), so success is one empty answer.
        Assert.Equal("(NIL)", Solve("((p a) (p b) (q a) (q b))", g));                 // forall-ok
        Assert.Equal("NIL", Solve("((p a) (p b) (q a))", g));                         // forall-fail
        Assert.Equal("(NIL)", Solve("((q a))", g));                                   // forall-vacuous
        Assert.Equal("(((?Y . 1)) ((?Y . 2)))",
            Solve("((p a) (q a) (r 1) (r 2))", "((forall (?x) ((p ?x)) ((q ?x))) (r ?y))")); // forall-then
    }

    [Fact] public void ShopForall_IsAnOrdinaryPredicate()
    {
        // In SHOP-USER an unqualified SHOP-FORALL is not the SHOP3.THEOREM-PROVER connective: it is proved as an
        // atom, and no SHOP-FORALL fact exists even though every (q ?x) holds (shop-forall-unqualified).
        Assert.Equal("NIL", Solve("((p a) (p b) (q a) (q b))", "(shop-forall (?x) ((p ?x)) ((q ?x)))"));
    }

    [Fact] public void Exists_NoBindingsExported()
    {
        const string g = "(exists (?x) ((p ?x)) ((q ?x)))";
        Assert.Equal("(((?X . ?X)))", Solve("((p a) (p b) (q b))", g));               // exists-ok
        Assert.Equal("NIL", Solve("((p a) (p b) (q c))", g));                         // exists-fail
        Assert.Equal("(((?X . ?X) (?Y . 1)) ((?X . ?X) (?Y . 2)))",
            Solve("((p a) (p b) (q b) (r 1) (r 2))", "((exists (?x) ((p ?x)) ((q ?x))) (r ?y))")); // exists-then
    }

    [Fact] public void Setof_RemovesDuplicates_BagofKeeps()
    {
        const string s = "((p a 1) (p b 1) (p c 2))";
        Assert.Equal("(((?N . ?N) (?X . ?X) (?L 1 2)))", Solve(s, "(setof ?n (p ?x ?n) ?l)"));   // setof
        Assert.Equal("(((?N . ?N) (?X . ?X) (?L 1 1 2)))", Solve(s, "(bagof ?n (p ?x ?n) ?l)")); // bagof
        // The collected list is substituted into the remaining goals.
        Assert.Equal("(((?X . ?X) (?L A B)))",
            Solve("((p a) (p b) (s (a b)) (s (b a)))", "((setof ?x (p ?x) ?l) (s ?l))"));      // setof-then
    }

    [Fact] public void Setof_Empty_Fails()
    {
        Assert.Equal("NIL", Solve("((r 1))", "(setof ?n (p ?x ?n) ?l)"));            // setof-empty
        Assert.Equal("NIL", Solve("((r 1))", "(bagof ?n (p ?x ?n) ?l)"));            // bagof-empty
    }

    [Fact] public void Assign_BindsEvaluatedValue_AndChecksEqualpWhenBound()
    {
        Assert.Equal("(((?Y . 3)))", Solve("((p a))", "(assign ?y (+ 1 2))"));         // assign-unbound
        Assert.Equal("(((?Y . FOO)))", Solve("((p a))", "(assign ?y 'foo)"));          // assign-quoted
        // Already bound: compared with EQUALP, no unification.
        Assert.Equal("(((?X . 3)))", Solve("((p 3) (p 4) (p 3.0))", "((p ?x) (assign ?x (+ 1 2)))")); // assign-bound
        Assert.Equal("(((?X . 3.0)))", Solve("((p 3.0) (p 4))", "((p ?x) (assign ?x (+ 1 2)))"));   // assign-equalp
        Assert.Equal("(NIL)", Solve("((p a))", "(assign 3 (+ 1 2))"));                // assign-const-match
        Assert.Equal("NIL", Solve("((p a))", "(assign 4 (+ 1 2))"));                  // assign-const-mismatch
        Assert.Equal("(((?X . 1) (?Y . 10)) ((?X . 2) (?Y . 20)))",
            Solve("((p 1) (p 2))", "((p ?x) (assign ?y (* ?x 10)))"));                 // assign-then
    }

    [Fact] public void AssignStar_BranchesPerElement()
    {
        // Each branch's answers are unioned in front (theorem-prover.lisp:582), so the last element comes first.
        Assert.Equal("(((?Y . 3)) ((?Y . 2)) ((?Y . 1)))", Solve("((p a))", "(assign* ?y (list 1 2 3))"));  // assign*-unbound
        Assert.Equal("(((?X . 2)))", Solve("((p 2) (p 5))", "((p ?x) (assign* ?x (list 1 2 3)))"));       // assign*-bound
        Assert.Equal("(((?Y . 3)) ((?Y . 2)))", Solve("((r 2) (r 3))", "((assign* ?y (list 1 2 3)) (r ?y))")); // assign*-then
        Assert.Equal("(((?Y . 1)) ((?Y . 2)))", Solve("((p a))", "(assign* ?y (list 1 2 1))"));            // assign*-dupes
    }

    [Fact] public void Call_TrueWhenNonNil()
    {
        Assert.Equal("(NIL)", Solve("((p a))", "(call > 3 2)"));                       // call-true
        Assert.Equal("NIL", Solve("((p a))", "(call > 2 3)"));                         // call-false
        Assert.Equal("(((?X . 3)) ((?X . 4)))", Solve("((p 1) (p 2) (p 3) (p 4))", "((p ?x) (call > ?x 2))")); // call-filter
    }

    [Fact] public void Eval_TrueWhenNonNil()
    {
        Assert.Equal("(NIL)", Solve("((p a))", "(eval (> 3 2))"));                     // eval-true
        Assert.Equal("NIL", Solve("((p a))", "(eval (> 2 3))"));                       // eval-false
        Assert.Equal("(((?X . 3)) ((?X . 4)))", Solve("((p 1) (p 2) (p 3) (p 4))", "((p ?x) (eval (> ?x 2)))")); // eval-filter
    }

    [Fact] public void SortBy_DefaultAscending_AndCustomPredicate()
    {
        const string s = "((dist a 3) (dist b 1) (dist c 2) (dist d 1))";
        // Unsorted order is A B C D (sort-by-none); B and D tie on 1 and keep that order in both directions
        // (SBCL's list SORT is a stable merge sort).
        Assert.Equal("(((?X . A) (?D . 3)) ((?X . B) (?D . 1)) ((?X . C) (?D . 2)) ((?X . D) (?D . 1)))",
            Solve(s, "(dist ?x ?d)"));                                                 // sort-by-none
        Assert.Equal("(((?X . B) (?D . 1)) ((?X . D) (?D . 1)) ((?X . C) (?D . 2)) ((?X . A) (?D . 3)))",
            Solve(s, "(:sort-by ?d (dist ?x ?d))"));                                   // sort-by-asc
        Assert.Equal("(((?X . A) (?D . 3)) ((?X . C) (?D . 2)) ((?X . B) (?D . 1)) ((?X . D) (?D . 1)))",
            Solve(s, "(:sort-by ?d #'> (dist ?x ?d))"));                               // sort-by-desc
        Assert.Equal("(((?X . A) (?D . -3)) ((?X . C) (?D . 2)) ((?X . B) (?D . 1)) ((?X . D) (?D . -1)))",
            Solve("((dist a -3) (dist b 1) (dist c 2) (dist d -1))", "(:sort-by (* ?d ?d) #'> ((dist ?x ?d)))")); // sort-by-expr
        Assert.Equal("NIL", Solve("((p a))", "(:sort-by ?d (dist ?x ?d))"));          // sort-by-empty
        // One satisfier: SORT never calls the key, so (car 3) is not evaluated.
        Assert.Equal("(((?X . A) (?D . 3)))", Solve("((dist a 3))", "(:sort-by (car ?d) (dist ?x ?d))")); // sort-by-single
    }

    [Fact] public void First_JustOne()
    {
        Assert.Equal("(((?X . C)))", Solve("((p a) (p b) (p c))", "(:first (p ?x))"));                     // first
        Assert.Equal("(((?X . B)))", Solve("((p a) (p b) (p c) (q a) (q b))", "(:first (p ?x) (q ?x))"));  // first-conj
        Assert.Equal("NIL", Solve("((p a))", "(:first (q ?x))"));                                          // first-none
    }

    [Fact] public void Random_PicksOneAnswer()
    {
        // SBCL returns ONE satisfier chosen with (random n) (random: (((?X . B)))), not a permutation. The pick
        // cannot match Lisp's generator, so assert only that it is one of the full answer set.
        var all = Solve("((p a) (p b) (p c))", "(p ?x)");
        Assert.Equal("(((?X . A)) ((?X . B)) ((?X . C)))", all);
        var picked = Prover().FindSatisfiers(R("(:random (p ?x))"), State("((p a) (p b) (p c))"), Bindings.Empty, false);
        Assert.Single(picked);
        Assert.Contains(Show(picked)[1..^1], all);
        // Fixed seed until PlanOptions.RandomSeed (Task 15): two fresh provers pick the same answer.
        Assert.Equal(Show(picked), Solve("((p a) (p b) (p c))", "(:random (p ?x))"));
        Assert.Equal("NIL", Solve("((p a))", "(:random (q ?x))"));                    // random-empty
    }

    [Fact] public void Enforce_Throws()
    {
        // Error arguments are not evaluated: (apply #'error error-args) after substitution (theorem-prover.lisp:620).
        var ex = Assert.Throws<ShopEvaluationException>(() =>
            Solve("((p a))", "(enforce (q ?x) \"no q for ~a and ~s\" foo \"bar\")"));
        Assert.Equal("no q for FOO and \"bar\"", ex.Message);                         // enforce-fail
        ex = Assert.Throws<ShopEvaluationException>(() =>
            Solve("((r b))", "((r ?y) (enforce (q ?y) \"no q for ~a\" ?y))"));
        Assert.Equal("no q for B", ex.Message);                                       // enforce-subst
    }

    [Fact] public void Enforce_Succeeds_IncorporatesAnswers() =>
        Assert.Equal("(((?X . B)) ((?X . A)))", Solve("((p a) (p b))", "(enforce (p ?x) \"no p\")")); // enforce-ok

    [Fact] public void External_FallsBackToProver()
    {
        // No external access in the port: always the Lisp fallback (find-satisfiers on the arguments).
        Assert.Equal("(((?X . B)) ((?X . A)))", Solve("((p a) (p b))", "(:external (p ?x))"));             // external
        Assert.Equal("(((?X . B)))", Solve("((p a) (p b) (q b))", "((:external (p ?x)) (q ?x))"));          // external-conj
    }
}
