# ADR-012: 엔진은 domain 지식을 SymExpr로 다루고, C# 타입은 바깥 층에만 둔다 — APPROVED

- 날짜: 2026-12-06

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

검토한 대안은 엔진 안까지 `Atom`, `Task`, `Precondition` 같은 C# 타입으로 감싸는 것이었다. API는 깔끔해지지만 Lisp 원본과 1:1로 대응시키기 어려워지고, 동작 차이가 plan 차이로 번질 위험이 커서 택하지 않았다. 대신 층을 나눈다. 겉은 .NET에서 쓰기 편하게, 속은 Lisp 원본과 똑같이 둔다.

| 층 | 형식 | 이유 |
|---|---|---|
| 바깥(API) | C# 빌더, JSON, `PlanResult` 레코드 | .NET에서 쓰기 편해야 한다 |
| 안쪽(엔진) | SymExpr (`object`) | domain 독립성, Lisp 원본과의 일치 |

## Constraint

- 모든 입력(`.lisp` 텍스트, C# 빌더, JSON)은 SymExpr로 바꾼 뒤 `DomainParser`/`ProblemParser`로 해석한다. 입력 방식마다 해석 경로를 따로 만들지 않는다.
- 엔진(`src/Shop3/Unification`, `State`, `Proving`, `Evaluation`, `Planning`)은 atom, precondition, task, binding 값, plan step을 SymExpr(`Symbol`, `Cons`, 수, 문자열)로 주고받는다. 이것들을 감싸는 C# 타입(`Atom`, `Task` 등)이나 domain별 타입(`Robot` 등)을 엔진에 넣지 않는다.
  - 대신 편의 타입은 바깥 층(`src/Shop3/Building`, `src/Shop3/Json`, `PlanResult`/`PlanStep`)에 두고, 그 층에서 SymExpr로 바꾼다.
- 모델 레코드(`OperatorDef`, `MethodDef`, `Problem` 등)는 SymExpr에 역할 이름만 붙인다. 필드의 내용은 SymExpr(`object`)로 둔다.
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
- `docs/tutorial/01-symexpr.md` — "SymExpr의 역할" 절
- Lisp 원본: `shop3/io/input.lisp:680` `defdomain` (Common Lisp 리더가 읽은 SymExpr를 그대로 해석)

## Consequences

- 새 입력 방식을 더할 때 SymExpr로 바꾸는 변환기만 만들면 된다. 파서와 엔진은 그대로 쓴다.
- Lisp 원본의 함수를 C#으로 옮기거나 두 구현의 결과를 비교하기 쉽다.
- 엔진 코드는 `object`를 주고받아 컴파일러의 타입 검사를 덜 받는다. 잘못된 모양의 SymExpr는 실행 중에야 드러난다. 그래서 모양 검사는 `DomainParser`와 JSON 스키마 검사(`src/Shop3/Json/SchemaValidator.cs`)에서 먼저 한다.
- 엔진 안의 값을 읽으려면 SymExpr를 알아야 한다. 튜토리얼 1장이 그 입문이다.
