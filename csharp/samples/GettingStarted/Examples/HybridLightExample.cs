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
// 써 볼 기능: Goal(...), goal method(head가 Goal(...)인 method), HybridShop3Library, HybridOptions
// 자세한 규칙: docs/hybrid.md, docs/adr/ADR-018-goal-tasks-only-in-hybrid.md, docs/adr/ADR-022-hybrid-classical-goal-search.md
//
// 세계
// - 0번 전등 domain에 !repair(고장 → 꺼짐)를 더했다.
// - goal method는 "꺼진 전등은 켜서 켠다" 하나뿐이다. 고장 난 전등을 켜는 method는 없다.
// - goal method로 안 되면 플래너가 operator(action)를 직접 골라 목표에 다가간다.
//   기본(GoalSearch.Classical)은 고전 해결기가 "지금 state에서 목표까지 가는 action 열은?"을 찾아 한꺼번에 넣는다.
//   GoalSearch.DepthFirst는 action을 하나씩 시도한다. 둘 다 action이나 method를 쓴 뒤에는 같은 goal task를 다시 걸어,
//   목표가 참이 될 때까지 계속한다.
//
// 확인해 볼 것
// - goal task는 HybridShop3Library만 푼다. TwoLamps()를 lib.FindPlans(...)(Shop3Library)로 풀면
//   ShopPlanningException "Goal task ... needs HybridShop3Library"가 난다. goal method가 있어도 마찬가지다.
// - TwoLamps()를 hybrid.FindPlans(...)로 풀면 3단계다: !TURN-ON LAMP1, !REPAIR LAMP2, !TURN-ON LAMP2.
//   lamp1은 goal method가 켠다. lamp2는 method의 precondition (off lamp2)가 거짓이라, 해결기가 !repair 다음 !turn-on을
//   찾는다. !repair는 목표 (on lamp2)를 직접 만들지 않지만 목표로 가는 길에 있으므로 쓰인다.
// - 같은 문제를 hybrid: new HybridOptions { GoalSearch = GoalSearch.DepthFirst }로 풀면 4단계다:
//   !TURN-ON LAMP1, !TURN-OFF LAMP1, !REPAIR LAMP2, !TURN-ON LAMP2.
//   두 번째 목표를 쫓을 때 지금 할 수 있는 action은 모두 후보이고(정의 순서상 !turn-off가 !repair보다 앞), 첫 목표는 이미
//   끝난 task라 다시 확인하지 않는다. 그래서 계획이 끝났을 때 lamp1은 꺼져 있다. 이것이 목표 간섭이다(docs/hybrid.md 7장).
//   DepthFirst에서 고치는 방법 셋. 모두 3단계 !TURN-ON LAMP1, !REPAIR LAMP2, !TURN-ON LAMP2가 된다.
//   1) action으로 쓸 operator를 줄인다: Operators = ["!turn-on", "!repair"]
//   2) 함께 참이어야 하는 목표는 goal task 하나로 준다: BothOn()
//   3) action 순서를 h_FF로 정한다: ActionOrdering = ActionOrdering.RelaxedPlan
//      "delete를 무시하면 목표까지 action 몇 개?"를 세면 !repair lamp2 뒤가 1개, !turn-off lamp1 뒤가 2개라서
//      !repair를 먼저 고른다. 다만 delete를 보지 않으므로 모든 간섭을 피하지는 못한다(docs/hybrid.md 7장의 both).
//   기본(Classical)에서는 ActionOrdering을 쓰지 않는다. 해결기는 목표에 가까워 보이는 state부터 펼친다.
// - BothOn(): (:goal (and (on lamp1) (on lamp2)))는 나누지 않는다. head가 (and ...) 전체와 맞는 goal method가 없으므로
//   action으로만 풀고, 목표 전체가 참이 될 때까지 끝나지 않는다. 기본과 DepthFirst 모두 3단계다.
// - AlreadyOn(): 목표가 이미 참이면 0단계 계획.
// - Unreachable(count): 아무 action으로도 켤 수 없는 전등이 하나 있다. 어떤 operator도 (on missing)을 만들지 않으므로,
//   delete를 무시해도 닿지 않는다. 기본(Classical)은 해결기가 이것을 알아내고 바로 "계획 없음"으로 끝낸다(count = 20이어도
//   1 ms 안팎). DepthFirst도 완화 분석의 가지치기(PruneUnreachableGoals, 기본 true)로 바로 끝낸다. DepthFirst에서
//   PruneUnreachableGoals = false로 끄면 MaxStepsPerGoal 단계 안의 경로를 모두 봐야 해서, count = 5와 8은 2초
//   TimeLimit에 걸린다. delete 때문에만 막히는 목표는 이렇게 자를 수 없으니 서비스에서는 TimeLimit을 꼭 준다.
//
// Program.cs에서 실행 (GettingStarted.csproj가 Shop3.Hybrid를 참조한다):
//   var lib = new Shop3Library();
//   lib.AddDomain(HybridLightExample.BuildDomain());
//   var hybrid = new HybridShop3Library(lib);
//   PlanResultPrinter.Print("two lamps", hybrid.FindPlans(HybridLightExample.TwoLamps()));
//   PlanResultPrinter.Print("two lamps, depth-first", hybrid.FindPlans(HybridLightExample.TwoLamps(),
//       hybrid: new HybridOptions { GoalSearch = GoalSearch.DepthFirst }));
//   PlanResultPrinter.Print("two lamps, depth-first, h_FF", hybrid.FindPlans(HybridLightExample.TwoLamps(),
//       hybrid: new HybridOptions { GoalSearch = GoalSearch.DepthFirst, ActionOrdering = ActionOrdering.RelaxedPlan }));
//   PlanResultPrinter.Print("both on", hybrid.FindPlans(HybridLightExample.BothOn()));
//   PlanResultPrinter.Print("unreachable", hybrid.FindPlans(HybridLightExample.Unreachable(8),
//       options: new PlanOptions { TimeLimit = TimeSpan.FromSeconds(2) }));
//   PlanResultPrinter.Print("unreachable, depth-first, no pruning", hybrid.FindPlans(HybridLightExample.Unreachable(8),
//       options: new PlanOptions { TimeLimit = TimeSpan.FromSeconds(2) },
//       hybrid: new HybridOptions { GoalSearch = GoalSearch.DepthFirst, PruneUnreachableGoals = false }));
public static class HybridLightExample
{
    public static Domain BuildDomain()
    {
        var light = Var("light");

        return new DomainBuilder("hybrid-lights")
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
            .Operator(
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
}
