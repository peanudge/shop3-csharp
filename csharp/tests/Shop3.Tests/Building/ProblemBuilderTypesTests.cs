using Shop3.Building;
using Shop3.Syntax;
using static Shop3.Building.Dsl;

namespace Shop3.Tests.Building;

/// <summary>ADR-026, problem side: objects get their type when registered, and can be read back by type.</summary>
public class ProblemBuilderTypesTests
{
    readonly TypeHierarchy types = new();
    readonly TypeSpec place, room, hallway, robot;

    public ProblemBuilderTypesTests()
    {
        place = types.Type("place");
        room = types.Type("room", parent: place);
        hallway = types.Type("hallway", parent: place);
        robot = types.Type("robot");
    }

    ProblemBuilder New() => new ProblemBuilder("p", "d").Types(types);

    [Fact] public void Objects_AddsTypeFacts_InCallOrder()
    {
        var problem = New()
            .Facts(Fact("at", "r1", "hall1"))
            .Objects(("r1", robot), ("room1", room))
            .Build();
        Assert.Equal("((AT R1 HALL1) (ROBOT R1) (ROOM ROOM1))", SExprPrinter.Prin1(Lisp.List([.. problem.State])));
    }

    [Fact] public void Objects_BeforeTypes_Throws()
    {
        var e = Assert.Throws<ArgumentException>(() => new ProblemBuilder("p", "d").Objects(("r1", robot)));
        Assert.Contains("Types", e.Message);
    }

    [Fact] public void Objects_NullType_Throws()
    {
        var e = Assert.Throws<ArgumentException>(() => New().Objects(("r1", null!)));
        Assert.Contains("R1", e.Message);
    }

    [Fact] public void Objects_TypeFromOtherHierarchy_Throws()
    {
        var foreign = new TypeHierarchy().Type("box");
        var e = Assert.Throws<ArgumentException>(() => New().Objects(("b1", foreign)));
        Assert.Contains("B1", e.Message);
        Assert.Contains("BOX", e.Message);
    }

    [Fact] public void Objects_Duplicate_Throws()
    {
        var b = New().Objects(("r1", robot));
        var e = Assert.Throws<ArgumentException>(() => b.Objects(("r1", room)));
        Assert.Contains("R1", e.Message);
    }

    [Fact] public void Objects_Duplicate_InOneCall_Throws() =>
        Assert.Throws<ArgumentException>(() => New().Objects(("r1", robot), ("R1", robot)));

    [Fact] public void Objects_NonSymbol_Throws()
    {
        Assert.Throws<ArgumentException>(() => New().Objects((5, robot)));
        Assert.Throws<ArgumentException>(() => New().Objects((Var("x"), robot)));
        Assert.Throws<ArgumentException>(() => New().Objects((":k", robot)));
        Assert.Throws<ArgumentException>(() => New().Objects((Str("r1"), robot)));
    }

    [Fact] public void Objects_FailedCall_AddsNothing()
    {
        var b = New();
        Assert.Throws<ArgumentException>(() => b.Objects(("r1", robot), (5, robot)));
        Assert.Empty(b.Build().State);
        Assert.Empty(b.ObjectsOf(robot));
    }

    [Fact] public void ObjectsOf_IncludesSubtypes_InRegistrationOrder()
    {
        var b = New().Objects(("room1", room), ("r1", robot), ("hall1", hallway), ("room2", room));
        Assert.Equal(["ROOM1", "HALL1", "ROOM2"], b.ObjectsOf(place).Select(t => SExprPrinter.Prin1(t.Sexpr)));
        Assert.Equal(["ROOM1", "ROOM2"], b.ObjectsOf(room).Select(t => SExprPrinter.Prin1(t.Sexpr)));
    }

    [Fact] public void ObjectsOf_OtherHierarchy_Throws() =>
        Assert.Throws<ArgumentException>(() => New().ObjectsOf(new TypeHierarchy().Type("box")));

    [Fact] public void Types_CalledTwice_Throws() =>
        Assert.Throws<ArgumentException>(() => New().Types(types));
}
