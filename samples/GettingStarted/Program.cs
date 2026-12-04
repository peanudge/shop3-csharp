// Getting-started sample for the C# SHOP3 port: docs/getting-started/csharp.md.
// Run from the repository root:  dotnet run --project samples/GettingStarted
using GettingStarted;
using Shop3;
using Shop3.Json;
using Shop3.Evaluation;
using Shop3.Planning;

// 1. Text front end: load a SHOP3 .lisp file (defdomain + defproblem) and solve a problem by name.
var fromText = new Shop3Library();
fromText.LoadFile(Path.Combine(RepoRoot(), "docs", "getting-started", "delivery.lisp"));
var textResult = fromText.FindPlans("morning-mail");
Print("1. delivery.lisp, first plan", textResult);

// 2. C# builder: the same domain and problem, written in C#.
var fromCode = new Shop3Library();
fromCode.AddDomain(DeliveryDomain.Build());
Print("2. C# builder, first plan", fromCode.FindPlans(DeliveryDomain.MorningMail()));

// 3. Search options: every plan, then the cheapest plan.
Print("3a. all plans", fromCode.FindPlans(DeliveryDomain.MorningMail(), new PlanOptions { Which = Which.All }));
Print("3b. cheapest plan", fromCode.FindPlans(DeliveryDomain.MorningMail(), new PlanOptions { OptimizeCost = true }));

// 4. JSON front end: the same domain and problem as JSON documents. Must give run 1's plan.
// The registry is for load-time checks of declared functions (this domain declares none); warnings are non-fatal.
var fromJson = new Shop3Library();
var jsonWarnings = new List<JsonDiagnostic>();
var jsonDomain = ShopJson.ReadDomain(
    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "delivery.domain.json")), fromJson.Functions, jsonWarnings);
fromJson.AddDomain(jsonDomain);
var jsonProblem = ShopJson.ReadProblem(
    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "morning-mail.problem.json")), jsonDomain, jsonWarnings);
foreach (var w in jsonWarnings) Console.WriteLine($"   warning: {w.Path}: {w.Message}");
var jsonResult = fromJson.FindPlans(jsonProblem);
Print("4. JSON, first plan", jsonResult);
if (Steps(jsonResult) != Steps(textResult))
{
    Console.Error.WriteLine("MISMATCH: the JSON plan differs from the .lisp plan");
    return 1;
}
Console.WriteLine("   same plan as run 1");
return 0;

static string Steps(PlanResult r) =>
    string.Join("\n", r.Plans.Select(p => $"{Numbers.FormatCost(p.Cost)}: " +
        string.Join(" | ", p.Steps.Select(s => $"{s.Operator} {string.Join(' ', s.Arguments)}"))));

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
