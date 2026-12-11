using Shop3;
using Shop3.Building;
using Shop3.Model;
using static Shop3.Building.Dsl;

namespace GettingStarted.Examples;

// 01. 전등: operator, method, 첫 plan
//
// 묻는 질문: "할 줄 아는 동작과 일을 나누는 방법을 알려 주고 일을 맡기면, 동작 순서(plan)가 나오나?"
// 써 볼 기능: DomainBuilder.Operator, DomainBuilder.Method(id, head, precondition, subtasks), Var, Fact, Not,
//             ProblemBuilder, Shop3Library.AddDomain / FindPlans
// 자세한 설명: docs/tutorial/00-using-shop3.md, docs/getting-started.md 2장
//
// 세계
// - 전등마다 (on ?light) 또는 (off ?light) 사실 하나가 있다. 목록에 없는 사실은 거짓이다.
// - operator(이름이 !로 시작): !turn-on, !turn-off. "언제 할 수 있고(pre), 하면 무엇이 사라지고(delete) 생기나(add)?"
// - method: make-on(전등 하나 켜기), all-on(꺼진 전등 모두 켜기). "이 일은 어떤 작은 일로 나누나?"
//   all-on은 자기 자신을 다시 부른다. 반복은 재귀로 쓴다: 꺼진 전등 하나를 켜고, 다시 all-on.
//
// 확인해 볼 것
// - AllOn(): lamp와 ceiling이 꺼져 있다. 결과는 2단계: !TURN-ON LAMP, !TURN-ON CEILING. desk는 이미 켜져 있어 건드리지 않는다.
//   plan에는 operator만 남는다. method(all-on)는 plan을 만드는 과정에만 쓰이고 plan에는 나오지 않는다.
// - MakeOn("desk"): 이미 켜져 있으므로 make-on-already-on이 쓰여 0단계 plan이다. "할 일이 없음"도 plan이다.
// - MakeOn("garage"): (on garage)도 (off garage)도 없다. 어느 method도 맞지 않아 "no plan"이다. 예외가 아니라 빈 결과다.
// - 바꿔 보기: all-on-next의 precondition을 Fact("on", light)로 바꾸면 켜진 전등을 다시 켜려다 !turn-on의 pre가
//   거짓이라 막힌다. 이때도 "no plan"이다.
// - 같은 task에 method가 여럿이면 적힌 순서대로 후보가 된다. 다만 if/else처럼 "앞 method가 안 될 때만"이라는 뜻은 없다.
//   그래서 all-on-done의 precondition에 "꺼진 전등이 없을 때"(Not)를 직접 적었다(ADR-016).
//
// Program.cs에서 실행: dotnet run --project samples/GettingStarted -- 1
public static class LightsExample
{
    public static Domain BuildDomain()
    {
        // Variables are C# locals: a typo such as `lihgt` is a compile error.
        var light = Var("light");

        return new DomainBuilder("lights")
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
            .Method(                                   // 이미 켜져 있으면, 할 일 없음
                id: "make-on-already-on",
                head: Task("make-on", light),
                precondition: Fact("on", light),
                subtasks: [])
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
    }

    /// <summary>lamp, ceiling은 꺼져 있고 desk는 켜져 있다. 할 일: all-on.</summary>
    public static Problem AllOn() =>
        new ProblemBuilder("all-on", "lights")
            .Facts(Fact("off", "lamp"), Fact("on", "desk"), Fact("off", "ceiling"))
            .Tasks(Task("all-on"))
            .Build();

    /// <summary>AllOn과 같은 state. 할 일: 전등 하나를 켜기.</summary>
    public static Problem MakeOn(string light) =>
        new ProblemBuilder($"make-on-{light}", "lights")
            .Facts(Fact("off", "lamp"), Fact("on", "desk"), Fact("off", "ceiling"))
            .Tasks(Task("make-on", light))
            .Build();

    public static void Run()
    {
        Show.Heading("01. lights: operator, method, first plan");

        var lib = new Shop3Library();
        lib.AddDomain(BuildDomain());

        Show.Plans("all-on", lib.FindPlans(AllOn()));
        Show.Plans("make-on desk (already on)", lib.FindPlans(MakeOn("desk")));
        Show.Plans("make-on garage (unknown lamp)", lib.FindPlans(MakeOn("garage")));
    }
}
