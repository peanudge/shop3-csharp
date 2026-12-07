# 1장. SymExpr: domain 텍스트는 어떤 데이터가 되는가

[← 전체 지도](README.md) · [← 0장 SHOP3 써 보기](00-using-shop3.md) · 테스트: [`tests/Shop3.Tests/Tutorial/Ch01_SymExprTests.cs`](../../tests/Shop3.Tests/Tutorial/Ch01_SymExprTests.cs)

```bash
dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Tutorial.Ch01" --logger "console;verbosity=detailed"
```

> 용어: 이 튜토리얼은 SHOP3 매뉴얼의 용어를 그대로 쓴다([ADR-013](../adr/ADR-013-shop3-terminology.md), 용어표 포함). 이 개념 자체는 SymExpr라고 부른다([ADR-011](../adr/ADR-011-symexpr-term.md)). 코드 식별자(`SExprReader`, `SExprPrinter`)의 `SExpr`, 그리고 바깥 자료의 "S-expression"도 같은 것을 가리킨다. 쉬운 설명을 먼저 하고 용어와 코드는 뒤에서 다룬다([ADR-014](../adr/ADR-014-explain-by-plain-question.md)).

## 쉽게 말하면

이 장은 다음 질문에 답한다.

> **"planner가 읽고, 맞춰 보고, 고칠 수 있으려면 지식을 어떤 모양으로 적어 두어야 하나?"**

답은 **괄호로 감싼 목록**이다. 이 모양을 SymExpr라고 부른다.

```
(at r1 hall)             "r1이 hall에 있다"
(!move r1 hall office)   "r1을 hall에서 office로 옮겨라"
```

### 키 이름이 없는 JSON 배열과 같다

SymExpr는 JSON 배열과 거의 같다. 쉼표와 따옴표가 없고, 대괄호 대신 소괄호를 쓸 뿐이다.

| SymExpr | JSON으로 쓰면 |
|---|---|
| `(at r1 hall)` | `["at", "r1", "hall"]` |
| `(on a (box b))` | `["on", "a", ["box", "b"]]` |
| `(temp plate1 37)` | `["temp", "plate1", 37]` |

재료는 넷뿐이다.

| 재료 | 예 | JSON에 빗대면 |
|---|---|---|
| symbol (이름) | `at`, `r1`, `?robot`, `!move` | 문자열 |
| 리스트 | `(at r1 hall)` | 배열 |
| 수 | `37`, `1.5` | 숫자 |
| 문자열 | `"letter"` | 문자열 |

텍스트를 이 데이터로 바꾸는 것이 리더(`SExprReader`, `JSON.parse`에 해당)이고, 데이터를 다시 텍스트로 바꾸는 것이 프린터(`SExprPrinter`, `JSON.stringify`에 해당)다.

### 모양만 있고 뜻은 없다

`["at", "r1", "hall"]`이라는 JSON 배열은 그 자체로는 아무 뜻이 없다. 이 배열을 읽는 프로그램이 "첫 칸은 관계, 나머지는 대상"이라고 정해야 비로소 뜻이 생긴다. SymExpr도 같다.

- `(at r1 hall)`이 "r1이 hall에 있다"는 **사실**인지, "r1이 hall에 있는가?"라는 **질문**인지는 SymExpr만 봐서는 알 수 없다. domain의 어느 칸(state인지 precondition인지)에 적혔는지가 정한다.
- `?robot`이 "빈칸"(variable)이고 `!move`가 "실제 동작"(primitive task)이라는 것도 SymExpr의 규칙이 아니다. SHOP3가 정한 **이름 규칙**이다. C#에서 `IFoo`가 인터페이스이고 `_count`가 필드라는 것을 이름으로 알아보는 관례와 비슷하다. 다만 SHOP3는 이 규칙을 관례가 아니라 실제 동작에 쓴다.

### 왜 굳이 이 모양인가

모든 지식이 같은 모양이면, 프로그램 하나가 모든 지식을 다룰 수 있다.

- **맞춰 보기:** 질문 `(at ?robot hall)`과 사실 `(at r1 hall)`을 칸마다 맞대어 `?robot = r1`을 알아낸다(2장 unification). `at`이 무슨 뜻인지 몰라도 된다.
- **채워 넣기:** 알아낸 값을 `(!move ?robot ?from ?to)`에 채우면 그대로 plan의 한 걸음 `(!move r1 hall office)`가 된다.
- **새 지식 더하기:** `(sealed plate1)` 같은 새 관계를 domain 파일에 쓰기만 하면 된다. C# 클래스를 새로 만들 필요가 없다.

그래서 planner의 엔진은 로봇도 실험실 장비도 모르고, 오직 "괄호로 감싼 목록"만 다룬다. 이 장은 그 목록을 이루는 부품(symbol, 리스트, 수)과 읽기, 쓰기, 같음 비교를 다룬다.

## 왜 여기서 시작하나

SHOP3의 모든 것은 SymExpr(Symbolic Expression)로 적는다. planning domain, planning problem, state의 atom, precondition, task, 그리고 결과 plan까지 전부 같은 모양의 데이터다.

```lisp
(:operator (!move ?robot ?from ?to)                 ; head
           ((at ?robot ?from) (connected ?from ?to)) ; precondition(전제조건)
           ((at ?robot ?from))                       ; delete list(지울 atom)
           ((at ?robot ?to)))                        ; add list(더할 atom)
```

Lisp 원본은 이 텍스트를 Common Lisp의 리더로 읽어 symbol과 리스트로 만든다. C# 버전에는 그 리더가 없으므로 `src/Shop3/Syntax/`가 같은 일을 한다. 뒤의 장(unification, state, theorem prover, search)은 모두 여기서 만든 객체를 주고받는다. 이 장의 부품만 알면 엔진 어디를 디버깅하든 값이 읽힌다.

## SymExpr의 역할

> **요약.** SymExpr는 planning에 쓰이는 모든 지식(atom, precondition, task, plan step)의 공통 형태다. 엔진은 이 형태 그대로 unification과 substitution을 계산하고, 각 SymExpr의 역할은 그것을 담은 C# 속성이 정한다.

하나하나의 지식은 SymExpr이고, 그것들을 모은 전체는 이름 붙은 속성으로 SymExpr를 담는 C# 객체다.

| 대상 | C#에서의 모양 |
|---|---|
| planning domain | `Domain`이 operator, method, axiom을 모아 둔다 |
| operator | `OperatorDef`의 Head, Precondition, Delete(delete list), Add(add list), Cost에 각각 SymExpr가 들어 있다 |
| method | `MethodDef`의 Head와, (precondition, tail) 쌍인 `MethodBranch`들. tail은 `MethodBranch.TaskNet`에 든 SymExpr다 |
| planning problem | `Problem`의 State(atom 목록)와 Tasks(task list)에 SymExpr가 들어 있다 |
| state | `MixedState`가 atom(SymExpr)들을 모아 둔 집합이다 |
| plan | plan step(ground operator head, SymExpr)과 cost의 목록이다. 바깥 API에서는 `PlanResult`로 감싼다 |

SymExpr 자체는 symbol, 리스트, 수, 문자열로 된 범용 자료구조라서 planning의 뜻을 갖고 있지 않다. 같은 `(at r1 hall)`라도 state의 atom일 수도, precondition일 수도, add list의 항목일 수도 있다. 어느 쪽인지는 아래 [모양은 SymExpr가, 뜻은 담긴 속성이 정한다](#모양은-symexpr가-뜻은-담긴-속성이-정한다)에서 다룬다.

### SymExpr의 문법과 SHOP3의 문법은 층이 다르다

이 장의 예제 텍스트에는 두 층의 문법이 섞여 있다.

- **SymExpr:** symbol, 리스트, 수, 문자열을 괄호로 겹쳐 트리를 적는 문법이다. 여기까지는 논리식도 아니다. `(at r1 hall)`도 `(hello (world 1 2) "text")`도 똑같이 "리스트"일 뿐이다.
- **SHOP3:** 그 트리 위에 planning을 위한 뜻을 정한 규칙이다. 어떤 symbol이 variable인지, 어떤 리스트가 logical atom이나 operator인지를 정한다. SHOP3 매뉴얼의 "The SHOP3 Formalism" 장이 이 규칙을 정의한다(`../shop3/docs/shop3-manual.texinfo:1042`).

SHOP3 층은 다시 논리와 planning으로 나뉜다. 튜토리얼의 장도 이 순서로 아래에서 위로 올라간다.

```
┌───────────────────────┬──────────────────────────────────────────────┬────────┐
│ SHOP3: planning 개념  │ task atom, task list, operator, method,      │ 6~9장  │
│                       │ state, plan, planning domain/problem         │        │
├───────────────────────┼──────────────────────────────────────────────┼────────┤
│ SHOP3: 논리           │ variable, constant, term, logical atom,      │ 2~5장  │
│                       │ logical expression(and·or·not·forall), axiom │        │
├───────────────────────┼──────────────────────────────────────────────┼────────┤
│ SymExpr               │ symbol, 리스트, 수, 문자열, quote            │ 1장    │
└───────────────────────┴──────────────────────────────────────────────┴────────┘
```

같은 텍스트를 두 층에서 읽으면 이렇게 다르다.

| 텍스트 | SymExpr로 읽으면 | SHOP3로 읽으면 | SHOP3 매뉴얼 |
|---|---|---|---|
| `?robot` | 이름이 `?ROBOT`인 symbol | variable | Symbols (`:1084`) |
| `?_` | 이름이 `?_`인 symbol | anonymous variable | Symbols |
| `!move` | 이름이 `!MOVE`인 symbol | primitive task symbol | Symbols |
| `!!inop` | 이름이 `!!INOP`인 symbol | internal operator | Internal Operators (`:1829`) |
| `at`, `r1`, `move-labware` | symbol | predicate, constant, compound task symbol 중 하나. 쓰인 자리가 정한다 | Symbols |
| `r1`, `37`, `?x` | symbol, 수 | term | Terms (`:1147`) |
| `(at r1 hall)` | symbol 셋의 리스트 | logical atom: predicate `at`, term `r1` `hall` | Logical Atoms (`:1282`) |
| `(and (at ?r ?x) (not (busy ?r)))` | 리스트 안의 리스트 | logical expression: conjunction, negation | Logical Expressions (`:1297`) |
| `(:- (near ?a ?b) ((at ?a ?x) (at ?b ?x)))` | 리스트 | axiom | Axioms (`:1620`) |
| `(eval (+ ?x 1))` | 리스트 | eval term. 5장에서 계산한다 | Eval Terms (`:1204`) |
| `(!pick-up r1 pkg hall)` | 리스트 | task atom (primitive) | Task Atoms (`:1663`) |
| `(:ordered (go-to r1) (!drop r1))` | 리스트 | task list | Task Lists (`:1684`) |
| `(:operator h pre del add)` | 원소 다섯 개의 리스트 | operator | Operators (`:1742`) |
| `(:method h pre tail)` | 리스트 | method | Methods (`:1965`) |
| `(defdomain d (…))`, `(defproblem p d (…) (…))` | 리스트 | planning domain, planning problem | Planning Domain (`:2065`), Planning Problem (`:2207`) |

눈여겨볼 점은 **`?`와 `!`의 뜻도 SHOP3의 규칙**이라는 것이다. 매뉴얼은 variable을 "이름이 물음표로 시작하는 **Lisp symbol**"이라고 정의한다(`:1094`). 리더는 `?robot`을 읽을 때 다른 symbol과 똑같이 다룬다. C#은 편의상 이 판정(`IsVariable`, `IsPrimitive`, `IsInternal`)을 `Symbol`에 두었지만(`src/Shop3/Syntax/Symbol.cs:42`), 그 규칙을 쓰는 것은 unification과 파서다. `:`로 시작하는 keyword만은 Lisp 자체의 규칙이다. SHOP3는 keyword를 `:operator`, `:ordered` 같은 표지로 골라 쓸 뿐이다.

두 층은 검사하는 곳도 다르다.

| 층 | 검사하는 곳 | 틀리면 |
|---|---|---|
| SymExpr | `SExprReader`: 괄호 짝, 따옴표, 수 표기 | 읽기 오류 |
| SHOP3 | `DomainParser`·`ProblemParser`(6장), JSON 스키마 검사 | `DomainParseException` 등 |
| (어디서도 안 함) | atom의 term 수 | 오류 없이 "plan 없음" |

그래서 SymExpr로는 맞지만 SHOP3로는 틀린 텍스트가 있다. 1.10에서 직접 확인한다.

SymExpr는 이 프로젝트의 **공용 데이터 형식**이다. 세 가지 입력이 SymExpr 하나로 모이고, 엔진은 SymExpr만 다루며, 결과 plan도 SymExpr로 나온다([ADR-012](../adr/ADR-012-engine-works-on-symexpr.md)).

```
.lisp 텍스트 ─┐
C# 빌더 ──────┼─▶ SymExpr ─▶ DomainParser ─▶ 엔진(unification·theorem prover·search) ─▶ plan(SymExpr) ─▶ 텍스트 / JSON
JSON ─────────┘
```

모델 타입을 보면 핵심 필드가 모두 `object`, 즉 SymExpr다.

```csharp
// src/Shop3/Model/Definitions.cs
public sealed record OperatorDef(object Head, object Precondition, object Delete, object Add, object Cost);
// src/Shop3/Planning/PlanResult.cs
public sealed record PlanStep(object Action, object Cost);   // Action = (!MOVE R1 HALL OFFICE)
```

### 모양은 SymExpr가, 뜻은 담긴 속성이 정한다

SymExpr는 planner가 해석하는 데이터 구조다. 다만 SymExpr 자체에는 뜻이 없다. `(at r1 hall)`은 symbol 세 개짜리 리스트일 뿐이다.

뜻은 **어느 속성에 담겼는가**로 정해진다. `(:operator …)` 정의는 위치로 인자를 넘기는 생성자 호출과 같고, 파서(6장)는 각 인자를 레코드의 속성으로 옮긴다.

```csharp
// (:operator (!move ?r ?from ?to)  ((at ?r ?from) …)  ((at ?r ?from))  ((at ?r ?to)))
new OperatorDef(Head,               Precondition,      Delete,          Add,          Cost)
// src/Shop3/Model/Definitions.cs:6
```

같은 값이라도 어느 매개변수로 넘기느냐에 따라 역할이 달라지는 것과 같다.

```csharp
Transfer(from: accountA, to: accountB);   // accountA는 출금 계좌
Transfer(from: accountB, to: accountA);   // 같은 accountA가 이번엔 입금 계좌
```

| 담긴 속성 | SHOP3 용어 | `(at r1 hall)`의 뜻 | 다루는 부품 |
|---|---|---|---|
| `Problem.State` | initial state | "지금 r1이 hall에 있다" | state (3장) |
| `OperatorDef.Precondition` | precondition | "r1이 hall에 있는가?" | theorem prover (4장) |
| `OperatorDef.Add` | add list | "이제 r1이 hall에 있게 하라" | operator 적용 (7장) |
| `Problem.Tasks` | task list | "at이라는 task를 수행하라" | method 분해, search (8~9장) |

`OperatorDef.Delete`(delete list)에 담기면 "r1이 hall에 있다는 atom을 지워라"가 된다. method의 precondition(`MethodBranch.Precondition`)과 tail(`MethodBranch.TaskNet`)도 같은 식으로 질문과 수행할 task가 된다.

planner가 뜻을 정할 때 보는 단서는 두 가지다.

- **어느 인자 위치인가:** `(:operator …)`의 두 번째 인자는 precondition, 세 번째는 delete list, 네 번째는 add list다. `DomainParser`가 이 위치를 읽어 속성에 담는다. SHOP3 매뉴얼은 이 위치 방식이 add list와 delete list의 순서를 바꿔 쓰는 실수를 부른다며, 키워드로 칸을 밝히는 새 형식 `(:op head :precond … :delete … :add …)`을 권한다(`../shop3/docs/shop3-manual.texinfo:1914` "Operators: Legacy Syntax").
- **symbol의 종류:** `?`는 variable, `!`는 primitive task, `:`는 정의의 종류를 알리는 keyword(`:operator`, `:method`) (1.2)

> **SymExpr 자신의 인자와 헷갈리지 말 것.** `(at r1 hall)`의 term `r1`, `hall`은 내용이다. 이것이 사실인지 질문인지는 이 term들로 알 수 없고, 담긴 속성으로 정해진다. variable `?x`도 마찬가지로 뜻을 정하지 않는다. variable은 **아직 모르는 값**을 나타낸다. precondition에 담긴 `(at ?r hall)`은 "hall에 있는 로봇이 **누구인가**?"라는 질문이고, `?r`이 그 "누구"다. 그 값은 unification(2장)이 채운다.

레코드는 SymExpr에 역할 이름만 붙인다. 속성의 타입은 `object`이고, 속성 안의 내용은 여전히 SymExpr다.

### 왜 SymExpr가 필요한가

domain과 problem에 담기는 지식은 **논리**다. 세계에는 constant(`r1`, `plate1`)가 있고, 그 사이의 관계를 나타내는 logical atom(`(at r1 hall)`)이 있고, variable을 쓴 규칙이 있다. "어떤 로봇 `?r`이 `?from`에 있고 `?from`과 `?to`가 이어져 있으면 `?r`을 `?to`로 옮길 수 있다"가 그런 규칙이다. SHOP3 매뉴얼도 problem은 logical atom(initial state)과 task list로, domain은 operator, method, axiom으로 이루어지며 이들이 모두 logical expression을 쓴다고 정의한다(`../shop3/docs/shop3-manual.texinfo:1044`).

planner는 이 지식으로 계산해야 한다. precondition을 state의 atom에 맞춰 보고, 찾은 값을 끼워 plan step을 만들고, task를 하위 task로 바꿔 쓴다. 이 계산이 되려면 표기에 네 가지가 있어야 한다.

| 필요한 것 | SymExpr가 주는 것 | SHOP3가 그 위에 정한 규칙 |
|---|---|---|
| predicate와 term이 나뉜다 | 리스트 | 첫 원소가 predicate, 나머지가 term: `(at r1 hall)` |
| variable과 constant가 구별된다 | 이름이 있는 symbol | `?`로 시작하면 variable: `(at ?r ?from)` |
| 얼마든지 겹쳐 쓸 수 있다 | 리스트 안의 리스트 | `and`, `or`, `not`, `forall`로 logical expression을 겹친다: `(and (at ?r ?x) (not (holding ?r ?p)))` |
| atom, precondition, task, plan이 **같은 형식**이다 | 모두 리스트 | 담긴 속성이 역할을 정한다. 한 단계의 출력이 그대로 다음 단계의 입력이 된다 |

SymExpr는 재료(트리)만 주고, 그 재료로 논리를 적는 규칙은 SHOP3가 정한다. 마지막 줄이 핵심이다. 형식이 하나라서 plan 한 걸음이 이렇게 닫힌 고리로 돈다.

```
precondition (at ?r ?from) ──unification──▶ ?r=R1, ?from=HALL ──대입──▶ plan step (!MOVE R1 HALL OFFICE)
      ▲                                                                         │
      └──────────── state (at r1 office) ◀──── add list (at ?r ?to)에 대입 ─────┘
```

#### SymExpr로 표현하면 가능한 것

아래 다섯 가지는 모두 1.9의 학습 테스트로 직접 확인한다.

| 가능한 것 | 예 | 엔진에서 쓰는 곳 | C# 클래스로 표현했다면 | 확인 |
|---|---|---|---|---|
| 패턴 하나로 어떤 atom이든 맞춘다 | `(incubated ?plate ?temp)` ~ `(incubated plate1 37)` → `?PLATE=PLATE1, ?TEMP=37` | unification(2장), theorem prover(4장) | predicate마다 비교 코드를 따로 써야 한다 | 1.9.1 |
| 찾은 값을 끼우면 곧 plan step이 된다 | `(!move ?robot ?from ?to)` → `(!MOVE R1 HALL OFFICE)` | operator 적용(7장), method 분해(8장) | 동작마다 생성 코드가 필요하다 | 1.9.2 |
| 새 predicate를 코드 수정 없이 쓴다 | state에 `(sealed plate1)`을 바로 더한다 | state(3장) | 새 클래스를 만들고 다시 빌드해야 한다 | 1.9.3 |
| 프로그램이 domain을 읽고 고친다 | 빈 task list `()` → `(:ORDERED (:TASK !!INOP))`, variable 목록 뽑기 | `DomainParser`(6장) | 리플렉션이나 별도의 메타 모델이 필요하다 | 1.9.4 |
| 문법이 달라도 같은 domain이 된다 | JSON domain과 `.lisp` domain이 같은 operator가 된다 | 입력 방식 셋(10장) | 입력 형식마다 엔진과의 연결을 따로 만들어야 한다 | 1.9.5 |

실험실 장비로 바꿔 말하면 이렇다. `(incubated plate1 37)`, `(sealed plate1)` 같은 새 predicate를 domain 파일에 쓰기만 하면 된다. 엔진 코드는 한 줄도 바뀌지 않는다. 엔진이 아는 것은 "리스트의 첫 원소는 predicate, `?`는 variable"이라는 SHOP3의 일반 규칙뿐이고, 개별 predicate는 모르기 때문이다.

#### 프로젝트 차원의 이유

1. **입력 방식이 셋이어도 엔진은 하나다.** 컴파일러가 여러 언어를 하나의 중간 표현으로 모으듯, `.lisp`·빌더·JSON이 모두 SymExpr가 되어 같은 파서와 엔진을 지난다. 빌더 객체는 "텍스트 리더가 만들 SymExpr와 정확히 같은 것"을 들고 있고(`src/Shop3/Building/Dsl.cs`), JSON은 `src/Shop3/Json/JsonToSexpr.cs`가 바꾼다.
2. **Lisp 원본과 결과가 같아야 한다**([ADR-001](../adr/ADR-001-lisp-shop3-as-oracle.md)). Lisp 원본의 알고리즘은 모두 SymExpr 위에서 돈다. 같은 데이터 모양을 쓰면 Lisp 함수 하나를 C# 메서드 하나로 옮길 수 있고, symbol의 동일성, `1.5`가 `float`인 것, `Equal`과 `EqualP`의 구분 같은 미묘한 동작까지 똑같이 재현된다. 결과 plan도 `Prin1`로 찍어 글자 그대로 비교할 수 있다.

#### 대가

범용인 만큼 컴파일러가 잡아 주는 것이 적다. 엔진은 `object`를 주고받으므로 `(at r1)`처럼 term이 빠진 atom도 타입 오류 없이 들어간다. 그런 atom은 어떤 패턴과도 맞지 않아 "plan 없음"으로만 드러난다. 그래서 모양 검사를 앞단에서 한다. `DomainParser`(6장)가 `:operator`, `:method` 같은 문법을 검사하고, JSON 입력은 스키마 검사(`src/Shop3/Json/SchemaValidator.cs`)와 교차 검사(`src/Shop3/Json/CrossCheck.cs`: task의 인자 수가 정의와 맞는지 등)를 먼저 거친다. atom의 term 수는 어느 단계도 검사하지 않는다.

### 왜 엔진 안을 C# 타입으로 감싸지 않았나

층을 나눴다. 겉은 .NET 사용자가 쓰기 편하게, 속은 Lisp 원본과 똑같이 둔다.

| 층 | 형식 | 이유 |
|---|---|---|
| 바깥(API) | C# 빌더, JSON, `PlanResult` 레코드 | .NET에서 쓰기 편해야 한다 |
| 안쪽(엔진) | SymExpr (`object`) | domain 독립성, Lisp 원본과의 일치 |

엔진 안까지 `Atom`, `Task` 같은 C# 타입으로 바꾸면 Lisp 원본과 1:1로 대응시키기 어려워지고, 사소한 동작 차이가 plan 차이로 번진다.

## 코드 위치

| 개념 | C# | 비고 |
|---|---|---|
| symbol | `Symbol` (`src/Shop3/Syntax/Symbol.cs:10`) | 이름 하나에 객체 하나. 종류 판정 `IsVariable` 등(`:42`–`:45`) |
| 리스트 칸 | `Cons` (`src/Shop3/Syntax/Cons.cs:11`) | `Car`(첫 값), `Cdr`(나머지) |
| 리스트 도구 | `Lisp` (`Cons.cs:18`) | `List`, `Iterate`, `Length`, `IsList`, `Eql`/`Equal`/`EqualP`(`:81`–`:112`) |
| 분수 | `Ratio` (`src/Shop3/Syntax/Ratio.cs`) | Lisp의 `1/3` |
| 읽기 | `SExprReader.ReadAll`/`ReadOne` (`src/Shop3/Syntax/SExprReader.cs:41`, `:53`) | 텍스트 → 객체 |
| 읽은 위치 | `SourcePositions.TryGet` (`SExprReader.cs:26`) | 오류 메시지에 `파일:줄`을 붙일 때 쓴다 |
| 출력 | `SExprPrinter.Print`/`Prin1` (`src/Shop3/Syntax/SExprPrinter.cs:9`, `:20`) | 객체 → 텍스트 |

SHOP3 매뉴얼은 symbol의 종류를 "Symbols" 절에서 정의한다(`../shop3/docs/shop3-manual.texinfo:1084`). Lisp 원본에서 이를 가르는 함수는 `../shop3/unification/unify.lisp:83`의 `variablep`(`?`로 시작), `../shop3/decls.lisp:224`의 `primitivep`(`!`로 시작), `../shop3/planning-engine/task-reductions.lisp:467`의 `internal-operator-p`(`!!`로 시작)다.

## 단계별 실행

### 1.1 symbol은 이름 하나에 객체 하나다 — `Step1`

리더는 symbol 이름을 대문자로 바꾸고, 같은 이름이면 늘 같은 객체를 돌려준다(intern). 그래서 symbol 비교는 문자열 비교가 아니라 참조 비교(`ReferenceEquals`)로 끝난다. 엔진이 빠른 이유 중 하나다.

```csharp
Read("plate1")  // 같은 객체
Read("PLATE1")  // 같은 객체
Symbol.Of("Plate1")  // 같은 객체: Of는 리더처럼 대문자로 바꾼다
Symbol.Intern("plate1")  // 다른 객체: Intern은 이름을 그대로 쓴다
```

```
plate1 → PLATE1
```

C# 코드에서 symbol을 만들 때는 `Symbol.Of`를 쓴다. `Symbol.Intern("plate1")`이 만드는 소문자 symbol은 domain 텍스트로는 만들 수 없으므로, domain의 어떤 symbol과도 맞지 않는다.

### 1.2 symbol의 종류는 이름의 첫 글자로 정해진다 — `Step2`

이 절의 규칙은 `:`(keyword)를 빼면 SymExpr가 아니라 SHOP3의 규칙이다([층 구분](#symexpr의-문법과-shop3의-문법은-층이-다르다)). 리더에게 `?robot`은 이름이 `?ROBOT`인 symbol일 뿐이고, C#의 `Symbol`은 SHOP3가 그 이름을 어떻게 볼지 미리 알려 주는 속성을 함께 들고 있다.

```
?ROBOT         var=True  prim=False internal=False kw=False
?_             var=True  prim=False internal=False kw=False
!PICK          var=False prim=True  internal=False kw=False
!!CHECK        var=False prim=True  internal=True  kw=False
:ORDERED       var=False prim=False internal=False kw=True
MOVE-LABWARE   var=False prim=False internal=False kw=False
```

- `?`로 시작: variable symbol. unification(2장)이 값을 채운다. `?_`는 anonymous variable이다. 어떤 값과도 맞고, 같은 식 안의 `?_` 둘이 같은 값일 필요도 없다.
- `!`로 시작: primitive task symbol. 같은 이름의 operator가 수행하고, plan에 그대로 남는다.
- `!!`로 시작: internal operator. primitive task이기도 하다(`prim=True`). Lisp 원본은 plan을 줄여 보여 줄 때 이것을 뺀다(`../shop3/planning-engine/search.lisp:437` `shorter-plan`, `../shop3/io/output.lisp:164`). C# 엔진은 아직 `IsInternal`을 읽지 않는다. 엔진이 따로 다루는 것은 빈 task list를 채우는 `!!INOP`(`Symbol.ShopInop`) 하나뿐이다.
- `:`로 시작: keyword. `:ordered`, `:operator`, `:method`처럼 문법의 표지로 쓴다. `:ordered`와 `ordered`는 서로 다른 symbol이다.
- 나머지: constant symbol, predicate symbol, compound task symbol. predicate(`at`), constant(`r1`), compound task(`move-labware`)가 여기 속한다. 어느 것인지는 이름이 아니라 쓰인 자리가 정한다.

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
- `Cons`는 만든 뒤 바꾸지 않는다고 보고 쓴다. state와 task list를 여러 search 갈래가 공유해도 안전한 이유다.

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

`1.5`가 `double`이 아니라 `float`인 것이 눈여겨볼 점이다. plan의 cost 합계가 Lisp 원본과 소수점까지 같아야 하므로(ADR-001) Lisp의 타입을 그대로 따른다.

### 1.5 같음은 세 가지다 — `Step5`

| | `EQL` | `EQUAL` | `EQUALP` |
|---|---|---|---|
| 따로 읽은 `(at lw-1 p-1)` 두 개 | 거짓 | 참 | 참 |
| `(label "ab")`과 `(label "AB")` | 거짓 | 거짓 | 참 |
| `1`(long)과 `1.0`(float) | 거짓 | 거짓 | 참 |

- `Lisp.Eql`: 같은 객체, 또는 같은 타입의 같은 수. symbol 비교에 쓴다.
- `Lisp.Equal`: 구조가 같으면 참. state에 같은 atom이 있는지 보거나 지울 때의 기준이다(`src/Shop3/State/MixedState.cs:28`).
- `Lisp.EqualP`: 문자열 대소문자와 수의 타입까지 무시한다. state에 atom을 더할 때는 이 기준을 쓴다. `EQUALP`로 같은 atom이 이미 있으면 새로 넣지 않는다(`MixedState.cs:82`, Lisp `pushnew ... :test equalp`). 3장에서 다시 본다.

뒤로 갈수록 더 많은 것을 같다고 본다. 엔진 코드에서 어느 같음을 쓰는지가 Lisp 원본과 결과가 갈리는 지점이 될 수 있으므로, 코드를 읽을 때 이 셋을 구별한다.

### 1.6 따옴표는 평범한 리스트가 된다 — `Step6`

| 텍스트 | 읽은 결과 |
|---|---|
| `'x` | `(QUOTE X)` |
| `` `(a ,b) `` | `(BACKQUOTE (A (UNQUOTE B)))` |
| `#'<` | `(FUNCTION <)` |
| `shop-user::foo` | `FOO` (패키지 접두사는 버린다) |
| `|Foo|` | 이름이 `Foo`인 symbol (대소문자를 지킨다) |

리더는 이 표기들을 실행하지 않고 리스트로만 바꾼다. 뜻을 붙이는 것은 뒤의 `Evaluator`(5장, `eval`·`call` term)와 `DomainParser`(6장)다.

### 1.7 출력은 두 가지다 — `Step7`

```csharp
var form = Read("(:task deliver \"letter\" 1.5)");
SExprPrinter.Print(form)  // (TASK DELIVER letter 1.5)       사람이 읽는 출력 (Lisp princ)
SExprPrinter.Prin1(form)  // (:TASK DELIVER "letter" 1.5)    다시 읽을 수 있는 출력 (Lisp prin1)
```

`Print`는 keyword의 콜론과 문자열의 따옴표를 뺀다. plan을 사람에게 보여 줄 때 쓴다. `Prin1`은 다시 읽으면 같은 구조(`EQUAL`)가 되는 출력이다. 디버깅하거나 Lisp 원본과 결과를 비교할 때는 `Prin1`을 쓴다.

### 1.8 domain 파일은 통째로 데이터다 — `Step8`

`delivery.lisp`를 `ReadAll`로 읽으면 최상위 형식 세 개가 나온다. 아직 아무것도 "실행"되지 않았다. 리스트 세 개일 뿐이다.

```
최상위 형식 3개:
  (IN-PACKAGE SHOP-USER ...)
  (DEFDOMAIN DELIVERY ...)
  (DEFPROBLEM MORNING-MAIL ...)
첫 operator: (:OPERATOR (!MOVE ?ROBOT ?FROM ?TO) ((AT ?ROBOT ?FROM) (CONNECTED ?FROM ?TO)) ((AT ?ROBOT ?FROM)) ((AT ?ROBOT ?TO)))
위치: delivery.lisp:11
```

`(defdomain name (items ...))`의 세 번째 원소가 operator와 method의 리스트다. 리더는 읽은 리스트마다 파일과 줄을 기억해 두므로(`SourcePositions`), 6장의 `DomainParser`가 "어느 줄의 operator가 잘못됐다"고 알려 줄 수 있다.

### 1.9 SymExpr로 무엇이 가능한가 — `Step9a`~`Step9e`

[왜 SymExpr가 필요한가](#왜-symexpr가-필요한가)의 다섯 가지를 직접 돌려 본다. 뒤 장의 부품(unification, state, 파서)을 미리 빌려 쓴다. 지금은 "SymExpr라서 이런 일이 된다"는 것만 보고, 부품의 속은 각 장에서 연다.

#### 1.9.1 패턴 하나로 어떤 atom이든 맞춘다 — `Step9a`

```
(at ?robot ?room)        ~ (at r1 hall)          → ?ROBOT=R1, ?ROOM=HALL
(incubated ?plate ?temp) ~ (incubated plate1 37) → ?PLATE=PLATE1, ?TEMP=37
(at ?x ?x)               ~ (at r1 hall)          → 실패
```

`Unifier.Unify`(`src/Shop3/Unification/Unifier.cs:16`)는 `at`도 `incubated`도 모른다. 두 리스트를 원소끼리 나란히 맞대어, variable 쪽에는 상대의 값을 적고, constant끼리는 같은지만 본다. 세 번째 줄은 `?x`가 `R1`이면서 동시에 `HALL`일 수 없어서 실패한다. 2장에서 자세히 본다.

#### 1.9.2 찾은 값을 끼우면 곧 plan step이 된다 — `Step9b`

```
(!MOVE ?ROBOT ?FROM ?TO) + ?TO=OFFICE, ?ROBOT=R1, ?FROM=HALL
  → (!MOVE R1 HALL OFFICE)
```

precondition `((at ?robot ?from) (connected ?from ?to))`를 state에 맞춰 얻은 값을 operator의 head에 대입(`Substitution.Apply`, `src/Shop3/Planning/Substitution.cs`)하면, 그 결과가 그대로 plan의 한 걸음이다. SHOP3 매뉴얼은 plan을 "ground operator instance의 head와 cost를 늘어놓은 리스트"로 정의한다(`../shop3/docs/shop3-manual.texinfo:2247`). delete list와 add list도 같은 방법으로 대입해 만든다(7장).

#### 1.9.3 state는 어떤 atom이든 받는다 — `Step9c`

```
(incubated plate1 37)을 지우고 (sealed plate1)을 더함: predicate를 정의한 코드는 어디에도 없다
```

`MixedState`(`src/Shop3/State/MixedState.cs`)는 atom을 predicate(`INCUBATED`, `SEALED`)로 묶어 저장할 뿐이다. 실험실 domain에 새 predicate가 생겨도 domain 파일에 쓰기만 하면 된다.

#### 1.9.4 프로그램이 domain을 읽고 고친다 — `Step9d`

```
()                     → (:ORDERED (:TASK !!INOP))
((go-to ...) (!pick-up ...)) → (:ORDERED (:TASK GO-TO ?ROBOT ?FROM) (:TASK !PICK-UP ?ROBOT ?PKG ?FROM))
variable 목록: ?PKG ?FROM ?ROBOT
```

domain이 데이터이므로 파서는 그것을 읽어 다른 SymExpr로 다시 쓴다. `TaskNet.Normalize`(`src/Shop3/Parsing/TaskNet.cs:25`)는 method의 tail(task list)에 `:ordered`, `:task` 표지를 붙여 한 가지 모양으로 맞추고, 빈 task list는 아무 일도 하지 않는 internal operator `!!INOP`으로 채운다. `Unifier.Variables`는 식에 든 variable을 뽑는다. 6장의 `DomainParser`가 이런 변환을 모아 한다. domain을 C# 클래스로 짰다면 코드가 코드를 고치는 일이라 훨씬 어렵다.

#### 1.9.5 문법이 달라도 같은 domain이 된다 — `Step9e`

같은 배달 domain을 JSON(`samples/GettingStarted/delivery.domain.json`)과 `.lisp`(`../docs/getting-started/delivery.lisp`)로 쓴 것을 비교한다.

```
텍스트 단계
  JSON  → (:OPERATOR (!MOVE ?ROBOT ?FROM ?TO) ((AT ?ROBOT ?FROM) (CONNECTED ?FROM ?TO)) ((AT ?ROBOT ?FROM)) ((AT ?ROBOT ?TO)) 1.0)
  .lisp → (:OPERATOR (!MOVE ?ROBOT ?FROM ?TO) ((AT ?ROBOT ?FROM) (CONNECTED ?FROM ?TO)) ((AT ?ROBOT ?FROM)) ((AT ?ROBOT ?TO)))
해석 단계 (Head, Precondition, Delete, Add, Cost)
  !DROP     같음 (Cost 1.0)
  !PICK-UP  같음 (Cost 1.0)
  !MOVE     같음 (Cost 1.0)
  !!INOP    같음 (Cost 0)
```

텍스트 단계에서는 method 셋이 글자까지 같고, operator는 JSON 쪽이 기본 cost `1.0`을 적어 둔 것만 다르다. 파서가 기본 cost를 채우는 해석 단계에서는 `OperatorDef`의 다섯 속성(head, precondition, delete list, add list, cost)이 모두 같아진다. `!!INOP`은 파서가 모든 domain에 넣어 두는 internal operator다(1.9.4의 빈 task list가 이것을 부른다). 두 입력이 같은 SymExpr가 되므로 같은 plan이 나온다.

### 1.10 SymExpr로 맞아도 SHOP3로는 틀릴 수 있다 — `Step10`

[층 구분](#symexpr의-문법과-shop3의-문법은-층이-다르다)을 직접 확인한다. 리더는 괄호 짝만 맞으면 무엇이든 읽고, SHOP3 규칙은 domain으로 해석할 때 처음 검사된다.

```
읽힘: (AT ?R HALL)
읽힘: (HELLO (WORLD 1 2) "text")
읽힘: (:OPERATOR (!MOVE ?R))
SHOP3 해석: mal-formed operator (:OPERATOR (!MOVE ?R)) in process-operator
```

첫 줄은 SHOP3로도 맞는 logical atom이다. 둘째 줄은 planning과 아무 상관이 없지만 똑같이 읽힌다. 셋째 줄은 operator에 precondition, delete list, add list가 빠졌는데도 SymExpr로는 문제가 없다. 이것을 `(defdomain …)` 안에 넣어 `Shop3Library.LoadText`로 해석하면 `DomainParser`가 `DomainParseException`을 낸다. 오류 문구는 Lisp 원본의 `process-operator` 오류와 같다.

## 바꿔 보기

테스트 파일을 고쳐서 돌려 보고, 예상과 같은지 확인한다.

1. `Step2`에 `Read("?ROBOT")`를 더해 `Read("?robot")`과 같은 객체인지 확인한다. `Read("|?robot|")`는 어떤가? variable인가?
2. `Step3`의 `(a . b)`를 `(a b . c)`로 바꾸면 `Lisp.Length`는 무엇을 하는가? (`Cons.cs:33`의 `Iterate`를 읽고 먼저 예상한다.)
3. `Step4`에 `Read("1.5e0")`, `Read("1.0")`, `Read("-3")`을 더해 타입을 찍어 본다.
4. `Step5`에서 `Lisp.Eql(1L, 1L)`과 `Lisp.Eql(1.5f, 1.5)`(float와 double)를 확인한다.
5. `Step8`에서 `items`를 모두 `Prin1`로 찍어 보고, method(`:method`) 하나를 골라 head, precondition, tail이 리스트의 몇 번째 원소인지 짚어 본다. 6장에서 파서가 바로 이 위치를 읽는다.
6. `Step9a`에 `(at ?robot hall)` ~ `(at r1 office)`를 더해 결과를 예상하고 확인한다. `(at ?r ?x)` ~ `(at r1 hall extra)`는 어떤가?
7. `Step9c`에 실험실 domain의 atom `(on-deck plate1 slot-3)`을 더하고, `Step9a`처럼 `(on-deck ?p ?slot)` 패턴으로 맞춰 본다. 엔진 코드를 고칠 일이 있었는가?

## 정리

- domain 텍스트는 `Symbol`, `Cons`, 수, 문자열로 된 리스트가 된다. 이것이 엔진의 유일한 데이터 모양이다.
- symbol은 이름당 객체 하나여서 참조로 비교한다. 종류(variable, primitive task, keyword)는 이름의 첫 글자가 정한다. keyword를 빼면 이 구분은 SHOP3의 규칙이다.
- SymExpr는 트리를 적는 문법일 뿐 논리식도 아니다. variable, logical atom, logical expression, axiom(논리)과 task, operator, method, domain, problem, plan(planning)은 모두 SHOP3가 그 위에 정한 개념이다. 리더는 괄호 짝만 검사하고, SHOP3 규칙은 파서가 검사한다(1.10).
- 같음은 `Eql` ⊂ `Equal` ⊂ `EqualP` 세 단계다.
- 리더는 아무것도 실행하지 않는다. 뜻은 뒤 장의 부품이 붙인다.
- SymExpr는 planner가 해석하는 공용 데이터 구조다. 모양은 SymExpr가 정하고, 뜻은 그것이 담긴 속성(initial state, precondition, add list, task list 등)이 정한다. SymExpr 자신의 term이나 variable은 뜻을 정하지 않는다.
- SymExpr라서 패턴 하나로 어떤 atom이든 맞추고, 찾은 값을 끼워 plan step을 만들고, 새 predicate를 코드 수정 없이 쓰고, 프로그램이 domain을 고치고, 문법이 다른 입력을 같은 domain으로 모을 수 있다(1.9).
- 세 입력이 SymExpr로 모이고 엔진은 SymExpr만 다룬다. domain 독립성과 Lisp 원본과의 일치를 위해서다. C# 타입은 바깥 층(빌더, JSON, `PlanResult`)에만 있다.

## 다음 장

[2장 **unification**](02-unification.md): variable이 든 SymExpr `(at ?robot ?from)`과 atom `(at r1 hall)`을 맞춰 `?robot = R1, ?from = HALL`을 얻는 과정. theorem prover와 method 선택이 모두 이 연산 위에 서 있다.
