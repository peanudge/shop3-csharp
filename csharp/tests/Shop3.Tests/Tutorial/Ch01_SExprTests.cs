using Shop3.Syntax;
using Xunit.Abstractions;

namespace Shop3.Tests.Tutorial;

/// <summary>
/// 튜토리얼 1장: SymbolicExpr. 문서는 docs/tutorial/01-sexpr.md. 각 Step은 문서의 같은 번호 절과 짝이다.
/// 실행: dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Tutorial.Ch01" --logger "console;verbosity=detailed"
/// </summary>
public class Ch01_SExprTests(ITestOutputHelper output)
{
    static object Read(string text) => SExprReader.ReadOne(text);

    // 1.1 기호는 이름 하나에 객체 하나다. 리더는 이름을 대문자로 바꾼다.
    [Fact]
    public void Step1_SymbolsAreInternedAndUpperCased()
    {
        var a = Read("plate1");
        var b = Read("PLATE1");
        var c = Symbol.Of("Plate1");

        Assert.Same(a, b); // 같은 이름 → 같은 객체 (ReferenceEquals)
        Assert.Same(a, c); // Symbol.Of는 리더처럼 대문자로 바꾼다
        Assert.Equal("PLATE1", ((Symbol)a).Name);
        Assert.NotSame(a, Symbol.Intern("plate1")); // Intern은 이름을 그대로 쓴다: 도메인 텍스트로는 만들 수 없는 기호

        output.WriteLine($"plate1 → {SExprPrinter.Print(a)}");
    }

    // 1.2 기호의 종류는 이름의 첫 글자로 정해진다.
    [Fact]
    public void Step2_SymbolKindsComeFromTheName()
    {
        var variable = (Symbol)Read("?robot");
        var anonymous = (Symbol)Read("?_");
        var primitive = (Symbol)Read("!pick");
        var internalOp = (Symbol)Read("!!check");
        var keyword = (Symbol)Read(":ordered");
        var plain = (Symbol)Read("move-labware");

        Assert.True(variable.IsVariable);
        Assert.True(anonymous.IsVariable && anonymous.IsAnonymousVariable);
        Assert.True(primitive.IsPrimitive && !primitive.IsInternal);
        Assert.True(internalOp.IsPrimitive && internalOp.IsInternal); // !!: 내부 오퍼레이터. 기본 작업이기도 하다
        Assert.True(keyword.IsKeyword && !keyword.IsVariable);
        Assert.False(plain.IsVariable || plain.IsPrimitive || plain.IsKeyword);

        Assert.NotSame(Read("ordered"), keyword); // :ordered와 ordered는 다른 기호다

        foreach (var s in new[] { variable, anonymous, primitive, internalOp, keyword, plain })
            output.WriteLine($"{SExprPrinter.Prin1(s),-14} var={s.IsVariable,-5} prim={s.IsPrimitive,-5} internal={s.IsInternal,-5} kw={s.IsKeyword}");
    }

    // 1.3 리스트는 Cons 칸의 사슬이고, 빈 리스트는 NIL이다.
    [Fact]
    public void Step3_ListsAreChainsOfCons()
    {
        var atom = Read("(at lw-1 p-1)");

        var first = Assert.IsType<Cons>(atom);
        Assert.Same(Symbol.Of("at"), first.Car);                 // 첫 칸의 Car = AT
        var second = Assert.IsType<Cons>(first.Cdr);
        Assert.Same(Symbol.Of("lw-1"), second.Car);               // 둘째 칸의 Car = LW-1
        var third = Assert.IsType<Cons>(second.Cdr);
        Assert.Same(Symbol.Nil, third.Cdr);                       // 마지막 칸의 Cdr = NIL

        Assert.Equal(3, Lisp.Length(atom));
        Assert.Equal(["AT", "LW-1", "P-1"], Lisp.Iterate(atom).Select(SExprPrinter.Print));

        Assert.Same(Symbol.Nil, Read("()"));                      // 빈 리스트와 NIL은 같은 객체
        Assert.Same(Symbol.Nil, Read("nil"));

        var dotted = Assert.IsType<Cons>(Read("(a . b)"));        // Cdr가 리스트가 아닌 칸: 점 쌍
        Assert.Same(Symbol.Of("b"), dotted.Cdr);
        Assert.False(Lisp.IsList(dotted));

        output.WriteLine($"(at lw-1 p-1) = Cons(AT, Cons(LW-1, Cons(P-1, NIL)))");
    }

    // 1.3 C#에서 같은 리스트를 만들기
    [Fact]
    public void Step3b_BuildingTheSameListInCSharp()
    {
        var built = Lisp.List(Symbol.Of("at"), Symbol.Of("lw-1"), Symbol.Of("p-1"));
        var read = Read("(at lw-1 p-1)");

        Assert.NotSame(built, read);         // 다른 Cons 객체지만
        Assert.True(Lisp.Equal(built, read)); // 구조가 같다 (EQUAL)
        Assert.Equal("(AT LW-1 P-1)", SExprPrinter.Print(built));
    }

    // 1.4 수는 C# 타입 다섯 가지로 읽힌다.
    [Fact]
    public void Step4_NumbersKeepTheirLispType()
    {
        Assert.Equal(12L, Assert.IsType<long>(Read("12")));      // 정수 → long
        Assert.Equal(1.5f, Assert.IsType<float>(Read("1.5")));   // 소수 → float (Lisp 기본 single-float)
        Assert.Equal(1.5, Assert.IsType<double>(Read("1.5d0")));  // d 지수 → double
        Assert.Equal(new Ratio(1, 3), Read("1/3"));               // 분수 → Ratio
        Assert.Equal(2L, Read("4/2"));                            // 나눠떨어지면 정수
        Assert.IsType<System.Numerics.BigInteger>(Read("123456789012345678901234567890"));

        output.WriteLine($"1.5 → {Read("1.5").GetType().Name}, 1.5d0 → {Read("1.5d0").GetType().Name}, 1/3 → {SExprPrinter.Print(Read("1/3"))}");
    }

    // 1.5 같음은 세 가지다: EQL, EQUAL, EQUALP.
    [Fact]
    public void Step5_ThreeKindsOfEquality()
    {
        var x = Read("(at lw-1 p-1)");
        var y = Read("(at lw-1 p-1)");
        Assert.False(ReferenceEquals(x, y));
        Assert.False(Lisp.Eql(x, y));   // EQL: 같은 객체(또는 같은 타입의 같은 수)
        Assert.True(Lisp.Equal(x, y));  // EQUAL: 구조가 같다

        var s1 = Read("(label \"ab\")");
        var s2 = Read("(label \"AB\")");
        Assert.False(Lisp.Equal(s1, s2)); // EQUAL: 문자열은 대소문자를 구분한다
        Assert.True(Lisp.EqualP(s1, s2)); // EQUALP: 구분하지 않는다

        Assert.False(Lisp.Eql(1L, 1.0f));   // EQL: 타입이 다르면 다르다
        Assert.False(Lisp.Equal(1L, 1.0f));
        Assert.True(Lisp.EqualP(1L, 1.0f)); // EQUALP: 수는 값으로 비교한다

        output.WriteLine("EQL ⊂ EQUAL ⊂ EQUALP: 뒤로 갈수록 더 많은 것을 같다고 본다");
    }

    // 1.6 리더 매크로: 따옴표류는 평범한 리스트가 된다.
    [Fact]
    public void Step6_ReaderMacrosBecomeLists()
    {
        Assert.Equal("(QUOTE X)", SExprPrinter.Print(Read("'x")));
        Assert.Equal("(BACKQUOTE (A (UNQUOTE B)))", SExprPrinter.Print(Read("`(a ,b)")));
        Assert.Equal("(FUNCTION <)", SExprPrinter.Print(Read("#'<")));
        Assert.Same(Symbol.Of("foo"), Read("shop-user::foo")); // 패키지 접두사는 버린다
        Assert.Equal("Foo", ((Symbol)Read("|Foo|")).Name);      // |...|는 대소문자를 지킨다
    }

    // 1.7 출력: Print(princ)와 Prin1(prin1).
    [Fact]
    public void Step7_PrintAndPrin1()
    {
        var form = Read("(:task deliver \"letter\" 1.5)");
        Assert.Equal("(TASK DELIVER letter 1.5)", SExprPrinter.Print(form));      // 사람이 읽는 출력
        Assert.Equal("(:TASK DELIVER \"letter\" 1.5)", SExprPrinter.Prin1(form)); // 다시 읽을 수 있는 출력
        Assert.True(Lisp.Equal(form, Read(SExprPrinter.Prin1(form))));         // Prin1 → Read 왕복
    }

    // 1.8 도메인 파일은 통째로 SymbolicExpr 데이터다.
    [Fact]
    public void Step8_ADomainFileIsJustData()
    {
        var path = TestPaths.Repo("../docs/getting-started/delivery.lisp");
        var forms = SExprReader.ReadAll(File.ReadAllText(path), path);

        output.WriteLine($"최상위 형식 {forms.Count}개:");
        foreach (var f in forms)
            output.WriteLine($"  ({SExprPrinter.Print(((Cons)f).Car)} {SExprPrinter.Print(((Cons)((Cons)f).Cdr).Car)} ...)");

        var defdomain = (Cons)forms.Single(f => f is Cons { Car: Symbol { Name: "DEFDOMAIN" } });
        var items = Lisp.Iterate(((Cons)((Cons)defdomain.Cdr).Cdr).Car).ToList(); // (defdomain 이름 (항목 ...))
        var firstOperator = items[0];

        Assert.Equal("(:OPERATOR (!MOVE ?ROBOT ?FROM ?TO) ((AT ?ROBOT ?FROM) (CONNECTED ?FROM ?TO)) ((AT ?ROBOT ?FROM)) ((AT ?ROBOT ?TO)))",
            SExprPrinter.Prin1(firstOperator));
        Assert.True(SourcePositions.TryGet(firstOperator, out var pos)); // 읽은 리스트는 파일 위치를 기억한다
        output.WriteLine($"첫 오퍼레이터: {SExprPrinter.Prin1(firstOperator)}");
        output.WriteLine($"위치: {Path.GetFileName(pos.File)}:{pos.Line}");
    }
}
