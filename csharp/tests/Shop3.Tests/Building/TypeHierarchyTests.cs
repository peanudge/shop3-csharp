using Shop3.Building;

namespace Shop3.Tests.Building;

/// <summary>ADR-026: types are made only through one <see cref="TypeHierarchy"/>, which can be read back.</summary>
public class TypeHierarchyTests
{
    [Fact] public void Type_RecordsNameParentAndOrder()
    {
        var types = new TypeHierarchy();
        var place = types.Type("place");
        var room = types.Type("room", parent: place);
        var robot = types.Type("robot");

        Assert.Equal(["PLACE", "ROOM", "ROBOT"], types.Types.Select(t => t.Name));
        Assert.Same(place, room.Parent);
        Assert.Null(robot.Parent);
        Assert.Same(types, room.Hierarchy);
        Assert.Equal("ROOM", room.ToString());
    }

    [Fact] public void SubtypesOf_IsTransitive_InCreationOrder()
    {
        var types = new TypeHierarchy();
        var place = types.Type("place");
        var room = types.Type("room", parent: place);
        var lab = types.Type("lab", parent: room);
        var hallway = types.Type("hallway", parent: place);

        Assert.Equal([room, lab, hallway], types.SubtypesOf(place));
        Assert.Equal([lab], types.SubtypesOf(room));
        Assert.Empty(types.SubtypesOf(lab));
    }

    [Theory, InlineData("object"), InlineData("OBJECT"), InlineData("Object")]
    public void Type_Object_Throws(string name)
    {
        var e = Assert.Throws<ArgumentException>(() => new TypeHierarchy().Type(name));
        Assert.Contains("object", e.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact] public void Type_DuplicateName_Throws()
    {
        var types = new TypeHierarchy();
        types.Type("room");
        var e = Assert.Throws<ArgumentException>(() => types.Type("ROOM"));
        Assert.Contains("ROOM", e.Message);
    }

    [Fact] public void Type_ParentFromOtherHierarchy_Throws()
    {
        var other = new TypeHierarchy().Type("place");
        var e = Assert.Throws<ArgumentException>(() => new TypeHierarchy().Type("room", parent: other));
        Assert.Contains("PLACE", e.Message);
    }

    [Theory, InlineData("?x"), InlineData(":k"), InlineData("a b"), InlineData("")]
    public void Type_BadSymbolName_Throws(string name) =>
        Assert.Throws<ArgumentException>(() => new TypeHierarchy().Type(name));

    [Fact] public void Contains_FalseForOtherHierarchy()
    {
        var types = new TypeHierarchy();
        var room = types.Type("room");
        Assert.True(types.Contains(room));
        Assert.False(new TypeHierarchy().Contains(room));
    }

    [Fact] public void SubtypesOf_OtherHierarchy_Throws()
    {
        var room = new TypeHierarchy().Type("room");
        Assert.Throws<ArgumentException>(() => new TypeHierarchy().SubtypesOf(room));
    }
}
