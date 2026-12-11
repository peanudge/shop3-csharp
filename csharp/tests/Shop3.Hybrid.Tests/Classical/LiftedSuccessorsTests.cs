using Shop3.Evaluation;
using Shop3.Proving;
using Shop3.Hybrid.Classical;
using Shop3.Planning;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Which actions apply in a search state, and where does each lead? Successors are proved lifted against the state,
/// applied with the planner's own operator application, and recorded as the change to the dynamic atoms.
/// </summary>
public class LiftedSuccessorsTests
{
    const string Lights = """
        (defdomain light
          ((:action turn-on
             :parameters (?l)
             :precondition (and (lamp ?l) (off ?l))
             :effect (and (not (off ?l)) (on ?l)))
           (:action repair
             :parameters (?l)
             :precondition (and (lamp ?l) (broken ?l))
             :effect (and (not (broken ?l)) (off ?l)))))
        """;

    sealed record Run(GrounderTests.Setup Setup, LiftedSuccessors Successors, MixedState Start,
        IReadOnlyList<Successor> Expanded);

    static LiftedSuccessors Make(GrounderTests.Setup s, MixedState start, bool indexedJoin = true) =>
        new(s.Domain, Grounder.Compile(s.Domain, s.Statics), s.Statics, s.Prover, start, indexedJoin: indexedJoin);

    static Run Expand(string domain, string state, bool indexedJoin = true)
    {
        var s = GrounderTests.Load(domain);
        var start = GrounderTests.State(state);
        var successors = Make(s, start, indexedJoin);
        var working = successors.Materialize(successors.Start);
        return new Run(s, successors, start, successors.Expand(successors.Start, working));
    }

    static List<string> Heads(Run r) => r.Expanded.Select(e => SExprPrinter.Prin1(e.Head)).ToList();

    static List<string> Sorted(IEnumerable<object> atoms) =>
        atoms.Select(a => SExprPrinter.Prin1(a)).Order(StringComparer.Ordinal).ToList();

    static List<string> DynamicAfter(LiftedSuccessors successors, GrounderTests.Setup s, SearchState next) =>
        Sorted(GrounderTests.DynamicAtoms(s, successors.Materialize(next)));

    /// <summary>The planner's dynamic atoms after applying <paramref name="head"/> to a copy of <paramref name="state"/>, or null.</summary>
    static List<string>? Planner(GrounderTests.Setup s, MixedState state, object head)
    {
        var copy = new MixedState(state.Atoms());
        var op = s.Domain.Operators[(Symbol)((Cons)head).Car];
        return OperatorApplication.Apply(s.Prover, copy, head, op, null, ProtectionList.Empty) is null
            ? null : Sorted(GrounderTests.DynamicAtoms(s, copy));
    }

    [Fact]
    public void Added_AreTheIdsTheChildHasAndTheParentLacks()
    {
        var r = Expand(Lights, "((lamp lamp1) (lamp lamp2) (off lamp1) (broken lamp2))");
        Assert.NotEmpty(r.Expanded);
        foreach (var e in r.Expanded)
            Assert.Equal(e.Next.Ids.Except(r.Successors.Start.Ids).Order(), e.Added.Order());
    }

    [Fact]
    public void Expand_OnlyApplicableActions_InDefinitionThenSatisfierOrder()
        => Assert.Equal(["(!TURN-ON L1)", "(!REPAIR L2)"], Heads(Expand(Lights, "((lamp l1) (lamp l2) (off l1) (broken l2))")));

    [Fact]
    public void Expand_NextStateEqualsOperatorApplication()
    {
        const string domain = """
            (defdomain d
              ((:action move
                 :parameters (?r ?from ?to)
                 :precondition (and (robot ?r) (at ?r ?from) (connected ?from ?to))
                 :effect (and (not (at ?r ?from)) (at ?r ?to)))
               (:action leave
                 :parameters (?r ?l)
                 :precondition (and (robot ?r) (at ?r ?l) (exit ?l))
                 :effect (and (forall (?x - robot) (not (at ?x ?l))) (gone ?r)))))
            """;
        var r = Expand(domain, "((robot r1) (robot r2) (at r1 a) (at r2 b) (at r2 c) (connected a b) (connected b c) (exit b) (exit c))");
        Assert.Equal(["(!LEAVE R2 B)", "(!LEAVE R2 C)", "(!MOVE R1 A B)", "(!MOVE R2 B C)"], Heads(r).Order(StringComparer.Ordinal));
        foreach (var (head, next) in r.Expanded)
            Assert.Equal(Planner(r.Setup, r.Start, head), DynamicAfter(r.Successors, r.Setup, next));
    }

    [Fact]
    public void Expand_NegativePrecondition_RespectedLikePlanner()
    {
        var r = Expand("""
            (defdomain d
              ((:action turn-on
                 :parameters (?l)
                 :precondition (and (lamp ?l) (not (on ?l)))
                 :effect (on ?l))))
            """, "((lamp l1) (lamp l2) (on l1))");
        Assert.Equal(["(!TURN-ON L2)"], Heads(r));
    }

    const string Doors = """
        (defdomain d
          ((:action leave
             :parameters (?r)
             :precondition (and (room ?r) (forall (?d - door) (closed ?d)))
             :effect (left ?r))))
        """;

    [Fact]
    public void Expand_ForallPrecondition_RespectedLikePlanner()
    {
        Assert.Equal(["(!LEAVE K)"], Heads(Expand(Doors, "((room k) (door d1) (door d2) (closed d1) (closed d2))")));
        Assert.Empty(Heads(Expand(Doors, "((room k) (door d1) (door d2) (closed d1))")));
    }

    [Fact]
    public void Expand_ForallEffect_AppliedLikePlanner()
    {
        var r = Expand("""
            (defdomain d
              ((:action switch-all
                 :parameters (?s)
                 :precondition (and (switch ?s) (ready ?s))
                 :effect (and (not (ready ?s)) (forall (?l - lamp) (on ?l))))))
            """, "((switch s) (ready s) (lamp l1) (lamp l2) (on l1))");
        var (head, next) = Assert.Single(r.Expanded);
        Assert.Equal(["(ON L1)", "(ON L2)"], DynamicAfter(r.Successors, r.Setup, next));
        Assert.Equal(Planner(r.Setup, r.Start, head), DynamicAfter(r.Successors, r.Setup, next));
    }

    [Fact]
    public void Expand_OrPrecondition_SameHeadOnce()
    {
        var r = Expand("""
            (defdomain d
              ((:action go
                 :parameters (?x)
                 :precondition (and (thing ?x) (or (a ?x) (b ?x)))
                 :effect (and (not (a ?x)) (not (b ?x)) (done ?x)))))
            """, "((thing x) (thing y) (a x) (b x) (b y))");
        Assert.Equal(["(!GO X)", "(!GO Y)"], Heads(r).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Expand_RandomSmallDomains_MatchBruteForce()
    {
        var s = GrounderTests.Load(GrounderTests.RichDelivery);
        var random = new Random(20261211);
        const int WalkSteps = 3;
        int compared = 0, walked = 0;
        for (int i = 0; i < 50; i++)
        {
            var start = GrounderTests.RandomSmallState(random);
            var successors = Make(s, start);
            var node = successors.Start;
            for (int step = 0; ; step++)
            {
                var state = successors.Materialize(node);
                var expected = new HashSet<string>(StringComparer.Ordinal);
                foreach (var head in GrounderTests.AllHeads(s.Domain, state))
                    if (Planner(s, state, head) is { } atoms)
                        expected.Add(SExprPrinter.Prin1(head) + " => " + string.Join(" ", atoms));

                var working = successors.Materialize(node);
                var expanded = successors.Expand(node, working);
                var actual = expanded
                    .Select(e => SExprPrinter.Prin1(e.Head) + " => " + string.Join(" ", DynamicAfter(successors, s, e.Next)))
                    .ToList();
                Assert.Equal(actual.Count, actual.Distinct().Count());
                Assert.True(expected.SetEquals(actual),
                    $"expected\n  {string.Join("\n  ", expected.Order())}\nbut got\n  {string.Join("\n  ", actual.Order())}");
                compared += actual.Count;
                if (step == WalkSteps || expanded.Count == 0) break;
                node = expanded[random.Next(expanded.Count)].Next;
                walked++;
            }
        }
        Assert.True(walked >= 140, $"only {walked} walk steps taken");
        Assert.True(compared > 1000, $"only {compared} successors compared");
    }

    [Fact]
    public void Load_ExpandsLikeMaterialize_SameSuccessorsInTheSameOrder()
    {
        // Load reuses one working state across nodes; walking from node to node, each node's successors and their
        // order must be exactly those of a freshly materialized state.
        var s = GrounderTests.Load(GrounderTests.RichDelivery);
        var random = new Random(20261212);
        int compared = 0;
        for (int i = 0; i < 30; i++)
        {
            var successors = Make(s, GrounderTests.RandomSmallState(random));
            var node = successors.Start;
            for (int step = 0; step < 6; step++)
            {
                var expected = successors.Expand(node, successors.Materialize(node));
                var loaded = successors.Load(node);
                Assert.Equal(Sorted(successors.Materialize(node).Atoms()), Sorted(loaded.Atoms()));
                var actual = successors.Expand(node, loaded);
                Assert.Equal(expected.Select(e => SExprPrinter.Prin1(e.Head)), actual.Select(e => SExprPrinter.Prin1(e.Head)));
                Assert.Equal(expected.Select(e => e.Next), actual.Select(e => e.Next));
                compared += actual.Count;
                if (actual.Count == 0) break;
                node = actual[random.Next(actual.Count)].Next;
            }
        }
        Assert.True(compared > 500, $"only {compared} successors compared");
    }

    /// <summary>
    /// The heads in the order the prover gives for each action's join-ordered conjunctions, applicable ones
    /// only, each once: the order Expand must produce.
    /// </summary>
    static List<string> ProverOrder(GrounderTests.Setup s, MixedState state, JoinStats stats)
    {
        var heads = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var op in Grounder.Compile(s.Domain, s.Statics))
            foreach (var c in op.Dnf)
                foreach (var b in Grounder.Satisfiers(s.Prover, JoinOrder.Order(c.Positive, s.Statics, stats), state))
                {
                    var head = Shop3.Unification.Unifier.Substitute(op.Head, b);
                    var text = SExprPrinter.Prin1(head);
                    if (seen.Add(text) && Planner(s, state, head) is not null) heads.Add(text);
                }
        return heads;
    }

    [Fact]
    public void Expand_IndexedJoin_SameHeadsAsTheProver_InAFixedOrder()
    {
        // ADR-033: the indexed join finds exactly the heads the prover finds, in its own order, and the same order
        // again for the same node, whatever the working state went through.
        var s = GrounderTests.Load(GrounderTests.RichDelivery);
        var random = new Random(20261213);
        int compared = 0;
        for (int i = 0; i < 30; i++)
        {
            var start = GrounderTests.RandomSmallState(random);
            var successors = Make(s, start);
            var stats = JoinStats.Of(start);
            var node = successors.Start;
            for (int step = 0; step < 6; step++)
            {
                var expected = ProverOrder(s, successors.Materialize(node), stats);
                var actual = successors.Expand(node, successors.Load(node)).Select(e => SExprPrinter.Prin1(e.Head)).ToList();
                Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
                var again = successors.Expand(node, successors.Materialize(node)).Select(e => SExprPrinter.Prin1(e.Head));
                Assert.Equal(actual, again);
                compared += actual.Count;
                if (actual.Count == 0) break;
                var next = successors.Expand(node, successors.Load(node));
                node = next[random.Next(next.Count)].Next;
            }
        }
        Assert.True(compared > 500, $"only {compared} successors compared");
    }

    [Fact]
    public void Expand_IndexedJoin_PickLab_SameHeadsAsTheProver()
    {
        // The issue-24 shape: !pick's dynamic atoms share no variable, and every type pair is static.
        var lib = new Shop3Library();
        var domain = PickLab.BuildDomain();
        lib.AddDomain(domain);
        var problem = PickLab.BuildProblem(4, 6, 12, [(12, PickLab.Nest(4, 2))]);
        var statics = StaticAnalysis.Of(domain);
        var prover = new TheoremProver(domain, new Evaluator(lib.Functions));
        var start = new MixedState([.. problem.State]);
        var indexed = new LiftedSuccessors(domain, Grounder.Compile(domain, statics), statics, prover, start);
        var proved = new LiftedSuccessors(domain, Grounder.Compile(domain, statics), statics, prover, start, indexedJoin: false);
        // Each keeps its own atom ids, so each walks its own nodes, following the same head.
        SearchState x = indexed.Start, y = proved.Start;
        for (int step = 0; step < 8; step++)
        {
            var a = indexed.Expand(x, indexed.Load(x));
            var b = proved.Expand(y, proved.Load(y));
            Assert.NotEmpty(a);
            var heads = a.Select(e => SExprPrinter.Prin1(e.Head)).Order(StringComparer.Ordinal).ToList();
            Assert.Equal(b.Select(e => SExprPrinter.Prin1(e.Head)).Order(StringComparer.Ordinal), heads);
            var chosen = heads[(step * 7 + 3) % heads.Count];
            x = a.Single(e => SExprPrinter.Prin1(e.Head) == chosen).Next;
            y = b.Single(e => SExprPrinter.Prin1(e.Head) == chosen).Next;
        }
    }

    [Fact]
    public void Expand_ProverJoin_HeadOrder_IsTheProversOrderForEachConjunction()
    {
        // Walking with the reused working state (Load), each node's heads come in exactly the prover's order for the
        // action's join-ordered conjunctions, as proved on a freshly materialized state: the order of a conjunction
        // that stays on the prover (indexedJoin: false makes every conjunction one).
        var s = GrounderTests.Load(GrounderTests.RichDelivery);
        var random = new Random(20261213);
        int compared = 0;
        for (int i = 0; i < 30; i++)
        {
            var start = GrounderTests.RandomSmallState(random);
            var successors = Make(s, start, indexedJoin: false);
            // The successors chose their join order from the start state's fact counts (ADR-030).
            var stats = JoinStats.Of(start);
            var node = successors.Start;
            for (int step = 0; step < 6; step++)
            {
                var expected = ProverOrder(s, successors.Materialize(node), stats);
                var actual = successors.Expand(node, successors.Load(node));
                Assert.Equal(expected, actual.Select(e => SExprPrinter.Prin1(e.Head)));
                compared += actual.Count;
                if (actual.Count == 0) break;
                node = actual[random.Next(actual.Count)].Next;
            }
        }
        Assert.True(compared > 500, $"only {compared} successors compared");
    }

    [Fact]
    public void Expand_IndexedJoin_CandidateOrder_IsTheNodesAtomOrder()
    {
        // The index lists a node's dynamic atoms in id order (the order the start state lists them: here x3 first),
        // whatever an earlier application did to the working state.
        var r = Expand("""
            (defdomain d
              ((:action cut
                 :parameters (?x)
                 :precondition (and (p ?x) (first ?x))
                 :effect (not (p ?x)))
               (:action mark
                 :parameters (?x)
                 :precondition (p ?x)
                 :effect (done ?x))))
            """, "((first x3) (p x1) (p x2) (p x3))");
        var listed = r.Start.Atoms().Select(a => SExprPrinter.Prin1(a)).Where(a => a.StartsWith("(P ")).Select(a => "(!MARK " + a[3..]);
        Assert.Equal(["(!CUT X3)", .. listed], Heads(r));
        Assert.Equal(["(!CUT X3)", "(!MARK X3)", "(!MARK X2)", "(!MARK X1)"], Heads(r));
    }

    [Fact]
    public void Expand_ProverJoin_CandidateOrder_IsTheNodesNotReshuffledByEarlierApplications()
    {
        // Undoing CUT's delete of (p x3) puts it back at the front of P's list; MARK must still see the node's order.
        var r = Expand(indexedJoin: false, domain: """
            (defdomain d
              ((:action cut
                 :parameters (?x)
                 :precondition (and (p ?x) (first ?x))
                 :effect (not (p ?x)))
               (:action mark
                 :parameters (?x)
                 :precondition (p ?x)
                 :effect (done ?x))))
            """, state: "((first x3) (p x1) (p x2) (p x3))");
        var fresh = r.Successors.Materialize(r.Successors.Start);
        var expected = Grounder.Satisfiers(r.Setup.Prover, [SExprReader.ReadOne("(p ?x)")], fresh)
            .Select(b => "(!MARK " + SExprPrinter.Prin1(Shop3.Unification.Unifier.Substitute(Symbol.Intern("?X"), b)) + ")")
            .ToList();
        Assert.Equal(["(!CUT X3)", .. expected], Heads(r));
    }

    [Fact]
    public void Expand_RestoresWorkingState()
    {
        var s = GrounderTests.Load(GrounderTests.RichDelivery);
        var successors = Make(s, GrounderTests.RandomSmallState(new Random(7)));
        var working = successors.Materialize(successors.Start);
        // Undoing a delete puts the atom back at the front of its predicate's list (MixedState), so compare as sets.
        var before = Sorted(working.Atoms());
        Assert.NotEmpty(successors.Expand(successors.Start, working));
        Assert.Equal(before, Sorted(working.Atoms()));
    }

    [Fact]
    public void CheckAtomLimit_Throws()
    {
        var r = Expand(Lights, "((lamp l1) (lamp l2) (off l1) (broken l2))");
        Assert.Throws<ClassicalSolverException>(() => r.Successors.CheckAtomLimit(new ClassicalLimits { MaxDynamicAtoms = 1 }));
        r.Successors.CheckAtomLimit(ClassicalLimits.Default);
    }
}
