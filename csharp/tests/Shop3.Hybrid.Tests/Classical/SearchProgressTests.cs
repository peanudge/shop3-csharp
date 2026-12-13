using Shop3.Hybrid.Classical;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// How far has a classical search got, and can a caller stop it by the states it reached (issue #47, ADR-044)?
/// </summary>
public class SearchProgressTests
{
    static List<string> Show(IEnumerable<IReadOnlyList<object>> plans) =>
        [.. plans.Select(p => string.Join(" ", p.Select(a => SExprPrinter.Prin1(a))))];

    static (ClassicalGoalSearch Search, ShopState State, object Goal) Blocker()
    {
        var lib = new Shop3Library();
        var domain = BlockerLab.BuildDomain();
        lib.AddDomain(domain);
        var goal = BlockerLab.Goal.Sexpr;
        return (new ClassicalGoalSearch(domain, goal), lib.CreateState(BlockerLab.BuildProblem(busyArms: 2, nests: 8, labware: 4)), goal);
    }

    sealed class StateBudgetExceeded(int reached) : Exception($"{reached} states")
    {
        public int Reached { get; } = reached;
    }

    [Fact]
    public void ActionOverload_CallsAndPlans_AsOnMaster()
    {
        // Recorded on master 788747b: the Action callback runs during the projection and the reachability check
        // (5 calls here) and once per expansion (11), never per new state.
        var (search, state, goal) = Blocker();
        int calls = 0;

        var plans = Show(search.Plans(state, goal, 12, () => calls++).Take(5));

        Assert.Equal(16, calls);
        Assert.Equal(11, search.Stats.Expansions);
        Assert.Equal(
        [
            "(!PICK BLOCKER DST ARM1) (!PLACE BLOCKER SPARE ARM1) (!PICK F1 SRC ARM1) (!PLACE F1 DST ARM1)",
            "(!PICK BLOCKER DST ARM1) (!PLACE BLOCKER SPARE ARM1) (!PICK F1 SRC ARM1) (!PICK A3W4 A3N4 ARM3) (!PLACE F1 DST ARM1)",
            "(!PICK BLOCKER DST ARM1) (!PLACE BLOCKER SPARE ARM1) (!PICK F1 SRC ARM1) (!PICK A3W3 A3N3 ARM3) (!PLACE F1 DST ARM1)",
            "(!PICK BLOCKER DST ARM1) (!PLACE BLOCKER SPARE ARM1) (!PICK F1 SRC ARM1) (!PICK A3W2 A3N2 ARM3) (!PLACE F1 DST ARM1)",
            "(!PICK BLOCKER DST ARM1) (!PLACE BLOCKER SPARE ARM1) (!PICK F1 SRC ARM1) (!PICK A3W1 A3N1 ARM3) (!PLACE F1 DST ARM1)",
        ], plans);
    }

    [Fact]
    public void ProgressOverload_SamePlans_AndOneCallPerExpansionAndPerNewState()
    {
        var (search, state, goal) = Blocker();
        var (twin, twinState, _) = Blocker();
        var seen = new List<ClassicalProgress>();

        var plans = Show(search.Plans(state, goal, 12, seen.Add).Take(5));
        var plain = Show(twin.Plans(twinState, goal, 12, () => { }).Take(5));

        Assert.Equal(plain, plans);
        // Projection and reachability report no progress; each later call announces one expansion or one new state.
        Assert.Equal(5, seen.TakeWhile(p => p == default).Count());
        var during = seen.Skip(5).ToList();
        Assert.Equal(new ClassicalProgress(0, 1), during[0]); // the start state
        for (int i = 1; i < during.Count; i++)
        {
            int de = during[i].Expansions - during[i - 1].Expansions;
            int ds = during[i].StatesReached - during[i - 1].StatesReached;
            Assert.True((de, ds) is (1, 0) or (0, 1), $"call {i}: {during[i - 1]} -> {during[i]}");
        }
        Assert.Equal(search.Stats.Expansions, during[^1].Expansions);
        Assert.Equal(search.Stats.StatesReached, during[^1].StatesReached);
        Assert.Equal(5 + search.Stats.Expansions + search.Stats.StatesReached, seen.Count);
        Assert.Equal(twin.Stats.StatesReached, search.Stats.StatesReached);
    }

    [Fact]
    public void Generated_CountsDuplicates_AtLeastTheNewStates()
    {
        var (search, state, goal) = Blocker();

        search.Plans(state, goal, 12).Take(5).ToList();

        Assert.True(search.Stats.StatesReached > 1);
        // Every state but the start is some expansion's child; picking a piece up and putting it back down reaches a
        // state already stored, so children outnumber new states.
        Assert.True(search.Stats.Generated > search.Stats.StatesReached - 1,
            $"generated {search.Stats.Generated}, reached {search.Stats.StatesReached}");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    public void ThrowingOnceStatesReachedExceedsN_StopsWithExactlyNStates(int n)
    {
        var (unlimited, freeState, goal) = Blocker();
        unlimited.Plans(freeState, goal, 12).First();
        Assert.True(unlimited.Stats.StatesReached > n, $"the first plan needs only {unlimited.Stats.StatesReached} states");

        var (search, state, _) = Blocker();
        var e = Assert.Throws<StateBudgetExceeded>(() => search.Plans(state, goal, 12, p =>
        {
            if (p.StatesReached > n) throw new StateBudgetExceeded(p.StatesReached);
        }).First());

        Assert.Equal(n + 1, e.Reached);
        Assert.Equal(n, search.Stats.StatesReached);
    }

    [Fact]
    public void Stats_AccumulateOverPlansCalls()
    {
        var (search, state, goal) = Blocker();
        search.Plans(state, goal, 12).First();
        var (expansions, reached, generated) = (search.Stats.Expansions, search.Stats.StatesReached, search.Stats.Generated);

        search.Plans(state, goal, 12).First();

        Assert.Equal(2 * expansions, search.Stats.Expansions);
        Assert.Equal(2 * reached, search.Stats.StatesReached);
        Assert.Equal(2 * generated, search.Stats.Generated);
    }

    [Fact]
    public void Stats_ArePublicReadOnly()
    {
        var stats = typeof(ClassicalSearchStats);
        Assert.True(stats.IsPublic);
        Assert.True(typeof(ClassicalGoalSearch).GetProperty(nameof(ClassicalGoalSearch.Stats))!.GetMethod!.IsPublic);
        foreach (var name in new[] { "Expansions", "StatesReached", "Generated", "PreferredExpansions", "Projections" })
        {
            var p = stats.GetProperty(name)!;
            Assert.True(p.GetMethod!.IsPublic, name);
            Assert.False(p.SetMethod!.IsPublic, name);
        }
    }
}
