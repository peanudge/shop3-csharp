using Shop3.Building;
using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;
using Xunit.Abstractions;
using static Shop3.Building.Dsl;

namespace Shop3.Tests.Tutorial;

/// <summary>
/// 튜토리얼 0장: SHOP3 써 보기. 문서는 docs/tutorial/00-using-shop3.md. 각 Step은 문서의 같은 번호 절과 짝이다.
/// 실행: dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Tutorial.Ch00" --logger "console;verbosity=detailed"
/// </summary>
public class Ch00_UsingShop3Tests(ITestOutputHelper output)
{
    // ---------------------------------------------------------------------------------------------
    // domain: 로봇이 할 줄 아는 것. operator(직접 하는 동작)와 method(큰 일을 작은 일로 나누는 방법).
    // ---------------------------------------------------------------------------------------------
    static Domain Delivery()
    {
        // variable(빈칸)은 C# 지역 변수다. 이름을 잘못 쓰면 컴파일 오류가 난다.
        var robot = Var("robot");
        var from = Var("from");
        var to = Var("to");
        var pkg = Var("pkg");
        var room = Var("room");

        return new DomainBuilder("delivery")
            // operator: "이 동작은 언제 할 수 있고, 하면 무엇이 바뀌나?"
            .Operator(Task("!move", robot, from, to),
                pre: And(Fact("at", robot, from), Fact("connected", from, to)),     // 언제: robot이 from에 있고, from과 to가 이어져 있을 때
                delete: [Fact("at", robot, from)],                                    // 바뀌는 것: from에 있다는 사실이 사라지고
                add: [Fact("at", robot, to)])                                         //            to에 있다는 사실이 생긴다
            .Operator(Task("!pick-up", robot, pkg, room),
                pre: And(Fact("at", robot, room), Fact("at", pkg, room), Fact("hand-empty", robot)),
                delete: [Fact("at", pkg, room), Fact("hand-empty", robot)],
                add: [Fact("holding", robot, pkg)])
            .Operator(Task("!drop", robot, pkg, room),
                pre: And(Fact("at", robot, room), Fact("holding", robot, pkg)),
                delete: [Fact("holding", robot, pkg)],
                add: [Fact("at", pkg, room), Fact("hand-empty", robot)])

            // method: "이 일은 어떤 작은 일들로 나누나? 상황마다 어떻게 다르게 나누나?"
            .Method(Task("go-to", robot, to),
                Branch("already-there", Fact("at", robot, to)),                       // 이미 있으면: 할 일 없음
                Branch("one-step",                                                     // 바로 이어져 있으면: 한 번 이동
                    And(Fact("at", robot, from), Fact("connected", from, to)),
                    Task("!move", robot, from, to)),
                Branch("via-hall",                                                     // 아니면 hall을 거쳐 두 번 이동
                    And(Fact("at", robot, from), Fact("connected", from, "hall"), Fact("connected", "hall", to)),
                    Task("!move", robot, from, "hall"), Task("!move", robot, "hall", to)))
            .Method(Task("deliver", pkg, to),
                Branch(And(Fact("at", pkg, from), Fact("robot", robot)),
                    Task("go-to", robot, from),
                    Task("!pick-up", robot, pkg, from),
                    Task("go-to", robot, to),
                    Task("!drop", robot, pkg, to)))
            .Method(Task("deliver-all"),
                Branch("next",                                                         // 아직 목적지에 없는 소포가 있으면: 하나 배달하고 다시
                    And(Fact("destination", pkg, to), Not(Fact("at", pkg, to))),
                    Task("deliver", pkg, to), Task("deliver-all")),
                Branch("done"))                                                        // 없으면: 끝
            .Build();
    }

    // ---------------------------------------------------------------------------------------------
    // problem: "지금 상황은 무엇이고, 무엇을 해 달라는가?"
    // ---------------------------------------------------------------------------------------------
    static readonly Atom[] Map =
    [
        Fact("connected", "hall", "office"), Fact("connected", "office", "hall"),
        Fact("connected", "hall", "lab"), Fact("connected", "lab", "hall"),
        Fact("connected", "hall", "kitchen"), Fact("connected", "kitchen", "hall"),
    ];

    static readonly Atom[] Robot = [Fact("robot", "r1"), Fact("at", "r1", "hall"), Fact("hand-empty", "r1")];

    static readonly Atom[] Packages =
    [
        Fact("at", "letter", "office"), Fact("destination", "letter", "lab"),
        Fact("at", "parcel", "kitchen"), Fact("destination", "parcel", "office"),
    ];

    static Problem MorningMail(IEnumerable<Atom>? map = null, IEnumerable<Atom>? packages = null) =>
        new ProblemBuilder("morning-mail", "delivery")
            .Facts([.. Robot, .. map ?? Map, .. packages ?? Packages])
            .Tasks(Task("deliver-all"))
            .Build();

    static Shop3Library Library()
    {
        var lib = new Shop3Library();
        lib.AddDomain(Delivery());
        return lib;
    }

    static string Step(PlanStep s) => $"{s.Operator} {string.Join(' ', s.Arguments)}";

    void PrintPlan(PlanResult result)
    {
        if (result.Plans.Count == 0) { output.WriteLine("plan 없음"); return; }
        var plan = result.Plans[0];
        for (int i = 0; i < plan.Steps.Count; i++) output.WriteLine($"{i + 1,2}. {Step(plan.Steps[i])}");
        output.WriteLine($"cost {Numbers.FormatCost(plan.Cost)}");
    }

    // 0.0 SHOP3에는 "이 상태가 되게 하라"는 입력이 없다. task는 할 일이고, 상태가 아니다.
    [Fact]
    public void Step0_TaskIsNotAGoalState()
    {
        var lib = Library();
        Problem With(TaskExpr task) => new ProblemBuilder("p", "delivery")
            .Facts([.. Robot, .. Map, .. Packages]).Tasks(task).Build();

        var action = lib.FindPlans(With(Task("!move", "r1", "hall", "lab")));     // 동작을 할 일로 주면: 그 동작 하나
        output.WriteLine("할 일 (!move r1 hall lab):");
        PrintPlan(action);
        Assert.Single(action.Plans[0].Steps);

        // 상태를 할 일로 주면: 그런 operator도 method도 없어서 오류다. Lisp 원본도 같은 문구를 낸다.
        var e = Assert.Throws<ShopPlanningException>(() => lib.FindPlans(With(Task("at", "letter", "lab"))));
        Assert.Equal("No method definition for task AT", e.Message);
        output.WriteLine($"할 일 (at letter lab): {e.GetType().Name}: {e.Message}");
    }

    // 0.1 problem은 사실 목록과 할 일 목록이다.
    [Fact]
    public void Step1_DefineProblem()
    {
        var problem = MorningMail();

        Assert.Equal(13, problem.State.Count);
        output.WriteLine($"사실 {problem.State.Count}개:");
        foreach (var fact in problem.State) output.WriteLine($"  {SExprPrinter.Print(fact)}");
        output.WriteLine($"할 일: {SExprPrinter.Prin1(problem.Tasks)}");
    }

    // 0.2 operator: 빌더가 만든 것은 SHOP3 원본 문법과 같은 SymExpr다.
    [Fact]
    public void Step2_DefineOperator()
    {
        var move = Delivery().Operators[Symbol.Of("!move")];

        Assert.Equal("(!MOVE ?ROBOT ?FROM ?TO)", SExprPrinter.Prin1(move.Head));
        output.WriteLine($"head          {SExprPrinter.Prin1(move.Head)}");
        output.WriteLine($"precondition  {SExprPrinter.Prin1(move.Precondition)}");
        output.WriteLine($"delete list   {SExprPrinter.Prin1(move.Delete)}");
        output.WriteLine($"add list      {SExprPrinter.Prin1(move.Add)}");
        output.WriteLine($"cost          {SExprPrinter.Prin1(move.Cost)}");
    }

    // 0.3 method: 갈래(branch)를 적힌 순서대로 본다.
    [Fact]
    public void Step3_DefineMethod()
    {
        var goTo = Delivery().MethodsFor(Symbol.Of("go-to")).Single();

        Assert.Equal(["ALREADY-THERE", "ONE-STEP", "VIA-HALL"], goTo.Branches.Select(b => b.Label.Name));
        output.WriteLine($"head {SExprPrinter.Prin1(goTo.Head)}");
        foreach (var b in goTo.Branches)
            output.WriteLine($"  {b.Label.Name,-14} 조건 {SExprPrinter.Prin1(b.Precondition)}\n  {"",-14} 할 일 {SExprPrinter.Prin1(b.TaskNet)}");
    }

    // 0.4 plan을 얻는다.
    [Fact]
    public void Step4_FindPlan()
    {
        var result = Library().FindPlans(MorningMail());

        Assert.Single(result.Plans);
        Assert.Equal("!MOVE R1 HALL OFFICE", Step(result.Plans[0].Steps[0]));
        PrintPlan(result);
    }

    // 0.5 plan의 각 줄은 어느 task를 나누다가 나왔나? (PlanTree 옵션)
    [Fact]
    public void Step5_WhereEachStepCameFrom()
    {
        var result = Library().FindPlans(MorningMail(), new PlanOptions { PlanTree = true });
        var forest = PlanFormatter.NormalizeGenerated(result.Trees![0]);

        void Walk(object node, int depth)
        {
            var items = Lisp.Iterate(node).ToList();
            var pad = new string(' ', depth * 2);
            if (items[0] is not Cons)                            // primitive task: (cost action position)
                output.WriteLine($"{pad}{SExprPrinter.Print(items[1])}");
            else                                                 // compound task: (task label (children...))
            {
                output.WriteLine($"{pad}{SExprPrinter.Print(items[0])}   ← {SExprPrinter.Print(items[1])} 갈래");
                foreach (var child in Lisp.Iterate(items[2])) Walk(child, depth + 1);
            }
        }
        foreach (var root in Lisp.Iterate(forest)) Walk(root, 0);
        Assert.NotNull(result.Trees);
    }

    // 0.6 상황을 바꾸면 plan이 바뀐다. 할 수 없으면 plan이 없다.
    [Fact]
    public void Step6_ChangeTheProblem()
    {
        var lib = Library();

        // (a) 로봇이 이미 letter가 있는 office에 있다면
        var robotInOffice = new ProblemBuilder("p", "delivery")
            .Facts([Fact("robot", "r1"), Fact("at", "r1", "office"), Fact("hand-empty", "r1"), .. Map, .. Packages])
            .Tasks(Task("deliver-all")).Build();
        output.WriteLine("(a) 로봇이 office에서 시작:");
        PrintPlan(lib.FindPlans(robotInOffice));

        // (b) lab으로 가는 길이 없다면: letter를 lab에 가져갈 수 없다
        var noLab = Map.Where(f => !SExprPrinter.Print(f.Sexpr).Contains("LAB")).ToArray();
        var result = lib.FindPlans(MorningMail(map: noLab));
        output.WriteLine("(b) lab으로 가는 길이 없음:");
        PrintPlan(result);
        Assert.Empty(result.Plans);
        Assert.False(result.TimedOut);
    }

    // 0.7 처음 찾은 plan이 가장 싼 plan은 아니다.
    [Fact]
    public void Step7_FirstIsNotCheapest()
    {
        var lib = Library();
        var all = lib.FindPlans(MorningMail(), new PlanOptions { Which = Which.All });
        var cheapest = lib.FindPlans(MorningMail(), new PlanOptions { OptimizeCost = true });

        output.WriteLine($"가능한 plan {all.Plans.Count}개, cost: {string.Join(", ", all.Plans.Select(p => Numbers.FormatCost(p.Cost)))}");
        output.WriteLine("가장 싼 plan:");
        PrintPlan(cheapest);
        Assert.True(all.Plans.Count > 1);
    }

    // 0.8 같은 domain을 .lisp로 쓴 것과 빌더로 쓴 것은 같은 SymExpr가 된다.
    [Fact]
    public void Step8_BuilderEqualsLispText()
    {
        var lispPath = TestPaths.Repo("../docs/getting-started/delivery.lisp");
        var fromText = new Shop3Library();
        fromText.LoadFile(lispPath);
        var text = fromText.GetDomain("delivery");
        var built = Delivery();

        foreach (var (name, op) in text.Operators)
        {
            var b = built.Operators[name];
            Assert.True(Lisp.Equal(op.Head, b.Head) && Lisp.Equal(op.Precondition, b.Precondition)
                        && Lisp.Equal(op.Delete, b.Delete) && Lisp.Equal(op.Add, b.Add) && Lisp.Equal(op.Cost, b.Cost));
        }
        var textPlan = fromText.FindPlans("morning-mail").Plans[0].Steps.Select(Step);
        var builtPlan = Library().FindPlans(MorningMail()).Plans[0].Steps.Select(Step);
        Assert.Equal(textPlan, builtPlan);
        output.WriteLine($"operator {text.Operators.Count}개 같음, plan 같음 ({builtPlan.Count()}단계)");
    }
}
