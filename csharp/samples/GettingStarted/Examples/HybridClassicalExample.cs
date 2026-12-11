using System.Diagnostics;
using System.Text;
using Shop3;
using Shop3.Building;
using Shop3.Hybrid;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Building.Dsl;
using static Shop3.Hybrid.Building.HybridDsl;

namespace GettingStarted.Examples;

// 11. HybridShop3: goal task를 고전 탐색으로 풀기 — 심화
//
// 묻는 질문: "목표만 주면, 고전 계획처럼 type으로 action을 줄이고 GBFS로 빠르게 찾나?"
// 써 볼 기능: Goal(...), DomainBuilder.Action(...), TypeHierarchy, Var(name, type), DomainBuilder.Types(...),
//             ProblemBuilder.Types(...)/Objects(...), HybridOptions.MaxStepsPerGoal, PlanOptions.TimeLimit
// 자세한 규칙: docs/hybrid.md 3장(action과 operator)과 5장(고전 탐색), docs/adr/ADR-023-action-schema-goal-tasks.md,
//             docs/adr/ADR-026-builder-types.md(빌더의 type)
//
// 세계
// - 로봇 r1 하나가 소포를 방에서 방으로 옮긴다. 한 번에 하나만 든다.
// - 방 room1..roomN과 복도 hall1..hall(N/2). room(2k-1)과 room(2k)는 hallk에 붙어 있고, 복도는 hall1-hall2-...로 이어진다.
// - 소포 pi는 room i에 있고, room(N+1-i)로 가야 한다. 로봇은 hall1에서 손이 빈 채로 시작한다.
// - type 계층(TypeHierarchy): place 아래에 room과 hallway, 그리고 robot, package. "방이나 복도면 장소다."
//   .Types(types)가 .lisp의 (:types room - place hallway - place place robot package) 항목을 넣고, 파서가 그것을
//   axiom (:- (place ?x) ((room ?x))), (:- (place ?x) ((hallway ?x)))로 바꾼다.
// - 객체의 type: ProblemBuilder.Objects(("r1", robot), ("room1", room), ...)가 사실 (robot r1), (room room1), ...을 넣는다.
//   type이 계층에 없는 객체는 Objects를 부르는 순간 오류다. 어떤 action도 type 사실을 지우거나 더하지 않으므로
//   (connected ?a ?b)와 함께 정적 predicate다("이 사실은 계획하는 동안 절대 바뀌지 않나?").
// - action(.Action): !move, !pick, !drop. head 변수에 type을 붙인다. 예: Var("to", place).
//   빌더는 변수마다 (place ?to) 같은 type atom을 precondition 맨 앞에 넣는다. !drop은 방에서만 내려놓으므로
//   ?place의 type이 room이다. head에 쓰는 변수를 모두 적는다. !move의 head는 (!move ?robot ?from ?to)다.
// - goal task 하나: 모든 소포가 목적지에 있는 상태. (:goal (and (at p1 room4) (at p2 room3)))처럼 준다.
//   goal method는 없다. 그래서 고전 탐색이 action만으로 푼다.
//
// 확인해 볼 것
// - goal task는 .Action으로 선언한 action만 쓴다. !move를 .Operator로 바꾸면 고전 탐색이 로봇을 움직일 수 없어 "no plan"이다.
// - action에 head에 없는 변수를 쓰면 정의 오류다. !move의 head에서 from을 빼 보면
//   BuildDomain()이 ArgumentException "... ?FROM is not a parameter ..."를 던진다.
// - 고전 탐색은 먼저 grounding을 한다: "action의 variable에 실제 값을 넣은 action을 미리 다 만들어 두면 몇 개인가?"
//   (connected ?from ?to)와 (place ?to)가 정적이므로, 이어진 장소 쌍마다 !move를 하나씩만 만든다. 이어지지 않은 쌍,
//   소포를 장소 자리에 넣은 것 같은 쓸모없는 조합은 처음부터 만들지 않는다. type이 후보를 줄인다.
//   그다음 GBFS로 찾는다: "지금까지 본 state 중 목표에 가장 가까워 보이는 것은?"을 h_FF로 재서 그 state를 펼친다.
//   계획 트리에서 그 action 열은 GOAL-PLAN이라는 label 아래에 있다.
// - 크기 (소포, 방) = (2, 4), (4, 8), (6, 12)에서 단계 수와 시간을 찍는다. 서비스에서처럼 TimeLimit을 준다(5 s).
//   잰 값(Release, Apple M2 Pro)은 docs/evaluation/benchmark.md에 있다.
//   - (2, 4): 14단계 약 17 ms(대부분 첫 실행의 JIT). (4, 8): 40단계 약 8 ms. (6, 12): 84단계 약 30 ms.
//   GBFS는 가장 짧은 계획을 보장하지 않는다. (6, 12)의 84단계에는 소포를 중간 방에 내려놓았다가 다시 드는 우회가 있다.
// - 계획이 길어서 MaxStepsPerGoal을 기본 20에서 MaxSteps로 올렸다. 고전 탐색 계획의 길이도 이 값 이하다.
//
// Program.cs에서 실행:
//   HybridClassicalExample.Run(packages: 2, rooms: 4);
//   HybridClassicalExample.Run(packages: 4, rooms: 8);
//   HybridClassicalExample.Run(packages: 6, rooms: 12);
public static class HybridClassicalExample
{
    /// <summary>The longest plan one goal task may take (<see cref="HybridOptions.MaxStepsPerGoal"/>).</summary>
    public const int MaxSteps = 100;

    public static Domain BuildDomain()
    {
        var robot = Var("robot", Types.Robot);
        var from = Var("from", Types.Place);
        var to = Var("to", Types.Place);
        var at = Var("at", Types.Place);
        var room = Var("room", Types.Room);
        var pkg = Var("pkg", Types.Package);

        return new DomainBuilder("hybrid-courier")
            .Types(Types.Hierarchy)
            .Action(
                head: Task("!move", robot, from, to),
                pre: And(
                    Fact("at", robot, from),
                    Fact("connected", from, to)),
                delete: [Fact("at", robot, from)],
                add: [Fact("at", robot, to)])
            .Action(
                head: Task("!pick", robot, pkg, at),
                pre: And(
                    Fact("at", robot, at),
                    Fact("at", pkg, at),
                    Fact("hand-empty", robot)),
                delete: [Fact("at", pkg, at), Fact("hand-empty", robot)],
                add: [Fact("holding", robot, pkg)])
            .Action(
                head: Task("!drop", robot, pkg, room),
                pre: And(
                    Fact("holding", robot, pkg),
                    Fact("at", robot, room)),
                delete: [Fact("holding", robot, pkg)],
                add: [Fact("at", pkg, room), Fact("hand-empty", robot)])
            .Build();
    }

    /// <summary>The courier's type hierarchy, shared by the domain and its problems.</summary>
    static class Types
    {
        public static readonly TypeHierarchy Hierarchy = new();
        public static readonly TypeSpec Place = Hierarchy.Type("place");
        public static readonly TypeSpec Room = Hierarchy.Type("room", parent: Place);
        public static readonly TypeSpec Hallway = Hierarchy.Type("hallway", parent: Place);
        public static readonly TypeSpec Robot = Hierarchy.Type("robot");
        public static readonly TypeSpec Package = Hierarchy.Type("package");
    }

    /// <summary>
    /// <paramref name="packages"/> packages p1.. in room1.., each to go to room(rooms+1-i); <paramref name="rooms"/> rooms
    /// (even, at least 2 × packages) on rooms/2 hallways. One goal task: every package at its destination.
    /// </summary>
    public static Problem Deliver(int packages, int rooms)
    {
        if (rooms < 2 || rooms % 2 != 0) throw new ArgumentOutOfRangeException(nameof(rooms), rooms, "rooms must be even and at least 2");
        if (packages < 1 || 2 * packages > rooms) throw new ArgumentOutOfRangeException(nameof(packages), packages, "need 1 <= packages <= rooms / 2");

        var objects = new List<(Term, TypeSpec)> { ("r1", Types.Robot) };
        var facts = new List<Atom> { Fact("at", "r1", "hall1"), Fact("hand-empty", "r1") };
        for (int k = 1; k <= rooms; k++)
        {
            string room = $"room{k}", hall = $"hall{(k + 1) / 2}";
            objects.Add((room, Types.Room));
            facts.Add(Fact("connected", room, hall));
            facts.Add(Fact("connected", hall, room));
        }
        for (int h = 1; h <= rooms / 2; h++)
        {
            objects.Add(($"hall{h}", Types.Hallway));
            if (h > 1)
            {
                facts.Add(Fact("connected", $"hall{h - 1}", $"hall{h}"));
                facts.Add(Fact("connected", $"hall{h}", $"hall{h - 1}"));
            }
        }
        for (int i = 1; i <= packages; i++)
        {
            objects.Add(($"p{i}", Types.Package));
            facts.Add(Fact("at", $"p{i}", $"room{i}"));
        }

        var goals = Enumerable.Range(1, packages).Select(i => (Cond)Fact("at", $"p{i}", $"room{rooms + 1 - i}")).ToArray();
        return new ProblemBuilder($"deliver-{packages}-{rooms}", "hybrid-courier")
            .Types(Types.Hierarchy)
            .Objects([.. objects])
            .Facts([.. facts])
            .Tasks(Goal(goals.Length == 1 ? goals[0] : And(goals)))
            .Build();
    }

    /// <summary>The goal atoms of <see cref="Deliver"/>, printed as SHOP3 prints them, e.g. <c>(AT P1 ROOM4)</c>.</summary>
    public static IReadOnlyList<string> GoalAtoms(int packages, int rooms) =>
        [.. Enumerable.Range(1, packages).Select(i => $"(AT P{i} ROOM{rooms + 1 - i})")];

    /// <summary>The hybrid options: plans up to <see cref="MaxSteps"/> actions long.</summary>
    public static HybridOptions Options() => new()
    {
        MaxStepsPerGoal = MaxSteps,
    };

    /// <summary>Solves <see cref="Deliver"/> within 5 s and prints steps, time, and the plan.</summary>
    public static void Run(int packages, int rooms)
    {
        var lib = new Shop3Library();
        lib.AddDomain(BuildDomain());
        var hybrid = new HybridShop3Library(lib);
        var problem = Deliver(packages, rooms);

        Console.WriteLine($"== classical goal search: {packages} packages, {rooms} rooms");
        var sw = Stopwatch.StartNew();
        var result = hybrid.FindPlans(
            problem,
            options: new PlanOptions { TimeLimit = TimeSpan.FromSeconds(5) },
            hybrid: Options());
        sw.Stop();

        string ms = $"{sw.Elapsed.TotalMilliseconds:F0} ms";
        if (result.Plans.Count == 0)
            Console.WriteLine($"   {(result.TimedOut ? "timed out" : "no plan")}, {ms}");
        else
        {
            var steps = result.Plans[0].Steps;
            Console.WriteLine($"   {steps.Count} steps, {ms}");
            Console.WriteLine(Wrap(steps.Select(s => SExprPrinter.Prin1(s.Action)), indent: "      "));
        }
        Console.WriteLine();
    }

    /// <summary>The actions on lines of at most 110 characters.</summary>
    static string Wrap(IEnumerable<string> actions, string indent)
    {
        var text = new StringBuilder();
        var line = new StringBuilder(indent);
        foreach (var action in actions)
        {
            if (line.Length > indent.Length && line.Length + 1 + action.Length > 110)
            {
                text.AppendLine(line.ToString());
                line.Clear().Append(indent);
            }
            if (line.Length > indent.Length) line.Append(' ');
            line.Append(action);
        }
        text.Append(line);
        return text.ToString();
    }
}
