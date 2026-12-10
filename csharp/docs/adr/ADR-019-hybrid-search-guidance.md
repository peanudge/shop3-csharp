# ADR-019: goal task 탐색은 깊이 우선 그대로 두고, 완화 분석으로 가지치기와 순서만 더한다 — SUPERSEDED by ADR-022

- 날짜: 2026-12-09
- 설계: [2026-12-09-hybrid-search-guidance-design.md](../superpowers/specs/2026-12-09-hybrid-search-guidance-design.md)

## Context

goal task의 action 탐색은 깊이 우선이고, action 후보를 정의 순서나 `GoalCount`로 시도한다. 그래서 도달할 수 없는 목표는 "계획 없음"을 증명하는 데 (action 수)^`MaxStepsPerGoal`만큼 걸릴 수 있고(전등 5개에서 이미 수 초 넘게 걸렸다), 도달할 수 있는 목표도 상관없는 action부터 시도한다.

고전 계획의 GBFS를 쓰면 빠르지만, 상태를 복사해 보관해야 하고(ADR-010과 충돌), 계획 하나만 내므로 backtrack·`Which.All`·`OptimizeCost`와 잘 맞지 않으며, 책의 TO-HTN 알고리즘과도 다르다. 사용자는 두 선택지 중 다음을 골랐다: **깊이 우선과 trail은 그대로 두고, GBFS가 쓰는 정보(delete relaxation)만 가져온다.**

고려한 대안:

- goal task 안쪽에 GBFS 해결기를 둔다: 위의 충돌 때문에 고르지 않았다. 이 ADR로 풀리지 않는 domain이 나오면 새 ADR로 다시 검토한다.
- 실패 기억(memo, "이 state에서 남은 단계 n으로는 실패"): 처음 계획에 있었지만 뺐다. 실패는 state만이 아니라 지금 경로의 방문 집합(고리 검사), 뒤에 남은 task, `OptimizeCost`의 bound, protection에도 달려 있어서, 기억해 두면 다른 경로에 있는 계획을 놓친다.

## Constraint

- goal task 탐색은 깊이 우선과 trail(ADR-010)로 한다. 안쪽에 다른 탐색(GBFS, BFS)을 두지 않는다.
  - 대신 탐색을 돕는 정보는 완화 분석(`RelaxedAnalysis`)으로 얻어 **후보를 내지 않을지**(가지치기)와 **후보의 순서**(`ActionOrdering`)에만 쓴다.
- 완화 분석은 자기 `MixedState`를 새로 만들어 쓴다. 탐색 state는 읽기만 하고 바꾸지 않는다.
- 완화 분석은 domain의 **모든** operator를 쓴다. `!!` internal operator와 `HybridOptions.Operators`에 없는 operator도 포함한다. goal method와 다른 task가 이들을 쓸 수 있기 때문이다.
- 완화한 식은 원래 식보다 항상 같거나 더 잘 참이 되어야 한다(과대 근사). 이렇게 만들 수 없는 경우를 만나면 "도달 불가"를 증명으로 쓰지 않는다.
  - 대상: `setof`·`bagof`, 비단조 axiom 본문, ground가 아닌 add 효과, 상한(층 64개, 새 atom 10,000개).
  - 새 논리 연산자를 prover에 더하면 `RelaxedAnalysis.Relax`와 `NonMonotone`에도 그 연산자의 완화 규칙을 정한다.
- 가지치기(`HybridOptions.PruneUnreachableGoals`, 기본 `true`)는 완화 분석이 도달 불가를 **증명**할 때만 한다. 찾는 계획을 바꾸지 않는다. 걸리는 시간만 바꾼다.
  - 대신 추정치(h_FF)만으로는 자르지 않는다.
- `ActionOrdering`의 기본값은 `DefinitionOrder`로 둔다. `RelaxedPlan`(h_FF)은 사용자가 고를 때만 쓴다.
- 실패 기억(memo)을 두지 않는다. 대신 state만으로 정해지는 완화 분석 결과만 (state, `g`)로 캐시한다. 캐시는 `FindPlans` 호출마다 새로 만든다(ADR-007).
- 코어(`src/Shop3`)는 이 ADR로 바꾸지 않는다. 예외는 `Shop3.Hybrid.Tests`에 대한 `InternalsVisibleTo` 한 줄이다(완화 분석 단위 테스트가 `TheoremProver`를 만든다).
  - 완화 분석이 드러낸 prover의 제곱 비용은 [ADR-020](ADR-020-linear-shop-union.md)이 코어에서 고쳤다.

## Code references

- `src/Shop3.Hybrid/Heuristics/RelaxedAnalysis.cs` — 완화 규칙(`Relax`), 단조성 검사(`IsMonotone`), 고정점, h_FF 추출
- `src/Shop3.Hybrid/Heuristics/RelaxedEstimates.cs` — (state, `g`) 캐시
- `src/Shop3.Hybrid/Heuristics/RelaxedPlan.cs` — `ActionOrdering.RelaxedPlan`
- `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs:71` — 가지치기
- `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs:142` — `Prepare`: 첫 goal task에서 분석과 순서를 만든다
- `src/Shop3.Hybrid/HybridOptions.cs:44` — `PruneUnreachableGoals`
- `src/Shop3/Shop3.csproj:13` — `InternalsVisibleTo Shop3.Hybrid.Tests`
- `tests/Shop3.Hybrid.Tests/RelaxedAnalysisTests.cs`, `PruningTests.cs`, `OrderingTests.cs`

## Consequences

- 완화로도 닿지 않는 목표(어떤 operator도 만들지 않는 fact가 필요한 목표)는 바로 "계획 없음"으로 끝난다. getting-started 샘플의 `Unreachable(8)`이 2초 시간 초과에서 1 ms 안팎으로 줄었다.
- 완화로는 닿지만 실제로는 닿지 않는 목표(delete 때문에 막히는 목표)는 여전히 오래 걸릴 수 있다. `TimeLimit`과 `MaxStepsPerGoal`은 계속 필요하다.
- goal task를 정제할 때마다 완화 분석을 한 번 한다(캐시에 없으면). operator와 fact가 아주 많은 domain에서는 이 비용이 이득보다 클 수 있다. 그때는 `PruneUnreachableGoals = false`로 끈다.
- 답이 아주 많은 precondition(예: 서로 다른 두 object의 모든 쌍)도 [ADR-020](ADR-020-linear-shop-union.md) 뒤로는 한 층이 수백 ms 안이다. 그 전에는 수 초에서 수십 초였고, 그동안 `TimeLimit`이 반응하지 않았다.
- 사용자 정의 함수(`call`, `eval`)가 부수 효과를 내거나 state를 읽으면 완화 분석의 전제가 깨진다. 그런 domain은 가지치기를 끈다.
