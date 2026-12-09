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

    [Fact] public void Disabled_SameAsShop3Library()
    {
        var lib = GoalLibrary();
        var problem = lib.GetProblem("p");
        var expected = Dump(lib.FindPlans(problem));
        var hybrid = new HybridShop3Library(lib);
        Assert.Equal(expected, Dump(hybrid.FindPlans(problem)));
        Assert.Equal(expected, Dump(hybrid.FindPlans(problem, hybrid: null)));
        Assert.Equal(expected, Dump(hybrid.FindPlans(problem, hybrid: new HybridOptions())));
    }

    [Fact] public void Enabled_NoGoalTasks_SameAsShop3Library()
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
        Assert.Equal(expected, Dump(hybrid.FindPlans(problem, options, new HybridOptions { Enabled = true })));
    }

    [Fact] public void Options_Defaults()
    {
        var o = new HybridOptions();
        Assert.False(o.Enabled);
        Assert.Equal(ActionOrdering.DefinitionOrder, o.ActionOrdering);
        Assert.Equal(20, o.MaxStepsPerGoal);
        Assert.Null(o.Operators);
    }

    [Fact] public void Enabled_MaxStepsPerGoalBelowOne_Throws()
    {
        var lib = GoalLibrary();
        var hybrid = new HybridShop3Library(lib);
        var problem = lib.GetProblem("p");
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            hybrid.FindPlans(problem, hybrid: new HybridOptions { Enabled = true, MaxStepsPerGoal = 0 }));
        // Disabled: the option is not used, so it is not checked.
        Assert.Single(hybrid.FindPlans(problem, hybrid: new HybridOptions { MaxStepsPerGoal = 0 }).Plans);
    }
}
