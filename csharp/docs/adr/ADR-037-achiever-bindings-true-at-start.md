# ADR-037: 목표 projection은 achiever의 동적 precondition이 시작 state에서 모두 참인 binding이 있으면 그 binding만 넣는다 — PROPOSED

- 날짜: 2026-12-12
- 대체: [ADR-027](ADR-027-lifted-classical-search.md)의 "목표 projection과 h_FF" 중 achiever를 묶는 항목. 지금까지는 achiever 연언의 binding을 모두 넣었다. 이제는 그중 동적 precondition이 시작 state에서 모두 참인 binding이 있으면 그것만 넣는다. 나머지 ADR-027의 결정은 그대로 유효하다.
- 관련: [ADR-030](ADR-030-cost-based-join-order.md)(join 순서), [ADR-035](ADR-035-fallback-leaves-for-null-h.md)(대체 잎), 근거 이슈 [#24](https://github.com/peanudge/shop3-csharp/issues/24)(passage 6문제 원인 분석), [#33](https://github.com/peanudge/shop3-csharp/issues/33)(설계 논의와 방안 A 측정)

## Context

(목표 projection은 목표에서 거꾸로 만든 작은 ground action 집합이다. 하위 목표 atom마다 그것을 add하는 action(achiever)을 찾고, 그 precondition을 시작 state에서 join해 변수를 묶는다. 시작 state에 답이 없는 동적 literal은 건너뛰고 하위 목표로 남긴다.)

#32 뒤 Bioflow 73문제 중 passage의 rinse/detach 6문제가 풀리지 않았다. 탐색을 시작하기 전에 projection에서 60초를 넘겼다(#24 원인 분석).

- 이 단계는 손에 물체를 든 채 시작한다. 목표를 이루려면 손이 비어야 하므로 `(occupied 1001 False)`가 하위 목표가 된다.
- 그 achiever "든 물체를 놓기"의 `?to`는 목표가 정해 주지 않는다. join 순서(ADR-030)가 정적 literal `(reachable arm ?to)`를 먼저 고르면, `?to`가 팔이 닿는 자리 약 1,200곳 전부로 묶인다.
- 그중 찬 자리 약 217곳에서는 `(occupied 그 자리 False)`에 답이 없어 하위 목표가 된다. 그러면 그 자리의 물체를 집는 achiever와 그 팔을 비우는 하위 목표가 연쇄로 끌려온다. 하위 목표 하나에 약 0.5초가 들었다.
- 빈 자리가 수백 곳 있으므로 h_FF는 이 연쇄를 쓰지 않는다. h_FF는 atom마다 가장 먼저 닿는 achiever 하나만 쓴다.

목표 연언에는 이미 같은 문제를 막는 규칙이 있다(`SeedJointly`). 모든 동적 atom이 참인 binding이 있으면 그 연언을 이미 참으로 본다. 이 ADR은 그 규칙을 achiever에도 적용한다. Nebel, Dimopoulos, Koehler(ECP 1997)의 "쓰는 초기 사실을 줄이는 관련성 분석"을 가장 단순하게 구현한 형태다.

고려한 대안(#33):

- **점유 성격의 atom을 하위 목표로 따라가지 않고 비용 1로 친다(LWR의 `optimisticBooleans`):** 어느 술어가 점유인지 알아야 한다. 사실 집합 표현(ADR-032)에서는 도메인 선언이나 정적 분석이 필요하다. 자원이 희소한 도메인에서 h가 지나치게 낙관적이 될 수 있다. 이 ADR로 passage가 풀리므로 보류한다.
- **같은 성질의 물체를 하나로 묶는다(Ridder & Fox 2014):** projection 크기 자체를 줄이는 다음 후보다. 속도 문제로 따로 다룬다.

## Constraint

- 목표 projection(`GoalProjection.Bind`)은 한 achiever 연언의 완전한 binding을 모두 구한 뒤 고른다.
  - 동적 양의 precondition이 모두 ground이고 시작 state에서 참인 binding이 하나라도 있으면, 그 binding들만 projection action으로 만든다.
  - 그런 binding이 없으면 지금처럼 모두 만든다. 그 거짓 precondition은 하위 목표가 된다.
- 고르는 기준은 시작 state다. 탐색 중의 state를 보고 다시 고르지 않는다.
- 이 규칙은 projection의 크기만 바꾼다. h는 여전히 순서만 정하고 state를 버리지 않는다(ADR-023 규칙 3). 그래서 찾을 수 있는 계획은 줄지 않는다.

## Code references

- `src/Shop3.Hybrid/Classical/GoalProjection.cs` — `Bind`(binding을 모아 시작 state에서 참인 것만 고른다), `SeedJointly`(목표 연언의 같은 규칙).
- `tests/Shop3.Hybrid.Tests/Classical/BlockerLab.cs` — `BuildHandProblem`(손에 물체를 든 채 시작하는 passage 모양).
- `tests/Shop3.Hybrid.Tests/Classical/BlockerLabTests.cs` — `Hand_SomeFreePlace_OnlyFreePlacesAreBound`(이 ADR 전에는 실패), `Hand_NoFreePlace_EveryPlaceIsBound`, `Hand_SomeFreePlace_PutsDownAndPicks`.
- `docs/evaluation/benchmark.md` — "achiever binding을 시작 state에서 참인 것으로 좁히기 (ADR-037)" 측정.

## Consequences

- passage 6문제가 풀린다. #33의 측정에서 Bioflow 73문제를 모두 풀었다(67 → 73). 기존 67문제의 펼침 수는 같고, 시간은 중앙값 1.01배였다.
- 손에 물체를 든 합성 문제에서 projection이 찬 자리 수에 비례해 커지지 않는다. 찬 자리 200곳에서 action이 606 → 5개, projection과 탐색이 75 → 44 ms다.
- 남긴 binding은 시작 state 기준이다. 탐색이 시작 state에서 멀어져 남긴 자리가 모두 차면, projection에는 다른 자리가 없다. 그러면 h가 커지거나 null이 될 수 있다. null은 대체 잎(ADR-035)이 일부 막고, helpful action(ADR-036)이 실제 successor에서 다른 자리를 추천한다. 빈 자리가 하나뿐인 BlockerLab의 막는 물체와 자리 바꾸기는 확장 수가 같았다.
- 남은 과제는 속도다. Bioflow에서 shop3-lwr보다 몇 배 느리고, 시간의 대부분이 goal projection이다.
