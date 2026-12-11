// Getting-started samples for the C# SHOP3 version: step-by-step examples, one file each in Examples/.
// Every domain and problem is defined in C# with the builder, except 09 (SHOP3 text and JSON).
// Run from csharp/:
//   dotnet run --project samples/GettingStarted            # every example, in order
//   dotnet run --project samples/GettingStarted -- 3 5     # only examples 03 and 05
//   dotnet run --project samples/GettingStarted -- list    # the list of examples
using GettingStarted.Examples;

(int Number, string Title, Action Run)[] examples =
[
    (1, "lights: operator, method, first plan", LightsExample.Run),
    (2, "delivery: variables, branches, problems from C# data", DeliveryExample.Run),
    (3, "travel: costs and search options", TravelCostExample.Run),
    (4, "cleaning robot: conditions, numbers, forall effects", CleaningExample.Run),
    (5, "robot dispatch: axioms, :first, :sort-by", DispatchExample.Run),
    (6, "breakfast: unordered tasks, :immediate, protection", BreakfastExample.Run),
    (7, "liquid handling: C# code in the domain", LiquidHandlingExample.Run),
    (8, "results and services: plan tree, limits, errors, concurrency", ResultsExample.Run),
    (9, "SHOP3 text and JSON: loading, validating, writing plans", TextAndJsonExample.Run),
    (10, "HybridShop3: goal tasks", HybridLightExample.Run),
    (11, "HybridShop3: classical search for goal tasks", RunHybridClassical),
    (12, "HybridShop3: goal tasks one after another", RunHybridErrands),
];

if (args is ["list"])
{
    foreach (var (number, title, _) in examples) Console.WriteLine($"{number,2}. {title}");
    return;
}

var selected = args.Length == 0
    ? examples
    : [.. args.Select(a => examples.SingleOrDefault(e => e.Number.ToString() == a.TrimStart('0'))).Where(e => e.Run is not null)];
if (selected.Length == 0)
{
    Console.WriteLine($"no example numbered {string.Join(", ", args)}; try: dotnet run --project samples/GettingStarted -- list");
    return;
}
foreach (var example in selected) example.Run();

static void RunHybridClassical()
{
    Show.Heading("11. HybridShop3: classical search for goal tasks");
    HybridClassicalExample.Run(packages: 2, rooms: 4);
    HybridClassicalExample.Run(packages: 4, rooms: 8);
    HybridClassicalExample.Run(packages: 6, rooms: 12);
}

static void RunHybridErrands()
{
    Show.Heading("12. HybridShop3: goal tasks one after another");
    HybridErrandsExample.Run("errands, one goal at a time", HybridErrandsExample.Errands());
    HybridErrandsExample.Run("all goals at once", HybridErrandsExample.AllAtOnce());
}
