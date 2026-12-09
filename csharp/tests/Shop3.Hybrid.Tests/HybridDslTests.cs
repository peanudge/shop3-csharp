using Shop3.Building;
using Shop3.Hybrid.Building;
using Shop3.Syntax;
using static Shop3.Building.Dsl;
using static Shop3.Hybrid.Building.HybridDsl;

namespace Shop3.Hybrid.Tests;

public class HybridDslTests
{
    [Fact] public void Goal_BuildsKeywordTask()
    {
        Assert.Equal("(:GOAL (ON LAMP1))", SExprPrinter.Prin1(Goal(Fact("on", "lamp1")).Sexpr));
        Assert.Equal(
            "(:GOAL (AND (ON A) (ON B)))",
            SExprPrinter.Prin1(Goal(And(Fact("on", "a"), Fact("on", "b"))).Sexpr));
    }

    [Fact] public void Goal_UsableAsMethodHeadAndProblemTask()
    {
        var light = Var("light");
        var domain = new DomainBuilder("light")
            .Operator(
                head: Task("!turn-on", light),
                pre: Fact("off", light),
                delete: [Fact("off", light)],
                add: [Fact("on", light)])
            .Method(
                head: Goal(Fact("on", light)),
                precondition: Fact("off", light),
                subtasks: Task("!turn-on", light))
            .Build();
        var problem = new ProblemBuilder("p", "light")
            .Facts(Fact("off", "lamp1"))
            .Tasks(Goal(Fact("on", "lamp1")))
            .Build();
        Assert.NotNull(domain);
        Assert.NotNull(problem);
    }

    [Fact] public void Goal_NullThrows() =>
        Assert.Throws<ArgumentNullException>(() => Goal(default)); // Cond is a struct: default holds no condition
}
