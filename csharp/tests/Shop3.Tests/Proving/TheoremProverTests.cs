using Shop3.Evaluation;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Proving;

// Every expected answer list below was observed by running the same query through
// shop3.theorem-prover:find-satisfiers in SBCL against a :mixed state (oracle script: theorem-prover-oracle.lisp next to this file).
// Answers are printed as Lisp prints FIND-SATISFIERS results: one (VAR . VAL) list per answer.
public class TheoremProverTests
{
    const string Empty = "(defdomain (tp-empty) ())";
    const string Cut = "(defdomain (tp-cut) ((:- (g ?x) b1 ((p ?x)) b2 ((q ?x)))))";
    const string Multi = "(defdomain (tp-multi) ((:- (g ?x) ((p ?x))) (:- (g ?x) ((q ?x)))))";
    const string Nested = "(defdomain (tp-nested) ((:- (o ?x) o1 ((g ?x)) o2 ((r ?x))) (:- (g ?x) ((p ?x)))))";
    const string Mix = "(defdomain (tp-mix) ((:- (p ?x) ((q ?x)))))";

    static TheoremProver Prover(string domainText)
    {
        var lib = new Shop3Library();
        lib.LoadText(domainText);
        var name = ((Symbol)((Cons)((Cons)((Cons)R(domainText)).Cdr).Car).Car).Name;
        return new TheoremProver(lib.GetDomain(name), new Evaluator(lib.Functions));
    }

    static MixedState State(string atoms) => new(Lisp.Iterate(R(atoms)));

    static string Show(IReadOnlyList<Bindings> answers) =>
        answers.Count == 0 ? "NIL"
        : "(" + string.Join(" ", answers.Select(b =>
            b.IsEmpty ? "NIL" : "(" + string.Join(" ", b.Pairs.Select(p => $"({SExprPrinter.Prin1(p.Item1)} . {SExprPrinter.Prin1(p.Item2)})")) + ")")) + ")";

    static string Solve(string domain, string atoms, string goal, bool justOne = false) =>
        Show(Prover(domain).FindSatisfiers(R(goal), State(atoms), Bindings.Empty, justOne));

    [Fact] public void Atom_AllAnswers_InStateOrder()
    {
        // Candidates come back most-recent-first (C B A); each new answer is unioned in front (theorem-prover.lisp:902).
        Assert.Equal("(((?X . A)) ((?X . B)) ((?X . C)))", Solve(Empty, "((p a) (p b) (p c))", "(p ?x)"));
        Assert.Equal("(((?X . A)) ((?X . B)) ((?X . C)))", Solve(Empty, "((p a) (p b) (p c))", "((p ?x))"));
    }

    [Fact] public void Atom_Ground_TrueFalse()
    {
        Assert.Equal("(NIL)", Solve(Empty, "((p a))", "(p a)"));
        Assert.Equal("NIL", Solve(Empty, "((p a))", "(p b)"));
    }

    [Fact] public void NilGoal_OneEmptyAnswer() => Assert.Equal("(NIL)", Solve(Empty, "((p a))", "nil"));

    [Fact] public void And_Joins()
    {
        const string s = "((p a) (p b) (p c) (q b) (q c) (q d))";
        // Explicit AND: inner find-satisfiers gives (B C), incorporate-unifiers unions new-first (:500) -> (C B).
        Assert.Equal("(((?X . C)) ((?X . B)))", Solve(Empty, s, "(and (p ?x) (q ?x))"));
        // Implicit conjunction (goal list) has no extra union layer.
        Assert.Equal("(((?X . B)) ((?X . C)))", Solve(Empty, s, "((p ?x) (q ?x))"));
        Assert.Equal("(((?X . B) (?Y . 2)) ((?X . B) (?Y . 1)) ((?X . A) (?Y . 2)) ((?X . A) (?Y . 1)))",
            Solve(Empty, "((p a) (p b) (q 1) (q 2))", "(and (p ?x) (q ?y))"));
    }

    [Fact] public void Answers_InVariableOccurrenceOrder() =>
        Assert.Equal("(((?X . A) (?Y . 1) (?Z . Z)))", Solve(Empty, "((p a 1) (q 1 z))", "((p ?x ?y) (q ?y ?z))"));

    [Fact] public void UnboundVariable_BoundToItself() =>
        Assert.Equal("(((?X . A) (?Y . ?Y)))", Solve(Empty, "((p a))", "(or (p ?x) (q ?y))"));

    [Fact] public void Or_UnionOrder()
    {
        // p: (A B), each unioned new-first -> (B A); r: B is a duplicate, C goes in front -> (C B A) (:674 -> :951).
        Assert.Equal("(((?X . C)) ((?X . B)) ((?X . A)))", Solve(Empty, "((p a) (p b) (r b) (r c))", "(or (p ?x) (r ?x))"));
        Assert.Equal("(((?X . C)) ((?X . B)) ((?X . A)))",
            Solve(Empty, "((p a) (p b) (r b) (r c) (s a) (s b) (s c))", "((or (p ?x) (r ?x)) (s ?x))"));
        // Ground disjuncts: both give the empty answer; EQUAL dedupe leaves one.
        Assert.Equal("(NIL)", Solve(Empty, "((p a) (q b))", "(or (p a) (q b))"));
    }

    [Fact] public void Not_NegationAsFailure_NoBindings()
    {
        Assert.Equal("(((?X . A)))", Solve(Empty, "((p a) (q b))", "(and (p ?x) (not (q ?x)))"));
        Assert.Equal("NIL", Solve(Empty, "((p a) (q a))", "(and (p ?x) (not (q ?x)))"));
        // Unbound variable inside NOT: (q ?y) is satisfiable, so the negation fails; nothing is bound.
        Assert.Equal("NIL", Solve(Empty, "((p a) (q b))", "(not (q ?y))"));
    }

    [Fact] public void Not_WrongArity_Throws()
    {
        var ex = Assert.Throws<IncorrectArityException>(() => Solve(Empty, "((p a))", "(not (p a) (p b))"));
        Assert.Equal("Operator NOT takes 1 arguments. Used incorrectly in (NOT (P A) (P B)).", ex.Message);
    }

    [Fact] public void Imply_NonGroundAntecedent_Throws()
    {
        // Lisp signals NON-GROUND-ERROR (theorem-prover.lisp:633-634).
        var ex = Assert.Throws<NonGroundException>(() => Solve(Empty, "((p a) (q a))", "(imply (p ?x) (q ?x))"));
        Assert.Equal("Variable ?X is not ground in (P ?X), but must be.", ex.Message);
        Assert.Equal("?X", ex.Variable.Name);
    }

    [Fact] public void Imply_Ground()
    {
        Assert.Equal("(NIL)", Solve(Empty, "((p a) (q a))", "(imply (p a) (q a))"));
        Assert.Equal("NIL", Solve(Empty, "((p a))", "(imply (p a) (q a))"));
        Assert.Equal("(((?Y . ?Y)) ((?Y . B)))", Solve(Empty, "((q b))", "(imply (p a) (q ?y))"));
        Assert.Equal("(((?Y . B)) ((?Y . C)))", Solve(Empty, "((p a) (q b) (q c))", "(imply (p a) (q ?y))"));
    }

    [Fact] public void Axiom_BranchCut()
    {
        // b1 succeeds -> answer returned, b2 never tried.
        Assert.Equal("(((?X . A)))", Solve(Cut, "((p a) (q b))", "(g ?x)"));
        // b1 matched (cut passed) but the rest of the conjunction failed: committed, so b2 is not tried.
        Assert.Equal("NIL", Solve(Cut, "((p a) (q b))", "((g ?x) (q ?x))"));
        // b1 fails before its cut: b2 is tried.
        Assert.Equal("(((?X . B)))", Solve(Cut, "((q b))", "(g ?x)"));
    }

    [Fact] public void Axiom_OuterCut_CommitsInnermostActiveAxiom()
    {
        // Lisp quirk: the outer axiom's %cut% runs inside the inner axiom's handler-bind, so it marks the INNER
        // axiom committed; the outer one then tries o2 and succeeds.
        Assert.Equal("(((?X . B)))", Solve(Nested, "((p a) (r b) (s b))", "((o ?x) (s ?x))"));
    }

    [Fact] public void Axiom_MultipleDefinitions_UnionedLaterFirst()
    {
        // g1 gives (A B), g2 gives (B C); do-conjunct-from-axioms unions the later axiom's answers first (:924).
        Assert.Equal("(((?X . B)) ((?X . C)) ((?X . A)))", Solve(Multi, "((p a) (p b) (q b) (q c))", "(g ?x)"));
    }

    [Fact] public void AtomsBeforeAxioms()
    {
        // Facts (A B) first, then axiom answers not already present (:863).
        Assert.Equal("(((?X . A)) ((?X . B)) ((?X . C)))", Solve(Mix, "((p a) (p b) (q b) (q c))", "(p ?x)"));
    }

    [Fact] public void EmptyConjunction_Succeeds() =>
        Assert.Equal("(((?X . A)))", Solve(Empty, "((p a))", "((p ?x) (and))"));

    [Fact] public void JustOne_ReturnsFirst()
    {
        Assert.Equal("(((?X . C)))", Solve(Empty, "((p a) (p b) (p c))", "(p ?x)", justOne: true));
        Assert.Equal("(((?X . B)))", Solve(Empty, "((p a) (p b) (p c) (q b) (q c) (q d))", "(and (p ?x) (q ?x))", justOne: true));
        Assert.Equal("(((?X . B)))", Solve(Multi, "((p a) (p b) (q b) (q c))", "(g ?x)", justOne: true));
    }

    [Fact] public void InitialBindings_SubstitutedIntoGoal()
    {
        // Same as SBCL (find-satisfiers '(and (p b) (q ?y)) ...): the answer covers the substituted goal's variables.
        var initial = Bindings.Empty.Bind(Symbol.Intern("?X"), Symbol.Intern("B"));
        var answers = Prover(Empty).FindSatisfiers(R("(and (p ?x) (q ?y))"), State("((p a) (p b) (q 1) (q 2))"), initial, false);
        Assert.Equal("(((?Y . 2)) ((?Y . 1)))", Show(answers));
    }

    [Fact] public void Inferences_Counted()
    {
        var p = Prover(Empty);
        p.FindSatisfiers(R("(p ?x)"), State("((p a))"), Bindings.Empty, false);
        Assert.True(p.Inferences > 0);
    }

    [Fact] public void ShopUnion_AThenNewMembersOfB()
    {
        object S(string v) => Symbol.Intern(v);
        var u = ShopUnion.Union([S("A"), S("B")], [S("B"), S("C"), S("C")], Lisp.Equal);
        // Duplicates inside b are kept: membership is tested against a only (unify.lisp:130).
        Assert.Equal(["A", "B", "C", "C"], u.Select(x => ((Symbol)x).Name));
    }

    // ADR-020: the hashed union gives the same list, in the same order, as the scan, also past the linear-scan size.
    [Theory]
    [InlineData(3)]
    [InlineData(40)]
    public void ShopUnionEqual_SameAsScan(int size)
    {
        object V(int i) => (i % 5) switch
        {
            0 => R($"(p a{i % 7} {i % 3})"),
            1 => $"s{i % 9}",
            2 => (long)(i % 11),
            3 => (double)(i % 4),
            _ => Symbol.Intern($"X{i % 6}"),
        };
        var s1 = Enumerable.Range(0, size).Select(V).ToList();
        var s2 = Enumerable.Range(size / 2, size * 2).Select(V).Append(1).Append(R("(p a1 1)")).ToList();
        var expected = ShopUnion.Union(s1, s2, Lisp.Equal);
        var actual = ShopUnion.UnionEqual(s1, s2);
        Assert.Equal(expected.Count, actual.Count);
        for (int i = 0; i < expected.Count; i++) Assert.Same(expected[i], actual[i]);
    }

    [Fact] public void ShopUnionEqual_IntIsLong_DoubleIsNotLong()
    {
        var s1 = Enumerable.Range(0, 20).Select(i => (object)(long)i).ToList();
        var u = ShopUnion.UnionEqual(s1, [5, 5.0, (long)25]);
        // A boxed int 5 is the integer 5 (dropped); 5.0 is not EQL to 5 (kept).
        Assert.Equal(22, u.Count);
        Assert.Equal(5.0, u[20]);
        Assert.Equal(25L, u[21]);
    }

    // ADR-020: the accumulator gives what repeated acc = shop-union(batch, acc) gives, duplicates in batches included.
    [Fact] public void UnionAccumulator_SameAsRepeatedUnion()
    {
        var rng = new Random(7);
        for (int round = 0; round < 50; round++)
        {
            var acc = new UnionAccumulator();
            List<object> expected = [];
            int batchCount = rng.Next(0, 12);
            for (int b = 0; b < batchCount; b++)
            {
                var batch = Enumerable.Range(0, rng.Next(0, 15))
                    .Select(_ => rng.Next(3) == 0 ? R($"(p {rng.Next(6)})") : (object)(long)rng.Next(10)).ToList();
                acc.Add(batch);
                expected = ShopUnion.Union(batch, expected, Lisp.Equal);
            }
            var actual = acc.ToList();
            Assert.Equal(expected.Count, actual.Count);
            for (int i = 0; i < expected.Count; i++) Assert.Same(expected[i], actual[i]);
        }
    }
}
