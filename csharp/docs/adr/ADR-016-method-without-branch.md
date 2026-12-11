# ADR-016: 분기가 하나인 메서드는 `Branch` 없이 `Method(head, pre, subtasks)`로 쓴다 — APPROVED

- 날짜: 2026-12-07

## Context

이 결정이 답하는 질문은 "조건과 하위작업이 한 벌뿐인 메서드를 빌더로 쓸 때, `Branch(...)`로 감싸야 하나?"이다.

빌더의 `Method(head, params MethodBranchSpec[])`는 조건과 하위작업을 `Branch(...)`로만 받았다. 그래서 분기가 하나인 메서드도 `Method(head, Branch(pre, subtasks))`로 써야 했다.

분기가 하나인 메서드는 흔하다. 책(Ghallab·Nau·Traverso, *Acting, Planning, and Learning* 5장)은 상황별로 메서드를 따로 둔다(`m1-uncover`, `m2-uncover`). 학습용 예제(`samples/GettingStarted`의 light 도메인)도 이 방식으로 쓰면서 `Branch` 감싸기가 군더더기가 되었다.

SHOP3 원본 문법은 이미 `(:method [id] head pre subtasks)`를 허용한다. 따라서 이 결정은 엔진이나 해석기를 바꾸지 않고, 빌더 표기만 더한다.

## Constraint

- 분기가 하나인 메서드는 `Method(head, precondition, subtasks...)` 또는 `Method(id, head, precondition, subtasks...)`로 쓸 수 있다. 이 호출은 `(:method [id] head pre subtasks)`와 같은 SymExpr를 만든다. 새 해석 경로를 만들지 않는다(ADR-012).
- 조건이 없는 메서드는 `Method(head, Always)`로 쓴다. 조건 인자를 생략하는 `Method(head, params TaskExpr[])` 오버로드는 만들지 않는다.
  - 그런 오버로드가 있으면 `Method(head)`가 기존 `Method(head, params MethodBranchSpec[])`와 모호해진다.
- 순서대로 시도하는 분기("앞 분기가 안 될 때만 뒤 분기")가 필요하면 지금처럼 `Method(head, Branch(..), Branch(..))`로 쓴다.
  - 같은 task에 메서드를 여럿 두는 것으로 대신하지 않는다. 메서드끼리는 동등한 후보라서, 뒤 메서드가 앞 메서드와 함께 후보가 되고 다른 계획이 나올 수 있다.
  - 메서드를 여럿으로 나눌 때는 배타 조건을 precondition에 직접 쓴다(예: `Not(Fact("off", light))`).
- 이 차이는 이 오버로드를 소개하는 문서와 예제에 함께 적는다.

## Code references

- `src/Shop3/Building/DomainBuilder.cs`: `Method(TaskExpr, Cond, TaskExpr[])`, `Method(string, TaskExpr, Cond, TaskExpr[])`
- `tests/Shop3.Tests/Building/BuilderTests.cs`:
  - `Method_WithoutBranch_EqualsParsedDomain`: `.lisp` 텍스트와 같은 도메인이 되는지 확인
  - `Method_WithoutBranch_SameTask_MethodsAreAlternatives`
- `samples/GettingStarted/Examples/LightsExample.cs`: light 도메인 예시
- `docs/getting-started.md`: 빌더 대응표의 한 줄
- Lisp 원본: `shop3/io/input.lisp`, `(:method [name] head pre tasks ...)` 해석

## Consequences

- 분기가 하나인 메서드와 책 방식(상황별 메서드)을 짧게 쓸 수 있다.
- 공개 API가 넓어진다. 오버로드가 둘 늘었고, 기존 호출은 그대로 컴파일된다.
- 분기 대신 메서드를 여럿 쓰면 탐색 결과(특히 `Which.All`)가 달라질 수 있다. 이 위험은 문서로만 막는다.
  - 확인 결과: light 도메인에서 조건 없는 `done` 메서드를 쓰면 계획이 2개에서 5개로 늘었다.
