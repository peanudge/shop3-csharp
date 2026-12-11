using Shop3;
using Shop3.Building;
using Shop3.Model;
using Shop3.Planning;
using static Shop3.Building.Dsl;

namespace GettingStarted.Examples;

// 06. 아침 준비: 순서 없는 task(Unordered), Immediate, protection
//
// 묻는 질문: "두 일을 섞어서(번갈아) 해도 될 때는? 어떤 단계는 바로 이어서 해야 할 때는?
//            앞 단계가 만든 조건을 다른 일이 중간에 깨지 못하게 하려면?"
// 써 볼 기능: Unordered(...), Ordered(...), Immediate(task), Protect(...)(add에서 걸고 delete에서 푼다), Which.All
// 자세한 설명: docs/getting-started.md 4장 "빌더에서 자주 쓰는 것", SHOP2 논문 요약 docs/references/shop-papers.md
//
// 세계
// - 커피: !grind-beans → !brew → !pour mug → !serve mug (make-coffee). 토스트: !toast → !butter (make-toast).
// - 머그를 헹구는 일 !rinse mug는 머그의 커피를 버린다((full mug)를 지운다).
// - !serve는 precondition이 없다. "머그에 커피가 있는가?"는 !pour가 protection으로 지킨다.
//
// 확인해 볼 것
// - Unordered(make-coffee, make-toast)의 첫 plan: !GRIND-BEANS, !TOAST, !BREW, !BUTTER, !POUR, !SERVE.
//   커피를 끝까지 한 뒤 토스트를 하는 것이 아니라 두 일을 번갈아 한다. 각 일 안의 순서는 지킨다.
//   Which.All로 모두 보면 15개다. 커피 4단계와 토스트 2단계의 순서를 지키며 섞는 방법의 수(6!/(4!·2!))다.
//   Ordered(...)로 주면(또는 task를 그냥 나열하면) 1개다.
// - make-coffee-hot은 !pour를 Immediate로 감쌌다. !brew 다음에 다른 일(토스트)이 끼지 못하고 바로 붓는다.
//   이때 섞는 방법은 10개로 준다(!brew + !pour를 한 덩어리로 세면 5!/(3!·2!)).
// - Unordered(make-coffee, (!rinse mug)), protection 없이: 5개. 그중 하나는 붓고 → 헹구고 → 내놓는 plan
//   (!POUR MUG) (!RINSE MUG) (!SERVE MUG)이다.
//   !serve에 precondition이 없어 빈 머그를 내놓는 잘못된 plan을 막지 못한다.
// - 같은 문제, protection 있음: 4개. 그 잘못된 plan만 빠진다. !pour가 add에 Protect((full mug))를 걸고 !serve가 delete에서 푼다.
//   그 사이에 (full mug)를 지우는 동작(!rinse)은 쓸 수 없으므로 SHOP3가 되돌아가 다른 순서를 고른다.
//   protection은 "이 조건은 내가 풀 때까지 지켜져야 한다"를 operator마다 precondition으로 적지 않고 한 번에 거는 방법이다.
//
// Program.cs에서 실행: dotnet run --project samples/GettingStarted -- 6
public static class BreakfastExample
{
    public static Domain BuildDomain(bool protect)
    {
        var cup = Var("cup");
        Effect[] pourAdds = protect ? [Fact("full", cup), Protect(Fact("full", cup))] : [Fact("full", cup)];
        Effect[] serveDeletes = protect ? [Fact("full", cup), Protect(Fact("full", cup))] : [Fact("full", cup)];

        return new DomainBuilder(protect ? "breakfast-protected" : "breakfast")
            .Operator(
                head: Task("!grind-beans"),
                add: [Fact("ground")])
            .Operator(
                head: Task("!brew"),
                pre: Fact("ground"),
                add: [Fact("brewed")])
            .Operator(
                head: Task("!pour", cup),
                pre: Fact("brewed"),
                add: pourAdds)
            .Operator(
                head: Task("!serve", cup),
                delete: serveDeletes,
                add: [Fact("served", cup)])
            .Operator(
                head: Task("!rinse", cup),
                delete: [Fact("full", cup)])
            .Operator(
                head: Task("!toast"),
                add: [Fact("toasted")])
            .Operator(
                head: Task("!butter"),
                pre: Fact("toasted"),
                add: [Fact("buttered")])
            .Method(
                head: Task("make-coffee"),
                precondition: Always,
                subtasks: [Task("!grind-beans"), Task("!brew"), Task("!pour", "mug"), Task("!serve", "mug")])
            .Method(
                head: Task("make-coffee-hot"),
                precondition: Always,
                subtasks: [Task("!grind-beans"), Task("!brew"), Immediate(Task("!pour", "mug")), Task("!serve", "mug")])
            .Method(
                head: Task("make-toast"),
                precondition: Always,
                subtasks: [Task("!toast"), Task("!butter")])
            .Build();
    }

    static Problem Problem(string domain, string name, TaskExpr tasks) =>
        new ProblemBuilder(name, domain)
            .Tasks(tasks)
            .Build();

    public static void Run()
    {
        Show.Heading("06. breakfast: unordered tasks, :immediate, protection");

        var lib = new Shop3Library();
        lib.AddDomain(BuildDomain(protect: false));
        lib.AddDomain(BuildDomain(protect: true));
        var all = new PlanOptions { Which = Which.All };

        var unordered = Problem("breakfast", "unordered", Unordered(Task("make-coffee"), Task("make-toast")));
        Show.Plans("unordered coffee and toast: first plan", lib.FindPlans(unordered));
        Count("unordered coffee and toast", lib.FindPlans(unordered, all));
        Count("ordered coffee and toast",
            lib.FindPlans(Problem("breakfast", "ordered", Ordered(Task("make-coffee"), Task("make-toast"))), all));
        Count("unordered, pour immediately after brewing",
            lib.FindPlans(Problem("breakfast", "hot", Unordered(Task("make-coffee-hot"), Task("make-toast"))), all));

        var rinse = Unordered(Task("make-coffee"), Task("!rinse", "mug"));
        Show.PlanLines("coffee and rinsing, no protection",
            lib.FindPlans(Problem("breakfast", "rinse", rinse), all));
        Show.PlanLines("coffee and rinsing, with protection",
            lib.FindPlans(Problem("breakfast-protected", "rinse-protected", rinse), all));
    }

    static void Count(string title, PlanResult result) =>
        Console.WriteLine($"== {title}: {result.Plans.Count} plan(s)\n");
}
