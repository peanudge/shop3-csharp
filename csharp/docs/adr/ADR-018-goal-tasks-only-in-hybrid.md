# ADR-018: goal task는 HybridShop3Library만 푼다 (켜고 끄는 옵션 없음) — SUPERSEDED by ADR-023

- 날짜: 2026-12-09
- 대체: [ADR-017](ADR-017-hybrid-goal-tasks.md)
- 대체됨: [ADR-023](ADR-023-action-schema-goal-tasks.md) — 규칙 3·4(action 후보)는 action만 쓰는 고전 해결기로 바뀌었다. 아직 유효한 결정(`HybridShop3Library`만 goal task를 푼다, 켜고 끄는 옵션 없음, `Shop3Library`는 goal task를 거부)은 ADR-023이 다시 적는다.

## Context

ADR-017은 APL 5장의 goal task `(:goal g)`를 별도 프로젝트 `Shop3.Hybrid`로 더하고, `HybridOptions.Enabled`(기본 `false`)로 켜게 했다. 꺼져 있으면 `(:goal g)`는 이름이 `:GOAL`인 보통 compound task였다(Lisp 원본과 같다).

써 보니 이 스위치는 지켜 주는 것이 없었다. "꺼 두면 무엇이 달라지나?"를 따져 보면:

- problem에 goal task가 없으면, 켜든 끄든 결과가 같다. reducer는 `:GOAL` task에만 개입한다.
- problem에 goal task가 있으면, 끄는 순간 사실상 풀리지 않는다. goal method는 hybrid를 위해서만 정의하는 것이라, 보통 method로 한 번 분해하고 목표가 참이 됐는지 확인하지 않고 끝내는 동작은 쓸모가 없다. `:GOAL` method가 하나도 없으면 원인을 알려 주지 않는 `No method definition for task :GOAL` 오류가 났다.

"기존 시스템에 영향이 없게"라는 의도는 플래그가 아니라 어느 라이브러리를 쓰느냐로 이미 지켜진다. 그래서 사용자는 `Enabled`를 없애고, hybrid가 아니면 goal task를 지원하지 않는 구조를 골랐다.

고려한 대안:

- `Enabled`를 두고, 꺼진 상태에서 `(:goal …)`이 보이면 미리 훑어서 예외를 낸다: 의미 없는 스위치가 남는다.
- 지금대로 두고 문서만 보강한다: "켜는 것을 잊은" 함정이 남는다.

나머지 결정(별도 프로젝트와 코어 확장 지점, APL 규칙 1~5, `and`를 나누지 않음, `(:goal g)` 표기, trail, 호출마다 reducer)은 ADR-017과 같고, 이 ADR이 그대로 이어받는다.

## Constraint

- goal task `(:goal g)`는 `HybridShop3Library.FindPlans`만 푼다. 켜고 끄는 옵션(`HybridOptions.Enabled` 같은 것)을 두지 않는다.
  - 대신 hybrid를 원하지 않으면 `Shop3Library`를 쓴다. `HybridShop3Library.FindPlans`의 `hybrid` 인자를 빼면 기본 `HybridOptions`로 푼다.
  - problem에 goal task가 없으면 `HybridShop3Library.FindPlans`는 `Shop3Library.FindPlans`와 같은 결과를 낸다.
- `Shop3Library.FindPlans`는 goal task를 계획하지 않는다. `:GOAL` task를 맡은 reducer 없이 goal task를 꺼내면 `ShopPlanningException`("Goal task … needs HybridShop3Library …")을 던진다. 도메인에 `:GOAL` method가 있어도 마찬가지다.
  - 대신 파싱과 빌드는 goal task와 goal method를 그대로 받는다. 같은 domain을 두 라이브러리가 함께 쓰기 때문이다. 거부는 계획할 때만 한다.
  - 이것은 Lisp 원본과의 의도적 차이다(ADR-001). Lisp 원본은 `(:goal …)`을 보통 compound task로 분해한다. goal task가 없는 problem은 계속 Lisp 원본과 같아야 한다.
- goal task의 처리 규칙은 `src/Shop3.Hybrid`에만 둔다. hybrid 로직을 `src/Shop3`에 넣지 않는다.
  - 대신 코어에는 `ITaskReducer` 확장 지점(`PlanOptions.TaskReducer`와 `Planner`의 분기 하나), 빌더가 파서처럼 키워드 이름의 method head를 받게 한 것(`DomainBuilder.AddMethod`), 위의 goal task 거부(`Planner`의 `:GOAL` 이름 확인 하나)만 둔다. 코어는 `Shop3.Hybrid`를 참조하지 않는다. 코어를 더 고쳐야 하면 새 ADR을 쓴다.
- goal task는 APL 5장 TOHTN의 정의를 따른다. 설계 문서의 규칙 1~5(이미 참이면 끝, 정제 뒤 목표를 다시 건다, goal method 다음 action, 적용 가능한 action 전부가 후보, `and`를 나누지 않음)는 이 ADR의 결정이다. 책 본문과 다르면 새 ADR로 책을 따르도록 고친다.
- `and` 목표를 자동으로 나누지 않는다. 대신 사용자가 goal task를 나눠 쓰거나 `and` 전체를 head로 하는 goal method를 쓴다. goal method의 head, action 후보, 휴리스틱은 `g` 전체를 기준으로 판단한다.
- goal task 표기는 `(:goal g)`다. task 이름은 키워드 `:GOAL`이다. `achieve` 같은 다른 이름이나 이름을 바꾸는 옵션을 만들지 않는다. 대신 goal task는 항상 `(:goal g)`로 쓴다. C# 빌더에서는 `HybridDsl.Goal(cond)`로 만든다.
- hybrid 결과는 Lisp 원본 비교(ADR-001)의 대상으로 삼지 않는다.
  - 대신 기대값은 손으로 따진 값과 "계획을 적용한 마지막 state가 목표를 만족하는가" 검사로 정한다.
- state는 ADR-010대로 trail로만 되돌린다. reducer는 state를 복사하거나 보관하지 않는다.
  - 대신 action을 시험 적용할 때는 그 자리에서 `Tag()`를 받고, 후보를 내기 **전에** `RetractTo`로 되돌린다. 실제 적용은 Planner의 기존 primitive 경로가 한다.
- 정적 가변 상태를 두지 않는다(ADR-007). 대신 reducer와 pursuit 상태는 `FindPlans` 호출마다 새로 만든다.

## Code references

- `src/Shop3/Planning/Planner.cs:43` — `GoalTaskName`(`:GOAL`)
- `src/Shop3/Planning/Planner.cs:334` — reducer가 맡지 않은 goal task를 거부한다
- `src/Shop3/Planning/Planner.cs:326` — 확장 지점 분기: reducer가 맡은 task 이름이면 후보를 차례로 적용한다
- `src/Shop3/Planning/TaskReducer.cs` — `ITaskReducer`, `TaskReductionCandidate`, `TaskReductionContext`
- `src/Shop3/Planning/PlanOptions.cs:50` — `internal ITaskReducer? TaskReducer`
- `src/Shop3/Building/DomainBuilder.cs:116` — `AddMethod`: 키워드 이름의 method head를 받는다(파서와 같게)
- `src/Shop3.Hybrid/HybridShop3Library.cs` — 스위치 없는 진입점. 호출마다 reducer를 만든다
- `src/Shop3.Hybrid/HybridOptions.cs` — `ActionOrdering`, `MaxStepsPerGoal`, `Operators`
- `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs` — 규칙 1~5의 구현
- `tests/Shop3.Tests/Planning/GoalTaskRejectedTests.cs` — `Shop3Library`의 goal task 거부
- `tests/Shop3.Hybrid.Tests/LibraryTests.cs` — `Shop3Library`는 거부, `HybridShop3Library`는 풂, goal task 없으면 같은 결과
- `docs/hybrid.md` — 사용 안내서
- Lisp 원본: `shop3/decls.lisp:483` — `(methods domain task-name)`: method가 없는 task 이름은 오류. Lisp 원본은 `:GOAL`도 이 경로로 간다

## Consequences

- "hybrid를 켜는 것을 잊어서" 원인 모를 `No method definition`이나 no plan이 나는 일이 없다. `Shop3Library`로 goal task를 풀면 무엇이 필요한지 알려 주는 오류가 난다.
- 공개 API가 하나 줄었다(`HybridOptions.Enabled`). 이를 쓰던 코드는 그 줄을 지우면 된다.
- `:GOAL` method가 있는 `.lisp` 파일은 Lisp 원본과 C# `Shop3Library`의 결과가 다르다(Lisp는 분해, C#은 오류). goal task가 없는 파일은 그대로 같다. Lisp 원본 비교 테스트에는 goal task가 없다.
- 코어가 `:GOAL`이라는 이름 하나를 안다. 처리 규칙은 여전히 `Shop3.Hybrid`에만 있다.
- 나머지 결과(도달할 수 없는 목표의 지수적 비용, 최단 계획 보장 없음, `and` 간섭은 사용자가 설계)는 ADR-017과 같다.
