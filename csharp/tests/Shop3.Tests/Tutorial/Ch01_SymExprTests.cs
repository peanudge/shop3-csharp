using Shop3.Json;
using Shop3.Parsing;
using Shop3.Planning;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;
using Xunit.Abstractions;

namespace Shop3.Tests.Tutorial;

/// <summary>
/// 튜토리얼 1장: SymExpr. 문서는 docs/tutorial/01-symexpr.md. 각 Step은 문서의 같은 번호 절과 짝이다.
/// 실행: dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Tutorial.Ch01" --logger "console;verbosity=detailed"
/// </summary>
public class Ch01_SymExprTests(ITestOutputHelper output)
{
    static object Read(string text) => SExprReader.ReadOne(text);

    // 1.1 symbol은 이름 하나에 객체 하나다. 리더는 이름을 대문자로 바꾼다.
    [Fact]
    public void Step1_SymbolsAreInternedAndUpperCased()
    {
        var a = Read("plate1");
        var b = Read("PLATE1");
        var c = Symbol.Of("Plate1");

        Assert.Same(a, b); // 같은 이름 → 같은 객체 (ReferenceEquals)
        Assert.Same(a, c); // Symbol.Of는 리더처럼 대문자로 바꾼다
        Assert.Equal("PLATE1", ((Symbol)a).Name);
        Assert.NotSame(a, Symbol.Intern("plate1")); // Intern은 이름을 그대로 쓴다: domain 텍스트로는 만들 수 없는 symbol

        output.WriteLine($"plate1 → {SExprPrinter.Print(a)}");
    }

    // 1.2 symbol의 종류는 이름의 첫 글자로 정해진다.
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
        Assert.True(internalOp.IsPrimitive && internalOp.IsInternal); // !!: internal operator. primitive task이기도 하다
        Assert.True(keyword.IsKeyword && !keyword.IsVariable);
        Assert.False(plain.IsVariable || plain.IsPrimitive || plain.IsKeyword);

        Assert.NotSame(Read("ordered"), keyword); // :ordered와 ordered는 다른 symbol이다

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

    // 1.8 domain 파일은 통째로 SymExpr 데이터다.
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
        output.WriteLine($"첫 operator: {SExprPrinter.Prin1(firstOperator)}");
        output.WriteLine($"위치: {Path.GetFileName(pos.File)}:{pos.Line}");
    }

    // ---- 1.9 SymExpr로 표현하면 무엇이 가능한가 ----

    static string Show(Bindings? b) =>
        b is null ? "실패" : string.Join(", ", b.Pairs.Select(p => $"{p.Item1.Name}={SExprPrinter.Prin1(p.Item2)}"));

    // 1.9.1 패턴 하나로 어떤 atom이든 맞춘다: 엔진은 predicate(at, incubated)를 몰라도 된다.
    [Fact]
    public void Step9a_OnePatternMatcherForEveryFact()
    {
        var b1 = Unifier.Unify(Read("(at ?robot ?room)"), Read("(at r1 hall)"));
        var b2 = Unifier.Unify(Read("(incubated ?plate ?temp)"), Read("(incubated plate1 37)")); // 처음 보는 predicate
        var b3 = Unifier.Unify(Read("(at ?x ?x)"), Read("(at r1 hall)"));                       // ?x가 둘 다일 수는 없다

        Assert.NotNull(b1);
        Assert.True(b1!.TryLookup(Symbol.Of("?robot"), out var robot));
        Assert.Same(Symbol.Of("r1"), robot);
        Assert.NotNull(b2);
        Assert.Null(b3);

        output.WriteLine($"(at ?robot ?room)        ~ (at r1 hall)          → {Show(b1)}");
        output.WriteLine($"(incubated ?plate ?temp) ~ (incubated plate1 37) → {Show(b2)}");
        output.WriteLine($"(at ?x ?x)               ~ (at r1 hall)          → {Show(b3)}");
    }

    // 1.9.2 찾은 값을 operator의 head에 끼우면 그것이 곧 plan의 한 걸음이다.
    [Fact]
    public void Step9b_BindingsTurnAnOperatorIntoAnAction()
    {
        var head = Read("(!move ?robot ?from ?to)");
        var bindings = Unifier.Unify(Read("((at ?robot ?from) (connected ?from ?to))"),
                                     Read("((at r1 hall) (connected hall office))"));

        var action = Substitution.Apply(head, Substitution.From(bindings!));

        Assert.Equal("(!MOVE R1 HALL OFFICE)", SExprPrinter.Prin1(action));
        output.WriteLine($"{SExprPrinter.Prin1(head)} + {Show(bindings)}");
        output.WriteLine($"  → {SExprPrinter.Prin1(action)}");
    }

    // 1.9.3 state는 어떤 atom이든 받는다: 새 predicate를 위해 코드를 고칠 필요가 없다.
    [Fact]
    public void Step9c_TheStateAcceptsAnyFact()
    {
        var state = new MixedState([Read("(at r1 hall)"), Read("(incubated plate1 37)")]);

        Assert.True(state.Contains(Read("(incubated plate1 37)")));
        state.Delete(Read("(incubated plate1 37)"));
        state.Add(Read("(sealed plate1)"));
        Assert.False(state.Contains(Read("(incubated plate1 37)")));
        Assert.True(state.Contains(Read("(sealed plate1)")));

        output.WriteLine("(incubated plate1 37)을 지우고 (sealed plate1)을 더함: predicate를 정의한 코드는 어디에도 없다");
    }

    // 1.9.4 domain은 데이터라서 프로그램이 읽고 고친다.
    [Fact]
    public void Step9d_ProgramsReadAndRewriteTheDomain()
    {
        var empty = TaskNet.Normalize(Read("()"));
        var subtasks = TaskNet.Normalize(Read("((go-to ?robot ?from) (!pick-up ?robot ?pkg ?from))"));
        var vars = Unifier.Variables(Read("((at ?pkg ?from) (robot ?robot))"));

        Assert.Equal("(:ORDERED (:TASK !!INOP))", SExprPrinter.Prin1(empty));
        Assert.Equal("(:ORDERED (:TASK GO-TO ?ROBOT ?FROM) (:TASK !PICK-UP ?ROBOT ?PKG ?FROM))", SExprPrinter.Prin1(subtasks));
        Assert.Equal(["?PKG", "?FROM", "?ROBOT"], vars.Select(v => v.Name));
        Assert.False(Unifier.IsGround(Read("(at ?pkg ?from)")));
        Assert.True(Unifier.IsGround(Read("(at letter office)")));

        output.WriteLine($"()                     → {SExprPrinter.Prin1(empty)}");
        output.WriteLine($"((go-to ...) (!pick-up ...)) → {SExprPrinter.Prin1(subtasks)}");
        output.WriteLine($"variable 목록: {string.Join(" ", vars.Select(v => v.Name))}");
    }

    // 1.9.5 문법이 달라도 같은 SymExpr: JSON으로 쓴 domain과 .lisp로 쓴 domain이 같은 SymExpr가 된다.
    [Fact]
    public void Step9e_OneDomainManySyntaxes()
    {
        var json = File.ReadAllText(TestPaths.Repo("samples/GettingStarted/delivery.domain.json"));
        var lispPath = TestPaths.Repo("../docs/getting-started/delivery.lisp");

        // (1) 텍스트 단계: JSON을 SHOP3 텍스트로 바꿔 읽고, 손으로 쓴 .lisp와 항목별로 비교한다.
        var fromJson = SExprReader.ReadOne(ShopJson.ToLisp(json));
        var fromLisp = SExprReader.ReadAll(File.ReadAllText(lispPath), lispPath)
            .Single(f => f is Cons { Car: Symbol { Name: "DEFDOMAIN" } });
        static List<object> Items(object defdomain) => Lisp.Iterate(((Cons)((Cons)((Cons)defdomain).Cdr).Cdr).Car).ToList();
        var a = Items(fromJson);
        var b = Items(fromLisp);

        Assert.Equal(b.Count, a.Count);
        Assert.True(Lisp.Equal(a[3], b[3]) && Lisp.Equal(a[4], b[4]) && Lisp.Equal(a[5], b[5])); // method 셋은 글자까지 같다
        Assert.Equal("1.0", SExprPrinter.Prin1(Lisp.Iterate(a[0]).Last()));                       // JSON 쪽은 기본 cost를 적어 둔다
        output.WriteLine("텍스트 단계");
        output.WriteLine($"  JSON  → {SExprPrinter.Prin1(a[0])}");
        output.WriteLine($"  .lisp → {SExprPrinter.Prin1(b[0])}");

        // (2) 해석 단계: 파서가 기본 cost를 채우면 OperatorDef의 다섯 속성(Head, Precondition, Delete, Add, Cost)이 모두 같다.
        var lib = new Shop3Library();
        lib.LoadFile(lispPath);
        var lispDomain = lib.GetDomain("delivery");
        var jsonDomain = ShopJson.ReadDomain(json);

        output.WriteLine("해석 단계 (Head, Precondition, Delete, Add, Cost)");
        foreach (var (name, l) in lispDomain.Operators)
        {
            var j = jsonDomain.Operators[name];
            Assert.True(Lisp.Equal(l.Head, j.Head) && Lisp.Equal(l.Precondition, j.Precondition)
                        && Lisp.Equal(l.Delete, j.Delete) && Lisp.Equal(l.Add, j.Add) && Lisp.Equal(l.Cost, j.Cost));
            output.WriteLine($"  {name.Name,-9} 같음 (Cost {SExprPrinter.Prin1(l.Cost)})");
        }
    }

    // 1.10 SymExpr로 맞아도 SHOP3로는 틀릴 수 있다. 리더는 괄호 짝만 보고, SHOP3 규칙은 DomainParser가 검사한다.
    [Fact]
    public void Step10_SymExprIsNotShop3()
    {
        // (1) SymExpr 층: 괄호 짝만 맞으면 무엇이든 읽힌다. ?x도 리더에게는 그냥 이름이 ?X인 symbol이다.
        string[] texts =
        [
            "(at ?r hall)",                       // SHOP3로도 맞는 logical atom
            "(hello (world 1 2) \"text\")",       // planning과 상관없는 리스트도 똑같이 읽힌다
            "(:operator (!move ?r))",             // operator 자리가 모자라도 읽힌다
        ];
        foreach (var t in texts)
            output.WriteLine($"읽힘: {SExprPrinter.Prin1(Read(t))}");

        // (2) SHOP3 층: 같은 텍스트를 domain으로 해석하면 그때서야 규칙을 검사한다.
        var lib = new Shop3Library();
        var ex = Assert.Throws<DomainParseException>(() =>
            lib.LoadText("(defdomain bad ((:operator (!move ?r))))"));
        output.WriteLine($"SHOP3 해석: {ex.Message}");
    }
}
