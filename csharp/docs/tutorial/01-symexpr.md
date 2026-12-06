# 1장. SymExpr: 도메인 텍스트는 어떤 데이터가 되는가

[← 전체 지도](README.md) · 테스트: [`tests/Shop3.Tests/Tutorial/Ch01_SymExprTests.cs`](../../tests/Shop3.Tests/Tutorial/Ch01_SymExprTests.cs)

```bash
dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Tutorial.Ch01" --logger "console;verbosity=detailed"
```

## 왜 여기서 시작하나

SHOP3의 모든 것은 SymExpr(Symbolic Expression)이다. 도메인, 문제, 상태의 사실, 전제조건, 작업, 그리고 결과 계획까지 전부 같은 모양의 데이터다.

> 용어: 이 프로젝트의 글에서는 이 개념을 SymExpr라고 부른다([ADR-011](../adr/ADR-011-symexpr-term.md)). 코드 식별자(`SExprReader`, `SExprPrinter`)의 `SExpr`, 그리고 바깥 자료의 "S-expression"도 같은 것을 가리킨다.

```lisp
(:operator (!move ?robot ?from ?to)          ; 머리: 작업 이름과 인자
           ((at ?robot ?from) (connected ?from ?to))  ; 전제조건
           ((at ?robot ?from))                ; 지울 사실
           ((at ?robot ?to)))                 ; 더할 사실
```

Lisp 원본은 이 텍스트를 Common Lisp의 리더로 읽어 기호와 리스트로 만든다. C# 버전에는 그 리더가 없으므로 `src/Shop3/Syntax/`가 같은 일을 한다. 뒤의 장(단일화, 상태, 증명기, 플래너)은 모두 여기서 만든 객체를 주고받는다. 이 장의 부품만 알면 엔진 어디를 디버깅하든 값이 읽힌다.

## SymExpr의 역할

SymExpr는 이 프로젝트의 **공용 데이터 형식**이다. 세 가지 입력이 SymExpr 하나로 모이고, 엔진은 SymExpr만 다루며, 결과 계획도 SymExpr로 나온다([ADR-012](../adr/ADR-012-engine-works-on-symexpr.md)).

```
.lisp 텍스트 ─┐
C# 빌더 ──────┼─▶ SymExpr ─▶ DomainParser ─▶ 엔진(단일화·증명·탐색) ─▶ 계획(SymExpr) ─▶ 텍스트 / JSON
JSON ─────────┘
```

모델 타입을 보면 핵심 필드가 모두 `object`, 즉 SymExpr다.

```csharp
// src/Shop3/Model/Definitions.cs
public sealed record OperatorDef(object Head, object Precondition, object Delete, object Add, object Cost);
// src/Shop3/Planning/PlanResult.cs
public sealed record PlanStep(object Action, object Cost);   // Action = (!MOVE R1 HALL OFFICE)
```

### 구조는 SymExpr가, 뜻은 플래너가 정한다

SymExpr는 플래너가 해석하는 데이터 구조다. 다만 SymExpr 자체는 모양만 가진다. `(at r1 hall)`은 기호 세 개짜리 리스트일 뿐이고, 그것이 사실인지, 조건인지, 작업인지는 **나무가 놓인 자리**를 보고 플래너가 정한다.

| 놓인 자리 | `(at r1 hall)`의 뜻 | 다루는 부품 |
|---|---|---|
| 문제의 초기 상태 | "지금 r1이 hall에 있다" (사실) | 상태 (3장) |
| 오퍼레이터의 전제조건 | "r1이 hall에 있는가?" (질문) | 정리 증명기 (4장) |
| 오퍼레이터의 더할 사실 | "이제 r1이 hall에 있게 하라" (변경) | 오퍼레이터 적용 (7장) |
| 작업망 | "at이라는 작업을 하라" (할 일) | 메서드 분해, 탐색 (8~9장) |

플래너가 뜻을 정할 때 보는 단서는 두 가지다.

- **위치:** `(:operator 머리 전제조건 지울것 더할것)`의 몇 번째 원소인가
- **기호의 종류:** `?`는 변수, `!`는 기본 작업, `:`는 문법 표지 (1.2)

이 규칙을 읽는 것이 6장의 `DomainParser`다. 그 결과인 `OperatorDef` 같은 레코드는 각 SymExpr에 역할 이름(`Precondition`, `Add` 등)만 붙인다. 내용은 여전히 SymExpr다. JSON에 빗대면 `{"x": 3}`이 좌표인지 수량인지는 앱이 정하는 것과 같다.

### 왜 SymExpr가 필요한가

1. **플래너는 도메인을 모른다.** SHOP3는 도메인 독립 플래너라서 엔진 안에 `Robot`, `Plate` 같은 C# 클래스를 둘 수 없다. 어떤 도메인의 어떤 사실이든 담는 범용 형식이 필요하고, 그것이 SymExpr다. 단일화(나무 모양만 보고 `?r`에 `r1`을 맞춤), 상태(첫 기호로 사실을 묶어 저장), 메서드 분해(변수 자리에 값을 끼워 하위 작업을 만듦)가 모두 이 범용성 위에 선다.
2. **입력 방식이 셋이어도 엔진은 하나다.** 컴파일러가 여러 언어를 하나의 중간 표현으로 모으듯, `.lisp`·빌더·JSON이 모두 SymExpr가 되어 같은 파서와 엔진을 지난다. 빌더 객체는 "텍스트 리더가 만들 SymExpr와 정확히 같은 것"을 들고 있고(`src/Shop3/Building/Dsl.cs`), JSON은 `src/Shop3/Json/JsonToSexpr.cs`가 바꾼다.
3. **Lisp 원본과 결과가 같아야 한다**([ADR-001](../adr/ADR-001-lisp-shop3-as-oracle.md)). Lisp 원본의 알고리즘은 모두 SymExpr 위에서 돈다. 같은 데이터 모양을 쓰면 Lisp 함수 하나를 C# 메서드 하나로 옮길 수 있고, 기호의 동일성, `1.5`가 `float`인 것, `Equal`과 `EqualP`의 구분 같은 미묘한 동작까지 똑같이 재현된다. 결과 계획도 `Prin1`로 찍어 글자 그대로 비교할 수 있다.

### 왜 엔진 안을 C# 타입으로 감싸지 않았나

층을 나눴다. 겉은 .NET 사용자가 쓰기 편하게, 속은 Lisp 원본과 똑같이 둔다.

| 층 | 형식 | 이유 |
|---|---|---|
| 바깥(API) | C# 빌더, JSON, `PlanResult` 레코드 | .NET에서 쓰기 편해야 한다 |
| 안쪽(엔진) | SymExpr (`object`) | 도메인 독립성, Lisp 원본과의 일치 |

엔진 안까지 `Atom`, `Task` 같은 C# 타입으로 바꾸면 Lisp 원본과 1:1로 대응시키기 어려워지고, 사소한 동작 차이가 계획 차이로 번진다.

## 코드 위치

| 개념 | C# | 비고 |
|---|---|---|
| 기호 | `Symbol` (`src/Shop3/Syntax/Symbol.cs:10`) | 이름 하나에 객체 하나. 종류 판정 `IsVariable` 등(`:42`–`:45`) |
| 리스트 칸 | `Cons` (`src/Shop3/Syntax/Cons.cs:11`) | `Car`(첫 값), `Cdr`(나머지) |
| 리스트 도구 | `Lisp` (`Cons.cs:18`) | `List`, `Iterate`, `Length`, `IsList`, `Eql`/`Equal`/`EqualP`(`:81`–`:112`) |
| 분수 | `Ratio` (`src/Shop3/Syntax/Ratio.cs`) | Lisp의 `1/3` |
| 읽기 | `SExprReader.ReadAll`/`ReadOne` (`src/Shop3/Syntax/SExprReader.cs:41`, `:53`) | 텍스트 → 객체 |
| 읽은 위치 | `SourcePositions.TryGet` (`SExprReader.cs:26`) | 오류 메시지에 `파일:줄`을 붙일 때 쓴다 |
| 출력 | `SExprPrinter.Print`/`Prin1` (`src/Shop3/Syntax/SExprPrinter.cs:9`, `:20`) | 객체 → 텍스트 |

Lisp 원본에서 기호 종류를 가르는 함수는 `../shop3/unification/unify.lisp:83`의 `variablep`(`?`로 시작), `../shop3/decls.lisp:224`의 `primitivep`(`!`로 시작), `../shop3/planning-engine/task-reductions.lisp:467`의 `internal-operator-p`(`!!`로 시작)다.

## 단계별 실행

### 1.1 기호는 이름 하나에 객체 하나다 — `Step1`

리더는 기호 이름을 대문자로 바꾸고, 같은 이름이면 늘 같은 객체를 돌려준다(intern). 그래서 기호 비교는 문자열 비교가 아니라 참조 비교(`ReferenceEquals`)로 끝난다. 엔진이 빠른 이유 중 하나다.

```csharp
Read("plate1")  // 같은 객체
Read("PLATE1")  // 같은 객체
Symbol.Of("Plate1")  // 같은 객체: Of는 리더처럼 대문자로 바꾼다
Symbol.Intern("plate1")  // 다른 객체: Intern은 이름을 그대로 쓴다
```

```
plate1 → PLATE1
```

C# 코드에서 기호를 만들 때는 `Symbol.Of`를 쓴다. `Symbol.Intern("plate1")`이 만드는 소문자 기호는 도메인 텍스트로는 만들 수 없으므로, 도메인의 어떤 기호와도 맞지 않는다.

### 1.2 기호의 종류는 이름의 첫 글자로 정해진다 — `Step2`

```
?ROBOT         var=True  prim=False internal=False kw=False
?_             var=True  prim=False internal=False kw=False
!PICK          var=False prim=True  internal=False kw=False
!!CHECK        var=False prim=True  internal=True  kw=False
:ORDERED       var=False prim=False internal=False kw=True
MOVE-LABWARE   var=False prim=False internal=False kw=False
```

- `?`로 시작: 변수. 단일화(2장)가 값을 채운다. `?_`는 값을 버리는 익명 변수다.
- `!`로 시작: 기본 작업(오퍼레이터). 계획에 그대로 남는 한 걸음이다.
- `!!`로 시작: 내부 오퍼레이터. 기본 작업이기도 하다(`prim=True`). Lisp 원본은 계획을 줄여 보여 줄 때 이것을 뺀다(`../shop3/planning-engine/search.lisp:437` `shorter-plan`, `../shop3/io/output.lisp:164`). C# 엔진은 아직 `IsInternal`을 읽지 않는다. 엔진이 따로 다루는 것은 빈 작업망을 채우는 `!!INOP`(`Symbol.ShopInop`) 하나뿐이다.
- `:`로 시작: 키워드. `:ordered`, `:operator`, `:method`처럼 문법의 표지로 쓴다. `:ordered`와 `ordered`는 서로 다른 기호다.
- 나머지: 평범한 기호. 사실의 이름(`at`), 객체 이름(`r1`), 복합 작업 이름(`move-labware`)이 여기 속한다.

### 1.3 리스트는 Cons 칸의 사슬이다 — `Step3`, `Step3b`

`(at lw-1 p-1)`은 칸 세 개의 사슬이다. 각 칸의 `Car`가 값이고 `Cdr`가 다음 칸이다. 마지막 칸의 `Cdr`는 `NIL`이다.

```
(at lw-1 p-1) = Cons(AT, Cons(LW-1, Cons(P-1, NIL)))

 ┌─────┬───┐   ┌──────┬───┐   ┌─────┬─────┐
 │ AT  │ ●─┼──▶│ LW-1 │ ●─┼──▶│ P-1 │ NIL │
 └─────┴───┘   └──────┴───┘   └─────┴─────┘
```

- 빈 리스트 `()`와 `nil`은 같은 객체 `Symbol.Nil`이다. "거짓"도 `NIL`이다.
- `(a . b)`처럼 마지막 `Cdr`가 `NIL`이 아니면 점 쌍이다. `Lisp.IsList`는 거짓을 돌려준다.
- C#에서는 `Lisp.List(Symbol.Of("at"), Symbol.Of("lw-1"), Symbol.Of("p-1"))`로 같은 리스트를 만든다. 읽은 리스트와 다른 객체지만 구조가 같다(1.5).
- `Cons`는 만든 뒤 바꾸지 않는다고 보고 쓴다. 상태와 작업망을 여러 탐색 갈래가 공유해도 안전한 이유다.

### 1.4 수는 Lisp의 타입을 지킨다 — `Step4`

| 텍스트 | C# 타입 |
|---|---|
| `12` | `long` |
| `1.5` | `float` (Lisp 기본 single-float) |
| `1.5d0` | `double` |
| `1/3` | `Ratio` |
| `4/2` | `long` 2 (나눠떨어지면 정수) |
| `123456789012345678901234567890` | `BigInteger` |

```
1.5 → Single, 1.5d0 → Double, 1/3 → 1/3
```

`1.5`가 `double`이 아니라 `float`인 것이 눈여겨볼 점이다. 비용 합계가 Lisp 원본과 소수점까지 같아야 하므로(ADR-001) Lisp의 타입을 그대로 따른다.

### 1.5 같음은 세 가지다 — `Step5`

| | `EQL` | `EQUAL` | `EQUALP` |
|---|---|---|---|
| 따로 읽은 `(at lw-1 p-1)` 두 개 | 거짓 | 참 | 참 |
| `(label "ab")`과 `(label "AB")` | 거짓 | 거짓 | 참 |
| `1`(long)과 `1.0`(float) | 거짓 | 거짓 | 참 |

- `Lisp.Eql`: 같은 객체, 또는 같은 타입의 같은 수. 기호 비교에 쓴다.
- `Lisp.Equal`: 구조가 같으면 참. 상태에 같은 사실이 있는지 보거나 지울 때의 기준이다(`src/Shop3/State/MixedState.cs:28`).
- `Lisp.EqualP`: 문자열 대소문자와 수의 타입까지 무시한다. 상태에 사실을 더할 때는 이 기준을 쓴다. `EQUALP`로 같은 사실이 이미 있으면 새로 넣지 않는다(`MixedState.cs:82`, Lisp `pushnew ... :test equalp`). 3장에서 다시 본다.

뒤로 갈수록 더 많은 것을 같다고 본다. 엔진 코드에서 어느 같음을 쓰는지가 Lisp 원본과 결과가 갈리는 지점이 될 수 있으므로, 코드를 읽을 때 이 셋을 구별한다.

### 1.6 따옴표는 평범한 리스트가 된다 — `Step6`

| 텍스트 | 읽은 결과 |
|---|---|
| `'x` | `(QUOTE X)` |
| `` `(a ,b) `` | `(BACKQUOTE (A (UNQUOTE B)))` |
| `#'<` | `(FUNCTION <)` |
| `shop-user::foo` | `FOO` (패키지 접두사는 버린다) |
| `|Foo|` | 이름이 `Foo`인 기호 (대소문자를 지킨다) |

리더는 이 표기들을 실행하지 않고 리스트로만 바꾼다. 뜻을 붙이는 것은 뒤의 평가기(5장)와 도메인 파서(6장)다.

### 1.7 출력은 두 가지다 — `Step7`

```csharp
var form = Read("(:task deliver \"letter\" 1.5)");
SExprPrinter.Print(form)  // (TASK DELIVER letter 1.5)       사람이 읽는 출력 (Lisp princ)
SExprPrinter.Prin1(form)  // (:TASK DELIVER "letter" 1.5)    다시 읽을 수 있는 출력 (Lisp prin1)
```

`Print`는 키워드의 콜론과 문자열의 따옴표를 뺀다. 계획을 사람에게 보여 줄 때 쓴다. `Prin1`은 다시 읽으면 같은 구조(`EQUAL`)가 되는 출력이다. 디버깅하거나 Lisp 원본과 결과를 비교할 때는 `Prin1`을 쓴다.

### 1.8 도메인 파일은 통째로 데이터다 — `Step8`

`delivery.lisp`를 `ReadAll`로 읽으면 최상위 형식 세 개가 나온다. 아직 아무것도 "실행"되지 않았다. 리스트 세 개일 뿐이다.

```
최상위 형식 3개:
  (IN-PACKAGE SHOP-USER ...)
  (DEFDOMAIN DELIVERY ...)
  (DEFPROBLEM MORNING-MAIL ...)
첫 오퍼레이터: (:OPERATOR (!MOVE ?ROBOT ?FROM ?TO) ((AT ?ROBOT ?FROM) (CONNECTED ?FROM ?TO)) ((AT ?ROBOT ?FROM)) ((AT ?ROBOT ?TO)))
위치: delivery.lisp:11
```

`(defdomain 이름 (항목 ...))`의 세 번째 원소가 오퍼레이터와 메서드의 리스트다. 리더는 읽은 리스트마다 파일과 줄을 기억해 두므로(`SourcePositions`), 6장의 도메인 파서가 "어느 줄의 오퍼레이터가 잘못됐다"고 알려 줄 수 있다.

## 바꿔 보기

테스트 파일을 고쳐서 돌려 보고, 예상과 같은지 확인한다.

1. `Step2`에 `Read("?ROBOT")`를 더해 `Read("?robot")`과 같은 객체인지 확인한다. `Read("|?robot|")`는 어떤가? 변수인가?
2. `Step3`의 `(a . b)`를 `(a b . c)`로 바꾸면 `Lisp.Length`는 무엇을 하는가? (`Cons.cs:33`의 `Iterate`를 읽고 먼저 예상한다.)
3. `Step4`에 `Read("1.5e0")`, `Read("1.0")`, `Read("-3")`을 더해 타입을 찍어 본다.
4. `Step5`에서 `Lisp.Eql(1L, 1L)`과 `Lisp.Eql(1.5f, 1.5)`(float와 double)를 확인한다.
5. `Step8`에서 `items`를 모두 `Prin1`로 찍어 보고, 메서드(`:method`) 하나를 골라 머리·전제조건·하위 작업이 리스트의 몇 번째 원소인지 짚어 본다. 6장에서 파서가 바로 이 위치를 읽는다.

## 정리

- 도메인 텍스트는 `Symbol`, `Cons`, 수, 문자열로 된 나무가 된다. 이것이 엔진의 유일한 데이터 모양이다.
- 기호는 이름당 객체 하나여서 참조로 비교한다. 종류(변수, 기본 작업, 키워드)는 이름의 첫 글자가 정한다.
- 같음은 `Eql` ⊂ `Equal` ⊂ `EqualP` 세 단계다.
- 리더는 아무것도 실행하지 않는다. 뜻은 뒤 장의 부품이 붙인다.
- SymExpr는 플래너가 해석하는 공용 데이터 구조다. 구조(나무 모양)는 SymExpr가, 의미(사실·조건·작업)는 놓인 자리를 보고 플래너가 정한다.
- 세 입력이 SymExpr로 모이고 엔진은 SymExpr만 다룬다. 도메인 독립성과 Lisp 원본과의 일치를 위해서다. C# 타입은 바깥 층(빌더, JSON, `PlanResult`)에만 있다.

## 다음 장

2장 **단일화**: 변수가 든 SymExpr `(at ?robot ?from)`과 사실 `(at r1 hall)`을 맞춰 `?robot = R1, ?from = HALL`을 얻는 과정. 정리 증명기와 메서드 선택이 모두 이 연산 위에 서 있다.
