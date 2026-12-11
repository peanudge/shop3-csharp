using Shop3.Evaluation;
using Shop3.Hybrid.Classical;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Which ground actions can ever happen from this state? Only declared actions are grounded. Static predicates act as
/// types; a delete-relaxed fixpoint decides which instances exist, and each one's effect must match the planner's own
/// operator application. The domains declare their actions with PDDL <c>:action</c>.
/// </summary>
public class GrounderTests
{
    internal const string Delivery = """
        (defdomain delivery
          ((:action move
             :parameters (?r ?from ?to)
             :precondition (and (robot ?r) (at ?r ?from) (connected ?from ?to))
             :effect (and (not (at ?r ?from)) (at ?r ?to)))
           (:action pick
             :parameters (?r ?p ?l)
             :precondition (and (robot ?r) (at ?r ?l) (at ?p ?l) (package ?p) (not (holding ?r ?p)))
             :effect (and (not (at ?p ?l)) (holding ?r ?p)))))
        """;

    internal const string DeliveryState = "((robot r1) (package p1) (at r1 a) (at p1 b) (connected a b) (connected b c))";

    /// <summary>
    /// Delivery plus constructs whose semantics are easy to get wrong: OR, EXISTS, a static negative, and a FORALL
    /// effect over a static bound.
    /// </summary>
    internal const string RichDelivery = """
        (defdomain delivery
          ((:action move
             :parameters (?r ?from ?to)
             :precondition (and (robot ?r) (at ?r ?from) (connected ?from ?to))
             :effect (and (not (at ?r ?from)) (at ?r ?to)))
           (:action pick
             :parameters (?r ?p ?l)
             :precondition (and (robot ?r) (at ?r ?l) (at ?p ?l) (package ?p) (not (holding ?r ?p)))
             :effect (and (not (at ?p ?l)) (holding ?r ?p)))
           (:action drop
             :parameters (?r ?p)
             :precondition (and (robot ?r) (holding ?r ?p) (exists (?l) (at ?r ?l)))
             :effect (and (not (holding ?r ?p)) (dropped ?p)))
           (:action place
             :parameters (?p ?l)
             :precondition (and (package ?p) (or (dropped ?p) (at ?p ?l)) (place ?l) (not (connected ?l ?l)))
             :effect (and (not (dropped ?p)) (at ?p ?l)))
           (:action unload-all
             :parameters (?r ?l)
             :precondition (and (robot ?r) (at ?r ?l))
             :effect (and (forall (?p - package) (not (holding ?r ?p))) (forall (?p - package) (at ?p ?l))))))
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

    internal static Grounding GroundOk(Setup s, MixedState state, ClassicalLimits? limits = null) =>
        Grounder.Ground(Grounder.Compile(s.Domain, s.Statics), s.Statics, s.Prover, state,
            limits ?? ClassicalLimits.Default, () => { });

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
        const int WalkSteps = 3;
        int compared = 0, walked = 0;
        for (int i = 0; i < 50; i++)
        {
            var state = RandomSmallState(random);
            var g = GroundOk(s, state);
            // A short random walk inside the closure: the planner's state is kept in lockstep with the ground actions.
            for (int step = 0; ; step++)
            {
                var applicable = CompareWithOperatorApplication(s, g, state);
                compared += applicable.Count;
                if (step == WalkSteps || applicable.Count == 0) break;
                var a = applicable[random.Next(applicable.Count)];
                var op = s.Domain.Operators[(Symbol)((Cons)a.Head).Car];
                Assert.NotNull(OperatorApplication.Apply(s.Prover, state, a.Head, op, null, ProtectionList.Empty));
                walked++;
            }
        }
        Assert.True(walked >= 140, $"only {walked} walk steps taken");
        Assert.True(compared > 1000, $"only {compared} actions compared");
    }

    /// <summary>
    /// A random start state for <see cref="RichDelivery"/>: two robots, two packages, four places, random roads (self-loops
    /// included) and random positions, holdings and drops. Shared with the lifted-search tests.
    /// </summary>
    internal static MixedState RandomSmallState(Random random)
    {
        string[] robots = ["r1", "r2"], packages = ["p1", "p2"], places = ["a", "b", "c", "d"];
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
        return State("(" + string.Join(" ", atoms) + ")");
    }

    /// <summary>
    /// For every head the planner could be given, the planner applies it exactly when some ground action with that head
    /// is applicable, and the planner's resulting dynamic atoms equal (state − Del) ∪ Add. An action's head names all
    /// its variables, so all applicable ground actions of one head have the same effects. Returns the applicable
    /// actions, one per head, which were compared.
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
            Assert.Single(applicable.Select(a => EffectKey(a)).Distinct());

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

    internal static List<object> DynamicAtoms(Setup s, MixedState state) =>
        state.Atoms().Where(a => a is Cons { Car: Symbol p } && !s.Statics.IsStatic(p)).ToList();

    /// <summary>Every head of every operator over the constants of the state.</summary>
    internal static IEnumerable<object> AllHeads(Domain domain, MixedState state)
    {
        var constants = state.Atoms().SelectMany(a => Lisp.Iterate(((Cons)a).Cdr)).Distinct(LispEqualComparer.Instance).ToList();
        foreach (var op in domain.Operators.Values.Where(o => o.Kind == OperatorKind.Action))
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
    public void PlainOperators_NotGrounded()
    {
        // An :operator is never an action, even one the solver could not compile (eval).
        var s = Load("""
            (defdomain d
              ((:operator (!go) ((eval (> 1 0))) () ((done)))
               (:operator (!also) () () ((fine)))
               (:action ok
                 :effect (fine))))
            """);
        var g = GroundOk(s, State("()"));
        Assert.Equal(["(!OK)"], g.Actions.Select(a => SExprPrinter.Prin1(a.Head)));
    }

    [Fact]
    public void OperatorEffect_MakesPredicateDynamic()
    {
        // Only the plain operator !lock changes OPEN; the action must still see OPEN as dynamic, not as a type.
        var s = Load("""
            (defdomain d
              ((:operator (!lock ?d) ((open ?d)) ((open ?d)) ())
               (:action enter
                 :parameters (?d)
                 :precondition (and (door ?d) (open ?d))
                 :effect (inside ?d))))
            """);
        Assert.False(s.Statics.IsStatic(Symbol.Intern("OPEN")));
        var g = GroundOk(s, State("((door d1) (open d1))"));
        var enter = Assert.Single(g.Actions);
        Assert.Equal([Id(g, "(open d1)")], enter.Pre);
    }

    [Fact]
    public void NoActions_NothingGrounded()
    {
        var s = Load("""
            (defdomain d
              ((:operator (!go ?x) ((place ?x)) () ((at ?x)))))
            """);
        Assert.Empty(Grounder.Compile(s.Domain, s.Statics));
        Assert.Empty(GroundOk(s, State("((place a))")).Actions);
    }

    [Fact]
    public void NegativeBeforeItsBindingPositive_Throws()
    {
        // The planner proves NOT left to right: inside the EXISTS, ?p is unbound at the NOT, so the NOT fails whenever
        // ?r holds anything (R4).
        var s = Load("""
            (defdomain d
              ((:action op
                 :parameters (?r)
                 :precondition (and (robot ?r) (exists (?p) (and (not (holding ?r ?p)) (package ?p))))
                 :effect (done ?r))))
            """);
        var e = Assert.Throws<ClassicalSolverException>(() => Grounder.Compile(s.Domain, s.Statics));
        Assert.Contains("(!OP ?R)", e.Message);
    }

    [Fact]
    public void DynamicAxiomInPrecondition_Throws()
    {
        var s = Load("""
            (defdomain d
              ((:- (lit ?l) ((on ?l)))
               (:action turn-on
                 :parameters (?l)
                 :precondition (and (lamp ?l) (not (lit ?l)))
                 :effect (on ?l))))
            """);
        var e = Assert.Throws<ClassicalSolverException>(() => Grounder.Compile(s.Domain, s.Statics));
        Assert.Contains("dynamic axiom LIT", e.Message);
    }

    [Fact]
    public void DynamicForallEffectBounds_Throws()
    {
        // The FORALL effect ranges over OPEN, which the action itself changes (R3b).
        var s = Load("""
            (defdomain d
              ((:action close-all
                 :effect (forall (?d - open) (closed ?d)))
               (:action open
                 :parameters (?d)
                 :precondition (door ?d)
                 :effect (open ?d))))
            """);
        var e = Assert.Throws<ClassicalSolverException>(() => Grounder.Compile(s.Domain, s.Statics));
        Assert.Contains("not static", e.Message);
    }

    [Fact]
    public void StaticForallEffect_Expanded()
    {
        var s = Load("""
            (defdomain d
              ((:action paint-all
                 :effect (forall (?r - room) (painted ?r)))))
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
              ((:action clean
                 :parameters (?r)
                 :precondition (room ?r)
                 :effect (clean ?r))
               (:action finish
                 :precondition (forall (?r - room) (clean ?r))
                 :effect (done))))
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
              ((:action go
                 :parameters (?x)
                 :precondition (and (place ?x) (not (blocked ?x)))
                 :effect (at ?x))))
            """);
        var g = GroundOk(s, State("((place a) (place b) (blocked b))"));
        var a = Assert.Single(g.Actions);
        Assert.Equal("(!GO A)", SExprPrinter.Prin1(a.Head));
        Assert.Empty(a.Neg);
    }

    [Fact]
    public void TooManyAtoms_Throws()
    {
        var s = Load("""
            (defdomain d
              ((:action tag
                 :parameters (?i ?c)
                 :precondition (and (item ?i) (color ?c))
                 :effect (tagged ?i ?c))))
            """);
        var atoms = Enumerable.Range(0, 1000).Select(i => $"(item i{i})")
            .Concat(Enumerable.Range(0, 101).Select(c => $"(color c{c})"));
        var e = Assert.Throws<ClassicalSolverException>(() => GroundOk(s, State("(" + string.Join(" ", atoms) + ")")));
        Assert.Contains("dynamic atoms", e.Message);
    }

    [Fact]
    public void TooManyActions_Throws()
    {
        var s = Load("""
            (defdomain d
              ((:action tag
                 :parameters (?i)
                 :precondition (item ?i)
                 :effect (tagged ?i))))
            """);
        var limits = ClassicalLimits.Default with { MaxGroundActions = 2 };
        Assert.Equal(2, GroundOk(s, State("((item a) (item b))"), limits).Actions.Count);
        var e = Assert.Throws<ClassicalSolverException>(() => GroundOk(s, State("((item a) (item b) (item c))"), limits));
        Assert.Contains("more than 2 ground actions", e.Message);
    }

    [Fact]
    public void NonGroundHead_Throws()
    {
        // R2 binds every parameter of a declared action, so a head left non-ground by a satisfier is a solver bug:
        // the grounder reports it instead of dropping the action.
        var s = Load("(defdomain d ())");
        var op = new Grounder.LiftedOperator(0, SExprReader.ReadOne("(!a ?x)"), [LiftedConjunction.Empty],
            Symbol.Nil, SExprReader.ReadOne("((done))"));
        var e = Assert.Throws<ClassicalSolverException>(() =>
            Grounder.Ground([op], s.Statics, s.Prover, State("()"), ClassicalLimits.Default, () => { }));
        Assert.Contains("(!A ?X)", e.Message);
    }
}
