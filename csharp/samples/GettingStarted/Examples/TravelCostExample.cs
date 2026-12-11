using Shop3;
using Shop3.Building;
using Shop3.Model;
using Shop3.Planning;
using static Shop3.Building.Dsl;

namespace GettingStarted.Examples;

// 03. 출퇴근: cost와 탐색 옵션 (Which, OptimizeCost, PlanNumLimit)
//
// 묻는 질문: "방법이 여럿이면 어느 plan이 나오나? 가능한 plan을 모두 보거나, 가장 싼 plan을 받으려면?"
// 써 볼 기능: Operator의 cost:(식), 숫자 사실 (distance a b 8), Add/Mul,
//             같은 task에 method 여럿(동등한 후보), PlanOptions.Which / OptimizeCost / PlanNumLimit
// 자세한 설명: docs/getting-started.md 6장, docs/tutorial/00-using-shop3.md 0.7
//
// 세계
// - 나는 home에 있다. home → park는 2 km, park → office는 8 km, home → office는 10 km다.
// - 이동 방법 셋: 걷기(cost = 거리), 택시(cost = 3 + 0.5 × 거리), 버스(cost 2, 버스 노선이 있을 때만).
//   버스 노선은 park → office에만 있다.
// - method travel ?to는 세 개다(by-walk, by-taxi, by-bus). Branch와 달리 method끼리는 동등한 후보라서,
//   앞 method로 plan을 만들 수 있어도 Which.All이면 뒤 method로 만든 plan도 모두 나온다(ADR-016).
// - 할 일: (travel park) 다음 (travel office). 공원에 들렀다가 사무실로 간다.
//
// 확인해 볼 것
// - FindPlans(problem): 기본은 Which.First. 처음 찾은 plan 하나만 준다: 둘 다 걷기, cost 10.
//   method를 적힌 순서(walk → taxi → bus)대로 해 보기 때문이다. 처음 찾은 plan이 가장 싼 plan은 아니다.
// - Which.All: 가능한 plan 6개(2 × 3). 버스는 park → office에서만 된다.
// - OptimizeCost = true: 가장 싼 plan. 걷기(2) + 버스(2) = cost 4.
// - Which.All + OptimizeCost: 가장 싼 cost의 plan만 모두. 여기서는 하나.
// - PlanNumLimit = 3 (Which.First와 함께): 처음 찾은 3개에서 멈춘다. 서비스에서 후보를 몇 개만 보여 줄 때 쓴다.
//   Which.All에는 적용되지 않는다(모두 찾는다). Lisp 원본 find-plans의 :plan-num-limit과 같다.
// - 바꿔 보기: (bus-line park office)를 지우면 가장 싼 plan은 걷기 + 택시(cost 2 + 7 = 9)가 된다.
// - cost는 Lisp 수다. 정수 연산은 정수, 0.5 같은 실수가 섞이면 실수가 된다. 출력은 Numbers.FormatCost로 찍는다.
//
// Program.cs에서 실행: dotnet run --project samples/GettingStarted -- 3
public static class TravelCostExample
{
    public static Domain BuildDomain()
    {
        var from = Var("from");
        var to = Var("to");
        var km = Var("km");

        return new DomainBuilder("travel")
            .Operator(
                head: Task("!walk", from, to, km),
                pre: Fact("at", "me", from),
                delete: [Fact("at", "me", from)],
                add: [Fact("at", "me", to)],
                cost: km)                                       // 걷기: 거리만큼
            .Operator(
                head: Task("!taxi", from, to, km),
                pre: Fact("at", "me", from),
                delete: [Fact("at", "me", from)],
                add: [Fact("at", "me", to)],
                cost: Add(3, Mul(0.5, km)))                     // 택시: 기본 3 + km당 0.5
            .Operator(
                head: Task("!bus", from, to),
                pre: And(Fact("at", "me", from), Fact("bus-line", from, to)),
                delete: [Fact("at", "me", from)],
                add: [Fact("at", "me", to)],
                cost: 2)                                        // 버스: 2, 노선이 있을 때만
            // 같은 task에 method 셋: 모두 동등한 후보다. 적힌 순서대로 먼저 시도할 뿐이다.
            .Method(
                id: "by-walk",
                head: Task("travel", to),
                precondition: And(Fact("at", "me", from), Fact("distance", from, to, km)),
                subtasks: Task("!walk", from, to, km))
            .Method(
                id: "by-taxi",
                head: Task("travel", to),
                precondition: And(Fact("at", "me", from), Fact("distance", from, to, km)),
                subtasks: Task("!taxi", from, to, km))
            .Method(
                id: "by-bus",
                head: Task("travel", to),
                precondition: Fact("at", "me", from),
                subtasks: Task("!bus", from, to))
            .Build();
    }

    public static Problem ParkThenOffice() =>
        new ProblemBuilder("park-then-office", "travel")
            .Facts(
                Fact("at", "me", "home"),
                Fact("distance", "home", "park", 2),
                Fact("distance", "park", "office", 8),
                Fact("distance", "home", "office", 10),
                Fact("bus-line", "park", "office"))
            .Tasks(Task("travel", "park"), Task("travel", "office"))
            .Build();

    public static void Run()
    {
        Show.Heading("03. travel: costs and search options");

        var lib = new Shop3Library();
        lib.AddDomain(BuildDomain());
        var problem = ParkThenOffice();

        Show.PlanLines("Which.First (default)", lib.FindPlans(problem));
        Show.PlanLines("Which.All", lib.FindPlans(problem, new PlanOptions { Which = Which.All }));
        Show.PlanLines("OptimizeCost", lib.FindPlans(problem, new PlanOptions { OptimizeCost = true }));
        Show.PlanLines("Which.All + OptimizeCost",
            lib.FindPlans(problem, new PlanOptions { Which = Which.All, OptimizeCost = true }));
        Show.PlanLines("Which.First + PlanNumLimit = 3",
            lib.FindPlans(problem, new PlanOptions { Which = Which.First, PlanNumLimit = 3 }));
    }
}
