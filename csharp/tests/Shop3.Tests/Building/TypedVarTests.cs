using Shop3.Building;
using Shop3.Syntax;
using static Shop3.Building.Dsl;

namespace Shop3.Tests.Building;

/// <summary>ADR-026: <c>Var(name, type)</c> prints like <c>Var(name)</c> and carries its type only inside the builder.</summary>
public class TypedVarTests
{
    readonly TypeHierarchy types = new();
    readonly TypeSpec place, room, hallway, robot;

    public TypedVarTests()
    {
        place = types.Type("place");
        room = types.Type("room", parent: place);
        hallway = types.Type("hallway", parent: place);
        robot = types.Type("robot");
    }

    [Fact] public void TypedVar_SameSexprAsPlainVar()
    {
        Assert.Equal("?TO", SExprPrinter.Prin1(Var("to", place).Sexpr));
        Assert.Same(Var("to").Sexpr, Var("to", place).Sexpr);
    }

    [Fact] public void TypedVar_EqualsPlainVar()
    {
        Assert.Equal(Var("x"), Var("x", room));
        Assert.Equal(Var("x").GetHashCode(), Var("x", room).GetHashCode());
        Assert.Equal(Var("x", hallway), Var("x", room));
    }

    [Fact] public void TypedVar_NullType_Throws() =>
        Assert.Throws<ArgumentNullException>(() => Var("x", null!));

    [Fact] public void Task_CollectsParamTypes_InOrder_Once()
    {
        var r = Var("r", robot);
        var l = Var("l", place);
        var task = Task("!m", r, Var("x"), l, r);

        Assert.Equal(
            [(Symbol.Intern("?R"), robot), (Symbol.Intern("?L"), place)],
            task.ParamTypes);
    }

    [Fact] public void Task_Untyped_HasNoParamTypes() =>
        Assert.Empty(Task("!m", Var("x"), "a").ParamTypes);

    [Fact] public void Task_SameVarTwoTypes_Throws()
    {
        var e = Assert.Throws<ArgumentException>(() => Task("!m", Var("x", room), Var("x", hallway)));
        Assert.Contains("?X", e.Message);
    }

    [Fact] public void Task_SameVarTypedOnce_PlainElsewhere_KeepsType() =>
        Assert.Equal([(Symbol.Intern("?X"), room)], Task("!m", Var("x"), Var("x", room)).ParamTypes);

    [Fact] public void TaskExpr_EqualityIgnoresTypes()
    {
        // Cons compares by reference, so compare one S-expression carried with and without types.
        var typed = Task("!m", Var("x", room));
        var untyped = typed with { ParamTypes = [] };
        Assert.Equal(untyped, typed);
        Assert.Equal(untyped.GetHashCode(), typed.GetHashCode());
    }
}
