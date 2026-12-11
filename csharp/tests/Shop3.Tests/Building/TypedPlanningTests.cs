using Shop3.Building;
using Shop3.Model;
using Shop3.Syntax;
using static Shop3.Building.Dsl;

namespace Shop3.Tests.Building;

/// <summary>ADR-026, planning: a type mismatch makes an operator or method not applicable (backtrack), never an error.</summary>
public class TypedPlanningTests
{
    static IReadOnlyList<string> FirstPlan(Domain domain, Problem problem)
    {
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        var result = lib.FindPlans(problem);
        return result.Plans.Count == 0 ? [] : [.. result.Plans[0].Steps.Select(s => SExprPrinter.Prin1(s.Action))];
    }

    [Theory]
    [InlineData("p1", "(!A P1)")]
    [InlineData("box9", "(!B BOX9)")]
    public void TypedMethodHead_WrongType_FallsThroughToNextMethod(string obj, string expected)
    {
        var types = new TypeHierarchy();
        var packageT = types.Type("package");
        var boxT = types.Type("box");
        var p = Var("p", packageT);
        var x = Var("x");
        var domain = new DomainBuilder("d")
            .Types(types)
            .Operator(head: Task("!a", x))
            .Operator(head: Task("!b", x))
            .Method(
                head: Task("deliver", p),
                precondition: Always,
                subtasks: [Task("!a", p)])
            .Method(
                head: Task("deliver", x),
                precondition: Always,
                subtasks: [Task("!b", x)])
            .Build();
        var problem = new ProblemBuilder("p", "d")
            .Types(types)
            .Objects(("p1", packageT), ("box9", boxT))  // box9 is an object of another type
            .Tasks(Task("deliver", obj))
            .Build();

        Assert.Equal([expected], FirstPlan(domain, problem));
    }

    [Fact] public void TypedOperatorHead_WrongType_NoPlan_NotError()
    {
        var types = new TypeHierarchy();
        var robotT = types.Type("robot");
        var boxT = types.Type("box");
        var r = Var("r", robotT);
        var domain = new DomainBuilder("d")
            .Types(types)
            .Operator(
                head: Task("!wake", r),
                add: [Fact("awake", r)])
            .Build();
        var problem = new ProblemBuilder("p", "d")
            .Types(types)
            .Objects(("b1", boxT))
            .Tasks(Task("!wake", "b1"))
            .Build();

        Assert.Empty(FirstPlan(domain, problem));
    }

    [Fact] public void ThreeLevelHierarchy_GrandchildObject_SatisfiesGrandparentType()
    {
        var types = new TypeHierarchy();
        var place = types.Type("place");
        var room = types.Type("room", parent: place);
        var lab = types.Type("lab", parent: room);
        var l = Var("l", place);
        var domain = new DomainBuilder("d")
            .Types(types)
            .Operator(head: Task("!enter", l))
            .Build();
        var problem = new ProblemBuilder("p", "d")
            .Types(types)
            .Objects(("lab1", lab))
            .Tasks(Task("!enter", "lab1"))
            .Build();

        Assert.Equal(["(!ENTER LAB1)"], FirstPlan(domain, problem));
    }

    [Fact] public void SubtypeMadeAfterDomainTypes_StillGetsItsAxiom()
    {
        // The (:types) item reflects the hierarchy at Build(), not at the Types(...) call: a subtype made later
        // must not silently leave the planner without its axiom.
        var types = new TypeHierarchy();
        var place = types.Type("place");
        var builder = new DomainBuilder("d").Types(types);
        var room = types.Type("room", parent: place);
        var domain = builder
            .Operator(head: Task("!enter", Var("l", place)))
            .Build();
        var problem = new ProblemBuilder("p", "d")
            .Types(types)
            .Objects(("room1", room))
            .Tasks(Task("!enter", "room1"))
            .Build();

        Assert.Equal(["(!ENTER ROOM1)"], FirstPlan(domain, problem));
    }
}
