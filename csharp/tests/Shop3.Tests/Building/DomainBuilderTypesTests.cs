using Shop3.Building;
using Shop3.Model;
using Shop3.Syntax;
using static Shop3.Building.Dsl;
using static Shop3.Tests.Building.BuilderTests;

namespace Shop3.Tests.Building;

/// <summary>ADR-026, domain side: <c>.Types(hierarchy)</c> and type atoms first where a typed variable is bound.</summary>
public class DomainBuilderTypesTests
{
    readonly TypeHierarchy types = new();
    readonly TypeSpec place, room, hallway, robotT;

    public DomainBuilderTypesTests()
    {
        place = types.Type("place");
        room = types.Type("room", parent: place);
        hallway = types.Type("hallway", parent: place);
        robotT = types.Type("robot");
    }

    static Domain Parse(string text, string name)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return lib.GetDomain(name);
    }

    static string Pre(Domain d, string op) => SExprPrinter.Prin1(d.Operators[Symbol.Intern(op)].Precondition);

    static IEnumerable<string> BranchPres(Domain d, string task) =>
        d.MethodsFor(Symbol.Intern(task)).SelectMany(m => m.Branches).Select(b => SExprPrinter.Prin1(b.Precondition));

    // ---- (:types ...) ----

    [Fact] public void Types_EmitsTypesItem_SameAsText()
    {
        var built = new DomainBuilder("d").Types(types).Build();
        var parsed = Parse("(defdomain d ((:types room - place hallway - place place robot)))", "d");
        Assert.Equal(DumpDomain(parsed), DumpDomain(built));
        Assert.Contains("AXIOM (PLACE", DumpDomain(built));
    }

    [Fact] public void Types_EmptyHierarchy_AddsNothing() =>
        Assert.Equal(DumpDomain(new DomainBuilder("d").Build()), DumpDomain(new DomainBuilder("d").Types(new TypeHierarchy()).Build()));

    [Fact] public void Types_CalledTwice_Throws() =>
        Assert.Throws<ArgumentException>(() => new DomainBuilder("d").Types(types).Types(types));

    // ---- action ----

    [Fact] public void Action_TypedHead_EqualsTextAction()
    {
        var robot = Var("robot", robotT);
        var from = Var("from", place);
        var to = Var("to", place);
        var built = new DomainBuilder("courier")
            .Types(types)
            .Action(
                head: Task("!move", robot, from, to),
                pre: And(
                    Fact("at", robot, from),
                    Fact("connected", from, to)),
                delete: [Fact("at", robot, from)],
                add: [Fact("at", robot, to)])
            .Build();
        var parsed = Parse("""
            (defdomain courier
              ((:types room - place hallway - place place robot)
               (:action move
                 :parameters (?robot - robot ?from ?to - place)
                 :precondition (and (at ?robot ?from) (connected ?from ?to))
                 :effect (and (not (at ?robot ?from)) (at ?robot ?to)))))
            """, "courier");

        Assert.Equal("((ROBOT ?ROBOT) (PLACE ?FROM) (PLACE ?TO) (AT ?ROBOT ?FROM) (CONNECTED ?FROM ?TO))", Pre(built, "!MOVE"));
        Assert.Equal(DumpOperator(parsed.Operators[Symbol.Intern("!MOVE")]), DumpOperator(built.Operators[Symbol.Intern("!MOVE")]));
    }

    [Fact] public void Action_TypedHead_SatisfiesR2_WithoutOtherLookup()
    {
        var r = Var("r", robotT);
        var built = new DomainBuilder("d")
            .Types(types)
            .Action(
                head: Task("!wake", r),
                add: [Fact("awake", r)])
            .Build();
        Assert.Equal("((ROBOT ?R))", Pre(built, "!WAKE"));
    }

    // ---- operator and method ----

    [Fact] public void Operator_TypedHead_PrependsTypeAtom()
    {
        var r = Var("r", robotT);
        var l = Var("l");
        var built = new DomainBuilder("d")
            .Types(types)
            .Operator(
                head: Task("!stay", r),
                pre: Fact("at", r, l))
            .Build();
        Assert.Equal("((ROBOT ?R) (AT ?R ?L))", Pre(built, "!STAY"));
    }

    [Fact] public void Method_TypedHead_PrependsToEveryBranch()
    {
        var l = Var("l", place);
        var built = new DomainBuilder("d")
            .Types(types)
            .Operator(head: Task("!go", l))
            .Method(
                head: Task("visit", l),
                Branch("near", Fact("near", l), Task("!go", l)),
                Branch("far", Task("!go", l)))
            .Method(
                head: Task("visit", l),
                precondition: Always,
                subtasks: [])
            .Build();
        Assert.Equal(["((PLACE ?L) (NEAR ?L))", "((PLACE ?L))", "((PLACE ?L))"], BranchPres(built, "VISIT"));
    }

    [Fact] public void SameTypedVar_InActionAndOperator_BothGetTypeAtom()
    {
        var r = Var("r", robotT);
        var built = new DomainBuilder("d")
            .Types(types)
            .Action(
                head: Task("!a", r),
                add: [Fact("done", r)])
            .Operator(
                head: Task("!b", r),
                pre: Fact("done", r))
            .Build();
        Assert.Equal("((ROBOT ?R))", Pre(built, "!A"));
        Assert.Equal("((ROBOT ?R) (DONE ?R))", Pre(built, "!B"));
    }

    [Fact] public void WrappedPrecondition_TypeAtomGoesInside()
    {
        var r = Var("r", robotT);
        var d = Var("d");
        var built = new DomainBuilder("d")
            .Types(types)
            .Operator(
                head: Task("!first", r),
                pre: First(And(Fact("a", r), Fact("b", r))))
            .Operator(
                head: Task("!sorted", r),
                pre: SortBy(d, Fact("dist", r, d)))
            .Operator(
                head: Task("!sorted-desc", r),
                pre: SortBy(d, Fact("dist", r, d), descending: true))
            .Operator(
                head: Task("!random", r),
                pre: PickRandom(Fact("a", r)))
            .Build();
        Assert.Equal("(:FIRST (ROBOT ?R) (A ?R) (B ?R))", Pre(built, "!FIRST"));
        Assert.Equal("(:SORT-BY ?D ((ROBOT ?R) (DIST ?R ?D)))", Pre(built, "!SORTED"));
        Assert.Equal("(:SORT-BY ?D (FUNCTION >) ((ROBOT ?R) (DIST ?R ?D)))", Pre(built, "!SORTED-DESC"));
        Assert.Equal("(:RANDOM (AND (ROBOT ?R) (A ?R)))", Pre(built, "!RANDOM"));
    }

    // ---- hierarchy checks in Build() ----

    [Fact] public void Build_TypeNotInRegisteredHierarchy_Throws()
    {
        var foreign = new TypeHierarchy().Type("box");
        var b = new DomainBuilder("d")
            .Types(types)
            .Operator(head: Task("!lift", Var("x", foreign)));
        var e = Assert.Throws<ArgumentException>(() => b.Build());
        Assert.Contains("?X", e.Message);
        Assert.Contains("BOX", e.Message);
    }

    [Fact] public void Build_TypedVarWithoutTypes_Throws()
    {
        var b = new DomainBuilder("d")
            .Operator(head: Task("!go", Var("l", place)));
        var e = Assert.Throws<ArgumentException>(() => b.Build());
        Assert.Contains("?L", e.Message);
        Assert.Contains("PLACE", e.Message);
    }

    [Fact] public void UntypedVars_Unchanged()
    {
        var l = Var("l");
        var built = new DomainBuilder("d")
            .Types(types)
            .Operator(
                head: Task("!go", l),
                pre: Fact("place", l))
            .Build();
        Assert.Equal("((PLACE ?L))", Pre(built, "!GO"));
    }

    // ---- quantified variables ----

    [Fact] public void Forall_TypedVar_PrependsToBounds()
    {
        var p = Var("p", robotT);
        var t = Var("t");
        var built = new DomainBuilder("d")
            .Types(types)
            .Operator(
                head: Task("!check", t),
                pre: Forall([p], Fact("in", p, t), Fact("ok", p)))
            .Build();
        Assert.Equal("((FORALL (?P) ((ROBOT ?P) (IN ?P ?T)) ((OK ?P))))", Pre(built, "!CHECK"));
    }

    [Fact] public void Exists_TypedVar_PrependsToBounds()
    {
        var l = Var("l", place);
        var built = new DomainBuilder("d")
            .Types(types)
            .Operator(
                head: Task("!any"),
                pre: Exists([l], Always, Fact("free", l)))
            .Build();
        Assert.Equal("((EXISTS (?L) ((PLACE ?L)) ((FREE ?L))))", Pre(built, "!ANY"));
    }

    [Fact] public void ForallEffect_TypedVar_EqualsTextForall()
    {
        var p = Var("p", robotT);
        var l = Var("l", place);
        var built = new DomainBuilder("d")
            .Types(types)
            .Operator(
                head: Task("!gather", l),
                add: [ForallEffect([p], Always, Fact("at", p, l))])
            .Build();
        var parsed = Parse("""
            (defdomain d
              ((:types room - place hallway - place place robot)
               (:operator (!gather ?l) ((place ?l)) () ((forall (?p) ((robot ?p)) ((at ?p ?l)))))))
            """, "d");
        Assert.Equal(DumpDomain(parsed), DumpDomain(built));
    }

    [Fact] public void Build_QuantifierTypeNotInHierarchy_Throws()
    {
        var foreign = new TypeHierarchy().Type("box");
        var b = new DomainBuilder("d")
            .Types(types)
            .Operator(
                head: Task("!any"),
                pre: Exists([Var("b", foreign)], Always, Fact("free", Var("b"))));
        var e = Assert.Throws<ArgumentException>(() => b.Build());
        Assert.Contains("?B", e.Message);
        Assert.Contains("BOX", e.Message);
    }

    [Fact] public void RejectedAction_LeavesNoTypeRecord()
    {
        // A caller that catches the rejection and goes on must not see Build() fail on the item it never added.
        var b = new DomainBuilder("d");
        Assert.Throws<ArgumentException>(() => b.Action(
            head: Task("!bad", Var("x", robotT)),
            add: [Fact("at", Var("x"), Var("free"))]));
        var built = b.Operator(head: Task("!ok")).Build();
        Assert.Single(built.Operators, o => o.Key.Name == "!OK");
    }

    [Fact] public void PickRandomAlways_TypedHead_NoNilConjunct()
    {
        var r = Var("r", robotT);
        var built = new DomainBuilder("d")
            .Types(types)
            .Operator(
                head: Task("!any", r),
                pre: PickRandom(Always))
            .Build();
        Assert.Equal("(:RANDOM (AND (ROBOT ?R)))", Pre(built, "!ANY"));
    }
}
