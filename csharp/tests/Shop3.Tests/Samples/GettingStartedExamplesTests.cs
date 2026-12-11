using GettingStarted.Examples;
using Shop3.Evaluation;
using Shop3.Json;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;
using D = Shop3.Building.Dsl;

namespace Shop3.Tests.Samples;

/// <summary>
/// <c>samples/GettingStarted/Examples/</c> 01–09: each example gives the results its comments describe. The plans of
/// 02 and 04–06 were checked against the Lisp original (the same domains written as <c>.lisp</c>, run with
/// <c>../scripts/lisp/plan.sh</c> and <c>run.sh</c>).
/// </summary>
public class GettingStartedExamplesTests
{
    static PlanResult Solve(Domain domain, Problem problem, PlanOptions? options = null)
    {
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        return lib.FindPlans(problem, options);
    }

    static string[] Steps(Plan plan) => [.. plan.Steps.Select(s => SExprPrinter.Prin1(s.Action))];

    static string Cost(Plan plan) => Numbers.FormatCost(plan.Cost);

    static readonly PlanOptions All = new() { Which = Which.All };

    [Fact]
    public void E01_Lights()
    {
        var domain = LightsExample.BuildDomain();
        Assert.Equal(["(!TURN-ON LAMP)", "(!TURN-ON CEILING)"], Steps(Solve(domain, LightsExample.AllOn()).Plans.Single()));
        Assert.Empty(Solve(domain, LightsExample.MakeOn("desk")).Plans.Single().Steps);
        Assert.Empty(Solve(domain, LightsExample.MakeOn("garage")).Plans);
    }

    [Fact]
    public void E02_Delivery()
    {
        var domain = DeliveryExample.BuildDomain();
        var morning = Solve(domain, DeliveryExample.MorningMail()).Plans.Single();
        Assert.Equal(11, morning.Steps.Count);
        Assert.Equal(["(!MOVE R1 HALL OFFICE)", "(!PICK-UP R1 LETTER OFFICE)"], Steps(morning).Take(2));
        Assert.Equal(10, Solve(domain, DeliveryExample.FromOffice()).Plans.Single().Steps.Count);
        var closed = Solve(domain, DeliveryExample.LabClosed());
        Assert.Empty(closed.Plans);
        Assert.False(closed.TimedOut);
    }

    [Fact]
    public void E03_TravelCosts()
    {
        var domain = TravelCostExample.BuildDomain();
        var problem = TravelCostExample.ParkThenOffice();

        Assert.Equal("10.00", Cost(Solve(domain, problem).Plans.Single()));
        var all = Solve(domain, problem, All).Plans;
        Assert.Equal(6, all.Count);
        Assert.Equal(["4.00"], Solve(domain, problem, new PlanOptions { Which = Which.All, OptimizeCost = true }).Plans.Select(Cost));
        var cheapest = Solve(domain, problem, new PlanOptions { OptimizeCost = true }).Plans.Single();
        Assert.Equal(["(!WALK HOME PARK 2)", "(!BUS PARK OFFICE)"], Steps(cheapest));
        Assert.Equal(3, Solve(domain, problem, new PlanOptions { PlanNumLimit = 3 }).Plans.Count);
        Assert.Equal(6, Solve(domain, problem, new PlanOptions { Which = Which.All, PlanNumLimit = 3 }).Plans.Count);
    }

    [Fact]
    public void E04_Cleaning()
    {
        var result = Solve(CleaningExample.BuildDomain(), CleaningExample.Tonight(), new PlanOptions { CollectState = true });
        Assert.Equal(
            ["(!GO DOCK KITCHEN)", "(!CLEAN KITCHEN 3 1)", "(!GO KITCHEN DOCK)", "(!CHARGE 1)", "(!GO DOCK LAB)",
             "(!CLEAN LAB 10 8)", "(!REPORT-SKIPPED (STORAGE))", "(!LIGHTS-OFF)", "(!GO LAB DOCK)"],
            Steps(result.Plans.Single()));
        var final = result.FinalStates![0].Select(a => SExprPrinter.Prin1(a)).ToList();
        Assert.Contains("(BATTERY R1 8)", final);
        Assert.DoesNotContain(final, a => a.StartsWith("(LIGHT-ON"));
    }

    [Fact]
    public void E05_Dispatch()
    {
        var domain = DispatchExample.BuildDomain();
        var any = Solve(domain, DispatchExample.Fetch("fetch-any")).Plans.Single();
        Assert.Equal(["(!DISPATCH R2 CUP 2)", "(!DISPATCH R1 ENGINE 8)"], Steps(any));
        Assert.Equal("10.00", Cost(any));
        Assert.Equal("8.00", Cost(Solve(domain, DispatchExample.Fetch("fetch-first")).Plans.Single()));
        var nearest = Solve(domain, DispatchExample.Fetch("fetch-nearest")).Plans.Single();
        Assert.Equal(["(!DISPATCH R3 CUP 0)", "(!DISPATCH R1 ENGINE 8)"], Steps(nearest));
    }

    [Fact]
    public void E06_Breakfast()
    {
        var plain = BreakfastExample.BuildDomain(protect: false);
        var lib = new Shop3Library();
        lib.AddDomain(plain);
        lib.AddDomain(BreakfastExample.BuildDomain(protect: true));
        int Count(string domain, Shop3.Building.TaskExpr tasks) =>
            lib.FindPlans(new Shop3.Building.ProblemBuilder("p", domain).Tasks(tasks).Build(), All).Plans.Count;

        Assert.Equal(15, Count("breakfast", D.Unordered(D.Task("make-coffee"), D.Task("make-toast"))));
        Assert.Equal(1, Count("breakfast", D.Ordered(D.Task("make-coffee"), D.Task("make-toast"))));
        Assert.Equal(10, Count("breakfast", D.Unordered(D.Task("make-coffee-hot"), D.Task("make-toast"))));
        var rinse = D.Unordered(D.Task("make-coffee"), D.Task("!rinse", "mug"));
        Assert.Equal(5, Count("breakfast", rinse));
        Assert.Equal(4, Count("breakfast-protected", rinse));
    }

    [Fact]
    public void E07_LiquidHandling()
    {
        var domain = LiquidHandlingExample.BuildDomain();
        var prepare = Solve(domain, LiquidHandlingExample.Prepare()).Plans.Single();
        Assert.Equal(9, prepare.Steps.Count);
        Assert.Equal("24.00", Cost(prepare));
        Assert.Equal("(!ASPIRATE RESERVOIR 200 500 300)", Steps(prepare)[0]);
        Assert.Empty(Solve(domain, LiquidHandlingExample.ToOfflineDeck()).Plans);
    }

    [Fact]
    public void E08_TimeLimitOnABlockedRequest()
    {
        var result = Solve(DeliveryExample.BuildDomain(), ResultsExample.OneBlockedRequest(),
            new PlanOptions { TimeLimit = TimeSpan.FromMilliseconds(200) });
        Assert.Empty(result.Plans);
        Assert.True(result.TimedOut);
    }

    [Fact]
    public void E09_TextAndJson()
    {
        var text = new Shop3Library();
        text.Functions.Register("door-open", (Func<string, bool>)(room => room != "LAB"));
        text.LoadText(TextAndJsonExample.DoorsLisp);
        Assert.Equal(["(!ENTER OFFICE)", "(!WAIT)"], Steps(text.FindPlans("visit-office").Plans.Single()));

        var check = ShopJson.Validate(TextAndJsonExample.BrokenDomain);
        Assert.Equal(2, check.Errors.Count);
        Assert.Single(check.Warnings);
    }
}
