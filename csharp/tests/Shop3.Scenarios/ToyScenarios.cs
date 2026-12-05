using Shop3.Building;
using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Planning;
using static Shop3.Building.Dsl;

namespace Shop3.Scenarios;

/// <summary>
/// SHOP3's toy examples written with the C# builder, checked against the oracle files of their .lisp versions
/// (tests/fixtures/toy/basic.lisp, optimize.lisp).
/// </summary>
public class ToyScenarios
{
    [Fact]
    public void Basic()
    {
        var a = Var("a");
        var x = Var("x");
        var y = Var("y");
        var domain = new DomainBuilder("basic-example")
            .Operator(Task("!pickup", a), add: [Fact("have", a)])
            .Operator(Task("!drop", a), pre: Fact("have", a), delete: [Fact("have", a)])
            .Method(Task("swap", x, y),
                Branch(Fact("have", x), Task("!drop", x), Task("!pickup", y)),
                Branch(Fact("have", y), Task("!drop", y), Task("!pickup", x)))
            .Build();

        ScenarioAssert.Solves(new(
            Name: "basic",
            Domain: domain,
            Problem: new ProblemBuilder("problem1", "basic-example")
                .Facts(Fact("have", "banjo"))
                .Tasks(Task("swap", "banjo", "kiwi"))
                .Build(),
            Options: new PlanOptions(),
            ExpectedPlans: [["(!DROP BANJO)", "(!PICKUP KIWI)"]],
            OracleExpectedPath: "tests/fixtures/toy/basic.first.expected"));
    }

    // Three ways to get money; :optimize-cost keeps the cheapest. Costs are single-floats (15f, 0.1f) as in the
    // .lisp file's 15.0 and .1 — a plain C# 0.1 would be the Lisp double 0.1d0.
    [Fact]
    public void LoanOptimize()
    {
        var result = ScenarioAssert.Solves(new(
            Name: "loan-optimize",
            Domain: LoanDomain(),
            Problem: new ProblemBuilder("p-150-both", "loan")
                .Facts(Fact("have-credit-card", 1001), Fact("have-house", 1001))
                .Tasks(Task("get-money", 150, 1001))
                .Build(),
            Options: new PlanOptions { OptimizeCost = true },
            ExpectedPlans: [["(!BORROW-CREDIT-CARD 150 1001)", "(!PAY-CREDIT-CARD-INTEREST 1001)"]],
            OracleExpectedPath: "tests/fixtures/toy/optimize.p150-first.expected"));

        Assert.Equal("30.00", Numbers.FormatCost(result.Plans[0].Cost));
    }

    static Domain LoanDomain()
    {
        var amount = Var("ammt");
        var account = Var("acct");
        return new DomainBuilder("loan")
            .Operator(Task("!borrow-mortgage", amount, account), add: [Fact("debt", amount, account)], cost: 15f)
            .Operator(Task("!borrow-credit-card", amount, account), add: [Fact("debt", amount, account)], cost: 0f)
            .Operator(Task("!procrastinate"), cost: 0f)
            .Operator(Task("!pay-mortgage-interest", account), pre: Fact("debt", amount, account), cost: Mul(0.1f, amount))
            .Operator(Task("!pay-credit-card-interest", account), pre: Fact("debt", amount, account), cost: Mul(0.2f, amount))
            .Method(Task("get-money", amount, account),
                Branch(Fact("have-credit-card", account),
                    Ordered(Task("!borrow-credit-card", amount, account), Task("!pay-credit-card-interest", account))))
            .Method(Task("get-money", amount, account),
                Branch(Fact("have-house", account),
                    Ordered(Task("!borrow-mortgage", amount, account), Task("!pay-mortgage-interest", account))))
            .Method(Task("get-money", amount, account),
                Branch(Fact("have-house", account),
                    Ordered(Task("!procrastinate"), Task("!borrow-mortgage", amount, account), Task("!pay-mortgage-interest", account))))
            .Build();
    }
}
