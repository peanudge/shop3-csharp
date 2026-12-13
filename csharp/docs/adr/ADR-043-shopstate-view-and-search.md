# ADR-043: reducer의 상태 view와 고전 탐색의 시작점도 `ShopState`로 한다 — APPROVED

- 날짜: 2026-12-12
- 일부 대체됨(amended by): [ADR-044](ADR-044-search-progress-and-states-reached.md)가 `Stats`(`ClassicalSearchStats`)를 읽기 전용으로 공개하고 도달한 상태 수로 한도를 거는 `PlansWithProgress`를 더한다. 그 범위에서는 ADR-044를 따른다. 내부 타입을 받는 `Plans`는 그대로 `internal`이다.
- 관련: [ADR-010](ADR-010-state-journal-backtracking.md)(journal), [ADR-025](ADR-025-htn-engine-performance-settled.md), [ADR-027](ADR-027-lifted-classical-search.md), [ADR-039](ADR-039-applicable-actions.md)(답의 순서), [ADR-042](ADR-042-public-state-api.md), 근거 이슈 [#45](https://github.com/peanudge/shop3-csharp/issues/45)

## Context

ADR-042는 엔진 밖에서 상태를 묻고 바꾸는 일을 `ShopState` 하나로 하게 했다. 그래도 임베드한 쪽(SLAB shop3-lwr)이 내부 타입에 닿아야 하는 곳이 둘 남았다.

1. **goal task의 상태.** reducer(`ITaskReducer`)는 분해 중에 계획기의 지금 상태를 묻고 탐색한다. 지금은 `TaskReductionContext.State`(`MixedState`)와 `.Prover`(`TheoremProver`)를 직접 쓴다. `ShopState`의 생성자는 atom 목록으로 새 `MixedState`를 만들기 때문에, 계획기의 상태 위에 씌우려면 복사해야 한다.
2. **고전 탐색의 시작점.** `ClassicalGoalSearch.Plans`는 `TheoremProver`와 `MixedState`를 받는다. `ShopState`는 둘을 감추고, `ClassicalGoalSearch`와 `ClassicalLimits`는 `internal`이다.

두 경우 모두 atom 순서를 지켜야 한다. prover와 고전 탐색은 atom이 들어온 순서로 답한다(ADR-039). `Atoms()`로 상태를 다시 만들면 순서가 바뀔 수 있다.

또 `RetractTo`에 오래된(stale) tag를 주면 `MixedState`는 아무 일도 하지 않거나, 그 뒤에 한 다른 변경을 말없이 되돌린다(ADR-010). 공개 API에서 가장 하기 쉬운 실수다.

고려한 대안:

- **`ShopState`에 `internal` 접근자만 둔다:** `Shop3.Hybrid`는 쓸 수 있지만, 임베드한 쪽은 여전히 `InternalsVisibleTo`가 필요하다.
- **`ITaskReducer`와 `TaskReductionContext`를 공개로 바꾼다:** 후보(`TaskReductionCandidate`)와 문맥이 `Substitution`을 담는다. 공개하면 ADR-025의 구조가 공개 계약이 되고, ADR-042의 "내부 타입을 내보내지 않는다"를 어긴다. 그래서 하지 않는다.
- **view를 복사본으로 만든다:** 단계마다 상태를 복사하게 되고(ADR-010, ADR-041), 순서가 바뀔 수 있다.

## Constraint

- reducer가 계획기의 상태를 묻고 바꿀 때는 `TaskReductionContext.View`(`ShopState`)를 쓴다. 새 reducer 코드에서 `State`와 `Prover`를 직접 쓰지 않는다. 대신 `View`의 `Holds`, `Satisfiers`, `TryApply`, `Tag`, `RetractTo`, `ApplicableActions`, `FluentAtoms`를 쓴다.
  - `View`는 계획기의 `MixedState`와 `TheoremProver` 자체를 감싼다. 복사하지 않고, `Atoms()`로 상태를 다시 만들지 않는다.
  - `View`의 `TryApply`는 그 task까지 경로의 protection을 지킨다. `View`로 바꾼 것은 계획기의 상태를 바꾼 것이다. 후보를 `yield`하기 전에 `RetractTo`로 되돌린다(`ITaskReducer.Reduce`의 규칙).
- `View`는 reducer의 코드가 그 task를 위해 실행되는 동안에만 쓴다. 곧 `Reduce` 호출 안과, 후보 enumerator의 `MoveNext`와 `Dispose` 안이다. 그 밖에서 쓰면 `InvalidOperationException`을 던진다.
  - 계획기(`Planner.SeekPlansNonprimitive`)는 `foreach` 대신 enumerator를 직접 돌리며, reducer 코드 둘레에서만 `StateViewLease.Active`를 켠다. 후보 아래의 탐색이 도는 동안과 분해가 끝난 뒤에는 꺼 둔다.
- 고전 탐색을 `ShopState`에서 시작할 때는 공개 `ClassicalGoalSearch.Plans(ShopState state, object goal, int maxDepth, Action? checkLimits = null)`를 쓴다. 이 메서드는 내부 `Plans(prover, state, …)`를 그 상태의 prover와 `MixedState`로 부르기만 한다. 같은 계산을 따로 두지 않는다.
  - `ClassicalGoalSearch`(생성자 둘, `HasActions`, 이 `Plans`)와 `ClassicalLimits`를 공개로 둔다. 내부 타입을 받는 `Plans`와 `Stats`는 `internal`로 둔다.
  - view에서 시작한 탐색은 계획을 하나 꺼낼 때마다 view를 쓸 수 있는지 확인한다.
- `ShopState.RetractTo`는 그 `ShopState`의 `Tag()`가 준 tag 중 아직 유효한 것만 받는다. 그 tag보다 앞으로 되돌린 적이 있거나 `Tag()`가 준 적이 없는 tag는 `ArgumentException`을 던진다. 내부 `MixedState.RetractTo`의 동작은 바꾸지 않는다.
- prover, unifier, `Substitution`(ADR-025), `MixedState`, 답의 순서, 고전 탐색의 결과를 바꾸지 않는다.
- `ITaskReducer`, `TaskReductionContext`, `TaskReductionCandidate`는 `internal`로 둔다. reducer를 공개하려면 `Substitution` 없이 후보를 나타내는 방법을 새 ADR로 정한다.

## Code references

- `src/Shop3/ShopState.cs` — view 생성자, `StateViewLease`, `EnsureUsable`, `internal` 접근자 `MixedState`와 `Prover`, stale tag 검사.
- `src/Shop3/Planning/TaskReducer.cs` — `TaskReductionContext.View`, `Protections`, `Lease`.
- `src/Shop3/Planning/Planner.cs` — `SeekPlansNonprimitive`의 reducer 루프.
- `src/Shop3.Hybrid/Classical/ClassicalGoalSearch.cs` — `Plans(ShopState, …)`.
- `tests/Shop3.Tests/Planning/ReducerStateViewTests.cs` — view가 복사가 아니고 같은 순서로 답한다, protection, callback 밖에서 쓰면 예외.
- `tests/Shop3.Hybrid.Tests/Classical/ShopStateSearchTests.cs` — `ShopState`와 view에서 시작한 탐색이 내부 경로와 같은 계획을 낸다.
- `tests/Shop3.Scenarios/ClassicalSearchScenarios.cs`, `ShopStateScenarios.cs` — 공개 API만으로 탐색하고, stale tag는 예외.

## Consequences

- 임베드한 쪽은 상태를 묻고, 바꾸고, 탐색하는 일을 모두 `ShopState`로 한다. 고전 탐색에는 `InternalsVisibleTo`가 필요 없다.
- reducer 자체(`ITaskReducer`)를 구현하려면 아직 `InternalsVisibleTo`가 필요하다. 이 ADR은 그 안의 상태 일만 `ShopState`로 옮긴다.
- 고전 탐색의 통계(`Stats`: 단계별 시간, 도달 검사 결과, projection 크기)는 공개하지 않는다(ADR-007). 이것이 필요한 쪽은 아직 내부에 닿는다.
- `ClassicalGoalSearch`와 `ClassicalLimits`가 공개 계약이 된다. 생성자, `Plans`의 의미, 한도 이름을 바꾸면 공개 API가 깨진다.
- 분해마다 문맥에 필드 몇 개가 더 붙는다. view는 처음 쓸 때만 만든다.
- `ShopState`는 준 tag를 목록으로 들고 있다. 길이는 journal 길이를 넘지 않는다.
