// Getting-started sample for the C# SHOP3 port: docs/getting-started.md.
// The domain and the problems are defined in C# (DeliveryExamples.cs); nothing is read from files.
// Run from csharp/:  dotnet run --project samples/GettingStarted
using System.Diagnostics;
using Shop3;
using Shop3.Building;
using GettingStarted.Examples;
using Shop3.Evaluation;
using Shop3.Planning;
using static Shop3.Building.Dsl;

// Variables are C# locals: a typo such as `robto` is a compile error.
var light = Var("light");

var domain = new DomainBuilder("lights")
    .Operator(
        head: Task("!turn-on", light),
        pre: Fact("off", light),
        delete: [Fact("off", light)],
        add: [Fact("on", light)])
    .Operator(
        head: Task("!turn-off", light),
        pre: Fact("on", light),
        delete: [Fact("on", light)],
        add: [Fact("off", light)])
    // 가지 하나 = 메서드 하나 (책의 m1-..., m2-... 방식).
    // 같은 task에 메서드가 여럿이면 적힌 순서대로 후보가 된다. 가지와 달리 "앞 메서드가 안 될 때만"이라는 뜻은 없으므로,
    // 그런 뜻이 필요하면 조건에 직접 적는다.
    .Method(                                   // 이미 켜져 있으면, 할 일 없음
        id: "make-on-already-on",
        head: Task("make-on", light),
        precondition: Fact("on", light))
    .Method(                                   // 꺼져 있으면 켠다.
        id: "make-on-switch",
        head: Task("make-on", light),
        precondition: Fact("off", light),
        subtasks: Task("!turn-on", light))
    .Method(                                   // 꺼진 전등 하나를 켜고, 다시 all-on
        id: "all-on-next",
        head: Task("all-on"),
        precondition: Fact("off", light),
        subtasks: [Task("!turn-on", light), Task("all-on")])
    .Method(                                   // 꺼진 전등이 하나도 없으면, 할 일 없음
        id: "all-on-done",
        head: Task("all-on"),
        precondition: Not(Fact("off", light)))
    .Build();


var lib = new Shop3Library();
lib.AddDomain(domain);

var problem = new ProblemBuilder("p1", domain.Name)
    .Facts(Fact("off", "lamp"), Fact("on", "desk"), Fact("off", "ceiling"))
    .Tasks([Task("all-on")])
    .Build();

CheckTime("1. first plan", () => lib.FindPlans(problem));

// 11. HybridShop3: goal task를 고전 해결기로 푼다 (Examples/HybridClassicalExample.cs).
HybridClassicalExample.Run(packages: 2, rooms: 4);
HybridClassicalExample.Run(packages: 4, rooms: 8);
HybridClassicalExample.Run(packages: 6, rooms: 12);

// 12. HybridShop3: goal task 여러 개를 차례로 풀기 (Examples/HybridErrandsExample.cs).
HybridErrandsExample.Run("errands, one goal at a time", HybridErrandsExample.Errands());
HybridErrandsExample.Run("all goals at once", HybridErrandsExample.AllAtOnce());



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

static void CheckTime(string testName, Func<PlanResult> func)
{
    Stopwatch sw = Stopwatch.StartNew();
    sw.Start();
    var result = func();
    sw.Stop();
    Print(testName, result);
    Console.WriteLine($"Time: {sw.Elapsed.TotalMilliseconds} ms");
}
