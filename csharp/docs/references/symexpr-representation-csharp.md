# SymExpr를 `object` 대신 무엇으로 표현할 수 있나: C# 선택지 조사

엔진은 SymExpr(ADR-011)를 `object`로 주고받는다. [ADR-012](../adr/ADR-012-engine-works-on-symexpr.md)는 이 구조를 지키기로 하면서 안 ②("`object` 대신 전용 타입, 예: `readonly struct SymExpr`")를 미뤄 두었다. 이 문서는 그 안을 다시 검토할 때 쓸 자료다. C#이 오늘(2026-12-07) 어떤 도구를 주는지, 다른 Lisp 구현은 어떻게 했는지, 각 방법이 무엇을 얻고 무엇을 깨는지를 정리한다. 결정은 하지 않는다.

경로는 `csharp/` 기준이다. 외부 소스 코드의 줄 번호는 2026-12-07에 각 저장소의 기본 브랜치에서 확인한 값이므로 나중에 바뀔 수 있다.

| 상태 표기 | 뜻 |
|---|---|
| **출시** | 정식 릴리스(GA)에 들어 있다 |
| **프리뷰** | 프리뷰 SDK나 `LangVersion preview`로만 쓸 수 있다 |
| **제안** | csharplang 저장소의 설계 문서일 뿐, 배포 계획이 정해지지 않았다 |
| **확인 못 함** | 1차 자료로 확인하지 못했다 |

## 한눈에 보기

- **C# 15의 union 타입과 `closed` 클래스는 출시되었다.** .NET 11이 2026-11-10에 나왔고, C# 15는 `net11.0`을 대상으로 하는 프로젝트의 기본 언어 버전이다([Announcing .NET 11](https://devblogs.microsoft.com/dotnet/?p=61205), [What's new in C# 15](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-15)).
- C# 15 union은 `long`, `string` 같은 **기존 타입을 그대로 case로 넣을 수 있다.** 그래서 SymExpr의 여덟 가지 종류를 하나의 타입으로 묶고 `switch`의 빠짐없음 검사를 받을 수 있다. 직접 쓴 union 타입은 `object` 필드 하나만 두어 지금과 같은 메모리 모양을 유지할 수도 있다.
- 다만 이 프로젝트는 `net10.0`(LTS)을 대상으로 한다(`Directory.Build.props:3`). 대상 프레임워크보다 새 C# 버전을 쓰는 것은 지원되지 않는다. union을 쓰려면 .NET 11(STS, 지원 2년)로 올려야 한다.
- 조사한 Lisp 구현 중 ABCL만 공통 기반 클래스(`LispObject`)를 두고 수를 감싼다. Clojure(JVM), ClojureCLR, IronScheme은 지금의 이 프로젝트처럼 `Object`/`object`를 쓴다.

## 1. 문제 정의

### SymExpr를 담는 C# 타입이 왜 문제인가

"엔진이 받는 값이 SymExpr라는 것을 컴파일러가 알게 하려면 어떤 C# 타입으로 적어야 하나?"가 이 문서의 질문이다.

비유하면, 지금의 `object`는 "무엇이든 넣을 수 있는 상자"다. 상자에 무엇이 들었는지는 열어 봐야(`is Cons`, `is Symbol`) 안다. 바라는 것은 "Symbol, Cons, 수, 문자열만 들어가는 상자"이고, 상자를 열 때 컴파일러가 "숫자 칸을 빠뜨렸다"고 알려 주는 것이다.

### SymExpr를 이루는 런타임 타입

| 종류 | C# 타입 | 근거 |
|---|---|---|
| symbol | `Symbol` (intern되어 참조 비교 = Lisp `EQ`) | `src/Shop3/Syntax/Symbol.cs:10`, `:48` |
| 빈 리스트 | `Symbol.Nil` (symbol이면서 빈 리스트) | `src/Shop3/Syntax/Symbol.cs:16`, `src/Shop3/Syntax/Cons.cs:20` `IsNil` |
| cons | `Cons` (`Car`/`Cdr`가 `object`, 점 리스트 허용) | `src/Shop3/Syntax/Cons.cs:11`–`:15` |
| 정수 | `long`, `BigInteger` (`int`는 들어오면 받아 줌) | `src/Shop3/Evaluation/Numbers.cs:8`–`:13` |
| 유리수 | `Ratio` | `src/Shop3/Syntax/Ratio.cs` |
| 실수 | `float`(Lisp single-float, operator cost 기본값 `1.0f`), `double` | `src/Shop3/Parsing/DomainParser.cs:122`, `:124`, `:149` |
| 문자열 | `string` | `src/Shop3/Syntax/Cons.cs:107` (`Equal`) |

`float`, `double`, `long`은 서로 다른 값으로 남아야 한다. Lisp의 `EQUAL`에서 `37`과 `37.0`은 다르다. `Lisp.Eql`은 런타임 타입이 다르면 거짓을 돌려준다(`src/Shop3/Syntax/Cons.cs:87`). 그래서 "수는 전부 `double` 하나로" 같은 단순화는 할 수 없다.

### 지금 `object`를 쓰는 이유 (R1–R4)

| | 이유 | 코드에서 확인한 것 |
|---|---|---|
| R1 | 공통 기반 타입이 없다 | `Symbol`과 `Cons`는 서로 관계없는 `sealed class`다(`Symbol.cs:10`, `Cons.cs:11`). `long`, `double`, `string`, `BigInteger`는 BCL 타입이라 새 기반 클래스를 줄 수 없다 |
| R2 | "리스트" 칸조차 두 타입이다 | 리스트는 `Cons` 또는 `Symbol.Nil`이다(`Cons.cs:20`, `:27`). cost 칸은 수, variable(`Symbol`), 식(`Cons`)이 모두 올 수 있다(`src/Shop3/Model/Definitions.cs:5`–`:6`) |
| R3 | 수는 사용자 C# 람다로 그대로 흘러간다 | `FunctionRegistry.Register(string, Delegate)`가 인자를 `long`/`double`/`string`으로 바꿔 넘긴다(`src/Shop3/Evaluation/FunctionRegistry.cs:61`, `:108`–`:130`). `Dsl.Test`, `Dsl.Fn`도 같은 경로다(`src/Shop3/Building/Dsl.cs:297`, `:317`, `:339`) |
| R4 | 뜨거운 경로가 타입 검사로 가득하다 | `src/Shop3`에서 `is (not) Cons/Symbol` 또는 `case Cons/Symbol`이 있는 줄은 181개다(2026-12-07 `grep -rcE "is (not )?(Cons\|Symbol)\|case (Cons\|Symbol)"`). 그중 `is` 형태만 158줄이고 Planning 39, Proving 11, Evaluation 11, Unification 5, State 4다. 할당과 박싱이 성능에 영향을 준다 |

### `object`가 치르는 비용 (C1–C4)

| | 비용 | 코드에서 확인한 것 |
|---|---|---|
| C1 | 종류를 가르는 `switch`가 빠짐없는지 컴파일러가 모른다 | `SExprPrinter.Write`는 `Cons`, `Symbol`, `string`, `float`, `double`를 나누고 나머지를 `default`로 보낸다(`src/Shop3/Syntax/SExprPrinter.cs:31`–`:66`). `long`이나 `Ratio`를 빠뜨려도 경고가 없다 |
| C2 | 아무 객체(예: `DateTime`)나 들어올 수 있다 | `CreateProblem(…, IEnumerable<object> state, object tasks, …)`(`src/Shop3/Shop3Library.cs:151`)는 무엇이든 받는다. 들어오는 값은 `Lisp.Canonicalize`를 지나지만, 이 함수는 모르는 타입을 그대로 돌려준다(`Cons.cs:77` `default: return x;`). 출력은 `Convert.ToString`으로 넘어간다(`SExprPrinter.cs:64`) |
| C3 | 시그니처가 의도를 말하지 않는다 | `OperatorDef(object Head, object Precondition, object Delete, object Add, object Cost)`(`Definitions.cs:6`)에서 "리스트"와 "아무 SymExpr"가 같은 `object`로 보인다 |
| C4 | 수는 저장될 때 박싱된다 | `Cons.Car`/`Cdr`가 `object`이므로 `long`, `double`이 들어가면 힙에 상자가 생긴다. 박싱은 "새 객체를 할당하고 만든다"([Boxing and Unboxing](https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/types/boxing-and-unboxing#performance)) |

### 공개 API 제약

공개 API가 `object`를 드러낸다. `PlanStep(object Action, object Cost)`와 `Arguments`(`src/Shop3/Planning/PlanResult.cs:6`, `:10`), `OperatorDef`(`Definitions.cs:6`), `Problem(…, IReadOnlyList<object> State, object Tasks)`(`src/Shop3/Model/Problem.cs:4`), `Cons.Car`/`Cdr`(`Cons.cs:13`–`:14`)가 그렇다. 이 타입을 바꾸면 사용자 코드가 깨진다(breaking change).

### 빠짐없음 검사가 실제로 도움이 되는 곳은 어디인가

"컴파일러가 '이 종류를 빠뜨렸다'고 알려 주면 엔진의 어느 함수가 안전해지나?"

엔진의 트리 연산은 대부분 "`Cons`면 재귀, variable이면 처리, 나머지는 그대로"라는 모양이다. 예: `Unifier.Std`(`src/Shop3/Unification/Unifier.cs:85`–`:99`), `UniquifyAnonymousVariables`(`Unifier.cs:102`–`:107`). 이 함수들의 `default`는 실수가 아니라 의도다. 빠짐없음 검사는 이런 곳에 주는 것이 없다. 검사가 도움이 되는 곳은 모든 종류를 하나씩 다뤄야 하는 함수다. 출력(`SExprPrinter`), 같음 비교(`Lisp.Eql`/`Equal`, `Cons.cs:81`, `:96`), 수 연산(`src/Shop3/Evaluation/Numbers.cs`), JSON 변환이 여기에 든다. 그래서 C1을 해결해도 얻는 범위는 R4의 181줄 전체가 아니라 이 일부다.

## 2. 선택지별 조사

### 2.1 C# 15 union 타입 — **출시** (C# 15 / .NET 11, 2026-11-10)

**묻는 질문**: "이 값은 A, B, C 타입 중 하나다. 그 밖의 타입은 들어올 수 없다"를 C#의 타입으로 적을 수 있나?

**무엇인가.** `union` 키워드로 "case 타입"의 목록을 선언한다. 각 case 타입에서 union으로의 암시적 변환이 생기고, `switch` 식은 모든 case 타입을 다루면 `_` 없이도 경고가 나지 않는다([Union types – C# reference](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/union)). 비유하면 TypeScript의 `string | number`나 F#의 판별 공용체에 가깝다. 다만 C# union은 "태그가 붙은" 공용체가 아니라 **타입의 공용체**다. 사양은 "unions of *types* and not 'discriminated' or 'tagged'"라고 적는다([csharplang `proposals/csharp-15.0/unions.md`](https://github.com/dotnet/csharplang/blob/main/proposals/csharp-15.0/unions.md) Motivation 절).

**기존 타입을 case로 쓸 수 있나.** 쓸 수 있다. 사양: "The *case_types* can be any type that converts to `object`"(unions.md, Union declarations 절). 언어 참조의 예에 `public union IntOrString(int, string);`이 있다. 따라서 R1(공통 기반 타입이 없음)이 문제가 되지 않는다.

**저장 방식과 박싱.** `union` 선언은 `object?` 필드 하나를 가진 struct로 내려간다(lowering). 사양: "*Boxing*: Any value types among their case types will be boxed on entry. *Compactness*: Union values only contain a single field."(unions.md, Union declarations 절) 즉 메모리 모양은 지금의 `object`와 같고, `long`이 박싱되는 것(C4)도 같다.

**직접 쓰는 union 타입.** `union` 키워드 대신 `[Union]` 특성을 단 struct나 class를 직접 써도 union으로 취급된다. 조건은 "case 타입마다 매개변수 하나짜리 public 생성자"와 "`object?`를 돌려주는 public `Value` 속성"이다. 여기에 `HasValue`와 case별 `TryGetValue(out T)`를 더하면(non-boxing access pattern) 컴파일러가 패턴 매칭에서 `Value` 대신 `TryGetValue`를 부른다. `UnionAttribute`와 `IUnion`은 .NET 11 런타임에 들어 있다([Union types – Custom union types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/union#custom-union-types)). 언어 참조는 "non-boxing"이 저장 방식을 강제하지 않는다고 분명히 적는다: 이름의 뜻은 컴파일러가 각 case를 강한 타입으로 꺼낼 수 있다는 것이지, 구현이 박싱하지 않는다는 보장이 아니다(unions.md, Examples of union types 절의 Note).

**SymExpr에 적용한 스케치.** 아래는 설명용이며 컴파일해 보지 않았다.

```csharp
// (가) 선언형: 가장 짧다. object 필드 하나, 수는 박싱(지금과 같음).
public union SymExpr(Symbol, Cons, long, BigInteger, Ratio, float, double, string);

// (나) 직접 쓴 union: ADR-012의 안 ②에 빠짐없음 검사를 더한 모양.
[Union]
public readonly struct SymExpr : IUnion
{
    readonly object _value;                   // 지금과 같은 참조 하나 (8바이트, 64비트 기준)
    public SymExpr(Symbol v) => _value = v;
    public SymExpr(Cons v) => _value = v;
    public SymExpr(long v) => _value = v;      // 박싱은 그대로
    public SymExpr(BigInteger v) => _value = v;
    public SymExpr(Ratio v) => _value = v;
    public SymExpr(float v) => _value = v;
    public SymExpr(double v) => _value = v;
    public SymExpr(string v) => _value = v;
    public object? Value => _value;
}

// 빠뜨리면 경고(CS8509)가 나는 switch
static string Kind(SymExpr x) => x switch
{
    Cons => "cons", Symbol => "symbol", string => "string",
    long or BigInteger or Ratio => "rational", float or double => "float",
};
```

`int`를 case에서 빼면, C# 코드에서 `int`가 들어올 때 컴파일러가 `long` 생성자를 고를지 확인하지 못했다(**확인 못 함**: 여러 case 타입이 "똑같이 적용 가능"하면 모호성 오류라는 규칙만 확인했다, [Union conversions](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/union#union-conversions)).

**C1–C4 중 무엇을 해결하나.**

| | 효과 |
|---|---|
| C1 | 해결. case를 모두 다루면 빠짐없음, 빠뜨리면 경고 |
| C2 | 해결. `DateTime`은 어느 생성자에도 맞지 않아 컴파일 오류. 단 `default(SymExpr)`는 `Value`가 `null`인 값이다(언어 참조 "A default union contains null"). 엔진에 `null`이 새로 생길 수 있다 |
| C3 | 해결. `SymExpr`라는 이름이 시그니처에 보인다. 다만 "리스트"와 "아무 SymExpr"의 구분은 여전히 없다. 리스트용 union(`Cons`와 `Nil`)을 따로 둘 수는 있지만 `Nil`은 `Symbol`의 한 값이지 별도 타입이 아니므로 타입으로 가를 수 없다(R2) |
| C4 | 해결하지 않음. 선언형은 박싱한다. 직접 쓴 타입은 `long` 필드를 따로 두면 피할 수 있지만 struct가 커진다(2.3 참고) |

**R1–R4와 공개 API에 미치는 영향.**

- R1: 문제 없음. 기존 타입을 case로 쓴다.
- R2: `Symbol.Nil`이 symbol이자 빈 리스트인 성질은 그대로다.
- R3: 사용자 람다에는 `x.Value`나 `TryGetValue`로 꺼낸 `long`/`string`을 넘긴다. 이 변환은 이미 `FunctionRegistry.ConvertArg`(`FunctionRegistry.cs:108`) 한 곳에 모여 있다.
- R4: 패턴 `x is Cons c`는 union에서도 그대로 쓸 수 있다(타입 패턴은 내용물을 검사한다). 단 `x is Symbol { IsVariable: true }` 같은 코드를 옮기는 작업량은 181줄 규모다.
- 공개 API: `Cons.Car`의 타입을 `SymExpr`로 바꾸면 breaking change다. `SymExpr` struct를 `object` 자리에 넣으면 struct 자체가 다시 박싱된다. 공개 API를 `object`로 유지하려면 경계에서 `.Value`를 꺼내 넘겨야 한다.

**성숙도.** 출시. 2026-04 .NET 11 Preview 2에서 처음 들어왔고([C# 15 union types 블로그, 2026-04-02](https://devblogs.microsoft.com/dotnet/csharp-15-union-types/)), 초기 프리뷰에서는 `UnionAttribute`/`IUnion`을 직접 선언해야 했다. 2026-11-10 .NET 11 GA에 포함되었다. 사양 파일이 `proposals/csharp-15.0/`에 있고 마지막 수정은 2026-08-18 "Update unions.md based on recent LDM decision"이다. 열린 질문(Open questions) 절이 아직 남아 있다.

**이 프로젝트에서의 걸림돌.** "Using a C# language version newer than the version associated with your target TFM isn't supported."([Configure language version](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/configure-language-version#c-language-version-reference)) 이 프로젝트는 `net10.0`이고 `LangVersion`이 `latest`다(`Directory.Build.props:3`, `:7`). 같은 문서는 `latest`가 "can change from machine to machine"이라며 쓰지 말라고 경고한다. 지금 설치된 SDK는 10.0.404이므로 C# 14로 컴파일된다(2026-12-07 `dotnet --list-sdks`). .NET 11 SDK를 설치한 기계에서는 `latest`가 C# 15가 되어, 지원되지 않는 조합(net10 + C# 15)이 조용히 만들어질 수 있다. `net10.0`에서 `UnionAttribute`/`IUnion`을 직접 선언해 union을 쓰는 방법이 실제로 동작하는지는 **확인 못 함**이다(초기 프리뷰가 그렇게 했다는 기록만 있다).

### 2.2 C# 15 `closed` 클래스 (closed hierarchy) — **출시** (C# 15 / .NET 11)

**묻는 질문**: "이 기반 클래스의 자식은 이 어셈블리에 있는 것이 전부다"를 컴파일러에게 약속할 수 있나?

**무엇인가.** 클래스에 `closed`를 붙이면 같은 어셈블리 안에서만 직접 상속할 수 있다. 컴파일러가 직접 자식을 모두 알므로, 자식을 모두 다룬 `switch`는 빠짐없음으로 인정된다. `closed` 클래스는 암시적으로 `abstract`다([What's new in C# 15 – Closed hierarchies](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-15#closed-hierarchies), [`closed-hierarchies.md`](https://github.com/dotnet/csharplang/blob/main/proposals/csharp-15.0/closed-hierarchies.md) "Same-assembly restriction"). 다른 언어(VB 등)에서의 상속을 막으려고 생성자에 `[CompilerFeatureRequired("ClosedClasses")]`를 붙인다(같은 문서 "Blocking subtyping from other languages/compilers").

**SymExpr에 적용한 스케치.**

```csharp
public closed class SymExpr;                          // 공통 기반
public sealed class Symbol : SymExpr { … }
public sealed class Cons(SymExpr car, SymExpr cdr) : SymExpr { … }
public sealed class Fixnum(long value) : SymExpr { … } // long을 감싸야 한다
public sealed class LispFloat(float value) : SymExpr { … }
public sealed class LispString(string value) : SymExpr { … }
// BigInteger, Ratio, double도 각각 감싼다
```

**C1–C4와 R1–R4.** C1, C2, C3을 해결한다. 그러나 `long`, `string`, `double`은 `SymExpr`를 상속할 수 없으므로 모두 감싸야 한다. 이것이 R1을 정면으로 깬다. 수마다 객체가 생기므로 C4는 나아지지 않고(박싱 대신 래퍼 할당), R3을 위해 경계에서 감싸고 푸는 코드가 생긴다. ABCL이 이 모양이다(3절). 공개 API의 `object`는 모두 바뀐다.

**판단.** SymExpr처럼 BCL 타입이 섞인 데이터에는 2.1의 union이 더 맞다. .NET 11 발표 글도 union은 "기존 타입을 묶는" 용도로, closed hierarchy는 "상속을 직접 통제하는 모델"용으로 나누어 소개한다([Announcing .NET 11](https://devblogs.microsoft.com/dotnet/?p=61205)).

### 2.3 오늘(C# 14 / .NET 10) 할 수 있는 것

#### (a) 추상 기반 클래스 + `sealed` 자식 + `private` 생성자

**묻는 질문**: "`closed` 키워드 없이도 자식 클래스 목록을 고정할 수 있나?"

기반 클래스의 생성자를 `private`로 두고 자식을 그 안에 중첩하면 다른 곳에서 상속할 수 없다. 하지만 C# 14 컴파일러는 이 사실로 빠짐없음을 판단하지 않는다. 모든 자식을 다뤄도 `_` 갈래가 없으면 CS8509("The switch expression does not handle all possible values of its input type")가 난다([Pattern matching warnings](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-messages/pattern-matching-warnings)). C# 15 `closed`가 이 빈틈을 메우려고 생겼다(closed-hierarchies.md Motivation: "no set of derived classes will be considered to 'exhaust' the base class"). 그리고 2.2와 같이 `long`, `string`을 감싸야 하는 문제가 그대로 있다.

#### (b) 태그를 단 `readonly struct` (Kind 열거형 + 필드)

**묻는 질문**: "값의 종류를 번호(태그)로 적어 두고, 수는 박싱 없이 struct 안에 바로 넣으면 어떨까?"

```csharp
public enum SymKind : byte { Symbol, Cons, Long, BigInteger, Ratio, Float, Double, String }

public readonly struct SymExpr
{
    readonly object? _ref;   // Symbol, Cons, BigInteger, Ratio, string
    readonly long _bits;     // long, 또는 float/double의 비트
    public readonly SymKind Kind;
    // 생성자들, AsLong(), AsCons() …
}
```

- C1: 부분 해결. `Kind`에 대한 `switch`는 열거형이 이름 없는 값을 가질 수 있어서, 이름 있는 값을 다 다뤄도 CS8524가 따로 난다([Pattern matching warnings](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-messages/pattern-matching-warnings) "Pattern completeness and redundancy"). 이 경고는 끌 수 있지만, 그러면 빠뜨린 경우를 잡는 것은 CS8509에만 기대게 된다.
- C2, C3: 해결.
- C4: 해결. 수가 struct 안에 들어간다.
- 대가: 필드가 셋이므로 크기가 참조 하나(8바이트)보다 크다(정확한 크기는 측정하지 않았다). Framework Design Guidelines는 struct를 "instance size under 16 bytes", "will not have to be boxed frequently"일 때만 권한다([Choosing Between Class and Struct](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/choosing-between-class-and-struct)). `Cons.Car`/`Cdr`가 이 struct가 되면 모든 cons가 커진다. 또 공개 API의 `object` 자리에 넣으면 struct가 박싱된다.
- R4: `x is Cons c`가 `x.Kind == SymKind.Cons`와 `x.AsCons()`로 바뀐다. 181줄을 모두 다시 써야 한다.

**1차 자료의 예.**

| 타입 | 모양 | 출처 |
|---|---|---|
| Roslyn `TypedConstant` | `readonly struct`에 `TypedConstantKind _kind`, `ITypeSymbolInternal? _type`, `object? _value` (값은 `object`로 박싱) | [dotnet/roslyn `src/Compilers/Core/Portable/Symbols/TypedConstant.cs:17`–`:21`](https://github.com/dotnet/roslyn/blob/main/src/Compilers/Core/Portable/Symbols/TypedConstant.cs) |
| Roslyn `ConstantValue` | 추상 클래스 + `ConstantValueTypeDiscriminator` 열거형 + 종류별 `sealed` 자식(`ConstantValueI64`는 `long _value`, `ConstantValueDouble`은 `double _value`를 박싱 없이 보관) | [`ConstantValue.cs:14`–`:41`](https://github.com/dotnet/roslyn/blob/main/src/Compilers/Core/Portable/ConstantValue.cs), [`ConstantValueSpecialized.cs:829`–`:831`, `:916`–`:918`](https://github.com/dotnet/roslyn/blob/main/src/Compilers/Core/Portable/ConstantValueSpecialized.cs) |
| `System.Text.Json.JsonElement` | `readonly struct`에 문서 참조 `JsonDocument _parent`와 위치 `int _idx`만 둔다. 값은 공유 버퍼에 있다 | [dotnet/runtime `JsonElement.cs:18`–`:21`](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/src/System/Text/Json/Document/JsonElement.cs) |

Roslyn은 상수처럼 종류가 고정된 값에 "태그 + 종류별 클래스"를 썼고, 그 클래스가 수를 박싱 없이 들고 있다. 즉 ABCL(3절)과 같은 방향이다. `JsonElement`는 읽기 전용 문서 안의 위치를 가리키는 방식이라, cons를 만들고 나누는 SymExpr에는 그대로 옮기기 어렵다.

#### (c) 소스 생성기와 분석기

**묻는 질문**: "언어에 기능이 없을 때, 빌드 도구가 대신 '빠뜨렸다'고 알려 줄 수 있나?"

| 도구 | 하는 일 | SymExpr에 맞나 | 상태 |
|---|---|---|---|
| [ExhaustiveMatching.Analyzer](https://github.com/WalkerCodeRanger/ExhaustiveMatching) | 기반 타입에 `[Closed(typeof(A), typeof(B))]`를 달고, `default`에서 `ExhaustiveMatch.Failed(x)`를 던지는 `switch`의 빠진 자식을 오류로 알린다(README) | 맞지 않음. 목록의 타입이 그 기반 타입의 자식이어야 한다("a closed type has a fixed set of direct subtypes", README). `long`, `string`은 넣을 수 없다 | 마지막 push 2023-11-19 (GitHub API, 2026-12-07 조회) |
| [Dunet](https://github.com/domn1995/dunet) | `[Union] partial record` 안에 중첩 `partial record`로 case를 선언하면 소스 생성기가 판별 공용체를 만든다(README) | 맞지 않음. case가 새로 선언하는 record다. 2.3(a)/2.2와 같이 수를 감싸야 한다 | 마지막 push 2026-11-16 |

#### (d) OneOf 라이브러리

**묻는 질문**: "제네릭 struct 하나로 'T0 또는 T1 또는 …'을 표현할 수 있나?"

[OneOf](https://github.com/mcintyre321/OneOf)의 `OneOf<T0, T1, T2>`는 `readonly struct`이고, 타입마다 필드 하나(`_value0`, `_value1`, `_value2`)와 `int _index`를 둔다(`OneOf/OneOfT2.generated.cs`). 빠짐없음은 `switch`가 아니라 `Match(Func<T0,TOut>, …)`처럼 처리 함수를 타입 수만큼 받는 방식으로 강제한다(README "Matching").

- 장점: 기존 타입(`long`, `string`)을 그대로 쓰고, 값 타입을 박싱하지 않는다(C4).
- 단점: SymExpr는 8가지라서 필드 8개 + 인덱스가 된다. struct가 매우 커지고, 그것이 모든 `Car`/`Cdr`에 들어간다. 엔진의 `switch`/`is` 패턴 매칭을 `Match` 람다로 바꿔야 하는데, 이는 ADR-012 Constraint("`Symbol`, `Cons`, 수, 문자열을 `switch`로 나누는 함수로 쓴다")와 어긋난다.
- C# 15가 나온 뒤에는 같은 일을 언어 기능(2.1)으로 할 수 있다. csharplang의 비교 문서는 이 문서 범위에서 읽지 않았다.

### 2.4 앞으로의 제안: 판별 공용체(case 선언)와 박싱 없는 배치 — **제안**

**묻는 질문**: "union이 수를 박싱하지 않고 struct 안에 바로 담게 될 예정이 있나?"

csharplang의 `proposals/discriminated-unions/` 디렉터리가 두 대안을 탐색한다: union에 `case` 선언을 더하는 안과, 데이터를 가진 `enum class`/`enum struct` 안이다([README](https://github.com/dotnet/csharplang/blob/main/proposals/discriminated-unions/README.md)). 그중 [Non-boxed storage](https://github.com/dotnet/csharplang/blob/main/proposals/discriminated-unions/union-enum-non-boxed-layout.md)는 case 데이터를 struct 안에 나눠 담아 박싱을 피하는 배치를 다룬다. 그러나 이 문서도 "Unions of existing types may need to retain boxed values"라고 적고, 비용은 "need measurement on representative workloads"라고 한다. 즉 SymExpr처럼 기존 타입을 모은 union에는 박싱이 남을 수 있다. 이 디렉터리는 `csharp-15.0` 같은 버전 폴더 밖에 있고 마지막 수정은 2026-10-17이다. 어느 C# 버전에 들어갈지는 정해지지 않았다(**제안**).

## 3. 다른 Lisp 구현은 어떻게 하나

**묻는 질문**: ".NET이나 JVM 위에서 Lisp를 만든 사람들은 Lisp 데이터를 어떤 타입으로 들고 다녔나?"

| 구현 | 플랫폼 | 데이터의 정적 타입 | 수 | 근거 |
|---|---|---|---|---|
| ABCL (Armed Bear Common Lisp) | JVM | 공통 기반 클래스 `LispObject` | `Fixnum extends LispInteger`가 `int value`를 감싼다. 0–255는 미리 만든 객체를 재사용(`MAX_POS_CACHE = 256`) | [`LispObject.java:39`](https://github.com/armedbear/abcl/blob/master/src/org/armedbear/lisp/LispObject.java), [`Fixnum.java:40`–`:62`](https://github.com/armedbear/abcl/blob/master/src/org/armedbear/lisp/Fixnum.java), [`Cons.java:38`–`:41`](https://github.com/armedbear/abcl/blob/master/src/org/armedbear/lisp/Cons.java) (`car`/`cdr`가 `LispObject`) |
| Clojure | JVM | `Object` | `Long`(박싱), `Numbers.num(long)`은 `Long.valueOf(x)` | [`RT.java:690`](https://github.com/clojure/clojure/blob/master/src/jvm/clojure/lang/RT.java) `first(Object x)`, [`Numbers.java:154`, `:1843`](https://github.com/clojure/clojure/blob/master/src/jvm/clojure/lang/Numbers.java) |
| ClojureCLR | .NET | `object` | 박싱된 `long`. `Numbers.add(object, object)`는 먼저 `x is long lx && y is long ly`를 검사하는 빠른 길을 둔다 | [`RT.cs:874`](https://github.com/clojure/clojure-clr/blob/master/Clojure/Clojure/Lib/RT.cs) `first(object x)`, [`Numbers.cs:346`, `:2152`](https://github.com/clojure/clojure-clr/blob/master/Clojure/Clojure/Lib/Numbers.cs), [`Cons.cs:19`, `:28`](https://github.com/clojure/clojure-clr/blob/master/Clojure/Clojure/Lib/Cons.cs) (`object _first`) |
| IronScheme | .NET | `object` | 박싱된 `int`. −100부터 999까지의 상자를 미리 만들어 재사용 | [`Runtime/Cons.cs:17`–`:20`](https://github.com/IronScheme/IronScheme/blob/master/IronScheme/IronScheme/Runtime/Cons.cs) (`object car`, `object cdr`), [`Microsoft.Scripting/RuntimeHelpers.cs:33`–`:68`](https://github.com/IronScheme/IronScheme/blob/master/IronScheme/Microsoft.Scripting/RuntimeHelpers.cs) `Int32ToObject` |

알 수 있는 것:

- **공통 기반 클래스(ABCL)를 택하면 대가가 따른다.** ABCL에서는 `Nil`도 `Symbol`의 자식이다(`Nil.java:38` `public final class Nil extends Symbol`). 이 프로젝트의 `Symbol.Nil`과 같은 성질이다. 그러나 Java 객체를 Lisp 쪽에 넣으려면 `JavaObject extends LispObject` 래퍼가 필요하다(`JavaObject.java:44`). 이 프로젝트로 옮기면 R3(사용자 람다와 `long`/`string`을 주고받음)마다 감싸고 푸는 일이 생긴다.
- **`object`를 쓴 구현들은 박싱 비용을 캐시로 줄였다.** IronScheme은 작은 정수의 상자를 미리 만들어 둔다. 주석은 이 캐시가 "improves pystone by ~5-10% on MS .Net 1.1"이라고 적는다(`RuntimeHelpers.cs:66`). 이는 2000년대 .NET 1.1에서 Python 벤치마크에 대한 주석일 뿐, 현재 런타임에서 측정한 값이 아니다. ABCL의 `Fixnum` 캐시도 같은 생각이다.
- **ClojureCLR은 자주 쓰는 타입의 빠른 길을 먼저 검사한다.** `Numbers.add`의 `is long` 검사(`Numbers.cs:346`)는 이 프로젝트의 `Lisp.Eql`이 `ReferenceEquals`를 먼저 보는 것(`Cons.cs:83`)과 같은 방식이다.
- Racket(Chez Scheme 기반, 네이티브)과 Common Larceny(.NET)는 조사하지 않았다.

## 4. 비교표

| 선택지 | 상태 (2026-12-07) | C1 빠짐없음 | C2 아무 객체 차단 | C3 의도 표시 | C4 박싱 | R1 기존 타입 그대로 | R3 람다 경계 | 공개 API | 엔진 수정량 |
|---|---|---|---|---|---|---|---|---|---|
| 지금 (`object`) | — | ✗ | ✗ | ✗ | 박싱 | ○ | 그대로 | 유지 | 없음 |
| 경계 검사만 추가(⓪, 아래 5절) | C# 14에서 가능 | ✗ | 실행 중에 ○ | ✗ | 박싱 | ○ | 그대로 | 유지 | 진입점 몇 곳 |
| C# 15 `union` 선언 (2.1 가) | 출시, .NET 11 필요 | ○ | ○ (`default`는 `null`) | ○ | 박싱 | ○ | `.Value`로 꺼냄 | `Cons`, 모델 레코드가 바뀜 | 큼 |
| C# 15 직접 쓴 union (2.1 나) | 출시, .NET 11 필요 | ○ | ○ | ○ | 박싱 (선택적으로 회피 가능, 대신 크기 증가) | ○ | `.Value`/`TryGetValue` | 위와 같음 | 큼 |
| C# 15 `closed` 클래스 (2.2) | 출시, .NET 11 필요 | ○ | ○ | ○ | 래퍼 할당 | ✗ (감싸야 함) | 감싸고 풀기 | 모두 바뀜 | 매우 큼 |
| 추상 클래스 + `private` 생성자 (2.3a) | C# 14에서 가능 | ✗ (CS8509) | ○ | ○ | 래퍼 할당 | ✗ | 감싸고 풀기 | 모두 바뀜 | 매우 큼 |
| 태그 struct (2.3b) | C# 14에서 가능 | △ (CS8524) | ○ | ○ | 없음 (struct가 커짐) | ○ | 꺼내서 넘김 | 바뀜, `object` 자리에선 재박싱 | 매우 큼 (`is`를 `Kind`로) |
| ExhaustiveMatching / Dunet (2.3c) | 라이브러리 | ○ (자식 타입만) | ○ | ○ | 래퍼 할당 | ✗ | 감싸고 풀기 | 모두 바뀜 | 매우 큼 |
| OneOf (2.3d) | 라이브러리 | ○ (`Match`로) | ○ | ○ | 없음 (struct가 매우 커짐) | ○ | 꺼내서 넘김 | 바뀜 | 매우 큼 (`switch`를 `Match`로, ADR-012와 충돌) |
| 박싱 없는 판별 공용체 (2.4) | 제안 | ○ | ○ | ○ | 기존 타입은 남을 수 있음 | ○ | — | — | — |

### 성능에 대해 확인한 것과 확인하지 못한 것

- **확인함**: 박싱은 힙 할당을 만든다([Boxing and Unboxing](https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/types/boxing-and-unboxing#performance)). C# 15 `union` 선언은 값 타입 case를 박싱하고 필드 하나만 둔다(unions.md). 따라서 지금보다 메모리나 할당이 늘지 않는다는 것은 사양에서 따라 나온다.
- **확인함**: .NET 9부터 JIT는 PGO 데이터가 특정 타입을 가리키면 그 타입을 싸게 검사하는 빠른 길을 만든다([What's new in the .NET 9 runtime](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-9/runtime)).
- **확인 못 함**: "`sealed` 클래스에 대한 `is` 검사는 메서드 테이블 비교 한 번"이라는 설명은 Microsoft 1차 자료에서 찾지 못했다. 제3자 글(Gérald Barré, [Performance benefits of sealed class](https://www.meziantou.net/performance-benefits-of-sealed-class.htm))만 있다. `Symbol`과 `Cons`는 이미 `sealed`다.
- **확인 못 함**: 타입 검사(`is Cons`)와 태그 `switch`(`Kind == …`)의 속도 차이, 태그 struct가 `Cons`를 키웠을 때의 영향에 대한 1차 벤치마크는 찾지 못했다. 이 프로젝트에서도 재지 않았다. 판단에 필요하면 BenchmarkDotNet으로 이 엔진의 fixture를 재야 한다.

## 5. 이 프로젝트에 대한 시사점

ADR-012는 안 ②를 다시 검토할 조건을 "엔진 코드에서 아무 C# 객체가 섞이는 실수가 실제로 생길 때"로 정했다. 2026-12-07 현재 그런 사례는 기록되어 있지 않다. 아래는 권고이며 결정이 아니다.

### 권고 1. 지금은 `object`를 유지하고, 경계에서 실행 중에 검사한다 (⓪)

**묻는 질문**: "타입을 바꾸지 않고 C2(아무 객체나 들어옴)만 막을 수 있나?"

C# 값이 엔진에 들어오는 길은 이미 `Lisp.Canonicalize` 몇 곳으로 모여 있다(`src/Shop3/Shop3Library.cs:152`–`:191`, `src/Shop3/Evaluation/FunctionRegistry.cs:52`). 지금 이 함수는 모르는 타입을 그대로 통과시킨다(`Cons.cs:77`). 여기서 SymExpr가 아닌 값을 만나면 예외를 던지게 하면 `DateTime` 같은 값이 엔진에 들어가기 전에 잡힌다. 이유는 셋이다.

- 공개 API와 엔진 코드를 바꾸지 않는다. ADR-012의 Constraint와 충돌하지 않는다.
- .NET 10(LTS)에 머물 수 있다.
- C2가 ADR-012의 재검토 조건이 가리키는 바로 그 실수다. 컴파일 시점은 아니지만 실행 중 가장 이른 지점에서 막는다.

C1(빠짐없음)은 이 방법으로 해결되지 않는다. 1절에서 본 대로, 빠짐없음이 도움이 되는 곳은 출력, 같음 비교, 수 연산 같은 일부 함수다. 이런 곳은 테스트로 지킬 수 있다. 예를 들면 "모든 SymExpr 종류를 `SExprPrinter`에 넣어 Lisp 원본의 출력과 비교"하는 식이다.

### 권고 2. 안 ②를 실제로 하게 되면, 태그 struct보다 C# 15의 직접 쓴 union 타입을 쓴다

ADR-012의 안 ②는 "`readonly struct SymExpr`로 감싸 Lisp 데이터만 들어가게 한다. 연산은 그대로 패턴 매칭이다"였다. C# 15의 직접 쓴 union 타입(2.1 나)이 바로 이 모양이다.

- `object` 필드 하나라서 메모리 모양이 지금과 같다. 성능을 새로 잴 필요가 가장 적다.
- `x is Cons c`, `x is Symbol { IsVariable: true }` 같은 지금의 패턴이 union에서도 그대로 쓰인다. ADR-012의 "`switch`로 나누는 함수" 원칙을 지킨다. 태그 struct(2.3b)와 OneOf(2.3d)는 이 패턴을 모두 다시 써야 한다.
- 기존 타입(`long`, `string`, `BigInteger`)을 그대로 case로 쓰므로 R1과 R3이 깨지지 않는다. ABCL식 공통 기반 클래스(2.2, 2.3a)는 수를 모두 감싸야 한다.

### 이 권고를 바꿀 조건

| 조건 | 바뀌는 판단 |
|---|---|
| 프로젝트가 .NET 11 이상으로 올라간다 (예: 다음 LTS로 옮길 때) | 권고 2의 비용이 크게 줄어든다. 공개 API를 깨도 되는 시점(메이저 버전)과 함께 검토한다 |
| 경계 검사(⓪)를 두었는데도 엔진 안에서 생긴 잘못된 값(예: 사용자 함수가 돌려준 값이 아닌, 엔진 내부 버그)이 보고된다 | 실행 중 검사로는 부족하다. 권고 2를 앞당긴다 |
| 프로파일링에서 수의 박싱(C4)이 병목으로 측정된다 | union 선언형(가)은 도움이 안 된다. 직접 쓴 union에 `long`/`double` 필드를 더하거나 2.4의 박싱 없는 배치가 출시되기를 기다린다. ADR-012 안 ③(precondition 컴파일)과 함께 비교한다 |
| 2.4의 판별 공용체가 출시되고 기존 타입 case도 박싱 없이 담는다 | C4까지 해결하는 선택지가 생긴다. 다시 조사한다 |
| 목표가 "Lisp 원본과 같은 plan"에서 바뀐다 (ADR-012 판단 3) | 엔진 내부를 C# 타입 모델로 새로 설계하는 안이 다시 열린다. 이 문서의 비교는 그때 다시 한다 |

### 관련해서 함께 볼 것

`Directory.Build.props:7`의 `<LangVersion>latest</LangVersion>`는 Microsoft 문서가 쓰지 말라고 하는 설정이다([Configure language version](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/configure-language-version)). .NET 11 SDK가 설치된 기계에서는 `net10.0` 프로젝트가 지원되지 않는 C# 15로 컴파일될 수 있다. union 도입 여부와 별개로, 언어 버전을 `14.0`처럼 고정할지 검토할 만하다.

## 출처 목록

| 출처 | 쓴 곳 |
|---|---|
| [What's new in C# 15](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-15) (ms.date 2026-11-10) | 2.1, 2.2 |
| [Union types – C# reference](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/union) (갱신 2026-10-23) | 2.1 |
| [csharplang `proposals/csharp-15.0/unions.md`](https://github.com/dotnet/csharplang/blob/main/proposals/csharp-15.0/unions.md) | 2.1 |
| [csharplang `proposals/csharp-15.0/closed-hierarchies.md`](https://github.com/dotnet/csharplang/blob/main/proposals/csharp-15.0/closed-hierarchies.md) | 2.2, 2.3a |
| [csharplang `proposals/discriminated-unions/`](https://github.com/dotnet/csharplang/tree/main/proposals/discriminated-unions) | 2.4 |
| [Announcing .NET 11](https://devblogs.microsoft.com/dotnet/?p=61205) (2026-11-10) | 한눈에 보기, 2.2 |
| [C# 15 union types 블로그](https://devblogs.microsoft.com/dotnet/csharp-15-union-types/) (2026-04-02) | 2.1 |
| [Configure language version](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/configure-language-version) | 2.1, 5 |
| [Pattern matching warnings](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-messages/pattern-matching-warnings) | 2.3a, 2.3b |
| [Boxing and Unboxing](https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/types/boxing-and-unboxing) | 1, 4 |
| [Choosing Between Class and Struct](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/choosing-between-class-and-struct) | 2.3b |
| [What's new in the .NET 9 runtime](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-9/runtime) | 4 |
| dotnet/roslyn, dotnet/runtime 소스 | 2.3b |
| OneOf, Dunet, ExhaustiveMatching 저장소 README와 소스 | 2.3c, 2.3d |
| ABCL, Clojure, ClojureCLR, IronScheme 소스 | 3 |
