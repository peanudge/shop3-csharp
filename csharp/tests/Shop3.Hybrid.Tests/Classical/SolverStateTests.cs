using Shop3.Hybrid.Classical;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>Which dynamic atoms hold now? The solver's state is a bitset over the grounding's atom ids.</summary>
public class SolverStateTests
{
    [Fact]
    public void From_StateOutsideClosure_ReturnsNull()
    {
        var s = GrounderTests.Load(GrounderTests.Delivery);
        var g = SmallGrounding.Delivery(s, GrounderTests.State(GrounderTests.DeliveryState));
        Assert.NotNull(SolverState.From(GrounderTests.State(GrounderTests.DeliveryState), g, s.Statics));
        Assert.Null(SolverState.From(GrounderTests.State("((robot r1) (at r1 a) (at r1 z))"), g, s.Statics));
    }

    [Fact]
    public void From_IgnoresStaticAtoms_AndHasReflectsState()
    {
        var s = GrounderTests.Load(GrounderTests.Delivery);
        var g = SmallGrounding.Delivery(s, GrounderTests.State(GrounderTests.DeliveryState));
        var st = SolverState.From(GrounderTests.State(GrounderTests.DeliveryState), g, s.Statics)!;
        Assert.True(st.Has(SmallGrounding.Id(g, "(at r1 a)")));
        Assert.False(st.Has(SmallGrounding.Id(g, "(at r1 b)")));
    }

    [Fact]
    public void Apply_DeleteThenAdd()
    {
        var s = GrounderTests.Load(GrounderTests.Delivery);
        var g = SmallGrounding.Delivery(s, GrounderTests.State(GrounderTests.DeliveryState));
        var st = SolverState.From(GrounderTests.State(GrounderTests.DeliveryState), g, s.Statics)!;
        var at = SmallGrounding.Id(g, "(at r1 a)");
        var both = new GroundAction(SExprReader.ReadOne("(!noop)"), 0, [at], [], [at], [at]);
        Assert.True(st.Apply(both).Has(at));

        var move = g.Actions.First(a => SExprPrinter.Prin1(a.Head) == "(!MOVE R1 A B)");
        Assert.True(st.IsApplicable(move));
        var after = st.Apply(move);
        Assert.False(after.Has(at));
        Assert.True(after.Has(SmallGrounding.Id(g, "(at r1 b)")));
        Assert.False(after.IsApplicable(move));
        Assert.True(st.Has(at)); // immutable
    }

    [Fact]
    public void IsApplicable_NegativeAtomBlocks()
    {
        var s = GrounderTests.Load(GrounderTests.Delivery);
        var g = SmallGrounding.Delivery(s, GrounderTests.State(GrounderTests.DeliveryState));
        var st = SolverState.From(GrounderTests.State(GrounderTests.DeliveryState), g, s.Statics)!;
        var blocked = new GroundAction(SExprReader.ReadOne("(!x)"), 0, [], [SmallGrounding.Id(g, "(at r1 a)")], [], []);
        Assert.False(st.IsApplicable(blocked));
    }

    [Fact]
    public void EqualStates_EqualHash()
    {
        var s = GrounderTests.Load(GrounderTests.Delivery);
        var g = SmallGrounding.Delivery(s, GrounderTests.State(GrounderTests.DeliveryState));
        var a = SolverState.From(GrounderTests.State(GrounderTests.DeliveryState), g, s.Statics)!;
        var b = SolverState.From(GrounderTests.State(GrounderTests.DeliveryState), g, s.Statics)!;
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        var moved = a.Apply(g.Actions.First(x => SExprPrinter.Prin1(x.Head) == "(!MOVE R1 A B)"));
        Assert.NotEqual(a, moved);
    }

    [Fact]
    public void MultiWordBitset_HasApplyEqualityAcrossWordBoundary()
    {
        const int N = 130;
        var conn = string.Join(" ", Enumerable.Range(0, N - 1).Select(i => $"(connected l{i} l{i + 1})"));
        var init = GrounderTests.State($"((robot r1) {conn} (at r1 l0))");
        var s = GrounderTests.Load(GrounderTests.Delivery);
        var g = SmallGrounding.Delivery(s, init);
        Assert.True(g.Atoms.Count > 64);
        var st = SolverState.From(init, g, s.Statics)!;
        var seen = new HashSet<SolverState> { st };
        for (int i = 0; i < N - 1; i++)
        {
            var move = g.Actions.Single(a => SExprPrinter.Prin1(a.Head) == $"(!MOVE R1 L{i} L{i + 1})");
            Assert.True(st.IsApplicable(move));
            var next = st.Apply(move);
            Assert.False(next.Has(SmallGrounding.Id(g, $"(at r1 l{i})")));
            Assert.True(next.Has(SmallGrounding.Id(g, $"(at r1 l{i + 1})")));
            Assert.True(seen.Add(next));
            var again = SolverState.From(GrounderTests.State($"((robot r1) {conn} (at r1 l{i + 1}))"), g, s.Statics)!;
            Assert.Equal(next, again);
            Assert.Equal(next.GetHashCode(), again.GetHashCode());
            st = next;
        }
    }
}
