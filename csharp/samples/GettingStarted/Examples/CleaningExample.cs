using Shop3;
using Shop3.Building;
using Shop3.Model;
using Shop3.Planning;
using static Shop3.Building.Dsl;

namespace GettingStarted.Examples;

// 04. 청소 로봇: 조건식, 숫자 state, forall effect
//
// 묻는 질문: "precondition에 '또는', '모두', '목록 모으기', 숫자 계산을 쓰려면? 동작 하나로 여러 사실을 지우려면?"
// 써 볼 기능: Or, Not, Forall(조건), SetOf, Call(">=", ...), Assign + Sub(숫자 계산), ForallEffect(효과)
// 자세한 설명: docs/getting-started.md 4장 "빌더에서 자주 쓰는 것", ../docs/getting-started/README.md 4장
//
// 세계
// - 청소 로봇 r1은 dock에 있고 배터리가 3이다. 방 하나를 청소하면 배터리가 2 준다. dock에서 충전하면 10이 된다.
// - 더러운 방: kitchen, lab, storage. lab과 storage는 잠겨 있다. r1은 lab 열쇠만 있다.
// - 불이 켜진 방: kitchen, lab, office.
// - 숫자도 사실로 둔다: (battery r1 3). 값을 바꾸려면 옛 사실을 지우고(delete) 새 사실을 더한다(add).
//
// method와 조건
// - clean-all의 next 분기: (dirty ?room) 그리고 (or (not (locked ?room)) (has-key r1 ?room)). "들어갈 수 있는 더러운 방"이다.
// - clean-all의 all-clean 분기: 더러운 방이 없으면 모든 불을 끄고 dock으로 간다.
// - clean-all의 some-skipped 분기: (forall (?room) ((dirty ?room)) ((locked ?room) (not (has-key r1 ?room)))).
//   "남은 더러운 방은 모두 열쇠 없이 잠긴 방인가?" 맞으면 남은 방 목록을 SetOf로 모아 보고하고, 불을 끄고 dock으로 간다.
// - clean-room의 enough 분기: (battery r1 ?b) (call >= ?b 2) (assign ?left (- ?b 2)). 계산한 ?left를 !clean에 넘긴다.
//   (call >= ?b 2)는 Lisp 함수 >=를 부른다. 결과가 NIL이 아니면 참이다.
// - clean-room의 recharge 분기: 배터리가 모자라면 dock에 가서 충전하고 clean-room을 다시 한다.
// - !lights-off의 delete: (forall (?room) ((light-on ?room)) ((light-on ?room))). 켜진 방마다 (light-on ?room)을 지운다.
//
// 확인해 볼 것
// - Tonight(): kitchen 청소(배터리 3 → 1), 배터리가 모자라 dock에서 충전(→ 10), lab 청소(→ 8).
//   storage는 열쇠가 없어 건너뛰고 !REPORT-SKIPPED (STORAGE), !LIGHTS-OFF, dock으로 돌아간다(Lisp 원본과 같은 plan).
//   CollectState로 받은 마지막 state에는 (BATTERY R1 8)이 있고 LIGHT-ON 사실은 하나도 없다.
// - 바꿔 보기: Fact("has-key", "r1", "storage")를 더하면 storage도 청소하고(배터리 8 → 6) all-clean 분기로 끝난다.
//   all-clean 분기가 왜 따로 있나? 답이 하나도 없으면 SetOf는 빈 목록(NIL)을 주는 것이 아니라 실패한다(Prolog와 같고,
//   Lisp 원본도 같다). all-clean 분기를 지우고 열쇠를 더해 보면 some-skipped의 SetOf가 실패해 "no plan"이 된다.
// - 바꿔 보기: enough 분기의 (call >= ?b 2)를 지우면 배터리가 음수(-1)가 되는 plan이 나온다. 숫자 범위는 플래너가
//   모르므로 조건으로 직접 막는다.
//
// Program.cs에서 실행: dotnet run --project samples/GettingStarted -- 4
public static class CleaningExample
{
    const int CleaningCost = 2;
    const int FullBattery = 10;

    public static Domain BuildDomain()
    {
        var from = Var("from");
        var to = Var("to");
        var room = Var("room");
        var rooms = Var("rooms");
        var battery = Var("battery");
        var left = Var("left");

        return new DomainBuilder("cleaning")
            .Operator(
                head: Task("!go", from, to),
                pre: Fact("at", "r1", from),
                delete: [Fact("at", "r1", from)],
                add: [Fact("at", "r1", to)])
            .Operator(
                head: Task("!clean", room, battery, left),
                pre: And(Fact("at", "r1", room), Fact("dirty", room), Fact("battery", "r1", battery)),
                delete: [Fact("dirty", room), Fact("battery", "r1", battery)],
                add: [Fact("battery", "r1", left)])
            .Operator(
                head: Task("!charge", battery),
                pre: And(Fact("at", "r1", "dock"), Fact("battery", "r1", battery)),
                delete: [Fact("battery", "r1", battery)],
                add: [Fact("battery", "r1", FullBattery)])
            .Operator(
                head: Task("!lights-off"),
                delete: [ForallEffect([room], Fact("light-on", room), Fact("light-on", room))])
            .Operator(
                head: Task("!report-skipped", rooms),
                cost: 0)
            .Method(
                head: Task("go-to", to),
                Branch("already-there", Fact("at", "r1", to)),
                Branch("go", Fact("at", "r1", from), Task("!go", from, to)))
            .Method(
                head: Task("clean-room", room),
                Branch("enough",
                    And(Fact("battery", "r1", battery),
                        Call(">=", battery, CleaningCost),
                        Assign(left, Sub(battery, CleaningCost))),
                    Task("go-to", room), Task("!clean", room, battery, left)),
                Branch("recharge",
                    Task("go-to", "dock"), Task("!charge", battery), Task("clean-room", room)))
            .Method(
                head: Task("clean-all"),
                Branch("next",
                    And(Fact("dirty", room),
                        Or(Not(Fact("locked", room)), Fact("has-key", "r1", room))),
                    Task("clean-room", room), Task("clean-all")),
                Branch("all-clean",
                    Not(Fact("dirty", room)),
                    Task("!lights-off"), Task("go-to", "dock")),
                Branch("some-skipped",
                    And(Forall([room], Fact("dirty", room), And(Fact("locked", room), Not(Fact("has-key", "r1", room)))),
                        SetOf(room, Fact("dirty", room), rooms)),
                    Task("!report-skipped", rooms), Task("!lights-off"), Task("go-to", "dock")))
            .Build();
    }

    public static Problem Tonight() =>
        new ProblemBuilder("tonight", "cleaning")
            .Facts(
                Fact("at", "r1", "dock"), Fact("battery", "r1", 3), Fact("has-key", "r1", "lab"),
                Fact("dirty", "kitchen"), Fact("dirty", "lab"), Fact("dirty", "storage"),
                Fact("locked", "lab"), Fact("locked", "storage"),
                Fact("light-on", "kitchen"), Fact("light-on", "lab"), Fact("light-on", "office"))
            .Tasks(Task("clean-all"))
            .Build();

    public static void Run()
    {
        Show.Heading("04. cleaning robot: conditions, numbers, forall effects");

        var lib = new Shop3Library();
        lib.AddDomain(BuildDomain());

        // CollectState: also return the state after the last step of each plan.
        var result = lib.FindPlans(Tonight(), new PlanOptions { CollectState = true });
        Show.Plans("tonight", result);
        Console.WriteLine("   final state:");
        foreach (var atom in result.FinalStates![0]) Console.WriteLine($"      {Shop3.Syntax.SExprPrinter.Prin1(atom)}");
        Console.WriteLine();
    }
}
