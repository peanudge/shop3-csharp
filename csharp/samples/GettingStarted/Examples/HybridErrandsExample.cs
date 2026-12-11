using System.Diagnostics;
using Shop3;
using Shop3.Building;
using Shop3.Hybrid;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Building.Dsl;
using static Shop3.Hybrid.Building.HybridDsl;

namespace GettingStarted.Examples;

// 12. HybridShop3: goal task를 여러 개 이어서 풀기
//
// 묻는 질문: "목표를 하나씩 차례로 주면, 플래너가 앞 목표가 남긴 state에서 다음 목표의 방법을 찾아 이어 붙이나?"
// 써 볼 기능: Goal(...), DomainBuilder.Action(...), goal task를 subtask로 쓰는 method, HybridShop3Library
// 자세한 규칙: docs/hybrid.md, docs/adr/ADR-023-action-schema-goal-tasks.md
//
// 세계 (사무실 심부름 로봇)
//
//     dock ── hall ── kitchen
//              │
//            office ── lab
//
// - 로봇 r1은 dock에서 손이 빈 채로 시작한다. 한 번에 물건 하나만 든다.
// - 물건: cup은 kitchen, laptop은 lab, mail은 dock에 있다.
// - 정적 사실(type): (robot r1), (item ?i), (place ?p), (connected ?a ?b). 어떤 action도 바꾸지 않는다.
// - action(.Action): !move, !pick, !drop. head에 쓰는 변수를 모두 적었으므로 고전 탐색이 미리 grounding할 수 있다.
// - operator(.Operator): !report. "배달 완료"를 기록하는 HTN 전용 행동이다. 고전 탐색은 operator를 쓰지 않는다.
// - method (deliver ?item ?to): subtask가 [goal task (:goal (at ?item ?to)), (!report ?item ?to)]이다.
//   "어떻게 옮길지"는 적지 않았다. goal task가 그것을 고전 탐색에 맡긴다.
//
// 확인해 볼 것
// - Errands(): 심부름 셋과 "dock으로 돌아오기"를 차례로 준다. goal task가 4개 이어진다.
//     (deliver cup office) (deliver laptop kitchen) (deliver mail lab) (:goal (at r1 dock))
//   각 goal task는 바로 앞 task가 끝난 state에서 풀린다. 예: laptop 심부름은 로봇이 office에 cup을 내려놓은
//   자리에서 출발하므로 office → lab으로 바로 간다. 계획에서 !REPORT가 각 심부름의 끝을 표시한다.
// - 마지막 goal (:goal (and (at cup office) (at laptop kitchen) (at mail lab) (at r1 dock)))은 확인용이다.
//   뒤 심부름이 앞 심부름의 결과를 깨지 않았으면 이미 참이므로 0단계로 끝난다(GOAL-HOLDS).
//   결과: 25단계. 심부름마다 한 줄로 찍힌다(마지막 줄은 dock으로 돌아오는 3단계).
// - AllAtOnce(): 같은 목표를 (and ...) 하나로 한 번에 준다. 고전 탐색이 순서를 스스로 정한다.
//   결과: 16단계. mail을 dock에서 바로 집어 lab에 두고, 그 자리의 laptop을 kitchen으로, kitchen의 cup을 office로 옮긴다.
//   Errands()는 사람이 정한 순서(cup → laptop → mail)를 따르므로 9단계 더 길다. goal task를 나누면 각 목표는
//   그 순간 state에서만 최선을 찾고, 뒤 목표를 내다보지 않는다. 대신 순서와 중간 보고(!REPORT)를 사람이 정할 수 있다.
//   GBFS는 가장 짧은 계획을 보장하지 않으므로 16단계도 최단이라는 보장은 없다.
// - !move를 .Operator로 바꿔 보라. 고전 탐색이 로봇을 움직일 수 없으므로 첫 goal task부터 풀리지 않아 "no plan"이다.
// - 각 goal task의 계획은 HybridOptions.MaxStepsPerGoal(기본 20) 이하여야 한다. 이 세계의 심부름은 그보다 짧다.
//
// Program.cs에서 실행:
//   HybridErrandsExample.Run("errands, one goal at a time", HybridErrandsExample.Errands());
//   HybridErrandsExample.Run("all goals at once", HybridErrandsExample.AllAtOnce());
public static class HybridErrandsExample
{
    public static Domain BuildDomain()
    {
        var robot = Var("robot");
        var from = Var("from");
        var to = Var("to");
        var item = Var("item");
        var place = Var("place");

        return new DomainBuilder("hybrid-errands")
            .Action(
                head: Task("!move", robot, from, to),
                pre: And(
                    Fact("robot", robot),
                    Fact("at", robot, from),
                    Fact("connected", from, to)),
                delete: [Fact("at", robot, from)],
                add: [Fact("at", robot, to)])
            .Action(
                head: Task("!pick", robot, item, place),
                pre: And(
                    Fact("robot", robot),
                    Fact("item", item),
                    Fact("at", robot, place),
                    Fact("at", item, place),
                    Fact("hand-empty", robot)),
                delete: [Fact("at", item, place), Fact("hand-empty", robot)],
                add: [Fact("holding", robot, item)])
            .Action(
                head: Task("!drop", robot, item, place),
                pre: And(
                    Fact("robot", robot),
                    Fact("holding", robot, item),
                    Fact("at", robot, place),
                    Fact("place", place)),
                delete: [Fact("holding", robot, item)],
                add: [Fact("at", item, place), Fact("hand-empty", robot)])
            // HTN 전용: 고전 탐색은 이것을 쓰지 않는다. method가 부를 때만 계획에 들어간다.
            .Operator(
                head: Task("!report", item, place),
                add: [Fact("reported", item, place)])
            // 심부름 하나 = goal task 하나 + 보고. 옮기는 방법은 goal task가 고전 탐색에 맡긴다.
            .Method(
                id: "deliver-then-report",
                head: Task("deliver", item, to),
                precondition: Always,
                subtasks: [Goal(Fact("at", item, to)), Task("!report", item, to)])
            .Build();
    }

    /// <summary>The map, the robot and the items; shared by both problems.</summary>
    static Atom[] World()
    {
        var facts = new List<Atom>
        {
            Fact("robot", "r1"), Fact("at", "r1", "dock"), Fact("hand-empty", "r1"),
            Fact("item", "cup"), Fact("at", "cup", "kitchen"),
            Fact("item", "laptop"), Fact("at", "laptop", "lab"),
            Fact("item", "mail"), Fact("at", "mail", "dock"),
        };
        foreach (var p in new[] { "dock", "hall", "kitchen", "office", "lab" })
            facts.Add(Fact("place", p));
        foreach (var (a, b) in new[] { ("dock", "hall"), ("hall", "kitchen"), ("hall", "office"), ("office", "lab") })
        {
            facts.Add(Fact("connected", a, b));
            facts.Add(Fact("connected", b, a));
        }
        return [.. facts];
    }

    /// <summary>Every goal of the errands together: the items delivered and the robot back at the dock.</summary>
    public static Cond AllDone() => And(
        Fact("at", "cup", "office"),
        Fact("at", "laptop", "kitchen"),
        Fact("at", "mail", "lab"),
        Fact("at", "r1", "dock"));

    /// <summary>Three errands and a return to the dock, one goal task after another, then a check that all still hold.</summary>
    public static Problem Errands() =>
        new ProblemBuilder("errands", "hybrid-errands")
            .Facts(World())
            .Tasks(
                Task("deliver", "cup", "office"),
                Task("deliver", "laptop", "kitchen"),
                Task("deliver", "mail", "lab"),
                Goal(Fact("at", "r1", "dock")),
                Goal(AllDone()))
            .Build();

    /// <summary>The same end state as one goal task: classical search picks the order.</summary>
    public static Problem AllAtOnce() =>
        new ProblemBuilder("all-at-once", "hybrid-errands")
            .Facts(World())
            .Tasks(Goal(AllDone()))
            .Build();

    /// <summary>Solves <paramref name="problem"/> within 5 s and prints the plan, one errand per line.</summary>
    public static void Run(string title, Problem problem)
    {
        var lib = new Shop3Library();
        lib.AddDomain(BuildDomain());
        var hybrid = new HybridShop3Library(lib);

        Console.WriteLine($"== {title}");
        var sw = Stopwatch.StartNew();
        var result = hybrid.FindPlans(problem, options: new PlanOptions { TimeLimit = TimeSpan.FromSeconds(5) });
        sw.Stop();

        string ms = $"{sw.Elapsed.TotalMilliseconds:F0} ms";
        if (result.Plans.Count == 0)
        {
            Console.WriteLine($"   {(result.TimedOut ? "timed out" : "no plan")}, {ms}");
            Console.WriteLine();
            return;
        }
        var steps = result.Plans[0].Steps;
        Console.WriteLine($"   {steps.Count} steps, {ms}");
        // !REPORT ends an errand: start a new line after it.
        var line = new List<string>();
        foreach (var step in steps)
        {
            line.Add(SExprPrinter.Prin1(step.Action));
            if (step.Operator.Name == "!REPORT")
            {
                Console.WriteLine($"      {string.Join(' ', line)}");
                line.Clear();
            }
        }
        if (line.Count > 0) Console.WriteLine($"      {string.Join(' ', line)}");
        Console.WriteLine();
    }
}
