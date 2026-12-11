using Shop3;
using Shop3.Building;
using Shop3.Model;
using static Shop3.Building.Dsl;

namespace GettingStarted.Examples;

// 05. 로봇 배차: axiom, First, SortBy
//
// 묻는 질문: "여러 곳에서 쓰는 조건에 이름을 붙이려면? 후보가 여럿일 때 어느 것을 먼저, 또는 하나만 고르게 하려면?"
// 써 볼 기능: DomainBuilder.Axiom + AxiomBranch(이름 붙인 조건), First(첫 답만), SortBy(답을 정렬),
//             Invoke("abs", ...)(Lisp 내장 함수), cost에 변수
// 자세한 설명: docs/getting-started.md 4장과 10장(자주 겪는 문제), ../docs/getting-started/README.md 4장
//
// 세계 (복도 위의 위치를 숫자로 둔다)
//
//     dock(0) ─────────────── lab(7) ── storage(8) ── office(9)
//
// - 로봇: r1(dock, 힘이 세다), r2(lab), r3(office). 일을 맡은 로봇은 (busy ?r)가 된다.
// - 상자: cup(office, 가볍다), engine(storage, 무겁다). 무거운 상자는 힘센 로봇만 든다.
// - !dispatch ?r ?box ?km: 로봇 ?r을 보낸다. cost는 로봇에서 상자까지의 거리(km)다.
//
// axiom: "이 조건이 참인가?"를 다른 사실로 증명하는 규칙. state에 저장하지 않고 물을 때마다 계산한다.
// - (available ?r)    ← (robot ?r) 그리고 (not (busy ?r))
// - (can-carry ?r ?b) ← light 분기: (light ?b). 안 되면 strong 분기: (strong ?r).
//   axiom의 분기는 앞 분기가 증명되지 않을 때만 뒤 분기를 본다.
//
// 같은 일을 고르는 방식만 다르게 세 method로 썼다.
// - fetch-any ?box:     precondition의 답을 하나씩 해 보고, 뒤에서 막히면 되돌아와 다른 로봇을 고른다.
// - fetch-first ?box:   First(...)로 첫 답 하나만 쓴다. 뒤에서 막혀도 다른 로봇을 고르지 않는다.
// - fetch-nearest ?box: SortBy(?km, ...)로 거리가 짧은 답부터 해 본다.
//
// 확인해 볼 것 (세 결과 모두 Lisp 원본과 같다)
// - Fetch("fetch-any"): cost 10. 처음에는 cup에 r1을 보낸다. 그러면 engine을 들 힘센 로봇이 남지 않아 막힌다.
//   SHOP3가 되돌아가 cup에 r2를 보내고, engine에 r1을 보낸다. 되돌아가기가 plan을 찾아 준다. 다만 가장 싼 plan은 아니다.
// - Fetch("fetch-first"): cost 8. 첫 답이 r3였고 마침 잘 풀렸다.
// - Fetch("fetch-nearest"): cost 8. cup에는 같은 자리의 r3(0 km), engine에는 r1(8 km). 순서를 거리로 정했으므로
//   사실을 어떤 순서로 적든 같은 plan이 나온다.
// - 답이 나오는 순서는 state에 사실을 적은 순서에 달려 있고, First의 "첫 답"과 일반 precondition이 먼저 해 보는 답이
//   서로 다를 수도 있다(위에서 fetch-any는 r1부터, fetch-first는 r3를 골랐다. Lisp 원본도 같다).
//   순서가 중요하면 사실의 순서에 기대지 말고 SortBy로 적는다.
// - 바꿔 보기: Fetch()의 로봇 사실을 r1, r2, r3 순서로 적는다. fetch-first는 r1을 첫 답으로 골라 cup에 보내고,
//   engine에서 막혀도 다른 로봇을 해 보지 않으므로 "no plan"이 된다. First는 탐색을 크게 줄이지만(불가능한 요청이
//   섞일 때 특히 중요하다, getting-started.md 10장) 이런 경우를 놓친다. fetch-any는 r3부터 해 보아 cost 8이 된다.
// - 바꿔 보기: fetch-nearest의 SortBy에 descending: true를 주면 먼 로봇부터 해 본다.
//
// Program.cs에서 실행: dotnet run --project samples/GettingStarted -- 5
public static class DispatchExample
{
    public static Domain BuildDomain()
    {
        var r = Var("r");
        var box = Var("box");
        var place = Var("place");
        var robotPlace = Var("robot-place");
        var x = Var("x");
        var y = Var("y");
        var km = Var("km");

        // The shared precondition: a free robot ?r that can carry ?box, and its distance ?km to it.
        Cond Candidate() => And(
            Fact("at", box, place),
            Fact("available", r),
            Fact("can-carry", r, box),
            Fact("at", r, robotPlace),
            Fact("pos", robotPlace, x),
            Fact("pos", place, y),
            Assign(km, Invoke("abs", Sub(x, y))));

        return new DomainBuilder("dispatch")
            .Axiom(
                head: Fact("available", r),
                AxiomBranch(And(Fact("robot", r), Not(Fact("busy", r)))))
            .Axiom(
                head: Fact("can-carry", r, box),
                AxiomBranch("light", Fact("light", box)),
                AxiomBranch("strong", Fact("strong", r)))
            .Operator(
                head: Task("!dispatch", r, box, km),
                pre: Fact("available", r),
                add: [Fact("busy", r)],
                cost: km)
            .Method(
                head: Task("fetch-any", box),
                precondition: Candidate(),
                subtasks: Task("!dispatch", r, box, km))
            .Method(
                head: Task("fetch-first", box),
                precondition: First(Candidate()),
                subtasks: Task("!dispatch", r, box, km))
            .Method(
                head: Task("fetch-nearest", box),
                precondition: SortBy(km, Candidate()),
                subtasks: Task("!dispatch", r, box, km))
            .Build();
    }

    /// <summary>The cup, then the engine, both fetched with the method <paramref name="method"/>.</summary>
    public static Problem Fetch(string method) =>
        new ProblemBuilder(method, "dispatch")
            .Facts(
                Fact("pos", "dock", 0), Fact("pos", "lab", 7), Fact("pos", "storage", 8), Fact("pos", "office", 9),
                Fact("robot", "r3"), Fact("at", "r3", "office"),
                Fact("robot", "r2"), Fact("at", "r2", "lab"),
                Fact("robot", "r1"), Fact("at", "r1", "dock"), Fact("strong", "r1"),
                Fact("at", "cup", "office"), Fact("light", "cup"),
                Fact("at", "engine", "storage"))
            .Tasks(Task(method, "cup"), Task(method, "engine"))
            .Build();

    public static void Run()
    {
        Show.Heading("05. robot dispatch: axioms, :first, :sort-by");

        var lib = new Shop3Library();
        lib.AddDomain(BuildDomain());

        foreach (var method in new[] { "fetch-any", "fetch-first", "fetch-nearest" })
            Show.Plans(method, lib.FindPlans(Fetch(method)));
    }
}
