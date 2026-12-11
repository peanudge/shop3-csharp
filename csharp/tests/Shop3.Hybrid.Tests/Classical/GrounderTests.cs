using Shop3.Evaluation;
using Shop3.Hybrid.Classical;
using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Which actions does classical search compile, and which does it refuse? Only declared actions are compiled; R3b and
/// R4 are checked once per domain. Also the small domains and helpers the lifted-search tests share. The domains
/// declare their actions with PDDL <c>:action</c>.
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
    public void PlainOperators_NotCompiled()
    {
        // An :operator is never an action, even one the solver could not compile (eval).
        var s = Load("""
            (defdomain d
              ((:operator (!go) ((eval (> 1 0))) () ((done)))
               (:operator (!also) () () ((fine)))
               (:action ok
                 :effect (fine))))
            """);
        Assert.Equal(["(!OK)"], Grounder.Compile(s.Domain, s.Statics).Select(a => SExprPrinter.Prin1(a.Head)));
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
        var enter = Assert.Single(Grounder.Compile(s.Domain, s.Statics));
        var conjunction = Assert.Single(enter.Dnf);
        Assert.Contains(conjunction.Positive, a => a is Cons { Car: Symbol { Name: "OPEN" } });
    }

    [Fact]
    public void NoActions_NothingCompiled()
    {
        var s = Load("""
            (defdomain d
              ((:operator (!go ?x) ((place ?x)) () ((at ?x)))))
            """);
        Assert.Empty(Grounder.Compile(s.Domain, s.Statics));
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


}
