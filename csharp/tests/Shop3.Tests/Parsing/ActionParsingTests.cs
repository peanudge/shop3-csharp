using Shop3.Model;
using Shop3.Parsing;
using Shop3.Syntax;

namespace Shop3.Tests.Parsing;

/// <summary>PDDL <c>:action</c>, <c>:types</c> and <c>:predicates</c> items in a <c>defdomain</c> (spec §4.2–4.3).</summary>
public class ActionParsingTests
{
    static string P(object x) => SExprPrinter.Prin1(x);
    static Symbol S(string n) => Symbol.Intern(n);

    static Domain Load(string items)
    {
        var lib = new Shop3Library();
        lib.LoadText($"(defdomain d ({items}))");
        return lib.GetDomain("D");
    }

    static DomainParseException Rejects(string items) =>
        Assert.Throws<DomainParseException>(() => Load(items));

    const string Drive = """
        (:action drive
          :parameters (?t - truck ?from ?to - place)
          :precondition (and (at ?t ?from) (connected ?from ?to))
          :effect (and (not (at ?t ?from)) (at ?t ?to)))
        """;

    [Fact] public void Action_HeadHasAllParameters_KindAction()
    {
        var op = Load(Drive).Operators[S("!DRIVE")];
        Assert.Equal("(!DRIVE ?T ?FROM ?TO)", P(op.Head));
        Assert.StartsWith("((TRUCK ?T) (PLACE ?FROM) (PLACE ?TO)", P(op.Precondition));
        Assert.Equal("((TRUCK ?T) (PLACE ?FROM) (PLACE ?TO) (AT ?T ?FROM) (CONNECTED ?FROM ?TO))", P(op.Precondition));
        Assert.Equal("((AT ?T ?FROM))", P(op.Delete));
        Assert.Equal("((AT ?T ?TO))", P(op.Add));
        Assert.Equal("1.0", P(op.Cost));
        Assert.Equal(OperatorKind.Action, op.Kind);
    }

    [Fact] public void Action_NameWithBang_Kept_ObjectTypeAddsNoAtom()
    {
        var op = Load("(:action !wait :parameters (?x - object ?y) :precondition (and (here ?x) (here ?y)) :effect ())")
            .Operators[S("!WAIT")];
        Assert.Equal("(!WAIT ?X ?Y)", P(op.Head));
        Assert.Equal("((HERE ?X) (HERE ?Y))", P(op.Precondition));
        Assert.Equal("NIL", P(op.Delete));
        Assert.Equal("NIL", P(op.Add));
    }

    [Fact] public void Action_CostKeyword()
    {
        var op = Load("(:action pay :parameters (?x - coin) :effect (spent ?x) :cost 3)").Operators[S("!PAY")];
        Assert.Equal("3", P(op.Cost));
        Assert.Equal("((COIN ?X))", P(op.Precondition));
    }

    [Fact] public void Action_QuantifiersTranslated()
    {
        var op = Load("""
            (:action unload-all
              :parameters (?t - truck)
              :precondition (and (exists (?p - pkg) (in ?p ?t)) (forall (?q - pkg) (ok ?q)))
              :effect (forall (?p - pkg) (and (not (in ?p ?t)) (out ?p))))
            """).Operators[S("!UNLOAD-ALL")];
        var pre = P(op.Precondition);
        Assert.StartsWith("((TRUCK ?T) (EXISTS (?P) (PKG ?P) (IN ?P ?T)) (FORALL (", pre);
        Assert.Matches(@"^\(\(FORALL \(\S+\) \(PKG \S+\) \(\(IN \S+ \?T\)\)\)\)$", P(op.Delete));
        Assert.Matches(@"^\(\(FORALL \(\S+\) \(PKG \S+\) \(\(OUT \S+\)\)\)\)$", P(op.Add));
    }

    [Fact] public void Types_BecomeAxioms()
    {
        var d = Load("(:types truck - vehicle room hallway - place)");
        Assert.Equal(["(TRUCK ?X)"], d.AxiomsFor(S("VEHICLE")).SelectMany(a => a.Branches).Select(b => P(b.Body)));
        Assert.Equal(["(HALLWAY ?X)", "(ROOM ?X)"], d.AxiomsFor(S("PLACE")).SelectMany(a => a.Branches).Select(b => P(b.Body)));
        Assert.Equal("(PLACE ?X)", P(d.AxiomsFor(S("PLACE"))[0].Head));
    }

    [Fact] public void Types_ObjectSupertype_NoAxiom()
    {
        var d = Load("(:types vehicle - object truck)");
        Assert.Empty(d.AxiomsFor(S("OBJECT")));
        Assert.Empty(d.AxiomPredicates);
    }

    [Fact] public void Predicates_Ignored()
    {
        var d = Load("(:predicates (at ?x ?y))");
        Assert.Equal([Symbol.ShopInop], d.Operators.Keys);
        Assert.Empty(d.AxiomPredicates);
        Assert.Empty(d.MethodTasks);
    }

    [Fact] public void Operator_KindStaysOperator()
    {
        var d = Load("(:operator (!go ?x) ((at ?x)) () ())");
        Assert.Equal(OperatorKind.Operator, d.Operators[S("!GO")].Kind);
        Assert.Equal(OperatorKind.Operator, d.Operators[Symbol.ShopInop].Kind);
    }

    [Fact] public void R1_FreeVariableNotParameter_Throws()
    {
        var e = Rejects("(:action drive :parameters (?t - truck ?to - place) :precondition (at ?t ?from) :effect (at ?t ?to))");
        Assert.Contains("?FROM", e.Message);
    }

    [Fact] public void R1_FreeVariableInEffect_Throws()
    {
        var e = Rejects("(:action drive :parameters (?t - truck) :effect (at ?t ?somewhere))");
        Assert.Contains("?SOMEWHERE", e.Message);
    }

    [Fact] public void R1_ExistsVariable_Allowed()
    {
        var d = Load("(:action check :parameters (?t - truck) :precondition (exists (?p) (in ?p ?t)) :effect (checked ?t))");
        Assert.Equal("((TRUCK ?T) (EXISTS (?P) (AND) (IN ?P ?T)))", P(d.Operators[S("!CHECK")].Precondition));
    }

    [Fact] public void R2_ParameterWithoutAtom_Throws()
    {
        var e = Rejects("(:action mark :parameters (?t - truck ?w) :precondition (at ?t) :effect (marked ?w))");
        Assert.Contains("?W", e.Message);
        Assert.Contains("type", e.Message);
    }

    [Fact] public void R2_ParameterOnlyUnderNegation_Throws()
    {
        var e = Rejects("(:action mark :parameters (?w) :precondition (not (marked ?w)) :effect (marked ?w))");
        Assert.Contains("?W", e.Message);
    }

    [Fact] public void R3a_Eval_Throws()
    {
        var e = Rejects("(:action e :parameters (?x - thing) :precondition (and (eval (> 1 0))) :effect (done ?x))");
        Assert.Contains("EVAL", e.Message);
    }

    [Theory]
    [InlineData("(call f ?x)", "CALL")]
    [InlineData("(assign ?y 1)", "ASSIGN")]
    [InlineData("(:external (p ?x))", ":EXTERNAL")]
    [InlineData("(setof ?y (p ?y) ?l)", "SETOF")]
    [InlineData("(:sort-by ?y (p ?y))", ":SORT-BY")]
    [InlineData("(:first (p ?x))", ":FIRST")]
    [InlineData("(%cut%)", "%CUT%")]
    [InlineData("(enforce (p ?x) \"no\")", "ENFORCE")]
    [InlineData("(?pred ?x)", "?PRED")]
    public void R3a_ForbiddenInPrecondition_Throws(string expr, string named)
    {
        var e = Rejects($"(:action e :parameters (?x - thing) :precondition (and {expr}) :effect (done ?x))");
        Assert.Contains(named, e.Message);
    }

    [Fact] public void R3a_WhenEffect_Throws()
    {
        var e = Rejects("(:action w :parameters (?x - thing) :effect (when (ready ?x) (done ?x)))");
        Assert.Contains("WHEN", e.Message);
    }

    [Theory]
    [InlineData("(assign (fuel ?x) 1)", "ASSIGN")]
    [InlineData("(increase (total-cost) 1)", "INCREASE")]
    [InlineData("(not (and (p ?x)))", "NOT")]
    [InlineData("(forall (?y) (p ?y))", "type")]
    public void R3a_UnmappableEffect_Throws(string effect, string named)
    {
        var e = Rejects($"(:action w :parameters (?x - thing) :effect {effect})");
        Assert.Contains(named, e.Message);
    }

    [Fact] public void EitherType_Throws()
    {
        var e = Rejects("(:action w :parameters (?x - (either a b)) :effect (done ?x))");
        Assert.Contains("EITHER", e.Message);
    }

    [Fact] public void UnknownKeyword_Throws()
    {
        var e = Rejects("(:action w :parameters (?x - a) :vars (?y) :effect (done ?x))");
        Assert.Contains(":VARS", e.Message);
    }

    [Fact] public void DuplicateName_Throws()
    {
        var e = Rejects(Drive + " (:operator (!drive ?t ?from ?to) () () ())");
        Assert.Contains("more than one operator named !DRIVE", e.Message);
    }

    [Theory]
    [InlineData("(not (= ?a ?b))", "=")]
    [InlineData("(= ?a ?b)", "=")]
    [InlineData("(< ?a ?b)", "<")]
    [InlineData("(> ?a ?b)", ">")]
    [InlineData("(<= ?a ?b)", "<=")]
    [InlineData("(>= ?a ?b)", ">=")]
    public void R3a_Comparison_Throws_SuggestsStaticFact(string expr, string named)
    {
        var e = Rejects($"(:action move :parameters (?a ?b - place) :precondition (and (at ?a) {expr}) :effect (at ?b))");
        Assert.Contains(named, e.Message);
        Assert.Contains("(different ?a ?b)", e.Message);
    }

    [Theory]
    [InlineData("(imply (in ?x) (ok ?x))")]
    [InlineData("(or (ready ?x) (imply (in ?x) (ok ?x)))")]
    [InlineData("(forall (?y - thing) (imply (in ?y) (ok ?y)))")]
    public void R3a_Imply_Throws_SuggestsOrNot(string expr)
    {
        // The classical solver cannot plan with IMPLY, so it is rejected when the action is defined.
        var e = Rejects($"(:action e :parameters (?x - thing) :precondition (and (thing ?x) {expr}) :effect (done ?x))");
        Assert.Contains("IMPLY", e.Message);
        Assert.Contains("(or (not a) b)", e.Message);
    }

    [Theory]
    [InlineData("(not (and (in ?x) (ok ?x)))")]
    [InlineData("(not (or (in ?x) (ok ?x)))")]
    [InlineData("(not (exists (?y - thing) (in ?y)))")]
    [InlineData("(exists (?y - thing) (not (not (in ?y))))")]
    public void R3a_NotAroundCompound_Throws(string expr)
    {
        // The classical solver only negates a single atom.
        var e = Rejects($"(:action e :parameters (?x - thing) :precondition (and (thing ?x) {expr}) :effect (done ?x))");
        Assert.Contains("NOT", e.Message);
        Assert.Contains("single atom", e.Message);
    }

    [Fact] public void NotAroundAtom_Accepted()
    {
        var op = Load("(:action e :parameters (?x - thing) :precondition (and (thing ?x) (not (in ?x))) :effect (done ?x))")
            .Operators[S("!E")];
        Assert.Contains("(NOT (IN ?X))", P(op.Precondition));
    }

    [Fact] public void DoubleBangName_Throws()
    {
        var e = Rejects("(:action !!x :parameters (?a - thing) :effect (done ?a))");
        Assert.Contains("!!X", e.Message);
    }

    [Fact] public void DuplicateParameter_Throws()
    {
        var e = Rejects("(:action a :parameters (?x ?x - thing) :effect (done ?x))");
        Assert.Contains("?X", e.Message);
        Assert.Contains("twice", e.Message);
    }

    [Fact] public void R1_CostVariableNotParameter_Throws()
    {
        var e = Rejects("(:action pay :parameters (?x - coin) :effect (spent ?x) :cost (+ ?price 1))");
        Assert.Contains("?PRICE", e.Message);
    }

    [Fact] public void R1_CostUsesParameter_Allowed()
    {
        var op = Load("(:action pay :parameters (?x - coin) :effect (spent ?x) :cost (+ ?x 1))").Operators[S("!PAY")];
        Assert.Equal("(+ ?X 1)", P(op.Cost));
    }

    [Fact] public void DuplicateName_OperatorFirst_Throws()
    {
        var e = Rejects("(:operator (!drive ?t ?from ?to) () () ()) " + Drive);
        Assert.Contains("more than one operator named !DRIVE", e.Message);
    }

    [Fact] public void Requirements_Ignored()
    {
        var d = Load("(:requirements :strips :typing) " + Drive);
        Assert.Equal(OperatorKind.Action, d.Operators[S("!DRIVE")].Kind);
        Assert.Empty(d.MethodTasks);
    }

    [Fact] public void Types_AxiomsComeAfterUserAxiomsForTheSamePredicate()
    {
        // pddl.lisp moves :types to the end of the items before parsing them in reverse, so its axioms follow
        // every user axiom for the supertype, wherever :types is written.
        var d = Load("(:types truck - vehicle) (:- (vehicle ?x) (car ?x))");
        Assert.Equal(["(CAR ?X)", "(TRUCK ?X)"], d.AxiomsFor(S("VEHICLE")).SelectMany(a => a.Branches).Select(b => P(b.Body)));
    }

    const string Delivery = """
        (defdomain deliver
          ((:action drive
             :parameters (?t - truck ?from ?to - place)
             :precondition (and (at ?t ?from) (connected ?from ?to))
             :effect (and (not (at ?t ?from)) (at ?t ?to)))
           (:method (deliver ?t ?to) ((at ?t ?from)) ((!drive ?t ?from ?to)))))
        """;

    static Shop3.Planning.PlanResult PlanWith(string truckFact)
    {
        var lib = new Shop3Library();
        lib.LoadText(Delivery + $"(defproblem p deliver ({truckFact} (place a) (place c) (at r1 a) (at t1 a) (connected a c)) ((deliver r1 c) ))");
        return lib.FindPlans("p");
    }

    [Fact] public void IllTypedCall_NotApplicable_NoThrow()
    {
        var r = PlanWith("(robot r1)");
        Assert.Empty(r.Plans);
    }

    [Fact] public void WellTypedCall_Plans()
    {
        var lib = new Shop3Library();
        lib.LoadText(Delivery + "(defproblem p deliver ((truck t1) (place a) (place c) (at t1 a) (connected a c)) ((deliver t1 c)))");
        var r = lib.FindPlans("p");
        var plan = Assert.Single(r.Plans);
        var step = Assert.Single(plan.Steps);
        Assert.Equal("(!DRIVE T1 A C)", P(step.Action));
        Assert.Equal("1.0", P(step.Cost));
    }

    [Fact] public void TypesAxioms_SatisfyTypeAtoms()
    {
        var lib = new Shop3Library();
        lib.LoadText("""
            (defdomain hall
              ((:types room hallway - place)
               (:action walk
                 :parameters (?from ?to - place)
                 :precondition (and (me-at ?from))
                 :effect (and (not (me-at ?from)) (me-at ?to)))))
            (defproblem p hall ((room r) (hallway h) (me-at r)) ((!walk r h)))
            """);
        var plan = Assert.Single(lib.FindPlans("p").Plans);
        Assert.Equal("(!WALK R H)", P(plan.Steps[0].Action));
    }

    [Fact] public void Quantifiers_ApplyAtPlanTime()
    {
        var lib = new Shop3Library();
        lib.LoadText("""
            (defdomain q
              ((:action unload-all
                 :parameters (?t - truck)
                 :precondition (and (exists (?p) (in ?p ?t)) (forall (?q - pkg) (ok ?q)))
                 :effect (forall (?p - pkg) (and (not (in ?p ?t)) (out ?p))))))
            (defproblem p q ((truck t) (pkg a) (pkg b) (in a t) (in b t) (ok a) (ok b)) ((!unload-all t) (!unload-all t)))
            (defproblem p1 q ((truck t) (pkg a) (pkg b) (in a t) (in b t) (ok a) (ok b)) ((!unload-all t)))
            """);
        Assert.Empty(lib.FindPlans("p").Plans); // the second call fails: nothing is in the truck any more
        var r = lib.FindPlans(lib.GetProblem("p1"), new Shop3.Planning.PlanOptions { CollectState = true });
        var state = Assert.Single(r.FinalStates!).Select(P).ToList();
        Assert.Contains("(OUT A)", state);
        Assert.Contains("(OUT B)", state);
        Assert.DoesNotContain("(IN A T)", state);
    }
}
