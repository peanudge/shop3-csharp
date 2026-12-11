using Shop3;
using Shop3.Building;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Building.Dsl;

namespace GettingStarted.Examples;

// 08. 결과 읽기와 서비스에 넣기: plan tree, 탐색량, 시간 제한, 취소, 오류, 동시 호출
//
// 묻는 질문: "plan의 각 줄은 어느 task를 어느 분기로 나누다가 나왔나? 오래 걸리는 탐색을 어떻게 끊나?
//            '계획 없음'과 '정의가 잘못됨'은 어떻게 구별하나? 서비스에서 여러 요청을 동시에 풀어도 되나?"
// 써 볼 기능: PlanOptions.PlanTree / TimeLimit, PlanResult.Trees / Expansions / Inferences / Elapsed / TimedOut,
//             CancellationToken, ShopPlanningException, KeyNotFoundException, Task.Run으로 동시 FindPlans
// 자세한 설명: docs/getting-started.md 5장(결과 읽기), 6장(탐색 옵션), 10장(자주 겪는 문제, 서비스에 넣을 때)
//
// 02번 배달 domain을 그대로 쓴다.
//
// 확인해 볼 것
// - plan tree: (DELIVER-ALL) ← NEXT 분기 아래에 (DELIVER LETTER LAB), 그 아래 (GO-TO R1 OFFICE) ← ONE-STEP ...
//   plan의 11줄은 이 나무의 잎(!로 시작하는 줄)을 위에서 아래로 읽은 것이다. 이름 없는 분기는 SHOP3가 지은 이름
//   (#:METH-DELIVER/G1 같은)이 붙고, 할 일이 없는 분기는 NIL로 나온다.
// - 탐색량: Expansions(task를 나눈 횟수), Inferences(조건을 증명한 횟수). Lisp 원본 Totals 줄의 같은 이름 값과 같다.
// - 막힌 요청 하나: 소포 8개 중 하나는 갈 수 없는 roof로 가야 한다. deliver-all이 소포 순서를 바꿔 가며 모든 경우를
//   해 보느라 오래 걸린다. TimeLimit = 300 ms이면 TimedOut = true, Plans는 빈 목록으로 돌아온다.
//   이런 domain은 First(...)로 "지금 가능한 요청 하나"만 고르게 고친다(05번, getting-started.md 10장).
// - 취소: CancellationToken을 100 ms 뒤에 취소하면 OperationCanceledException이 난다. TimeLimit과 달리 결과가 없다.
// - 오류와 "계획 없음"은 다르다. 계획 없음은 빈 Plans(예외 아님). domain에 없는 task를 주면 ShopPlanningException
//   ("No method definition for task ..."), 등록하지 않은 problem 이름은 KeyNotFoundException이다.
//   모든 SHOP3 오류는 Shop3Exception을 상속한다.
// - 동시 호출: domain을 모두 등록한 뒤에는 한 Shop3Library에서 FindPlans를 동시에 불러도 된다(ADR-007, 제안 상태).
//   FindPlans는 끝날 때까지 호출한 스레드를 막으므로 요청 스레드에서는 Task.Run으로 감싼다.
//
// Program.cs에서 실행: dotnet run --project samples/GettingStarted -- 8
public static class ResultsExample
{
    /// <summary>Eight packages, one of them addressed to a room that does not exist.</summary>
    public static Problem OneBlockedRequest()
    {
        string[] rooms = ["office", "lab", "kitchen"];
        Package[] mail =
        [
            .. Enumerable.Range(1, 7).Select(i => new Package($"box{i}", At: rooms[i % 3], Destination: rooms[(i + 1) % 3])),
            new("letter", At: "office", Destination: "roof"),
        ];
        return DeliveryExample.Problem("one-blocked-request", robotAt: "hall", rooms, mail);
    }

    public static void Run()
    {
        Show.Heading("08. results and services: plan tree, limits, errors, concurrency");

        var lib = new Shop3Library();
        lib.AddDomain(DeliveryExample.BuildDomain());

        // ---- plan tree and search counters ----
        var result = lib.FindPlans(DeliveryExample.MorningMail(), new PlanOptions { PlanTree = true });
        Console.WriteLine("== plan tree of the morning mail");
        PrintTree(result.Trees![0]);
        Console.WriteLine($"   expansions {result.Expansions}, inferences {result.Inferences}, " +
                          $"elapsed {result.Elapsed.TotalMilliseconds:F1} ms");
        Console.WriteLine();

        // ---- time limit: the plans found so far (none here) and TimedOut ----
        var limited = lib.FindPlans(OneBlockedRequest(), new PlanOptions { TimeLimit = TimeSpan.FromMilliseconds(300) });
        Console.WriteLine($"== one blocked request, TimeLimit 300 ms: {limited.Plans.Count} plan(s), " +
                          $"TimedOut = {limited.TimedOut}, elapsed {limited.Elapsed.TotalMilliseconds:F0} ms");
        Console.WriteLine();

        // ---- cancellation: an exception, no result ----
        using (var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100)))
        {
            try
            {
                lib.FindPlans(OneBlockedRequest(), cancellationToken: cts.Token);
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine("== one blocked request, cancelled after 100 ms: OperationCanceledException");
                Console.WriteLine();
            }
        }

        // ---- errors are exceptions; "no plan" is not ----
        var unknownTask = new ProblemBuilder("unknown-task", "delivery")
            .Facts(Fact("robot", "r1"))
            .Tasks(Task("fly-to", "r1", "roof"))
            .Build();
        try
        {
            lib.FindPlans(unknownTask);
        }
        catch (ShopPlanningException e)
        {
            Console.WriteLine($"== a task no method or operator defines: {e.GetType().Name}: {e.Message}");
        }
        try
        {
            lib.FindPlans("no-such-problem");
        }
        catch (KeyNotFoundException e)
        {
            Console.WriteLine($"== a problem name never added: {e.GetType().Name}: {e.Message}");
        }
        Console.WriteLine();

        // ---- concurrent requests on one library (domains registered first) ----
        string[] starts = ["hall", "office", "lab", "kitchen"];
        var requests = starts
            .Select(start => System.Threading.Tasks.Task.Run(() =>
                (start, lib.FindPlans(DeliveryExample.Problem($"from-{start}", start, DeliveryExample.Rooms, DeliveryExample.Mail)))))
            .ToArray();
        System.Threading.Tasks.Task.WaitAll(requests);
        Console.WriteLine("== four requests at once");
        foreach (var (start, r) in requests.Select(t => t.Result))
            Console.WriteLine($"   robot starts in {start,-7}: {r.Plans[0].Steps.Count} steps");
        Console.WriteLine();
    }

    /// <summary>
    /// Prints a plan tree: a compound node is <c>(task label children)</c>, a primitive node <c>(cost action position)</c>.
    /// Names SHOP3 generated (uninterned symbols) are made readable with <see cref="PlanFormatter.NormalizeGenerated"/>.
    /// </summary>
    public static void PrintTree(object forest)
    {
        void Walk(object node, int depth)
        {
            var items = Lisp.Iterate(node).ToList();
            var pad = new string(' ', 3 + depth * 2);
            if (items[0] is not Cons)
                Console.WriteLine($"{pad}{SExprPrinter.Print(items[1])}");
            else
            {
                Console.WriteLine($"{pad}{SExprPrinter.Print(items[0])}   <- {SExprPrinter.Print(items[1])}");
                foreach (var child in Lisp.Iterate(items[2])) Walk(child, depth + 1);
            }
        }
        foreach (var root in Lisp.Iterate(PlanFormatter.NormalizeGenerated(forest))) Walk(root, 0);
    }
}
