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

// 11. HybridShop3: goal task를 고전 해결기로 풀기 — 심화
//
// 묻는 질문: "목표만 주면, 고전 계획처럼 type으로 action을 줄이고 GBFS로 빠르게 찾나?"
// 써 볼 기능: Goal(...), HybridOptions.GoalSearch(Classical = 기본, DepthFirst), ActionOrdering.RelaxedPlan,
//             DomainBuilder.Axiom(...), PlanOptions.TimeLimit
// 자세한 규칙: docs/hybrid.md 4장, docs/adr/ADR-022-hybrid-classical-goal-search.md
//
// 세계
// - 로봇 r1 하나가 소포를 방에서 방으로 옮긴다. 한 번에 하나만 든다.
// - 방 room1..roomN과 복도 hall1..hall(N/2). room(2k-1)과 room(2k)는 hallk에 붙어 있고, 복도는 hall1-hall2-...로 이어진다.
// - 소포 pi는 room i에 있고, room(N+1-i)로 가야 한다. 로봇은 hall1에서 손이 빈 채로 시작한다.
// - type 사실: (robot r1), (room ?x), (hallway ?x), (package ?p), (connected ?a ?b).
//   어떤 operator도 이 사실을 지우거나 더하지 않는다. 그래서 정적 predicate다("이 사실은 계획하는 동안 절대 바뀌지 않나?").
// - type 계층 axiom: "방이나 복도면 장소(place)다."
//     (:- (place ?x) ((room ?x)))
//     (:- (place ?x) ((hallway ?x)))
//   정적 사실로만 증명하므로 정적 axiom이다. 해결기는 이것도 type처럼 쓴다.
// - operator: !move(갈 곳이 (place ?to)여야 한다), !pick, !drop(방에서만 내려놓는다).
// - goal task 하나: 모든 소포가 목적지에 있는 상태. (:goal (and (at p1 room4) (at p2 room3)))처럼 준다.
//   goal method는 없다. 그래서 action만으로 푼다.
//
// 확인해 볼 것
// - 기본(GoalSearch.Classical)은 해결기가 푼다. 해결기는 먼저 grounding을 한다:
//   "operator의 variable에 실제 값을 넣은 action을 미리 다 만들어 두면 몇 개인가?"
//   (connected ?from ?to)와 (place ?to)가 정적이므로, 이어진 장소 쌍마다 !move를 하나씩만 만든다. 이어지지 않은 쌍,
//   소포를 장소 자리에 넣은 것 같은 쓸모없는 조합은 처음부터 만들지 않는다. type이 후보를 줄인다.
//   그다음 GBFS로 찾는다: "지금까지 본 state 중 목표에 가장 가까워 보이는 것은?"을 h_FF로 재서 그 state를 펼친다.
//   계획 트리에서 그 action 열은 GOAL-PLAN이라는 label 아래에 있다.
// - GoalSearch.DepthFirst는 action을 하나씩 시도하고 다시 goal task를 건다. 여기서는 ActionOrdering.RelaxedPlan으로
//   h_FF가 작은 action부터 시도하게 했다. 막히면 바로 직전 갈림길로 되돌아간다.
// - 크기 (소포, 방) = (2, 4), (4, 8), (6, 12)에서 두 방식의 단계 수와 시간을 찍는다. 실행마다 TimeLimit = 30 s.
//   30 s 안에 못 찾으면 "timed out", 계획이 없다고 끝나면 "no plan"이라고 찍는다.
//   잰 값(Release, Apple M2 Pro)은 docs/evaluation/benchmark.md "HybridShop3 goal task: Classical vs DepthFirst"에 있다.
//   - (2, 4): 둘 다 14단계, 둘 다 약 18 ms. 이 크기에서는 Classical이 빠르지 않다. 이 ms는 대부분 첫 실행의 JIT 시간일 것이다(추정, 따로 재지 않음).
//   - (4, 8): Classical 36단계 약 5 ms. DepthFirst는 30 s 안에 못 찾는다(timed out).
//   - (6, 12): Classical 88단계 약 20 ms. DepthFirst는 timed out.
//   GBFS는 가장 짧은 계획을 보장하지 않는다. (6, 12)의 88단계에는 소포를 중간 방에 내려놓았다가 다시 드는 우회가 있다.
// - 계획이 길어서 MaxStepsPerGoal을 기본 20에서 MaxSteps로 올렸다. 해결기 계획의 길이도 이 값 이하다.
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
        var robot = Var("robot");
        var from = Var("from");
        var to = Var("to");
        var place = Var("place");
        var pkg = Var("pkg");
        var x = Var("x");

        return new DomainBuilder("hybrid-courier")
            // type 계층: 방이나 복도면 장소다. 정적 사실로만 증명하는 정적 axiom.
            .Axiom(
                head: Fact("place", x),
                branches: AxiomBranch(Fact("room", x)))
            .Axiom(
                head: Fact("place", x),
                branches: AxiomBranch(Fact("hallway", x)))
            .Operator(
                head: Task("!move", robot, from, to),
                pre: And(Fact("robot", robot), Fact("at", robot, from), Fact("connected", from, to), Fact("place", to)),
                delete: [Fact("at", robot, from)],
                add: [Fact("at", robot, to)])
            .Operator(
                head: Task("!pick", robot, pkg, place),
                pre: And(Fact("robot", robot), Fact("package", pkg), Fact("at", robot, place), Fact("at", pkg, place),
                    Fact("hand-empty", robot)),
                delete: [Fact("at", pkg, place), Fact("hand-empty", robot)],
                add: [Fact("holding", robot, pkg)])
            .Operator(
                head: Task("!drop", robot, pkg, place),
                pre: And(Fact("robot", robot), Fact("holding", robot, pkg), Fact("at", robot, place), Fact("room", place)),
                delete: [Fact("holding", robot, pkg)],
                add: [Fact("at", pkg, place), Fact("hand-empty", robot)])
            .Build();
    }

    /// <summary>
    /// <paramref name="packages"/> packages p1.. in room1.., each to go to room(rooms+1-i); <paramref name="rooms"/> rooms
    /// (even, at least 2 × packages) on rooms/2 hallways. One goal task: every package at its destination.
    /// </summary>
    public static Problem Deliver(int packages, int rooms)
    {
        if (rooms < 2 || rooms % 2 != 0) throw new ArgumentOutOfRangeException(nameof(rooms), rooms, "rooms must be even and at least 2");
        if (packages < 1 || 2 * packages > rooms) throw new ArgumentOutOfRangeException(nameof(packages), packages, "need 1 <= packages <= rooms / 2");

        var facts = new List<Atom> { Fact("robot", "r1"), Fact("at", "r1", "hall1"), Fact("hand-empty", "r1") };
        for (int k = 1; k <= rooms; k++)
        {
            string room = $"room{k}", hall = $"hall{(k + 1) / 2}";
            facts.Add(Fact("room", room));
            facts.Add(Fact("connected", room, hall));
            facts.Add(Fact("connected", hall, room));
        }
        for (int h = 1; h <= rooms / 2; h++)
        {
            facts.Add(Fact("hallway", $"hall{h}"));
            if (h > 1)
            {
                facts.Add(Fact("connected", $"hall{h - 1}", $"hall{h}"));
                facts.Add(Fact("connected", $"hall{h}", $"hall{h - 1}"));
            }
        }
        for (int i = 1; i <= packages; i++)
        {
            facts.Add(Fact("package", $"p{i}"));
            facts.Add(Fact("at", $"p{i}", $"room{i}"));
        }

        var goals = Enumerable.Range(1, packages).Select(i => (Cond)Fact("at", $"p{i}", $"room{rooms + 1 - i}")).ToArray();
        return new ProblemBuilder($"deliver-{packages}-{rooms}", "hybrid-courier")
            .Facts([.. facts])
            .Tasks(Goal(goals.Length == 1 ? goals[0] : And(goals)))
            .Build();
    }

    /// <summary>The goal atoms of <see cref="Deliver"/>, printed as SHOP3 prints them, e.g. <c>(AT P1 ROOM4)</c>.</summary>
    public static IReadOnlyList<string> GoalAtoms(int packages, int rooms) =>
        [.. Enumerable.Range(1, packages).Select(i => $"(AT P{i} ROOM{rooms + 1 - i})")];

    /// <summary>
    /// The hybrid options of a mode. <see cref="GoalSearch.DepthFirst"/> orders actions by h_FF
    /// (<see cref="ActionOrdering.RelaxedPlan"/>); <see cref="GoalSearch.Classical"/> does not use the ordering.
    /// </summary>
    public static HybridOptions Options(GoalSearch mode) => new()
    {
        GoalSearch = mode,
        ActionOrdering = ActionOrdering.RelaxedPlan,
        MaxStepsPerGoal = MaxSteps,
    };

    /// <summary>Solves <see cref="Deliver"/> in both modes, 30 s each, and prints steps, time, and the plan.</summary>
    public static void Run(int packages, int rooms)
    {
        var lib = new Shop3Library();
        lib.AddDomain(BuildDomain());
        var hybrid = new HybridShop3Library(lib);
        var problem = Deliver(packages, rooms);

        Console.WriteLine($"== classical goal search: {packages} packages, {rooms} rooms");
        foreach (var mode in new[] { GoalSearch.Classical, GoalSearch.DepthFirst })
        {
            var sw = Stopwatch.StartNew();
            var result = hybrid.FindPlans(
                problem,
                options: new PlanOptions { TimeLimit = TimeSpan.FromSeconds(30) },
                hybrid: Options(mode));
            sw.Stop();

            string label = mode == GoalSearch.Classical ? "Classical (default)" : "DepthFirst + RelaxedPlan";
            string ms = $"{sw.Elapsed.TotalMilliseconds:F0} ms";
            if (result.Plans.Count == 0)
            {
                Console.WriteLine($"   {label,-26} {(result.TimedOut ? "timed out" : "no plan")}, {ms}");
                continue;
            }
            var steps = result.Plans[0].Steps;
            Console.WriteLine($"   {label,-26} {steps.Count} steps, {ms}");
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
