// Getting-started sample for the C# SHOP3 port: docs/getting-started.md.
// The domain and the problems are defined in C# (DeliveryDomain.cs); nothing is read from files.
// Run from csharp/:  dotnet run --project samples/GettingStarted
using GettingStarted;
using Shop3;
using Shop3.Evaluation;
using Shop3.Planning;

// Register the domain once; then solve as many problems as needed.
var lib = new Shop3Library();
lib.AddDomain(DeliveryDomain.Build());

// 1. The first plan found.
Print("1. first plan", lib.FindPlans(DeliveryDomain.MorningMail()));

// 2. Search options: every plan, then the cheapest plan.
Print("2a. all plans", lib.FindPlans(DeliveryDomain.MorningMail(), new PlanOptions { Which = Which.All }));
Print("2b. cheapest plan", lib.FindPlans(DeliveryDomain.MorningMail(), new PlanOptions { OptimizeCost = true }));

// 3. Another situation is another problem: change the C# data, keep the domain.
Print("3a. robot starts in the office",
    lib.FindPlans(DeliveryDomain.Problem("from-office", robotAt: "office", DeliveryDomain.Rooms, DeliveryDomain.Mail)));
Print("3b. no corridor to the lab",
    lib.FindPlans(DeliveryDomain.Problem("no-lab", robotAt: "hall", ["office", "kitchen"], DeliveryDomain.Mail)));

static void Print(string title, PlanResult result)
{
    Console.WriteLine($"== {title}");
    if (result.Plans.Count == 0)
    {
        Console.WriteLine(result.TimedOut ? "   no plan (time limit reached)" : "   no plan");
        Console.WriteLine();
        return;
    }
    for (int p = 0; p < result.Plans.Count; p++)
    {
        var plan = result.Plans[p];
        Console.WriteLine($"   plan {p + 1}: {plan.Steps.Count} steps, cost {Numbers.FormatCost(plan.Cost)}");
        int i = 0;
        foreach (var step in plan.Steps)
        {
            // step.Operator is the action name (e.g. !MOVE); step.Arguments are its arguments (symbols print in upper case).
            Console.WriteLine($"   {++i,3}. {step.Operator} {string.Join(' ', step.Arguments)}");
        }
    }
    Console.WriteLine();
}
