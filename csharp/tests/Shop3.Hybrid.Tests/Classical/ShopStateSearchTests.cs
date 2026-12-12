using Shop3.Hybrid.Classical;
using Shop3.Parsing;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// <see cref="ClassicalGoalSearch.Plans(ShopState, object, int, Action?)"/> (ADR-043) gives the plans of the internal
/// path, in the same order: from a state of its own, and from a reducer's view of the planner's state.
/// </summary>
public class ShopStateSearchTests
{
    static readonly Symbol GoalKw = Symbol.Keyword("GOAL");

    static List<string> Show(IEnumerable<IReadOnlyList<object>> plans) =>
        [.. plans.Select(p => string.Join(" ", p.Select(a => SExprPrinter.Prin1(a))))];

    [Fact]
    public void FromAShopState_TheSamePlansAsTheInternalPath()
    {
        var lib = new Shop3Library();
        var domain = BlockerLab.BuildDomain();
        lib.AddDomain(domain);
        var problem = BlockerLab.BuildProblem(busyArms: 2, nests: 8, labware: 4);
        var goal = BlockerLab.Goal.Sexpr;
        var state = lib.CreateState(problem);
        var twin = lib.CreateState(problem);

        var fromShopState = Show(new ClassicalGoalSearch(domain, goal).Plans(state, goal, 12).Take(5));
        var internalPath = Show(new ClassicalGoalSearch(domain, ClassicalLimits.Default, goal)
            .Plans(twin.Prover, twin.MixedState, goal, 12, () => { }).Take(5));

        Assert.Equal(5, fromShopState.Count);
        Assert.Equal(internalPath, fromShopState);
        // The planner's goal task gets the same first plan.
        var planned = new HybridShop3Library(lib).FindPlans(problem);
        Assert.Equal(fromShopState[0], string.Join(" ", planned.Plans[0].Steps.Select(s => SExprPrinter.Prin1(s.Action))));
    }

    /// <summary>A reducer that searches its goal task both ways on the planner's state, then yields nothing.</summary>
    sealed class SearchingReducer : ITaskReducer
    {
        public List<string>? FromView { get; private set; }
        public List<string>? Internal { get; private set; }
        public ShopState? Kept { get; private set; }

        public bool Claims(Symbol taskName) => ReferenceEquals(taskName, GoalKw);

        public IEnumerable<TaskReductionCandidate> Reduce(TaskReductionContext context)
        {
            var goal = ((Cons)((Cons)context.TaskBody).Cdr).Car;
            FromView = Show(new ClassicalGoalSearch(context.Domain, goal).Plans(context.View, goal, 12).Take(5));
            Internal = Show(new ClassicalGoalSearch(context.Domain, ClassicalLimits.Default, goal)
                .Plans(context.Prover, context.State, goal, 12, context.CheckLimits).Take(5));
            Kept = context.View;
            yield break;
        }
    }

    [Fact]
    public void FromAReducersView_TheSamePlansAsTheInternalPath_AndNotAfterTheCallback()
    {
        var lib = new Shop3Library();
        var domain = BlockerLab.BuildDomain();
        lib.AddDomain(domain);
        var reducer = new SearchingReducer();

        lib.FindPlans(BlockerLab.BuildProblem(busyArms: 2, nests: 8, labware: 4), new PlanOptions { TaskReducer = reducer });

        Assert.NotEmpty(reducer.FromView!);
        Assert.Equal(reducer.Internal, reducer.FromView);
        var goal = BlockerLab.Goal.Sexpr;
        Assert.Throws<InvalidOperationException>(() => new ClassicalGoalSearch(domain, goal).Plans(reducer.Kept!, goal, 12));
    }

    [Fact]
    public void PlansFromAView_EnumeratedAfterTheCallback_Throw()
    {
        IEnumerable<IReadOnlyList<object>>? lazy = null;
        var lib = new Shop3Library();
        var domain = BlockerLab.BuildDomain();
        lib.AddDomain(domain);
        var goal = BlockerLab.Goal.Sexpr;
        var reducer = new LambdaReducer(context => lazy = new ClassicalGoalSearch(domain, goal).Plans(context.View, goal, 12));

        lib.FindPlans(BlockerLab.BuildProblem(busyArms: 2, nests: 8, labware: 4), new PlanOptions { TaskReducer = reducer });

        Assert.NotNull(lazy);
        Assert.Throws<InvalidOperationException>(() => lazy!.First());
    }

    sealed class LambdaReducer(Action<TaskReductionContext> body) : ITaskReducer
    {
        public bool Claims(Symbol taskName) => ReferenceEquals(taskName, GoalKw);

        public IEnumerable<TaskReductionCandidate> Reduce(TaskReductionContext context)
        {
            body(context);
            yield break;
        }
    }
}
