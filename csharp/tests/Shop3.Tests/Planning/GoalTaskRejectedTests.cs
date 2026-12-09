using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Tests.Planning;

/// <summary>
/// ADR-018: <c>Shop3Library</c> does not plan goal tasks <c>(:goal g)</c>. They parse and build as before (a domain may be
/// shared with <c>HybridShop3Library</c>), but planning one without a reducer that claims <c>:GOAL</c> throws, even when the
/// domain has <c>:GOAL</c> methods. The Lisp takes the method path instead (an intended difference).
/// </summary>
public class GoalTaskRejectedTests
{
    const string Domain = """
        (defdomain light
          ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:method (:goal (on ?l)) ((off ?l)) ((!turn-on ?l)))
           (:method (all-on) () ((:goal (on lamp1))))))
        """;

    static PlanResult Run(string tasks, PlanOptions? options = null)
    {
        var lib = new Shop3Library();
        lib.LoadText(Domain + $"""

            (defproblem p light ((off lamp1)) {tasks})
            """);
        return lib.FindPlans(lib.LastProblem!, options);
    }

    [Fact] public void GoalTaskInProblem_WithGoalMethod_Throws()
    {
        var e = Assert.Throws<ShopPlanningException>(() => Run("((:goal (on lamp1)))"));
        Assert.Contains("HybridShop3Library", e.Message);
        Assert.Contains("(ON LAMP1)", e.Message);
    }

    [Fact] public void GoalTaskInMethodSubtasks_Throws() =>
        Assert.Throws<ShopPlanningException>(() => Run("((all-on))"));

    [Fact] public void ReducerNotClaimingGoal_Throws()
    {
        var reducer = new NeverClaims();
        Assert.Throws<ShopPlanningException>(() => Run("((:goal (on lamp1)))", new PlanOptions { TaskReducer = reducer }));
    }

    [Fact] public void NoGoalTask_Unchanged()
    {
        var r = Run("((!turn-on lamp1))");
        Assert.Equal("(!TURN-ON LAMP1)", SExprPrinter.Prin1(Assert.Single(r.Plans[0].Steps).Action));
    }

    sealed class NeverClaims : ITaskReducer
    {
        public bool Claims(Symbol taskName) => false;
        public IEnumerable<TaskReductionCandidate> Reduce(TaskReductionContext context) => [];
    }
}
