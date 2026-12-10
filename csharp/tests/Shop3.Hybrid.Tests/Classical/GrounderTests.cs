using Shop3.Evaluation;
using Shop3.Hybrid.Classical;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Which ground actions can ever happen from this state? Static predicates act as types; a delete-relaxed fixpoint
/// decides which instances exist, and each one's effect must match the planner's own operator application.
/// </summary>
public class GrounderTests
{
    internal const string Delivery = """
        (defdomain delivery
          ((:operator (!move ?r ?from ?to) ((robot ?r) (at ?r ?from) (connected ?from ?to)) ((at ?r ?from)) ((at ?r ?to)))
           (:operator (!pick ?r ?p ?l) ((robot ?r) (at ?r ?l) (at ?p ?l) (package ?p) (not (holding ?r ?p))) ((at ?p ?l)) ((holding ?r ?p)))))
        """;

    internal const string DeliveryState = "((robot r1) (package p1) (at r1 a) (at p1 b) (connected a b) (connected b c))";

    /// <summary>
    /// Delivery plus constructs whose semantics are easy to get wrong: OR, EXISTS, a static negative, a FORALL effect
    /// over a static bound, and a precondition variable outside the head that changes the effects (ambiguous heads).
    /// </summary>
    const string RichDelivery = """
        (defdomain delivery
          ((:operator (!move ?r ?from ?to) ((robot ?r) (at ?r ?from) (connected ?from ?to)) ((at ?r ?from)) ((at ?r ?to)))
           (:operator (!pick ?r ?p ?l) ((robot ?r) (at ?r ?l) (at ?p ?l) (package ?p) (not (holding ?r ?p))) ((at ?p ?l)) ((holding ?r ?p)))
           (:operator (!drop ?r ?p) ((robot ?r) (holding ?r ?p) (exists (?l) ((at ?r ?l)))) ((holding ?r ?p)) ((dropped ?p)))
           (:operator (!place ?p ?l) ((package ?p) (or (dropped ?p) (at ?p ?l)) (place ?l) (not (connected ?l ?l))) ((dropped ?p)) ((at ?p ?l)))
           (:operator (!unload-all ?r ?l) ((robot ?r) (at ?r ?l))
             ((forall (?p) ((package ?p)) ((holding ?r ?p))))
             ((forall (?p) ((package ?p)) ((at ?p ?l)))))
           (:operator (!wander ?r) ((robot ?r) (at ?r ?from) (connected ?from ?to)) ((at ?r ?from)) ((at ?r ?to)))))
        """;

    internal sealed record Setup(Domain Domain, StaticAnalysis Statics, TheoremProver Prover);

    internal static Setup Load(string text)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        var domain = lib.LastDomain!;
        return new Setup(domain, StaticAnalysis.Of(domain), new TheoremProver(domain, new Evaluator(lib.Functions)));
    }

    internal static MixedState State(string atoms) => new(Lisp.Iterate(SExprReader.ReadOne(atoms)).ToList());

    static Grounding? Ground(Setup s, MixedState state, out FallbackReason reason, IReadOnlySet<Symbol>? allowed = null) =>
        Grounder.TryGround(s.Domain, s.Statics, s.Prover, state, allowed, () => { }, out reason);

    internal static Grounding GroundOk(Setup s, MixedState state)
    {
        var g = Ground(s, state, out var reason);
        Assert.Equal(FallbackReason.None, reason);
        return Assert.IsType<Grounding>(g);
    }

    internal static int Id(Grounding g, string atom)
    {
        Assert.True(g.Atoms.TryGet(SExprReader.ReadOne(atom), out var id), $"no id for {atom}");
        return id;
    }

    [Fact]
    public void GroundsOnlyReachableTypedActions()
    {
        var s = Load(Delivery);
        var g = GroundOk(s, State(DeliveryState));
        Assert.Equal(["(!MOVE R1 A B)", "(!MOVE R1 B C)", "(!PICK R1 P1 B)"],
            g.Actions.Select(a => SExprPrinter.Prin1(a.Head)).Order(StringComparer.Ordinal));
        foreach (var atom in new[] { "(robot r1)", "(connected a b)", "(package p1)" })
            Assert.False(g.Atoms.TryGet(SExprReader.ReadOne(atom), out _), atom);
        Assert.True(g.Closure.Contains(SExprReader.ReadOne("(at r1 c)")));
        Assert.True(g.Closure.Contains(SExprReader.ReadOne("(robot r1)")));
    }

    [Fact]
    public void NegativePrecondition_BecomesNegIds()
    {
        var s = Load(Delivery);
        var g = GroundOk(s, State(DeliveryState));
        var pick = Assert.Single(g.Actions, a => SExprPrinter.Prin1(a.Head) == "(!PICK R1 P1 B)");
        Assert.Equal([Id(g, "(holding r1 p1)")], pick.Neg);
        Assert.Equal([Id(g, "(at p1 b)"), Id(g, "(at r1 b)")], pick.Pre.Order());
        var move = g.Actions.First(a => SExprPrinter.Prin1(a.Head) == "(!MOVE R1 A B)");
        Assert.True(move.OperatorOrder < pick.OperatorOrder, "definition order: !move before !pick");
    }

    [Fact]
    public void DeleteBeforeAdd_SameAsOperatorApplication()
    {
        var s = Load(Delivery);
        var state = State(DeliveryState);
        var g = GroundOk(s, state);
        int compared = CompareWithOperatorApplication(s, g, state).Count;
        Assert.Equal(1, compared); // only (!move r1 a b) is applicable at the start
    }

    [Fact]
    public void RandomSmallDomains_MatchOperatorApplication()
    {
        var s = Load(RichDelivery);
        var random = new Random(20261210);
        string[] robots = ["r1", "r2"], packages = ["p1", "p2"], places = ["a", "b", "c", "d"];
        const int WalkSteps = 3;
        int compared = 0, walked = 0;
        for (int i = 0; i < 50; i++)
        {
            var atoms = new List<string>();
            atoms.AddRange(robots.Select(r => $"(robot {r})"));
            atoms.AddRange(packages.Select(p => $"(package {p})"));
            atoms.AddRange(places.Select(l => $"(place {l})"));
            foreach (var from in places)
                foreach (var to in places)
                    if (random.Next(3) == 0) atoms.Add($"(connected {from} {to})"); // self-loops included
            foreach (var r in robots) atoms.Add($"(at {r} {places[random.Next(places.Length)]})");
            foreach (var p in packages)
            {
                // Independent, so a package can be held and lying somewhere at once: (not (holding ...)) matters.
                if (random.Next(3) == 0) atoms.Add($"(holding {robots[random.Next(robots.Length)]} {p})");
                if (random.Next(3) == 0) atoms.Add($"(dropped {p})");
                if (random.Next(3) != 0) atoms.Add($"(at {p} {places[random.Next(places.Length)]})");
            }
            var state = State("(" + string.Join(" ", atoms) + ")");
            var g = GroundOk(s, state);
            // A short random walk inside the closure: the planner's state is kept in lockstep with the ground actions.
            for (int step = 0; ; step++)
            {
                var unambiguous = CompareWithOperatorApplication(s, g, state);
                compared += unambiguous.Count;
                if (step == WalkSteps || unambiguous.Count == 0) break;
                var a = unambiguous[random.Next(unambiguous.Count)];
                var op = s.Domain.Operators[(Symbol)((Cons)a.Head).Car];
                Assert.NotNull(OperatorApplication.Apply(s.Prover, state, a.Head, op, null, ProtectionList.Empty));
                walked++;
            }
        }
        Assert.True(walked >= 140, $"only {walked} walk steps taken");
        Assert.True(compared > 1500, $"only {compared} actions compared");
    }

    /// <summary>
    /// For every head the planner could be given, the planner applies it exactly when some ground action with that head
    /// is applicable, and for an unambiguous head the planner's resulting dynamic atoms equal (state − Del) ∪ Add.
    /// Returns the unambiguous applicable actions, which were compared.
    /// </summary>
    static List<GroundAction> CompareWithOperatorApplication(Setup s, Grounding g, MixedState state)
    {
        var dynamicNow = DynamicAtoms(s, state);
        var present = new HashSet<int>(dynamicNow.Select(a => g.Atoms.TryGet(a, out var id) ? id : -1));
        bool Applicable(GroundAction a) => a.Pre.All(present.Contains) && !a.Neg.Any(present.Contains);

        var compared = new List<GroundAction>();
        foreach (var group in g.Actions.GroupBy(a => SExprPrinter.Prin1(a.Head)))
        {
            var applicable = group.Where(Applicable).ToList();
            var head = group.First().Head;
            var op = s.Domain.Operators[(Symbol)((Cons)head).Car];
            var copy = new MixedState(state.Atoms());
            var applied = OperatorApplication.Apply(s.Prover, copy, head, op, null, ProtectionList.Empty);
            Assert.True((applied is not null) == (applicable.Count > 0), $"applicability differs for {group.Key}");
            if (applicable.Count == 0) continue;
            var effects = applicable.Select(a => EffectKey(a)).Distinct().ToList();
            if (effects.Count > 1) continue; // ambiguous: the planner takes its first satisfier

            var a = applicable[0];
            var expected = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in present.Where(id => id >= 0).Except(a.Del).Union(a.Add))
                expected.Add(SExprPrinter.Prin1(g.Atoms.Atom(id)));
            var actual = DynamicAtoms(s, copy).Select(x => SExprPrinter.Prin1(x)).ToHashSet(StringComparer.Ordinal);
            Assert.True(expected.SetEquals(actual),
                $"{group.Key}: expected {string.Join(" ", expected.Order())} but planner gave {string.Join(" ", actual.Order())}");
            compared.Add(a);
        }

        // Every head the planner can apply in this state is one of the ground actions.
        var grounded = g.Actions.Select(a => SExprPrinter.Prin1(a.Head)).ToHashSet(StringComparer.Ordinal);
        foreach (var head in AllHeads(s.Domain, state))
        {
            if (grounded.Contains(SExprPrinter.Prin1(head))) continue;
            var op = s.Domain.Operators[(Symbol)((Cons)head).Car];
            Assert.True(OperatorApplication.Apply(s.Prover, new MixedState(state.Atoms()), head, op, null, ProtectionList.Empty) is null,
                $"the planner applies {SExprPrinter.Prin1(head)}, which was not grounded");
        }
        return compared;
    }

    static string EffectKey(GroundAction a) =>
        string.Join(",", a.Del.Order()) + "|" + string.Join(",", a.Add.Order());

    static List<object> DynamicAtoms(Setup s, MixedState state) =>
        state.Atoms().Where(a => a is Cons { Car: Symbol p } && !s.Statics.IsStatic(p)).ToList();

    /// <summary>Every head of every operator over the constants of the state.</summary>
    static IEnumerable<object> AllHeads(Domain domain, MixedState state)
    {
        var constants = state.Atoms().SelectMany(a => Lisp.Iterate(((Cons)a).Cdr)).Distinct(LispEqualComparer.Instance).ToList();
        foreach (var op in domain.Operators.Values)
        {
            var name = (Symbol)((Cons)op.Head).Car;
            if (name.Name.StartsWith("!!", StringComparison.Ordinal)) continue; // internal operators are never grounded
            int arity = Lisp.Length(op.Head) - 1;
            IEnumerable<List<object>> tuples = [[]];
            for (int i = 0; i < arity; i++)
                tuples = tuples.SelectMany(t => constants.Select(c => (List<object>)[.. t, c]));
            foreach (var t in tuples) yield return Lisp.List([name, .. t]);
        }
    }

    [Fact]
    public void EvalInPrecondition_Fallback()
    {
        var s = Load("""
            (defdomain d
              ((:operator (!go) ((eval (> 1 0))) () ((done)))))
            """);
        Assert.Null(Ground(s, State("()"), out var reason));
        Assert.Equal(FallbackReason.OperatorNotGroundable, reason);
    }

    [Fact]
    public void NotAllowedOperator_Ignored()
    {
        var s = Load("""
            (defdomain d
              ((:operator (!go) ((eval (> 1 0))) () ((done)))
               (:operator (!ok) () () ((fine)))))
            """);
        var g = Ground(s, State("()"), out var reason, new HashSet<Symbol> { Symbol.Intern("!OK") });
        Assert.Equal(FallbackReason.None, reason);
        Assert.Equal(["(!OK)"], Assert.IsType<Grounding>(g).Actions.Select(a => SExprPrinter.Prin1(a.Head)));
    }

    [Fact]
    public void NonGroundEffect_Fallback()
    {
        var s = Load("""
            (defdomain d
              ((:operator (!mark ?x) ((thing ?x)) () ((marked ?x ?y)))))
            """);
        Assert.Null(Ground(s, State("((thing a))"), out var reason));
        Assert.Equal(FallbackReason.OperatorNotGroundable, reason);
    }

    [Fact]
    public void NegativeBeforeItsBindingPositive_Fallback()
    {
        // The planner proves NOT left to right: at the NOT, ?p is unbound, so the NOT fails whenever ?r holds anything.
        var s = Load("""
            (defdomain d
              ((:operator (!op ?r) ((robot ?r) (not (holding ?r ?p)) (package ?p)) () ((done ?r)))))
            """);
        Assert.Null(Ground(s, State("((robot r1) (package p1))"), out var reason));
        Assert.Equal(FallbackReason.OperatorNotGroundable, reason);
    }

    [Fact]
    public void NegativeBoundByHeadVariable_Grounds()
    {
        // The planner binds ?r from the task before proving the precondition; the head stays non-ground here.
        var s = Load("""
            (defdomain d
              ((:operator (!rest ?r) ((not (busy ?r))) () ((rested ?r)))))
            """);
        var g = Ground(s, State("((robot r1))"), out var reason);
        Assert.Equal(FallbackReason.None, reason);
        Assert.Empty(Assert.IsType<Grounding>(g).Actions);
    }

    [Fact]
    public void StaticForallEffect_Expanded()
    {
        var s = Load("""
            (defdomain d
              ((:operator (!paint-all) () () ((forall (?r) ((room ?r)) ((painted ?r)))))))
            """);
        var g = GroundOk(s, State("((room r1) (room r2))"));
        var a = Assert.Single(g.Actions);
        Assert.Equal(new[] { Id(g, "(painted r1)"), Id(g, "(painted r2)") }.Order(), a.Add.Order());
    }

    [Fact]
    public void StaticForallPrecondition_ExpandedIntoPre()
    {
        var s = Load("""
            (defdomain d
              ((:operator (!clean ?r) ((room ?r)) () ((clean ?r)))
               (:operator (!finish) ((forall (?r) ((room ?r)) ((clean ?r)))) () ((done)))))
            """);
        var g = GroundOk(s, State("((room r1) (room r2))"));
        var finish = Assert.Single(g.Actions, a => SExprPrinter.Prin1(a.Head) == "(!FINISH)");
        Assert.Equal(new[] { Id(g, "(clean r1)"), Id(g, "(clean r2)") }.Order(), finish.Pre.Order());
    }

    [Fact]
    public void StaticNegativeThatHolds_DropsAction()
    {
        var s = Load("""
            (defdomain d
              ((:operator (!go ?x) ((place ?x) (not (blocked ?x))) () ((at ?x)))))
            """);
        var g = GroundOk(s, State("((place a) (place b) (blocked b))"));
        var a = Assert.Single(g.Actions);
        Assert.Equal("(!GO A)", SExprPrinter.Prin1(a.Head));
        Assert.Empty(a.Neg);
    }

    [Fact]
    public void TooManyAtoms_TooLarge()
    {
        var s = Load("""
            (defdomain d
              ((:operator (!tag ?i ?c) ((item ?i) (color ?c)) () ((tagged ?i ?c)))))
            """);
        var atoms = Enumerable.Range(0, 1000).Select(i => $"(item i{i})")
            .Concat(Enumerable.Range(0, 101).Select(c => $"(color c{c})"));
        Assert.Null(Ground(s, State("(" + string.Join(" ", atoms) + ")"), out var reason));
        Assert.Equal(FallbackReason.TooLarge, reason);
    }
}
