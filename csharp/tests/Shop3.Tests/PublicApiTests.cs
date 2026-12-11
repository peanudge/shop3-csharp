using Shop3.Building;
using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Parsing;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Tests;

/// <summary>Pins the embedding surface: engine types stay internal so hosts go through <see cref="Shop3Library"/>.</summary>
public class PublicApiTests
{
    [Theory]
    [InlineData(typeof(Planner))]
    [InlineData(typeof(TheoremProver))]
    [InlineData(typeof(MixedState))]
    [InlineData(typeof(Unifier))]
    [InlineData(typeof(Bindings))]
    [InlineData(typeof(ShopUnion))]
    [InlineData(typeof(DomainParser))]
    [InlineData(typeof(ProblemParser))]
    [InlineData(typeof(TaskNet))]
    [InlineData(typeof(TaskNetEvaluation))]
    [InlineData(typeof(Evaluator))]
    public void EngineType_IsNotPublic(Type type) => Assert.False(type.IsPublic, $"{type.FullName} must be internal");

    // Final review I6: the types a host needs stay public.
    [Theory]
    [InlineData(typeof(Shop3Library))] [InlineData(typeof(PlanOptions))] [InlineData(typeof(PlanResult))]
    [InlineData(typeof(Plan))] [InlineData(typeof(PlanStep))] [InlineData(typeof(Which))] [InlineData(typeof(Domain))]
    [InlineData(typeof(Problem))] [InlineData(typeof(DomainBuilder))] [InlineData(typeof(ProblemBuilder))]
    [InlineData(typeof(Dsl))] [InlineData(typeof(FunctionRegistry))] [InlineData(typeof(LispFunction))]
    [InlineData(typeof(Symbol))] [InlineData(typeof(Lisp))] [InlineData(typeof(Cons))] [InlineData(typeof(Numbers))]
    [InlineData(typeof(SExprReader))] [InlineData(typeof(SExprPrinter))] [InlineData(typeof(PlanFormatter))]
    [InlineData(typeof(TypeHierarchy))] [InlineData(typeof(TypeSpec))]
    public void HostType_IsPublic(Type type) => Assert.True(type.IsPublic, $"{type.FullName} must stay public");

    // Ledger 200: callers must not flip whether an expression is passed to a lambda as data.
    [Fact] public void ExprIsTerm_IsNotPublic() =>
        Assert.False(typeof(Expr).GetProperty(nameof(Expr.IsTerm), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!.GetMethod!.IsPublic);

    // Ledger 162: CheckInterval 0 made the prover divide by zero.
    [Theory, InlineData(0), InlineData(-1)]
    public void CheckInterval_NotPositive_Throws(int value) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new TheoremProver(new Domain("D", Symbol.Nil), new Evaluator(new FunctionRegistry())) { CheckInterval = value });

    // Final review M3 (ledger 133): one catch for every error the library raises about domains, problems and planning.
    [Theory]
    [InlineData(typeof(DomainParseException))] [InlineData(typeof(UnsupportedLispException))] [InlineData(typeof(ReaderException))]
    [InlineData(typeof(ShopEvaluationException))] [InlineData(typeof(ShopPlanningException))] [InlineData(typeof(TheoremProverException))]
    [InlineData(typeof(NonGroundException))] [InlineData(typeof(IncorrectArityException))]
    public void Exception_DerivesFromShop3Exception(Type type) => Assert.True(typeof(Shop3Exception).IsAssignableFrom(type));
}
