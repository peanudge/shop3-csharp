# ADR-021: goal task의 정의 — 지금 state에서 `g`가 증명될 때까지 정제하는 task이고, `g`는 부분 조건이다 — APPROVED

- 날짜: 2026-12-09
- 관련: [ADR-023](ADR-023-action-schema-goal-tasks.md)(goal task 처리 규칙; [ADR-018](ADR-018-goal-tasks-only-in-hybrid.md)을 대체), [ADR-019](ADR-019-hybrid-search-guidance.md)(탐색 안내)

## Context

goal task `(:goal g)`를 "literal 조합으로 적은 state 스냅샷에 도달하는 것"으로 이해하기 쉽다. 이 이해는 두 군데가 틀린다.

- `g`는 state 전체가 아니다. `g`에 나오지 않는 fact는 무엇이든 상관없다. 그래서 `g`를 만족하는 state는 보통 여럿이다.
- `g`는 literal의 조합보다 넓다. 달성 여부는 method precondition과 같은 prover로 증명하므로, prover가 받는 식(`and`·`or`·`not`, axiom, 변수)을 모두 쓸 수 있다.

ADR-018은 처리 규칙을 정했지만 "goal task가 무엇인가"를 한 문장으로 정하지 않았다. 사용자는 다음 정의를 승인했다: **goal task는 지금 state에서 `g`가 증명될 때까지 action과 goal method로 정제하는 task이고, `g`는 state 전체가 아닌 부분 조건이다.**

## Constraint

- goal task `(:goal g)`는 "지금 state에서 `g`가 증명될 때까지 action과 goal method로 정제하는 task"로 다룬다. 코드, 테스트, 문서는 이 정의를 따른다.
- `g`는 부분 조건으로 다룬다. `g`를 목표 state의 스냅샷으로 다루지 않는다(예: `g`에 없는 fact가 참이거나 거짓이라는 이유로 달성을 거부하거나, state 전체를 `g`와 비교하는 것).
  - 대신 달성 여부는 `Prover.FindSatisfiers(g, state, …)`에 답이 하나라도 있는지로만 판단한다.
- `g`는 prover가 증명하는 식이면 무엇이든 받는다. goal task를 위한 별도 문법(literal 목록만 받는 형식 등)을 만들지 않는다.
  - 대신 prover에 논리 연산자를 더하면 goal task에도 그대로 쓰인다(완화 규칙은 ADR-019를 따른다).
- `g`의 변수는 존재 조건으로 다룬다. `g`를 만족하는 satisfier마다 backtrack 지점이 되고, 고른 binding은 뒤따르는 task로 넘어간다.
- goal task의 "달성"은 그 task가 끝나는 시점에 `g`가 참이라는 뜻이다. 계획이 끝났을 때 `g`가 참이어야 한다는 뜻이 아니다. 뒤에 남은 task가 `g`를 깨뜨려도 막지 않는다.
  - 대신 계획 끝까지 `g`가 참이어야 하면, 사용자가 goal task를 task network 끝에 두거나 protection을 쓴다.
- 탐색 범위는 HTN이 정한다. 정제는 `HybridOptions.MaxStepsPerGoal`번까지 하고, 지금 경로에서 이미 지나간 state로는 돌아가지 않는다(ADR-018).

## Code references

- `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs:74` — 달성 판단: `FindSatisfiers`, satisfier마다 후보 하나(규칙 1)
- `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs:99` — goal method로 정제하고 `(:goal g)`를 다시 건다(규칙 2)
- `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs:115` — 고전 해결기의 계획(선언된 action)으로 정제하고 `(:goal g)`를 다시 건다(ADR-023 규칙 3~4)
- `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs:91,96` — 지나간 state 거부, `MaxStepsPerGoal` 상한
- `src/Shop3.Hybrid/Goals/GoalPursuit.cs` — 한 goal의 정제 횟수와 방문한 state
- `src/Shop3.Hybrid/Building/HybridDsl.cs:10` — `HybridDsl.Goal(cond)`: `g`는 precondition과 같은 `Cond`

## Consequences

- goal task를 "precondition이 참이 될 때까지 분해를 이어 가는 task"로 이해하면 되므로, 기존 SHOP3의 precondition 지식을 그대로 쓸 수 있다.
- `g`가 부분 조건이라 목표 state가 여럿이고, 그중 어느 것에 먼저 닿을지는 탐색 순서(`ActionOrdering`)에 따라 달라진다.
- "계획 끝까지 유지되는 목표"는 goal task만으로 표현되지 않는다. 필요하면 task network 배치나 protection으로 따로 표현해야 한다.
