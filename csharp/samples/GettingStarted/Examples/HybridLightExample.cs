using Shop3;
using Shop3.Building;
using Shop3.Hybrid;
using Shop3.Model;
using Shop3.Planning;
using static Shop3.Building.Dsl;
using static Shop3.Hybrid.Building.HybridDsl;

namespace GettingStarted.Examples;

// 10. HybridShop3: goal task (:goal g) — 심화
//
// 묻는 질문: "할 일(task) 대신 원하는 상태(goal)만 주면, 플래너가 방법을 찾아 주나?"
// 써 볼 기능: Goal(...), goal method(head가 Goal(...)인 method), HybridShop3Library
// 자세한 규칙: docs/hybrid.md, docs/adr/ADR-023-action-schema-goal-tasks.md
//
// 세계
// - 01번 전등 domain에 !repair(고장 → 꺼짐)를 더했다.
// - goal method는 "꺼진 전등은 켜서 켠다" 하나뿐이다. 고장 난 전등을 켜는 method는 없다.
// - goal method로 안 되면 고전 탐색이 "지금 state에서 목표까지 가는 action 열은?"을 찾아 한꺼번에 넣는다.
//   고전 탐색은 .Action(...)으로 선언한 action만 쓴다(.Operator(...)는 쓰지 않는다). action 열이나 method를 쓴 뒤에는
//   같은 goal task를 다시 걸어, 목표가 참이 될 때까지 계속한다.
//
// 확인해 볼 것
// - goal task는 HybridShop3Library만 푼다. TwoLamps()를 lib.FindPlans(...)(Shop3Library)로 풀면
//   ShopPlanningException "Goal task ... needs HybridShop3Library"가 난다. goal method가 있어도 마찬가지다.
// - TwoLamps()를 hybrid.FindPlans(...)로 풀면 3단계다: !TURN-ON LAMP1, !REPAIR LAMP2, !TURN-ON LAMP2.
//   lamp1은 goal method가 켠다. lamp2는 method의 precondition (off lamp2)가 거짓이라, 고전 탐색이 !repair 다음 !turn-on을
//   찾는다. !repair는 목표 (on lamp2)를 직접 만들지 않지만 목표로 가는 길에 있으므로 쓰인다.
// - BothOn(): (:goal (and (on lamp1) (on lamp2)))는 나누지 않는다. head가 (and ...) 전체와 맞는 goal method가 없으므로
//   action으로만 풀고, 목표 전체가 참이 될 때까지 끝나지 않는다. 3단계다.
// - AlreadyOn(): 목표가 이미 참이면 0단계 계획.
// - Unreachable(count): 아무 action으로도 켤 수 없는 전등이 하나 있다. 어떤 action도 (on missing)을 만들지 않으므로,
//   delete를 무시해도 닿지 않는다. 고전 탐색은 이것을 알아내고 바로 "계획 없음"으로 끝낸다(count = 20이어도 1 ms 안팎).
//   delete 때문에만 막히는 목표는 이렇게 바로 알 수 없으니 서비스에서는 TimeLimit을 꼭 준다.
//
// Program.cs에서 실행: dotnet run --project samples/GettingStarted -- 10
// (GettingStarted.csproj가 Shop3.Hybrid를 참조한다)
public static class HybridLightExample
{
    public static Domain BuildDomain()
    {
        var light = Var("light");

        return new DomainBuilder("hybrid-lights")
            .Action(
                head: Task("!turn-on", light),
                pre: Fact("off", light),
                delete: [Fact("off", light)],
                add: [Fact("on", light)])
            .Action(
                head: Task("!turn-off", light),
                pre: Fact("on", light),
                delete: [Fact("on", light)],
                add: [Fact("off", light)])
            .Action(
                head: Task("!repair", light),
                pre: Fact("broken", light),
                delete: [Fact("broken", light)],
                add: [Fact("off", light)])
            .Method(                                   // goal method: 꺼진 전등은 켜서 켠다.
                id: "switch-on",
                head: Goal(Fact("on", light)),
                precondition: Fact("off", light),
                subtasks: Task("!turn-on", light))
            .Build();
    }

    /// <summary>lamp1은 꺼져 있고 lamp2는 고장 났다. 목표는 둘 다 켜진 상태(goal task 두 개).</summary>
    public static Problem TwoLamps() =>
        new ProblemBuilder("two-lamps", "hybrid-lights")
            .Facts(Fact("off", "lamp1"), Fact("broken", "lamp2"))
            .Tasks(Goal(Fact("on", "lamp1")), Goal(Fact("on", "lamp2")))
            .Build();

    /// <summary>lamp1이 이미 켜져 있다. 할 일 없음으로 끝나는 0단계 계획.</summary>
    public static Problem AlreadyOn() =>
        new ProblemBuilder("already-on", "hybrid-lights")
            .Facts(Fact("on", "lamp1"))
            .Tasks(Goal(Fact("on", "lamp1")))
            .Build();

    /// <summary>TwoLamps와 같은 state. 목표는 (and ...) 하나로 준다.</summary>
    public static Problem BothOn() =>
        new ProblemBuilder("both-on", "hybrid-lights")
            .Facts(Fact("off", "lamp1"), Fact("broken", "lamp2"))
            .Tasks(Goal(And(Fact("on", "lamp1"), Fact("on", "lamp2"))))
            .Build();

    /// <summary>
    /// 꺼진 전등 <paramref name="count"/>개(lamp1, lamp2, ...)와, 어떤 fact도 없어 켤 수 없는 전등 missing.
    /// 목표는 (on missing): 계획이 없다.
    /// </summary>
    public static Problem Unreachable(int count) =>
        new ProblemBuilder($"unreachable-{count}", "hybrid-lights")
            .Facts(Enumerable.Range(1, count).Select(i => Fact("off", $"lamp{i}")).ToArray())
            .Tasks(Goal(Fact("on", "missing")))
            .Build();

    public static void Run()
    {
        Show.Heading("10. HybridShop3: goal tasks");

        var lib = new Shop3Library();
        lib.AddDomain(BuildDomain());
        var hybrid = new HybridShop3Library(lib);

        // A goal task needs HybridShop3Library: Shop3Library alone throws.
        try
        {
            lib.FindPlans(TwoLamps());
        }
        catch (ShopPlanningException e)
        {
            Console.WriteLine($"== two lamps with Shop3Library: {e.GetType().Name}: {e.Message}");
            Console.WriteLine();
        }
        Show.Plans("two lamps", hybrid.FindPlans(TwoLamps()));
        Show.Plans("both on, one (and ...) goal", hybrid.FindPlans(BothOn()));
        Show.Plans("already on", hybrid.FindPlans(AlreadyOn()));
        Show.Plans("unreachable", hybrid.FindPlans(Unreachable(8),
            options: new PlanOptions { TimeLimit = TimeSpan.FromSeconds(2) }));
    }
}
