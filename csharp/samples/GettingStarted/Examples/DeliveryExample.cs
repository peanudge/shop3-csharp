using Shop3;
using Shop3.Building;
using Shop3.Model;
using static Shop3.Building.Dsl;

namespace GettingStarted.Examples;

/// <summary>A package to deliver: where it is now and where it must go.</summary>
public sealed record Package(string Name, string At, string Destination);

// 02. 배달 로봇: variable, 분기(Branch), problem을 C# 데이터로 만들기
//
// 묻는 질문: "같은 일이라도 상황마다 다르게 나누려면? 무엇을 집을지 같은 빈칸은 누가 채우나?"
// 써 볼 기능: Var(빈칸), Method(head, Branch(...), Branch(...)), And, Not, 재귀 method,
//             C# 데이터(record, 배열)에서 ProblemBuilder로 problem 만들기
// 자세한 설명: docs/tutorial/00-using-shop3.md 0.1~0.6, docs/getting-started.md 4장
// 같은 domain을 SHOP3 텍스트로 쓴 것: ../docs/getting-started/delivery.lisp (같은 plan을 낸다)
//
// 세계
//
//             office
//               │
//   kitchen ── hall ── lab
//
// - 로봇 r1은 hall에서 손이 빈 채로 시작한다. 방은 모두 hall을 통해서만 이어진다.
// - letter는 office → lab, parcel은 kitchen → office로 가야 한다.
//
// 확인해 볼 것
// - MorningMail(): 11단계, cost 11. office에서 letter를 집고 hall을 거쳐 lab에 둔 뒤, kitchen의 parcel을 office로 옮긴다.
// - Branch는 if / else-if다. go-to는 already-there → one-step → via-hall 순서로 precondition을 보고, 처음 맞은 분기만 쓴다.
//   (go-to r1 office)는 hall에서 바로 이어져 one-step, (go-to r1 lab)은 office에서 출발하므로 via-hall로 나뉜다.
// - 빈칸 채우기: deliver-all의 next 분기는 "목적지에 아직 없는 소포 ?pkg"를 찾는다. 후보가 둘이면 SHOP3가 하나를 골라
//   끝까지 가 보고, 막히면 되돌아가(backtracking) 다른 값을 고른다. 이 선택은 method가 아니라 플래너가 한다.
// - FromOffice(): 로봇이 office에서 시작한다. 첫 이동이 사라져 10단계다(go-to가 already-there로 나뉜다).
// - LabClosed(): hall-lab 길이 없다. letter를 옮길 수 없어 "no plan"이다. done 분기(조건 없음)로 넘어가지 않는 이유:
//   next 분기의 precondition이 이미 맞았으므로, 그 분기 안의 다른 선택(parcel부터)만 모두 해 보고 실패한다.
// - 바꿔 보기: Mail에 new("box", At: "lab", Destination: "kitchen")를 더한다. 실제 앱에서도 이렇게 C# 데이터만 바꿔
//   problem을 새로 만들고, domain은 한 번 등록해 둔 것을 계속 쓴다.
//
// Program.cs에서 실행: dotnet run --project samples/GettingStarted -- 2
public static class DeliveryExample
{
    /// <summary>The domain: what the robot can do.</summary>
    public static Domain BuildDomain()
    {
        // Variables are C# locals: a typo such as `robto` is a compile error.
        var robot = Var("robot");
        var from = Var("from");
        var to = Var("to");
        var pkg = Var("pkg");
        var room = Var("room");

        return new DomainBuilder("delivery")
            // ---- Operators: primitive actions (names start with !) ----
            .Operator(
                head: Task("!move", robot, from, to),
                pre: And(Fact("at", robot, from), Fact("connected", from, to)),
                delete: [Fact("at", robot, from)],
                add: [Fact("at", robot, to)])
            .Operator(
                head: Task("!pick-up", robot, pkg, room),
                pre: And(Fact("at", robot, room), Fact("at", pkg, room), Fact("hand-empty", robot)),
                delete: [Fact("at", pkg, room), Fact("hand-empty", robot)],
                add: [Fact("holding", robot, pkg)])
            .Operator(
                head: Task("!drop", robot, pkg, room),
                pre: And(Fact("at", robot, room), Fact("holding", robot, pkg)),
                delete: [Fact("holding", robot, pkg)],
                add: [Fact("at", pkg, room), Fact("hand-empty", robot)])

            // ---- Methods: how to break a task into subtasks ----
            // Branches are tried in order; the first whose precondition holds is used (if / else-if).
            .Method(
                head: Task("go-to", robot, to),
                Branch("already-there", Fact("at", robot, to)),
                Branch("one-step",
                    And(Fact("at", robot, from), Fact("connected", from, to)),
                    Task("!move", robot, from, to)),
                Branch("via-hall",
                    And(Fact("at", robot, from), Fact("connected", from, "hall"), Fact("connected", "hall", to)),
                    Task("!move", robot, from, "hall"), Task("!move", robot, "hall", to)))
            .Method(
                head: Task("deliver", pkg, to),
                precondition: And(Fact("at", pkg, from), Fact("robot", robot)),
                subtasks:
                [
                    Task("go-to", robot, from),
                    Task("!pick-up", robot, pkg, from),
                    Task("go-to", robot, to),
                    Task("!drop", robot, pkg, to),
                ])
            // Repetition is recursion: deliver one package, then deliver-all again; stop when none is left.
            .Method(
                head: Task("deliver-all"),
                Branch("next",
                    And(Fact("destination", pkg, to), Not(Fact("at", pkg, to))),
                    Task("deliver", pkg, to), Task("deliver-all")),
                Branch("done"))
            .Build();
    }

    /// <summary>The building: hall connects to every room, both ways.</summary>
    public static readonly string[] Rooms = ["office", "lab", "kitchen"];

    /// <summary>This morning's mail.</summary>
    public static readonly Package[] Mail =
    [
        new("letter", At: "office", Destination: "lab"),
        new("parcel", At: "kitchen", Destination: "office"),
    ];

    /// <summary>The morning-mail problem of delivery.lisp: robot r1 in the hall, <see cref="Mail"/> to deliver.</summary>
    public static Problem MorningMail() => Problem("morning-mail", robotAt: "hall", Rooms, Mail);

    /// <summary>The same mail, the robot starting in the office.</summary>
    public static Problem FromOffice() => Problem("from-office", robotAt: "office", Rooms, Mail);

    /// <summary>The same mail, but the lab is not connected to anything.</summary>
    public static Problem LabClosed() => Problem("lab-closed", robotAt: "hall", rooms: ["office", "kitchen"], Mail);

    /// <summary>
    /// A problem made from plain C# data: the state is a list of facts, the task is (deliver-all).
    /// In an application this data comes from a database or the devices.
    /// </summary>
    public static Problem Problem(string name, string robotAt, IEnumerable<string> rooms, IEnumerable<Package> packages)
    {
        List<Atom> facts = [Fact("robot", "r1"), Fact("at", "r1", robotAt), Fact("hand-empty", "r1")];
        foreach (var room in rooms)
            facts.AddRange([Fact("connected", "hall", room), Fact("connected", room, "hall")]);
        foreach (var p in packages)
            facts.AddRange([Fact("at", p.Name, p.At), Fact("destination", p.Name, p.Destination)]);

        return new ProblemBuilder(name, "delivery")
            .Facts([.. facts])
            .Tasks(Task("deliver-all"))
            .Build();
    }

    public static void Run()
    {
        Show.Heading("02. delivery: variables, branches, problems from C# data");

        // Register the domain once; build a new problem for every situation.
        var lib = new Shop3Library();
        lib.AddDomain(BuildDomain());

        Show.Plans("morning mail", lib.FindPlans(MorningMail()));
        Show.Plans("robot starts in the office", lib.FindPlans(FromOffice()));
        Show.Plans("lab not connected", lib.FindPlans(LabClosed()));
    }
}
