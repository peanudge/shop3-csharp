# ADR-012: 엔진은 domain 지식을 SymExpr로 다루고, C# 타입은 바깥 층에만 둔다 — APPROVED

- 날짜: 2026-12-06 (2026-12-07: 검토한 대안과 판단 1·2·3 보강)

## Context

SymExpr(Symbolic Expression, 용어는 ADR-011)는 이 프로젝트의 공용 데이터 형식이다. 이미 코드는 이 구조로 되어 있다. 이 ADR은 그 구조를 지켜야 할 결정으로 기록한다.

```
.lisp 텍스트 ─┐
C# 빌더 ──────┼─▶ SymExpr ─▶ DomainParser ─▶ 엔진(unification·theorem prover·search) ─▶ plan(SymExpr) ─▶ 텍스트 / JSON
JSON ─────────┘
```

SymExpr 자체에는 뜻이 없다. 뜻은 어느 속성에 담겼는가로 정해진다. `(:operator head precondition delete-list add-list cost)`는 위치로 인자를 넘기는 생성자 호출과 같고, 파서가 각 인자를 `OperatorDef(Head, Precondition, Delete, Add, Cost)`의 속성으로 옮긴다. 같은 `(at r1 hall)`이 `Problem.State`(initial state)에 담기면 사실, `OperatorDef.Precondition`(precondition)에 담기면 질문, `OperatorDef.Add`(add list)에 담기면 변경, `Problem.Tasks`(task list)에 담기면 수행할 task다. SymExpr 자신의 term(`r1`, `hall`)이나 variable(`?x`, 아직 모르는 값)은 뜻을 정하지 않는다. **모양은 SymExpr가 정하고, 뜻은 담긴 속성이 정한다.**

엔진이 SymExpr를 다뤄야 하는 이유는 셋이다.

1. **domain 독립성.** SHOP3는 domain 독립 planner라서 엔진이 `Robot`, `Plate` 같은 domain 개념을 알 수 없다. 어떤 domain의 atom이든 담는 범용 형식이 필요하다. unification, state 저장, method 분해(task reduction)가 모두 이 범용성에 기대어 리스트의 모양만 보고 동작한다.
2. **입력 방식이 셋이어도 엔진은 하나.** `.lisp`, C# 빌더, JSON이 같은 SymExpr로 모여 같은 파서와 엔진을 지난다. 그래서 입력 방식이 달라도 같은 plan이 나온다(ADR-008).
3. **Lisp 원본과의 일치(ADR-001).** Lisp 원본의 알고리즘은 SymExpr 위에서 돈다. 같은 데이터 모양을 쓰면 Lisp 함수를 C# 메서드로 1:1 옮길 수 있다. symbol의 동일성, 수의 타입(`1.5`는 `float`), `Equal`과 `EqualP`의 구분 같은 미묘한 동작도 그대로 재현된다. 결과 plan을 `Prin1`로 찍어 글자 그대로 비교할 수도 있다.

### 검토한 대안: `DomainParser`에서 구체적인 C# 타입으로 바꾸기

모델 레코드의 필드가 `object`라서, 파서가 SymExpr를 `LogicalAtom`, `And`, `Or`, `Forall`, `TaskAtom`, `TaskList` 같은 C# 타입으로 바꾸고 엔진이 그 타입을 다루자는 대안을 검토했다(2026-12-07). API가 깔끔해지고 컴파일러가 잘못된 모양을 잡아 주지만, 아래 두 판단과 위의 3번(Lisp 원본과의 일치) 때문에 택하지 않았다.

**판단 1. 엔진의 연산은 객체지향(클래스 계층)보다 패턴 매칭에 맞다.**

엔진이 하는 일은 대부분 식의 종류와 상관없이 트리 전체에 똑같이 적용되는 연산이다.

| 연산 | C# | Lisp 원본 |
|---|---|---|
| unification | `Unifier.Unify` (`src/Shop3/Unification/Unifier.cs:16`) | `shop3/unification/unify.lisp` |
| variable 이름 바꾸기 | `Unifier.Standardize` (`Unifier.cs:80`) | `standardize` (`unify.lisp:383`) |
| 대입 | `Substitution.Apply` (`src/Shop3/Planning/Substitution.cs:40`) | |
| variable 뽑기 | `Unifier.Variables` | |
| 같음 비교 | `Lisp.Eql`/`Equal`/`EqualP` (`src/Shop3/Syntax/Cons.cs:81`) | `eql`/`equal`/`equalp` |
| 출력 | `SExprPrinter` | `prin1`/`princ` |

데이터의 종류는 symbol, `Cons`, 수, 문자열 넷으로 적고 고정되어 있는데, 그 위의 연산은 많고 계속 늘어난다. 이 모양에서는 연산마다 `switch`로 종류를 나누는 함수 하나를 두는 편이 단순하다. `Standardize`는 `Cons`와 variable 두 경우만 다루는 20줄짜리 재귀 함수다(`Unifier.cs:86`). 반대로 식의 종류마다 클래스를 두면, 연산 하나를 더할 때마다 모든 클래스에 메서드를 구현하거나 Visitor를 늘려야 한다. 데이터 종류가 적고 연산이 많으면 함수와 패턴 매칭이, 데이터 종류가 많고 연산이 적으면 클래스 계층이 유리하다(expression problem). 이 엔진은 앞의 경우다.

logical expression의 종류를 가르는 곳도 클래스가 아니라 **첫 symbol**이다. theorem prover는 goal의 첫 symbol이 `AND`, `OR`, `NOT`, `IMPLY`, `FORALL`, `EXISTS`, `SETOF`, `BAGOF`, `ASSIGN` 등 중 무엇인지를 참조 비교로 보고 처리를 나눈다(`src/Shop3/Proving/TheoremProver.cs:198`). Lisp 원본도 같다. connective는 symbol에 붙인 메서드로 확장된다(`def-logical-keyword`, `shop3/theorem-prover/theorem-prover.lisp:266`, `logical-keywordp`는 `(eql 'name)`으로 symbol을 구별한다). 그래서 같은 모양이 symbol에 따라 connective가 되기도 하고 predicate가 되기도 한다. 예를 들어 domain에 쓴 `SHOP-FORALL`은 SBCL에서 일반 predicate로 취급된다(`TheoremProver.cs:206`). 클래스로 바꾸면 이 규칙을 변환 단계에서 따로 재현해야 하고, 하나라도 어긋나면 plan이 달라진다.

**판단 2. 파서에서 변환을 끝낼 수 없는 경우가 있다.**

- **tail은 실행 중에 만들어질 수 있다.** Lisp 원본의 `process-method`는 tail을 `(quote …)`, backquote, `(simple-backquote …)` 중 하나로 감싸 두고(`shop3/io/input.lisp:405`–`:413`), method를 적용할 때 binding을 대입한 **뒤에** 평가한다. backquote나 `call`이 든 tail은 이 평가에서 비로소 task list가 정해진다(`shop3/decls.lisp:207` `quotify`). 원본의 주석도 이유를 그렇게 적는다: "you can write code to *call a function* at task expansion time to generate (part of) the task network on the fly"(`input.lisp:396`). C#도 같다: `TaskNet.EvaluationKind`가 감싼 종류를 가르고(`src/Shop3/Parsing/TaskNet.cs:41`), `TaskReduction.EvaluateTaskNet`이 실행 중에 평가한다(`src/Shop3/Planning/TaskReduction.cs:357`, `:378`). 파싱 시점에는 그 task list가 아직 없으므로 파서가 `TaskList` 타입으로 미리 바꿔 둘 수 없다. 타입 모델을 쓰려면 실행 중에도 SymExpr를 타입으로 바꾸는 두 번째 변환 경로가 필요하다.
- **term은 닫힌 타입이 아니다.** SHOP3의 term에는 list term(임의의 리스트), eval term, call term(Lisp 식)이 들어가고(`shop3/docs/shop3-manual.texinfo:1147`), variable에는 리스트도 묶인다. 타입 모델을 만들어도 맨 아래에는 "아무 SymExpr나 담는 칸"이 남는다. 그 칸 안에서는 타입이 주는 이점이 없다.

### 검토한 대안: 겉의 결과만 테스트로 맞추고 안은 객체지향으로 새로 설계하기

겉의 동작을 Lisp 원본과 비교하는 테스트로 검증하고, 엔진 안은 C# 방식으로 자유롭게 설계하자는 대안도 검토했다(2026-12-07). 일반적으로는 좋은 원칙이지만 이 저장소에서는 택하지 않았다.

**판단 3. 이 저장소의 목표는 Lisp SHOP3의 포팅이다.** 사용자가 "Lisp로 만들어진 SHOP3를 포팅하는 것이 목표이니 그대로 유지한다"고 결정했다. 근거는 다음과 같다.

- **겉의 결과가 안의 순서에 묶여 있다.** 결과는 "처음 찾은 plan"이고, 그것은 state에서 atom을 꺼내는 순서(나중에 들어간 predicate가 먼저, 같은 predicate 안에서는 최근 atom이 먼저: `src/Shop3/State/MixedState.cs:8`, `:195`)와 바인딩 셀 공유, 중첩 cut 같은 내부 동작(ADR-006)에 따라 달라진다. 안을 새로 설계해도 이것들을 그대로 재현해야 하므로 설계의 자유가 작다.
- **테스트는 표본이다.** Lisp 원본과 비교하는 fixture(`tests/fixtures`) 밖의 domain에서 결과가 갈리면, 구조가 같을 때는 Lisp 함수와 C# 메서드를 하나씩 대조해 원인을 찾을 수 있다. 설계가 다르면 그 대조가 불가능하다.
- **planning 구조는 이미 C# 클래스다.** `Planner`, `PlanTree`, `MixedState`, `ProtectionList`, `TheoremProver`, `Evaluator`, `Substitution`/`BindingCell`이 클래스로 되어 있다. SymExpr로 남긴 것은 domain 지식의 표현(atom, precondition, task)뿐이다.

목표가 "Lisp 원본과 같은 plan"에서 "올바른 plan"(VAL 검증기로 검사)으로 바뀌면 이 판단을 다시 한다. 그때는 ADR-001과 이 ADR을 함께 대체하는 새 ADR을 쓴다.

판단 1과 2 때문에, 타입 모델을 만들면 SymExpr 위의 연산을 없애지 못한 채 변환 경로와 클래스 계층만 하나 더 생긴다. 대신 층을 나눈다. 겉은 .NET에서 쓰기 편하게, 속은 Lisp 원본과 똑같이 둔다.

| 층 | 형식 | 이유 |
|---|---|---|
| 바깥(API) | C# 빌더, JSON, `PlanResult` 레코드 | .NET에서 쓰기 편해야 한다 |
| 안쪽(엔진) | SymExpr (`object`) | domain 독립성, Lisp 원본과의 일치 |

`object` 때문에 타입 검사가 약한 문제는 엔진을 바꾸지 않고 다음 순서로 줄인다. ②와 ③은 지금 하지 않으며, 조건이 생기면 새 ADR로 결정한다.

| 안 | 내용 | 다시 검토할 조건 |
|---|---|---|
| ① 파서 검사 보강 | term 수, 정의되지 않은 predicate 같은 모양 오류를 `DomainParser`에서 검사한다 | 잘못된 domain이 "plan 없음"으로만 드러나는 일이 문제가 될 때 |
| ② `object` 대신 전용 타입 | 예: `readonly struct SymExpr`로 감싸 Lisp 데이터만 들어가게 한다. 연산은 그대로 패턴 매칭이다 | 엔진 코드에서 아무 C# 객체가 섞이는 실수가 실제로 생길 때. 2026-12-07 검토 결과와 다시 검토할 조건은 ADR-015 |
| ③ precondition만 타입 트리로 컴파일 | 파서가 precondition을 `LogicalExpr` 트리로 바꾸고 theorem prover가 실행한다 | theorem prover의 성능이 병목으로 측정될 때. 판단 1의 symbol 규칙 재현이 전제다 |

## Constraint

- 모든 입력(`.lisp` 텍스트, C# 빌더, JSON)은 SymExpr로 바꾼 뒤 `DomainParser`/`ProblemParser`로 해석한다. 입력 방식마다 해석 경로를 따로 만들지 않는다.
- 엔진(`src/Shop3/Unification`, `State`, `Proving`, `Evaluation`, `Planning`)은 atom, precondition, task, binding 값, plan step을 SymExpr(`Symbol`, `Cons`, 수, 문자열)로 주고받는다. 이것들을 감싸는 C# 타입(`Atom`, `Task` 등)이나 domain별 타입(`Robot` 등)을 엔진에 넣지 않는다.
  - 대신 편의 타입은 바깥 층(`src/Shop3/Building`, `src/Shop3/Json`, `PlanResult`/`PlanStep`)에 두고, 그 층에서 SymExpr로 바꾼다.
- 모델 레코드(`OperatorDef`, `MethodDef`, `Problem` 등)는 SymExpr에 역할 이름만 붙인다. 필드의 내용은 SymExpr(`object`)로 둔다. `DomainParser`에서 식을 `LogicalAtom`, `TaskList` 같은 C# 타입으로 바꾸지 않는다.
  - 대신 SHOP3 문법 검사는 `DomainParser`/`ProblemParser`에 더하고, 통과한 식은 SymExpr 그대로 레코드에 담는다.
- 엔진에 SymExpr 연산을 더할 때는 `Symbol`, `Cons`, 수, 문자열을 `switch`로 나누는 함수로 쓴다(예: `Unifier.Standardize`, `src/Shop3/Unification/Unifier.cs:80`). 식의 종류별 클래스 계층이나 Visitor를 만들지 않는다.
- logical expression과 task list의 종류는 첫 symbol을 참조 비교해서 가른다. Lisp 원본이 그 symbol을 어떻게 취급하는지(connective인가 predicate인가)를 그대로 따른다(`src/Shop3/Proving/TheoremProver.cs:198`).
- SymExpr의 같음은 Lisp 원본이 그 자리에서 쓰는 비교(`Lisp.Eql`, `Lisp.Equal`, `Lisp.EqualP`)로 판단한다. C#의 `==`나 `object.Equals`로 대신하지 않는다.
- SymExpr를 넘겨준 뒤에는 그 `Cons`를 고치지 않는다. 바꿔야 하면 새 리스트를 만든다(`Lisp.List`, `src/Shop3/Syntax/Cons.cs`의 주석).

## Code references

- `src/Shop3/Syntax/` — SymExpr를 표현하는 타입(`Symbol`, `Cons`, `Ratio`)과 읽기·출력(`SExprReader`, `SExprPrinter`)
- `src/Shop3/Model/Definitions.cs`, `src/Shop3/Model/Problem.cs` — 역할 이름만 붙이고 내용은 `object`인 레코드
- `src/Shop3/Building/Dsl.cs` — 빌더 객체가 "텍스트 리더가 만들 SymExpr와 정확히 같은 것"을 들고 있음
- `src/Shop3/Json/JsonToSexpr.cs` — JSON을 SymExpr로 바꾸는 곳
- `src/Shop3/Unification/Unifier.cs:16` — `Unify(object a, object b)`: 리스트의 모양만 보고 맞추는 범용 연산
- `src/Shop3/State/MixedState.cs` — atom을 SymExpr로 저장하고 `Equal`/`EqualP`로 비교
- `src/Shop3/Planning/PlanResult.cs` — `PlanStep(object Action, object Cost)`: 결과도 SymExpr
- `src/Shop3/Unification/Unifier.cs:80` — `Standardize`: 패턴 매칭으로 쓴 트리 연산의 예(판단 1)
- `src/Shop3/Proving/TheoremProver.cs:198`–`:213` — 첫 symbol로 logical expression의 종류를 가르는 곳(판단 1)
- `src/Shop3/Parsing/TaskNet.cs:41`, `src/Shop3/Planning/TaskReduction.cs:378` — 실행 중에 평가되는 tail(판단 2)
- Lisp 원본: `shop3/theorem-prover/theorem-prover.lisp:266` `def-logical-keyword`, `shop3/io/input.lisp:405` tail 감싸기, `shop3/decls.lisp:207` `quotify`
- `docs/tutorial/01-symexpr.md` — "SymExpr의 역할" 절
- Lisp 원본: `shop3/io/input.lisp:680` `defdomain` (Common Lisp 리더가 읽은 SymExpr를 그대로 해석)

## Consequences

- 새 입력 방식을 더할 때 SymExpr로 바꾸는 변환기만 만들면 된다. 파서와 엔진은 그대로 쓴다.
- Lisp 원본의 함수를 C#으로 옮기거나 두 구현의 결과를 비교하기 쉽다.
- 엔진 코드는 `object`를 주고받아 컴파일러의 타입 검사를 덜 받는다. 잘못된 모양의 SymExpr는 실행 중에야 드러난다. 그래서 모양 검사는 `DomainParser`와 JSON 스키마 검사(`src/Shop3/Json/SchemaValidator.cs`)에서 먼저 한다.
- 엔진 안의 값을 읽으려면 SymExpr를 알아야 한다. 튜토리얼 1장이 그 입문이다.
