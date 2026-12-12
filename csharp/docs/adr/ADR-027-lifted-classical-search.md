# ADR-027: 고전 탐색은 grounding하지 않는다. successor는 지금 state에서 lifted로 만들고, h_FF는 목표 projection 위에서 계산한다 — APPROVED

- 날짜: 2026-12-11
- 대체: [ADR-023](ADR-023-action-schema-goal-tasks.md)의 "ADR-022에서 이어받는 고전 탐색 결정" 중 **grounding**, **고전 탐색 state**, **GBFS의 후보 순서**, **h_FF**, **취소와 시간** 항목과, "grounding할 수 없을 때"의 크기 상한(`ClassicalLimits`) 항목. 나머지 ADR-023의 결정은 그대로 유효하다.
- 일부 대체됨: [ADR-030](ADR-030-cost-based-join-order.md)이 아래 **join 순서**, **후보 순서**, projection의 literal 순서를 비용 기반 순서로 바꾼다. 그 항목은 ADR-030을 따른다.
- 일부 대체됨: [ADR-033](ADR-033-indexed-join-for-successors.md)이 successor의 양의 literal을 prover 대신 인자 색인 join으로 찾게 한다.
- 일부 대체: [ADR-035](ADR-035-fallback-leaves-for-null-h.md)가 h가 ∞인 state를 대체 잎으로 다시 잰다. [ADR-036](ADR-036-helpful-actions-dual-queue.md)이 open list를 둘로 나눈다. [ADR-037](ADR-037-achiever-bindings-true-at-start.md)(PROPOSED)이 achiever의 binding을 시작 state에서 참인 것으로 좁힌다.
- 관련: [ADR-021](ADR-021-goal-task-definition.md)(goal task의 정의), [ADR-024](ADR-024-classical-search-term.md)(용어), [ADR-025](ADR-025-htn-engine-performance-settled.md)(HTN 엔진 성능 확정, 고전 탐색은 범위 밖), [ADR-026](ADR-026-builder-types.md)(type atom을 precondition 앞에 둔다), 근거 이슈 [#21](https://github.com/peanudge/shop3-csharp/issues/21)

## Context

지금 고전 탐색(ADR-023)은 탐색 전에 domain 전체를 grounding한다. 지금 state에서 delete를 무시한 고정점을 구하고, 그 고정점의 모든 satisfier를 ground action으로 만든다. 그런 다음 GBFS는 노드마다 ground action 전체를 훑고, 새 자식마다 ground action 전체 위에서 h_FF를 계산한다.

객체가 많고 목표가 작은 domain에서는 이 구조가 무너진다. 랙 R개(랙마다 slot 96개), workbench 2개, action 3개로 만든 합성 랙 실험실에서 tube 2개를 옮기는 목표로 쟀다.

| 랙 / tube | ground action | grounding | h_FF 1회 | GBFS 시간 중 h_FF 비율 |
|---|---|---|---|---|
| 2 / 24 | 18,444 | 0.4 s | 0.13 ms | 96% |
| 4 / 48 | 73,768 | 3.7 s | 1.4 ms | 95% |
| 8 / 96 | 295,056 | 42 s | 7.5 ms | 97% |

- **근본 원인:** delete를 무시하면 모든 tube가 모든 slot에 갈 수 있다. 그래서 ground action 수(N)는 목표가 아니라 객체 수의 곱(tube × slot × workbench)으로 커진다. 목표에 나오는 tube는 2개뿐이다.
- grounding의 고정점은 매 pass마다 모든 satisfier를 다시 증명한다(4랙에서 9 pass). 그래서 grounding 시간은 N의 약 10배가 된다.
- h_FF는 부를 때마다 N 전체를 고정점까지 퍼뜨리고, 목표에 닿아도 멈추지 않는다. 노드마다 전체를 훑는 비용은 2~4%에 그쳤다.
- 8랙부터는 ground action이 `ClassicalLimits`(200,000개)를 넘어 계획하지 못한다.

고려한 대안은 다음과 같다.

- **목표에서 거꾸로 관련성 분석을 해서 grounding을 줄인다:** 이 domain에서는 거의 줄지 않는다. `slot-free`를 거꾸로 따라가면 모든 tube가 다시 끌려온다. 관련 없다고 잘라낸 action이 실제로 필요하면 "open list를 다 썼으면 닿을 수 없다"(ADR-023 규칙 3)가 깨진다.
- **목표에 나온 객체만 남긴다:** 건전하지 않다. 길을 막은 객체를 치워야 하는 문제에서 틀린 "계획 없음"을 낸다.
- **semi-naive grounding과 h_FF 조기 종료:** 의미가 바뀌지 않지만 N은 그대로다. 8랙에서 ground action 30만 개를 만드는 비용이 남는다.
- **h_FF를 지연 평가한다(부모의 h로 넣는다):** 측정해 보니 더 느렸다. 펼친 노드가 14개에서 497개로 늘었다.
- **lifted successor + 목표 projection h_FF (채택):** 시제품(2026-12-11)으로 같은 랙 실험실에서 쟀다.

| 랙 / tube / 목표 tube | 시제품 | 지금 해결기 |
|---|---|---|
| 4 / 48 / 2 | 41 ms, 8단계 | 4.4 s, 10단계 |
| 4 / 48 / 6 | 442 ms, 16단계 | 7.1 s, 18단계 |
| 8 / 96 / 10 | 394 ms, 24단계 | 42초 뒤 `ClassicalLimits` 예외 |
| 16 / 192 / 4 | 431 ms, 12단계 | 90초 시간 초과 |

projection은 14~46개 action이었고, h_FF 1회는 0.04~0.3 ms였다. 기존 hybrid 테스트 225개 중 217개가 통과했다. 실패한 8개는 동작이 아니라 지금 구조를 전제로 한 계약이다. 이 ADR이 아래에서 그 계약을 다시 정한다.

시제품이 드러낸 한계도 있다.

- **작은 domain에서는 느려진다.** 배달 예제 (6,12)에서 63 ms가 241 ms가 되었다(약 3.8배). 원인은 두 가지다. ADR-026이 type atom을 precondition 앞에 두므로 prover가 type 조합부터 나열하고, 자식마다 state 전체를 복사한다.
- **안내 문제는 풀지 못한다.** 배달 예제 (16,32)는 지금 해결기도 시제품도 30초 안에 풀지 못한다. 수백 단계 계획을 h가 이끌지 못하는 것이고, 이 ADR의 범위 밖이다.
- **h가 ∞가 되지 않는다.** 그래서 닿을 수 없는 목표를 빨리 알아내지 못한다.

구현 뒤 실측(2026-12-11, Release, 웜업 뒤 중앙값): 배달 (6,12) 24.3 ms, 70단계(지금 해결기 10 ms, 84단계). 랙 8/96/2는 92 ms, 8단계(지금 해결기는 40.7초 뒤 `ClassicalLimits` 예외), 4/48/6은 34 ms, 16/192/4는 167 ms. 자세한 값은 `docs/evaluation/benchmark.md`의 "lifted 고전 탐색 (ADR-027)"에 있다.

## Constraint

### successor

- 고전 탐색은 action을 미리 grounding하지 않는다. 대신 노드를 펼칠 때 action마다 지금 state에서 precondition의 satisfier를 모두 구하고, satisfier마다 ground head를 만든다.
- satisfier는 precondition을 DNF로 바꾼 뒤 연언마다 구한다. 연언의 양의 literal을 **join 순서**로 늘어놓은 식을 증명한다.
  - **(ADR-030이 대체)** join 순서: 동적 atom이 먼저, 그다음 인자가 둘 이상인 정적 atom, 마지막으로 인자가 하나인 정적 atom(type atom과 정적 axiom)이다. 같은 묶음 안에서는 원래 순서를 지킨다.
  - DNF의 양의 literal은 `or`와 `exists`가 이미 풀린 atom이다. 부정 literal과 `forall`은 satisfier를 구할 때 쓰지 않는다. `OperatorApplication.Apply`가 원래 precondition 전체로 다시 확인한다.
  - 후보 순서에서 연언은 DNF 순서를 따른다.
  - domain에 적힌 precondition과 ADR-026의 type atom 위치는 바꾸지 않는다. join 순서는 고전 탐색이 satisfier를 구할 때만 쓴다.
- ground head마다 그 적용은 `OperatorApplication.Apply`로 만든다. 고전 탐색만의 effect 계산을 따로 두지 않는다. 그래서 고전 탐색의 다음 state는 Planner가 같은 action을 같은 state에서 적용한 결과와 언제나 같다.
- 같은 노드에서 같은 ground head는 한 번만 후보로 둔다.
- **(ADR-030이 대체: join 순서는 ADR-030의 순서)** 후보 순서는 action 정의 순서, 그다음 join 순서로 구한 satisfier 순서다. 결과는 결정적이다. 후보 순서가 바뀌어 계획이 지금과 달라지는 것은 허용한다. 대신 테스트의 기대값은 "계획을 적용한 마지막 state가 목표를 만족하는가"와 계획 길이로 정한다(ADR-023).

### 목표 판정과 고전 탐색 state

- 목표 state 판정은 prover로 `g`를 그 state에서 증명하는 것이다. GOAL-HOLDS(ADR-023 규칙 1)와 같은 판정이다.
- 고전 탐색 state는 동적 atom의 집합이다. 정적 atom은 탐색 시작 때 한 번 모아 두고 모든 노드가 함께 쓴다. state의 같음은 동적 atom 집합의 같음이다.
- 탐색 state(`MixedState`)는 읽기만 한다(ADR-010). 노드를 펼칠 때 쓰는 작업용 state는 고전 탐색이 따로 만들고, 적용한 effect는 그때마다 trail로 되돌린다.
- 작업용 state는 하나를 노드 사이에 재사용한다. 정적 atom은 한 번만 넣고, 노드마다 동적 atom만 id 순서로 바꿔 넣는다. 그래서 술어마다 atom 순서는 새로 만든 state와 같고, 후보 순서도 바뀌지 않는다.

### 목표 projection과 h_FF

- `Plans`를 부를 때마다 그때 state(시작 state)에서 목표 projection을 한 번 만든다. 목표 projection은 h_FF만을 위한 작은 ground action 집합이다.
  - `g`를 DNF로 바꾸고, 각 연언의 양의 ground 동적 atom 중 시작 state에서 거짓인 것을 하위 목표로 둔다.
  - 변수가 있는 연언은 양의 literal을 join 순서로 **함께** 시작 state에서 증명한다(아래 action 연언과 같은 규칙). 그래서 정적 literal이 변수를 묶는다. 예: `(and (tube-in t1 ?s) (slot-of ?s rack8))`의 `?s`는 rack8의 slot들이 된다. 모든 동적 atom이 참인 묶음이 있을 때만 그 연언을 "이미 참"으로 본다. 아니면 묶음마다 거짓인 ground 동적 atom을 하위 목표로 둔다. literal 하나씩 따로 보면 `(tube-in t1 r7s1)`이 참이라 목표가 이미 참으로 보이고, h가 모든 노드에서 "모름"이 된다(2026-12-11 최종 리뷰 I1).
  - 하위 목표 atom마다, 그것을 add effect(평범한 atom인 것만)로 만드는 action과 그 action의 DNF 연언을 찾는다. 연언의 양의 literal을 join 순서로 하나씩 시작 state에서 증명해서 변수를 묶는다. 시작 state에 맞는 사실이 없는 동적 literal은 묶지 않고 하위 목표로 남긴다. 정적 literal은 반드시 맞아야 한다. (ADR-037(PROPOSED): 동적 precondition이 모두 참인 binding이 있으면 그것만 넣는다.)
  - 이렇게 만든 ground action의 동적 precondition 중 시작 state에서 거짓인 것은 다시 하위 목표가 된다. 새 하위 목표가 없을 때까지 반복한다.
  - projection 안에서 그것을 만드는 action이 없는 atom은 거짓이면 action 하나 값으로 친다("낙관적 잎").
- h_FF는 지금의 카운터 방식을 projection 위에서 그대로 쓴다. `not`은 완화할 때 참으로 둔다.
- h_FF는 순서만 정한다. h로 노드를 버리지 않는다. projection으로 계산한 h가 ∞이면 큰 유한값으로 open에 넣는다. 그래서 successor가 정확한 한 open list를 다 쓰는 것은 여전히 "남은 단계 안에 닿을 수 없다"의 증명이다(ADR-023 규칙 3).

### 닿을 수 없는 목표

- 탐색을 시작하기 전에 지금 state에서 lifted relaxed 도달 검사를 한 번 한다.
  - 층마다 action마다 지금까지 도달한 사실에서 satisfier를 구하고, add effect를 더한다.
  - `g`가 증명되는 층에서 멈춘다. 고정점까지 가도 `g`가 증명되지 않으면 계획을 내지 않는다.
- 이 검사는 탐색 전에 한 번만 한다. 노드마다 하지 않는다.
- 검사에 atom 수 예산(`ClassicalLimits.MaxReachabilityAtoms`)을 둔다. closure에 더한 새 atom이 예산을 넘으면 검사를 그만두고 탐색을 그대로 진행한다. 예외를 던지지 않는다(2026-12-11 사용자 결정).
  - 이유: 큰 domain에서 이 검사는 예전 grounding의 closure만큼 커진다(16랙에서 약 29만 atom). 예외를 던지면 이 ADR의 목적인 큰 domain에서 다시 계획하지 못한다. 탐색은 h로 노드를 버리지 않으므로 검사를 건너뛰어도 완전하다.
  - 대가: 예산을 넘는 domain에서 닿을 수 없는 목표는 깊이 상한이나 시간 제한까지 탐색한 뒤 "계획 없음"이 된다.
  - 예산은 시간이 아니라 atom 수로 둔다. 같은 problem의 동작이 기계마다 달라지지 않게 하기 위해서다.

### 정의할 때와 계획할 때의 검사

- R1, R2, R3a(ADR-023)는 그대로 둔다. lifted successor가 `eval` 같은 형식을 증명할 수 있어도 R3a를 풀지 않는다. R3a를 바꾸려면 새 ADR을 쓴다.
- `g`를 DNF로 바꿀 수 없으면, 지금처럼 고전 탐색을 처음 부를 때 `ShopPlanningException`을 던진다. 메시지도 같다.
- `ClassicalLimits`는 다음 셋으로 바꾼다. 넘으면 지금처럼 `ShopPlanningException`을 던진다.
  - projection의 ground action 200,000개
  - 고전 탐색 하나가 만든 서로 다른 동적 atom 100,000개 (도달 검사의 closure는 세지 않는다. 그쪽은 위의 예산을 쓴다)
  - `g`를 펼친 연언 1,000개
  
  ground action 수의 상한은 없앤다. 미리 만드는 ground action이 없기 때문이다.

### 취소와 시간

- `TimeLimit`과 취소는 펼침마다 `checkLimits()`로 확인한다.
- 목표 projection을 만들 때는 하위 목표 하나를 꺼낼 때마다, relaxed 도달 검사에서는 층마다 action 하나를 처리할 때마다 확인한다. (처음 문장은 projection도 "action마다"였다. 2026-12-11 최종 리뷰에서 코드의 동작에 맞췄다. 하위 목표 하나가 만드는 일은 그 atom의 achiever를 묶는 것뿐이라 짧다.)

### 그대로 유지하는 것

- ADR-023의 GBFS 규칙은 그대로다. open list는 (h, 넣은 순서) 순서이고, closed는 최소 깊이를 두고 다시 열며, 목표 state는 펼치지 않는다. 깊이 상한은 `MaxStepsPerGoal`에서 이미 쓴 단계를 뺀 값이다.
- 생성기, 비용, `MaxStepsPerGoal`, pursuit, `:unordered` 이어 가기, 상태(ADR-007, `internal`)도 ADR-023 그대로다.
- 깊이 상한을 `MaxStepsPerGoal`과 분리하는 것은 이 ADR에서 다루지 않는다. 대신 별도 ADR로 정한다.

### 해결기는 하나다 (2026-12-11 결정)

- 고전 탐색의 해결기는 lifted 방식 하나만 둔다. 지금의 ground 방식을 함께 두거나, domain 크기에 따라 해결기를 고르는 옵션이나 자동 전환을 두지 않는다.
  - 이유: 두 방식이 지는 모양이 비대칭이다. ground 방식은 큰 domain에서 계획을 내지 못한다(수십 초, `ClassicalLimits` 예외). lifted 방식은 작은 domain에서 수십~수백 ms 느려진다. 그리고 lifted 방식의 약점은 구현으로 줄일 수 있지만, ground 방식의 약점(N이 객체 수의 곱으로 커짐)은 구조에서 나온다. 해결기가 둘이면 서로 다른 계획, 두 배의 테스트, 어느 쪽이 골라졌는지 예측할 수 없는 동작이 생긴다.
  - 대신 작은 domain의 속도는 구현에서 줄인다. 노드를 펼칠 때 state 전체를 복사하지 않고, satisfier는 join 순서로 구한다.
- 구현은 다음 **받아들이는 기준**을 모두 넘어야 한다. 측정은 Release 빌드에서 하고, `docs/evaluation/benchmark.md`에 기록한다.
  - 배달 예제(`HybridClassicalExample`) (6,12)의 `FindPlans` 전체 시간이 50 ms 미만이다(Release, 웜업 뒤 중앙값). (2026-12-11 결정: 받아들일 만한 성능이면 배수로 판단하지 않는다.) 처음 기준은 "같은 기계에서 잰 지금 해결기(ADR-023)의 2배 이내"였다. 실측 24.3 ms는 지금 해결기(10 ms)의 2.4배다.
  - 합성 랙 실험실 8랙(tube 96개, 목표 tube 2개)에서 `FindPlans`가 1초 안에 유효한 계획을 낸다.
  - 기존 hybrid 테스트가 모두 통과한다. 이 ADR이 바꾸는 계약(`Groundings` 카운터, 계획 순서 기대값, `ClassicalLimits`)의 테스트는 위 규칙대로 고친 뒤 통과해야 한다.
- 기준을 넘지 못하면 이 ADR을 APPROVED로 구현하지 않는다. 대신 측정 결과를 기록하고, ground 방식과 함께 두는 설계를 새 ADR로 검토한다.

### projection은 `Plans` 호출마다 한 번 만든다

- 노드 수나 낙관적 잎 비율로 projection을 다시 만드는 규칙은 두지 않는다. 측정에서 projection은 한 번에 0.5~1.9 ms였고, 받아들이는 기준의 경우들은 노드 14~248개를 펼쳐 계획을 찾았다. 다시 만들어야 할 근거가 드러나지 않았다.
- 안내가 약한 긴 계획(배달 (16,32))은 다시 만들기로 풀 문제가 아니라 아래 Consequences의 안내 문제로 둔다.

## Code references

- `src/Shop3.Hybrid/Classical/ClassicalGoalSearch.cs:52-80` — 진입점 `Plans`. 목표가 이미 참인지 보고, projection과 목표 판정을 만들고, 도달 검사 뒤 lifted GBFS를 돌린다. `:120-131`의 `Guard`가 `ClassicalSolverException`을 goal을 담은 `ShopPlanningException`으로 바꾼다. `:137-152`가 탐색 state를 projection의 atom id로 옮겨 h_FF를 잰다.
- `src/Shop3.Hybrid/Classical/LiftedSuccessors.cs:88-154` — lifted successor. `Load`가 작업용 state 하나를 재사용하고(정적 atom은 한 번, 동적 atom은 id 순서로), `Expand`가 action마다 DNF 연언을 join 순서로 증명해 `OperatorApplication.Apply`(`:138`)로 다음 state를 만든다. `:157-162`가 동적 atom 상한을 확인한다.
- `src/Shop3.Hybrid/Classical/LiftedGbfs.cs` — GBFS 규칙((h, 넣은 순서), 더 얕은 깊이로 다시 열기, 목표 state는 펼치지 않음, 깊이 상한). h가 없으면 `Unknown`(`:16`, 큰 유한값)으로 넣고 버리지 않는다. 펼침마다 `checkLimits`(`:75`).
- `src/Shop3.Hybrid/Classical/SearchState.cs` — 탐색 state(정렬된 동적 atom id).
- `src/Shop3.Hybrid/Classical/JoinOrder.cs:13` — 연언의 양의 literal 순서: 동적 atom, 정적 관계, 정적 단항(type) 순.
- `src/Shop3.Hybrid/Classical/GoalProjection.cs` — 목표 projection. `Seed`(`:119-166`)가 목표 연언에서 하위 목표를 만든다(변수가 있으면 함께 증명). `Run`(`:80-105`)이 하위 목표마다 `checkLimits`를 부른다(`:91`). `Join`(`:199`)이 achiever를 시작 state에서 묶는다. 잎 action과 projection 상한은 `AddLeaves`·`Add`.
- `src/Shop3.Hybrid/Classical/RelaxedReachability.cs` — 도달 검사. `Check`(`:52-102`)가 층마다 action마다 `checkLimits`(`:74`)를 부르고, 예산을 넘으면 `Unknown`. `Lookahead`(`:159`)가 다음 층이 목표에 닿는지 미리 본다(ground 목표, 그리고 정적 literal을 묶으면 동적 literal이 ground가 되는 목표).
- `src/Shop3.Hybrid/Classical/ClassicalLimits.cs` — 상한 셋(projection action, 동적 atom, 목표 연언)과 도달 검사 예산.
- `src/Shop3.Hybrid/Classical/Grounder.cs:29` — `Compile`(R3b, R4 검사와 DNF). 미리 grounding하는 코드는 없다.
- `src/Shop3.Hybrid/Classical/RelaxedPlanHeuristic.cs`, `GoalTest.cs` — projection 위의 h_FF와 목표 판정.
- `src/Shop3/Planning/OperatorApplication.cs` — successor의 effect를 계산하는 유일한 곳.
- `tests/Shop3.Hybrid.Tests/Classical/ClassicalIntegrationTests.cs` — 새 구조의 카운터(`Projections`, `UnreachableVerdicts`, `LastReachability`)와 랙 실험실 8랙 끝까지 테스트(ground 목표, 변수 목표).
- `tests/Shop3.Hybrid.Tests/GoalActionTests.cs:107`, `:181` — `GoalInsideMethod`, `GoalWithStaticAxiomAndForall`은 계획 순서 대신 목표 만족과 길이를 확인한다.
- `docs/evaluation/benchmark.md` — 합성 랙 실험실과 배달 예제의 측정, 받아들이는 기준의 판정.

## Consequences

- 객체가 많고 목표가 작은 domain(랙 실험실)에서 고전 탐색이 10~100배 이상 빨라지고, 지금은 `ClassicalLimits`나 시간 제한에 걸리는 규모도 풀 수 있다.
- successor를 Planner와 같은 `OperatorApplication`으로 만든다. 그래서 고전 탐색과 Planner가 어긋날 여지가 줄어든다. 부정 precondition, `forall` 조건과 효과도 Planner와 같은 뜻이 된다.
- 계획은 지금과 달라질 수 있다. 시제품에서는 같거나 더 짧았다.
- 노드마다 prover를 부르므로 작은 domain에서는 느려질 수 있다. 그 폭은 받아들이는 기준(배달 예제 (6,12)에서 50 ms 미만)으로 묶는다. 실측은 24.3 ms였다.
- 긴 계획의 안내 문제(배달 (16,32))는 그대로 남는다. 대신 goal method로 목표를 나누거나, 별도 ADR로 탐색 기법을 정한다.
- `ClassicalGoalSearch.Groundings` 같은 grounding 전제의 내부 카운터와 그것을 쓰는 테스트가 바뀐다.
- `docs/hybrid.md` 5장의 "grounding" 설명과 크기 상한 설명을 고쳐야 한다.
- 운영 범위: 3초 안에 끝나는 문제 크기를 hybrid.md 5장 '3초 운영 범위'에 정의한다 (2026-12-11 결정: 더 큰 규모로 키우는 일은 목표가 아니다).
