using Shop3.Planning;

namespace Shop3.Tests;

/// <summary>Pins the embedding surface: engine types stay internal so hosts go through <see cref="Shop3Library"/>.</summary>
public class PublicApiTests
{
    [Theory]
    [InlineData(typeof(Planner))]
    public void EngineType_IsNotPublic(Type type) => Assert.False(type.IsPublic, $"{type.FullName} must be internal");
}
