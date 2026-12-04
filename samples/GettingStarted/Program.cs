// Getting-started sample for the C# SHOP3 port: docs/getting-started/csharp.md.
// Run from the repository root:  dotnet run --project samples/GettingStarted
using GettingStarted;
using Shop3;
using Shop3.Evaluation;
using Shop3.Planning;

// 1. Text front end: load a SHOP3 .lisp file (defdomain + defproblem) and solve a problem by name.
var fromText = new Shop3Library();
fromText.LoadFile(Path.Combine(RepoRoot(), "docs", "getting-started", "delivery.lisp"));
Print("1. delivery.lisp, first plan", fromText.FindPlans("morning-mail"));

// 2. C# builder: the same domain and problem, written in C#.
var fromCode = new Shop3Library();
fromCode.AddDomain(DeliveryDomain.Build());
Print("2. C# builder, first plan", fromCode.FindPlans(DeliveryDomain.MorningMail()));

// 3. Search options: every plan, then the cheapest plan.
Print("3a. all plans", fromCode.FindPlans(DeliveryDomain.MorningMail(), new PlanOptions { Which = Which.All }));
Print("3b. cheapest plan", fromCode.FindPlans(DeliveryDomain.MorningMail(), new PlanOptions { OptimizeCost = true }));

static void Print(string title, PlanResult result)
{
    Console.WriteLine($"== {title}");
    if (result.Plans.Count == 0)
    {
        Console.WriteLine(result.TimedOut ? "   no plan (time limit reached)" : "   no plan");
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

// The repository root: the first directory above the program that holds Shop3.slnx.
static string RepoRoot()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, "Shop3.slnx"))) return dir.FullName;
    throw new DirectoryNotFoundException("Shop3.slnx not found above " + AppContext.BaseDirectory);
}
