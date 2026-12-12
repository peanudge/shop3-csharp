using System.Text.RegularExpressions;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;
using Xunit.Abstractions;

namespace Shop3.Tests.Tutorial;

/// <summary>
/// 튜토리얼 2장: unification. 문서는 docs/tutorial/02-unification.md. 각 Step은 문서의 같은 번호 절과 짝이다.
/// 실행: dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Tutorial.Ch02" --logger "console;verbosity=detailed"
/// </summary>
public class Ch02_UnificationTests(ITestOutputHelper output)
{
    static object Read(string text) => SExprReader.ReadOne(text);

    // binding 목록을 "?X=R1, ?Y=HALL"처럼 찍는다. 앞에 있는 것이 나중에 만들어진 binding이다. null은 실패다.
    static string Show(Bindings? b) =>
        b is null ? "실패" : b.IsEmpty ? "성공 (binding 없음)" : string.Join(", ", b.Pairs.Select(p => $"{p.Item1.Name}={SExprPrinter.Prin1(p.Item2)}"));

    // 새로 만든 variable 이름의 번호는 실행할 때마다 다르므로, 나온 순서대로 N1, N2…로 바꿔 찍는다.
    static string Mask(string s)
    {
        var seen = new Dictionary<string, string>();
        return Regex.Replace(s, @"(\?[A-Z_-]+?)(\d+)", m =>
            seen.TryGetValue(m.Value, out var name) ? name : seen[m.Value] = $"{m.Groups[1].Value}N{seen.Count + 1}");
    }

    void Try(string a, string b)
    {
        var result = Unifier.Unify(Read(a), Read(b));
        output.WriteLine($"{a,-24} ~ {b,-24} → {Show(result)}");
    }

    // 2.1 결과는 셋 중 하나다: binding 목록, 빈 binding 목록(성공), null(실패).
    [Fact]
    public void Step1_ThreeOutcomes()
    {
        var found = Unifier.Unify(Read("(at ?robot ?room)"), Read("(at r1 hall)"));
        var same = Unifier.Unify(Read("(at r1 hall)"), Read("(at r1 hall)"));
        var fail = Unifier.Unify(Read("(at r1 hall)"), Read("(at r2 hall)"));

        Assert.NotNull(found);
        Assert.False(found!.IsEmpty);
        Assert.NotNull(same);       // 성공했지만
        Assert.True(same!.IsEmpty); // 채울 variable이 없었다
        Assert.Null(fail);          // 실패

        Try("(at ?robot ?room)", "(at r1 hall)");
        Try("(at r1 hall)", "(at r1 hall)");
        Try("(at r1 hall)", "(at r2 hall)");
    }

    // 2.2 원소끼리 나란히 맞댄다. variable은 양쪽 어디에 있어도 되고, 리스트 안의 리스트도 같은 방법으로 맞춘다.
    [Fact]
    public void Step2_ElementByElement()
    {
        Assert.NotNull(Unifier.Unify(Read("(at ?r hall)"), Read("(at r1 ?room)")));
        Assert.NotNull(Unifier.Unify(Read("(on ?x (box ?y))"), Read("(on a (box b))")));
        Assert.Null(Unifier.Unify(Read("(at ?r)"), Read("(at r1 hall)")));
        Assert.Null(Unifier.Unify(Read("(at ?r hall)"), Read("(in ?r hall)")));

        Try("(at ?r hall)", "(at r1 ?room)");
        Try("(on ?x (box ?y))", "(on a (box b))");
        Try("(at ?r)", "(at r1 hall)");
        Try("(at ?r hall)", "(in ?r hall)");
    }

    // 2.3 앞에서 찾은 binding은 뒤의 원소에 먼저 대입된다. 그래서 같은 variable은 같은 값이어야 한다.
    [Fact]
    public void Step3_EarlierBindingsFlowRight()
    {
        Assert.Null(Unifier.Unify(Read("(at ?x ?x)"), Read("(at r1 hall)")));
        var b = Unifier.Unify(Read("(at ?x ?x)"), Read("(at r1 ?y)"));
        Assert.True(b!.TryLookup(Symbol.Of("?y"), out var y) && Lisp.Equal(y, Symbol.Of("r1")));

        // ?X=?Y를 먼저 찾고, 뒤에서 ?Y=R1을 찾으면 앞의 binding 값도 R1로 고쳐 둔다(compose).
        var c = Unifier.Unify(Read("(p ?x ?y)"), Read("(p ?y r1)"));
        Assert.True(c!.TryLookup(Symbol.Of("?x"), out var x) && Lisp.Equal(x, Symbol.Of("r1")));

        Try("(at ?x ?x)", "(at r1 hall)");
        Try("(at ?x ?x)", "(at r1 ?y)");
        Try("(p ?x ?y)", "(p ?y r1)");
    }

    // 2.4 variable끼리도 맞는다. 같은 variable이면 binding 없이 성공한다.
    [Fact]
    public void Step4_VariableToVariable()
    {
        var b = Unifier.Unify(Read("?x"), Read("?y"));
        Assert.True(b!.TryLookup(Symbol.Of("?x"), out var v) && ReferenceEquals(v, Symbol.Of("?y")));
        Assert.True(Unifier.Unify(Read("?x"), Read("?x"))!.IsEmpty);

        Try("?x", "?y");
        Try("?x", "?x");
    }

    // 2.5 variable이 아닌 값끼리는 Lisp의 EQUAL로 비교한다. 수의 타입과 문자열의 대소문자가 다르면 맞지 않는다.
    [Fact]
    public void Step5_ConstantsCompareWithEqual()
    {
        Assert.NotNull(Unifier.Unify(Read("(temp plate1 37)"), Read("(temp plate1 37)")));
        Assert.Null(Unifier.Unify(Read("(temp plate1 37)"), Read("(temp plate1 37.0)")));
        Assert.Null(Unifier.Unify(Read("(label \"ab\")"), Read("(label \"AB\")")));
        Assert.True(Lisp.EqualP(Read("(temp plate1 37)"), Read("(temp plate1 37.0)"))); // EQUALP였다면 같았다

        Try("(temp plate1 37)", "(temp plate1 37)");
        Try("(temp plate1 37)", "(temp plate1 37.0)");
        Try("(label \"ab\")", "(label \"AB\")");
    }

    // 2.6 occurs check: variable을 자기 자신이 든 식에 묶지 않는다.
    [Fact]
    public void Step6_OccursCheck()
    {
        Assert.Null(Unifier.Unify(Read("?x"), Read("(f ?x)")));
        Assert.Null(Unifier.Unify(Read("(p ?x ?x)"), Read("(p ?y (f ?y))")));

        Try("?x", "(f ?x)");
        Try("(p ?x ?x)", "(p ?y (f ?y))");
    }

    // 2.7 Bindings는 바꿀 수 없는 연결 리스트다. 새 binding은 앞에 붙고, 찾을 때는 앞에서부터 본다.
    [Fact]
    public void Step7_BindingsList()
    {
        var x = Symbol.Of("?x");
        var empty = Bindings.Empty;
        var one = empty.Bind(x, Symbol.Of("r1"));
        var two = one.Bind(x, Symbol.Of("r2")); // 같은 variable을 또 묶으면 앞의 것이 가린다

        Assert.True(empty.IsEmpty);
        Assert.True(one.TryLookup(x, out var v1) && Lisp.Equal(v1, Symbol.Of("r1")));
        Assert.True(two.TryLookup(x, out var v2) && Lisp.Equal(v2, Symbol.Of("r2")));
        Assert.False(empty.TryLookup(x, out _)); // one, two를 만들어도 empty는 그대로다

        output.WriteLine($"one: {Show(one)}");
        output.WriteLine($"two: {Show(two)}");
    }

    // 2.8 Substitute는 한 번만 바꾼다. 바꿔 넣은 값 안의 variable은 다시 바꾸지 않는다.
    [Fact]
    public void Step8_SubstituteIsSinglePass()
    {
        var chained = Bindings.Empty.Bind(Symbol.Of("?y"), Symbol.Of("r1")).Bind(Symbol.Of("?x"), Symbol.Of("?y"));
        var once = Unifier.Substitute(Read("(at ?x ?y)"), chained);
        Assert.Equal("(AT ?Y R1)", SExprPrinter.Prin1(once));

        // Unify가 돌려주는 binding은 compose로 이미 풀려 있어서 한 번만 대입해도 끝난다.
        var unified = Unifier.Unify(Read("(p ?x ?y)"), Read("(p ?y r1)"))!;
        Assert.Equal("(AT R1 R1)", SExprPrinter.Prin1(Unifier.Substitute(Read("(at ?x ?y)"), unified)));

        output.WriteLine($"손으로 만든 {Show(chained)} → {SExprPrinter.Prin1(once)}");
        output.WriteLine($"Unify가 만든 {Show(unified)} → {SExprPrinter.Prin1(Unifier.Substitute(Read("(at ?x ?y)"), unified))}");
    }

    // 2.9 Standardize: 정의를 쓸 때마다 variable 이름을 새것으로 바꿔, 다른 식의 같은 이름과 섞이지 않게 한다.
    [Fact]
    public void Step9_StandardizeApart()
    {
        var task = Read("(f b ?x)");
        var head = Read("(f ?x a)");
        Assert.Null(Unifier.Unify(head, task)); // 우연히 이름이 같은 ?x 때문에 실패

        var fresh = Unifier.Standardize(head);
        var b = Unifier.Unify(fresh, task);
        Assert.NotNull(b);

        // 같은 이름은 같은 새 이름으로 바뀐다
        var twice = (Cons)Unifier.Standardize(Read("(at ?r ?r)"));
        Assert.Same(((Cons)twice.Cdr).Car, ((Cons)((Cons)twice.Cdr).Cdr).Car);
        Assert.NotSame(Symbol.Of("?r"), ((Cons)twice.Cdr).Car);

        output.WriteLine($"그대로:      {SExprPrinter.Prin1(head)} ~ {SExprPrinter.Prin1(task)} → 실패");
        output.WriteLine(Mask($"Standardize: {SExprPrinter.Prin1(fresh)} ~ {SExprPrinter.Prin1(task)} → {Show(b)}"));
        output.WriteLine(Mask($"(at ?r ?r) → {SExprPrinter.Prin1(twice)}"));
    }

    // 2.10 anonymous variable ?_는 나올 때마다 다른 variable이 되어야 한다. 파서가 미리 바꿔 둔다.
    [Fact]
    public void Step10_AnonymousVariables()
    {
        var pattern = Read("(at ?_ ?_)");
        Assert.Null(Unifier.Unify(pattern, Read("(at r1 hall)"))); // 같은 symbol ?_ 둘이라 R1이면서 HALL일 수 없다

        var uniq = Unifier.UniquifyAnonymousVariables(pattern);
        Assert.NotNull(Unifier.Unify(uniq, Read("(at r1 hall)")));

        output.WriteLine($"그대로:   (at ?_ ?_) ~ (at r1 hall) → 실패");
        output.WriteLine(Mask($"Uniquify: {SExprPrinter.Prin1(uniq)} ~ (at r1 hall) → {Show(Unifier.Unify(uniq, Read("(at r1 hall)")))}"));
    }

    // 2.11 theorem prover는 goal 하나를 state의 atom마다 unification해서 답을 모은다(4장의 미리보기).
    [Fact]
    public void Step11_GoalAgainstStateAtoms()
    {
        var goal = Read("(at ?r hall)");
        object[] state = [Read("(at r1 hall)"), Read("(at r2 office)"), Read("(at r3 hall)"), Read("(holding r1 pkg)")];

        var answers = new List<Bindings>();
        foreach (var atom in state)
        {
            var b = Unifier.Unify(goal, atom);
            output.WriteLine($"{SExprPrinter.Prin1(goal)} ~ {SExprPrinter.Prin1(atom),-18} → {Show(b)}");
            if (b is not null) answers.Add(b);
        }

        Assert.Equal(2, answers.Count);
        output.WriteLine($"답 {answers.Count}개: " + string.Join(" / ", answers.Select(a => SExprPrinter.Prin1(Unifier.Substitute(goal, a)))));

        // 실제 state는 같은 predicate의 atom만, 최근에 더한 것부터 내준다(3장). ADR-038: goal에 묶인 인자(hall)가
        // 있으면 그 인자를 가진 atom만 내준다(순서는 그대로). 묶인 인자가 없으면 predicate 전체를 내준다.
        var real = new MixedState(state).Candidates(goal).Select(a => SExprPrinter.Prin1(a)).ToList();
        Assert.Equal(["(AT R3 HALL)", "(AT R1 HALL)"], real);
        var all = new MixedState(state).Candidates(Read("(at ?r ?place)")).Select(a => SExprPrinter.Prin1(a)).ToList();
        Assert.Equal(["(AT R3 HALL)", "(AT R2 OFFICE)", "(AT R1 HALL)"], all);
        output.WriteLine($"MixedState.Candidates: {string.Join(" ", real)}");

        // 그런데 theorem prover는 새 답을 앞에 붙여 모으므로(shop-union), 실제로 먼저 쓰이는 답은 R1이다. Lisp 원본도 같다.
        var lib = new Shop3Library();
        lib.LoadText("""
            (defdomain pick ((:operator (!pick ?r) () () ()) (:method (go) ((at ?r hall)) ((!pick ?r)))))
            (defproblem p pick ((at r1 hall) (at r2 office) (at r3 hall)) ((go)))
            """);
        var first = SExprPrinter.Prin1(lib.FindPlans("p").Plans[0].Steps[0].Action);
        Assert.Equal("(!PICK R1)", first);
        output.WriteLine($"실제 plan의 첫 답: {first}");
    }
}
