using Shop3.Hybrid;
using Shop3.Hybrid.Classical;
using Shop3.Syntax;

namespace Shop3.Scenarios;

/// <summary>
/// An embedding program runs the classical goal search from a public <see cref="ShopState"/> (ADR-043), with no
/// access to Shop3's or Shop3.Hybrid's internals, and gets the plan the planner's goal task gets.
/// </summary>
public class ClassicalSearchScenarios
{
    const string Lights = """
        (defdomain light
          ((:action turn-on
             :parameters (?l)
             :precondition (off ?l)
             :effect (and (not (off ?l)) (on ?l)))
           (:action repair
             :parameters (?l)
             :precondition (broken ?l)
             :effect (and (not (broken ?l)) (off ?l)))))
        (defproblem p light
          ((off lamp1) (broken lamp2))
          ((:goal (and (on lamp1) (on lamp2)))))
        """;

    const string Goal = "(and (on lamp1) (on lamp2))";

    static string P(object x) => SExprPrinter.Prin1(x);

    [Fact]
    public void ASearchFromAShopState_GivesTheGoalTasksPlan_AndItReachesTheGoal()
    {
        var lib = new Shop3Library();
        lib.LoadText(Lights);
        var state = lib.CreateState(lib.LastProblem!);
        var planned = new HybridShop3Library(lib).FindPlans(lib.LastProblem!);

        var search = new ClassicalGoalSearch(lib.LastDomain!, SExprReader.ReadOne(Goal));
        var plan = search.Plans(state, Goal, maxDepth: 10).First();

        Assert.Equal(planned.Plans[0].Steps.Select(s => P(s.Action)), plan.Select(P));
        Assert.False(state.Holds(Goal)); // the search only reads the state
        foreach (var action in plan) Assert.True(state.TryApply(action).Succeeded, P(action));
        Assert.True(state.Holds(Goal));
    }

    [Fact]
    public void ASearchFromAShopState_AGoalThatHolds_IsOneEmptyPlan_AndAnUnreachableOneNone()
    {
        var lib = new Shop3Library();
        lib.LoadText(Lights);
        var state = lib.CreateState(lib.LastProblem!);
        var search = new ClassicalGoalSearch(lib.LastDomain!, ClassicalLimits.Default, SExprReader.ReadOne(Goal));

        Assert.Empty(Assert.Single(search.Plans(state, "(off lamp1)", maxDepth: 10)));
        Assert.Empty(search.Plans(state, "(on lamp3)", maxDepth: 10));
    }

    sealed class TooManyStates(int reached) : Exception($"{reached} states reached");

    [Fact]
    public void AnEmbeddingProgram_ReadsTheSearchCounters_AndStopsTheSearchByStatesReached()
    {
        var lib = new Shop3Library();
        lib.LoadText(Lights);
        var state = lib.CreateState(lib.LastProblem!);
        var search = new ClassicalGoalSearch(lib.LastDomain!, SExprReader.ReadOne(Goal));

        Assert.NotEmpty(search.Plans(state, Goal, maxDepth: 10).First());
        ClassicalSearchStats stats = search.Stats;
        Assert.True(stats.Expansions > 0);
        Assert.True(stats.StatesReached > 2);
        Assert.True(stats.Generated >= stats.StatesReached - 1);

        var limited = new ClassicalGoalSearch(lib.LastDomain!, SExprReader.ReadOne(Goal));
        Assert.Throws<TooManyStates>(() => limited.PlansWithProgress(state, Goal, maxDepth: 10, onProgress: p =>
        {
            if (p.StatesReached > 2) throw new TooManyStates(p.StatesReached);
        }).First());
        Assert.Equal(2, limited.Stats.StatesReached);
    }

    [Fact]
    public void PlansWithoutProgress_StillTakesNull_AndAParameterlessDelegate()
    {
        // The progress callback has its own method name (ADR-044), so these calls to Plans compile as they did before.
        var lib = new Shop3Library();
        lib.LoadText(Lights);
        var state = lib.CreateState(lib.LastProblem!);
        var search = new ClassicalGoalSearch(lib.LastDomain!, SExprReader.ReadOne(Goal));
        int calls = 0;

        var a = search.Plans(state, Goal, 10, null).First();
        var b = search.Plans(state, Goal, 10, checkLimits: null).First();
        var c = search.Plans(state, Goal, 10, delegate { calls++; }).First();

        Assert.Equal(a.Select(P), b.Select(P));
        Assert.Equal(a.Select(P), c.Select(P));
        Assert.True(calls > 0);
    }
}
