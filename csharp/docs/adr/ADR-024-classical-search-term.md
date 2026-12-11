# ADR-024: goal task 안의 탐색은 "고전 탐색(classical search)"이라고 부른다 — APPROVED

- 날짜: 2026-12-11

## Context

goal task를 action만으로 푸는 부분(grounding + GBFS + h_FF, ADR-023)을 문서는 지금까지 "고전 해결기"라고 불렀다. "해결기"는 그것이 무엇을 하는지 드러내지 않는다.

대안으로 "forward search algorithm"을 검토했다. 하지만 SHOP3 자체도 task를 실행 순서대로 분해하며 state를 앞으로 진행시키는 forward search다(교과서는 SHOP을 forward decomposition 계열로 분류한다). 그래서 이 이름으로는 바깥 HTN 탐색과 구분되지 않는다. 둘의 차이는 진행 방향이 아니라, task 없이 state 공간만 탐색한다는 점이다.

사용자는 코드 이름 `ClassicalGoalSearch`, 폴더 `Shop3.Hybrid/Classical/`과 맞는 "고전 탐색(classical search)"으로 정했다.

## Constraint

- 한국어로 쓴 문서와 코드 주석에서 이 부분을 "고전 탐색"이라고 쓴다. "해결기", "고전 해결기", "solver"라고 쓰지 않는다.
- 문서에서 처음 나올 때는 `고전 탐색(classical search)`처럼 영어 이름을 한 번 덧붙인다. 설명하는 문서(`docs/hybrid.md` 5장)에서는 "action만으로 하는 forward state-space search(GBFS + h_FF)"라고 정의한다.
- "forward search"만 따로 쓰지 않는다. SHOP3의 HTN 탐색과 구분되지 않는다. 대신 "고전 탐색"이나 "forward state-space search"라고 쓴다.
- 영어로 쓴 코드 주석과 오류 메시지에서는 "classical search"라고 쓴다. "classical solver"라고 쓰지 않는다.
- 코드 식별자(`ClassicalSolverException`, `SolverState`, `GoalTaskReducer.Solver` 등)는 바꾸지 않는다. 바꾸려면 별도의 ADR로 정한다.
- SUPERSEDED된 ADR(ADR-018, ADR-019, ADR-022)과 `docs/superpowers/`의 설계 문서·계획은 기록용이므로 고치지 않는다.

## Code references

- `docs/hybrid.md` 5장 — 이 용어를 정의하는 곳
- `docs/adr/ADR-023-action-schema-goal-tasks.md` — 이 용어로 goal task 규칙을 적은 곳
- `src/Shop3.Hybrid/Classical/ClassicalGoalSearch.cs` — 고전 탐색의 진입점. 이름의 근거
- `src/Shop3/Parsing/PddlAction.cs`, `src/Shop3.Hybrid/Classical/Grounder.cs`, `src/Shop3.Hybrid/Classical/GoalTest.cs` — "classical search"를 쓰는 오류 메시지

## Consequences

- 코드 이름과 문서 용어가 같아서 문서에서 코드로 찾아가기 쉽다.
- 내부 식별자에는 아직 `Solver`가 남아 있다. 독자는 `ClassicalSolverException`, `SolverState`가 고전 탐색의 일부임을 알아야 한다.
- 오류 메시지 문구가 바뀌었다. 메시지의 "classical solver"를 문자열로 비교하던 호출자가 있으면 고쳐야 한다.
