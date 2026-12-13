using Shop3.Building;
using Shop3.Hybrid.Building;
using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Building.Dsl;
using static Shop3.Hybrid.Building.HybridDsl;

namespace Shop3.Hybrid.Tests;

public class LibraryTests
{
    static string Dump(PlanResult r) =>
        string.Join("|", r.Plans.Select(p =>
            string.Join(";", p.Steps.Select(s => SExprPrinter.Prin1(s.Action))) + "#" + SExprPrinter.Prin1(p.Cost)));

    static Shop3Library GoalLibrary()
    {
        var light = Var("light");
        var lib = new Shop3Library();
        lib.AddDomain(new DomainBuilder("light")
            .Operator(
                head: Task("!turn-on", light),
                pre: Fact("off", light),
                delete: [Fact("off", light)],
                add: [Fact("on", light)])
            .Method(
                head: Goal(Fact("on", light)),
                precondition: Fact("off", light),
                subtasks: Task("!turn-on", light))
            .Build());
        lib.AddProblem(new ProblemBuilder("p", "light")
            .Facts(Fact("off", "lamp1"))
            .Tasks(Goal(Fact("on", "lamp1")))
            .Build());
        return lib;
    }

    [Fact] public void GoalTask_Shop3LibraryRejects_HybridPlans()
    {
        var lib = GoalLibrary();
        var problem = lib.GetProblem("p");
        Assert.Throws<ShopPlanningException>(() => lib.FindPlans(problem));
        var hybrid = new HybridShop3Library(lib);
        const string expected = "(!TURN-ON LAMP1)#1.0";
        Assert.Equal(expected, Dump(hybrid.FindPlans(problem)));
        Assert.Equal(expected, Dump(hybrid.FindPlans(problem, hybrid: null)));
        Assert.Equal(expected, Dump(hybrid.FindPlans(problem, hybrid: new HybridOptions())));
    }

    [Fact] public void NoGoalTasks_SameAsShop3Library()
    {
        var lib = new Shop3Library();
        lib.LoadText("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:method (all-on)
                 ((off ?l))
                 ((!turn-on ?l)))))
            (defproblem light-problem light
              ((off lamp1) (off lamp2))
              ((all-on)))
            """);
        var problem = lib.GetProblem("light-problem");
        var options = new PlanOptions { Which = Which.All };
        var expected = Dump(lib.FindPlans(problem, options));
        var hybrid = new HybridShop3Library(lib);
        Assert.Equal(expected, Dump(hybrid.FindPlans(problem, options)));
    }

    [Fact] public void Options_Defaults() => Assert.Equal(100, new HybridOptions().MaxStepsPerGoal);

    [Fact] public void HybridOptions_OnlyMaxStepsPerGoal()
    {
        var properties = typeof(HybridOptions)
            .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Select(p => p.Name)
            .ToList();
        Assert.Equal(["MaxStepsPerGoal"], properties);
        // No public option enums remain (the goal-search mode and the action ordering went with the depth-first path).
        // The classical search and its limits are public for a search from a ShopState (ADR-043), its progress and
        // counters too (ADR-044).
        var publicTypes = typeof(HybridOptions).Assembly.GetExportedTypes().Select(t => t.Name).Order(StringComparer.Ordinal);
        Assert.Equal(["ClassicalGoalSearch", "ClassicalLimits", "ClassicalProgress", "ClassicalSearchStats", "HybridDsl",
            "HybridOptions", "HybridShop3Library"], publicTypes);
    }

    [Fact] public void MaxStepsPerGoalBelowOne_Throws()
    {
        var lib = GoalLibrary();
        var hybrid = new HybridShop3Library(lib);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            hybrid.FindPlans(lib.GetProblem("p"), hybrid: new HybridOptions { MaxStepsPerGoal = 0 }));
    }
}
