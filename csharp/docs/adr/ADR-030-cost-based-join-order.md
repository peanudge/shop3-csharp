# ADR-030: 고전 탐색의 join 순서는 술어별 사실 수로 추정한 비용이 가장 작은 순서다 — APPROVED

- 날짜: 2026-12-11 (2026-12-11 사용자 승인)
- 대체: [ADR-027](ADR-027-lifted-classical-search.md)의 "successor" 중 **join 순서** 항목과 **후보 순서** 항목의 "join 순서로 구한 satisfier 순서" 부분, "목표 projection과 h_FF" 중 achiever와 변수가 있는 목표 연언을 "join 순서로 하나씩" 증명한다는 부분. 나머지 ADR-027의 결정은 그대로 유효하다.
- 일부 대체됨: [ADR-033](ADR-033-indexed-join-for-successors.md)이 successor의 satisfier 순서(후보 순서)를 색인 join의 순서로 바꾸고, successor용 비용을 색인 비용으로 매긴다. 그 항목은 ADR-033을 따른다.
- 관련: [ADR-025](ADR-025-htn-engine-performance-settled.md)(HTN 엔진의 성능은 고치지 않는다), [ADR-026](ADR-026-builder-types.md)(type atom을 precondition 앞에 둔다), 근거 이슈 [#24](https://github.com/peanudge/shop3-csharp/issues/24)

## Context

(join 순서는 "연언의 literal을 어떤 차례로 증명해야 일이 가장 적은가?"에 대한 답이다. 고전 탐색은 successor, 도달 검사, 목표 projection에서 이 순서로 precondition을 증명한다.)

ADR-027은 순서를 세 묶음으로 고정했다. 동적 atom, 인자가 둘 이상인 정적 atom, 인자가 하나인 정적 atom 순이다. 이슈 #24가 이 규칙이 큰 실험실 도메인에서 무너지는 것을 보였다. `!Pick`의 `(location ?l ?from)`과 `(occupied ?to false)`는 변수를 공유하지 않는다. 그런데 둘을 먼저 증명하므로 (놓인 labware) × (빈 자리)를 다 만든 뒤에야 `(reachable ?to ?from)`이 거른다. 노드 하나를 펼치는 데 약 3초가 걸렸다.

이슈의 코멘트는 "이미 묶인 변수를 공유하는 literal을 다음에 고른다"는 규칙을 제안했다. 구현해 재 보니 랙 실험실에서 노드당 비용이 약 5 ms에서 11 ms로 두 배가 되었다. 원인은 state의 구조에 있다. `MixedState`는 인자 색인이 없다. 인자가 모두 묶인 atom은 해시 확인 한 번이지만, 그 밖의 atom은 묶인 인자가 있어도 그 술어의 사실을 **모두** 훑는다. 그래서 `?s`가 묶인 `(slot-of ?s ?r)`도 slot 1,536개를 다 본다. 변수를 공유하는 literal이 싸다는 전제가 이 state에서는 맞지 않는다. state에 색인을 더하는 것은 ADR-025가 막는다.

projection에는 또 하나의 함정이 있었다. projection은 완전한 바인딩에 이르지 못한 동적 literal을 건너뛴다(ADR-027). 이 판정은 그 literal **앞에서** 묶인 바인딩마다 따로 한다. 그래서 순서를 바꾸면 projection의 내용이 바뀐다. 비용만으로 고르면 `(location ?l ?from)`이 `?from`이 묶인 뒤로 밀린다. 그러면 labware가 이미 목표에 닿는 자리에 있어도, 목표에 닿는 모든 자리마다 achiever를 만든다. 측정에서 projection이 1,453개에서 7,720개 action으로 커지고 h가 4배 느려졌다.

고려한 대안은 다음과 같다.

- **묶인 변수를 공유하는 literal 먼저 (이슈 코멘트 1단계):** 랙 실험실이 두 배 느려진다(위).
- **`MixedState`에 인자 색인을 둔다:** ADR-025가 막는다. Planner와 같은 state·prover를 쓴다는 ADR-027의 결정도 흔든다.
- **정적 join 결과를 캐시한다(이슈 코멘트 3단계):** 구현해 쟀다. 재현 도메인에서 projection 시간이 바뀌지 않았다. projection 시간이 목표 수에 비례하는 것은 projection 자체가 목표 수에 비례해 커지기 때문이었다. 되돌렸다. 정적 axiom의 증명이 비싼 도메인에서는 다시 검토할 만하다.
- **비용 모델 + projection에서는 묶인 동적 literal 먼저 (채택).**

## Constraint

### 비용 모델

- join 순서는 `JoinOrder`가 비용 모델로 고른다. 묶음을 고정한 순서를 쓰지 않는다.
- 비용은 prover가 `MixedState`를 읽는 방식대로 센다.
  - 인자가 모두 묶인 atom을 증명하는 비용은 바인딩 하나당 1이다.
  - 그 밖의 atom은 바인딩 하나당 `1 + n`이다. `n`은 그 술어의 사실 수다.
  - atom을 증명한 뒤 남는 바인딩 수는 `r × n × Π 1/d`로 추정한다. 곱은 증명하는 시점에 고정된 인자 자리(상수이거나 묶인 변수)마다 하고, `d`는 그 자리의 서로 다른 값의 수다.
- 사실 수와 값의 수(`JoinStats`)는 `Plans`를 부를 때마다 그때 state(시작 state)에서 한 번 센다. successor, 도달 검사, projection이 모두 이 값을 함께 쓴다. 탐색 중에는 다시 세지 않는다.
  - 사실 수는 적어도 1로 본다. 시작 state에 사실이 없는 동적 술어(예: `holding`)도 탐색 중에는 사실이 생기기 때문이다.
  - axiom으로 정의된 술어는 사실 수 100, 자리마다 값 10개로 본다.
- 순서는 아직 증명하지 않은 atom의 부분집합에 대한 동적 계획법으로, 비용의 합이 가장 작은 것을 고른다. atom이 14개를 넘으면 한 번에 하나씩 고른다(이번 비용 + 남는 바인딩 수가 가장 작은 것).
- 비용이 같으면 동적 atom을 먼저, 그다음 작성 순서를 따른다.
- 순서는 연언과 (증명한 atom, 묶인 변수)마다 한 번 계산해 둔다. successor와 도달 검사는 action의 연언마다 시작할 때 한 번 정한다.

### 목표 projection

- projection은 literal을 바인딩하면서 다음 literal을 그때그때 고른다. 순서를 미리 고정하지 않는다. 그래서 동적 literal을 건너뛴 뒤에는 남은 literal의 순서를 지금 묶인 변수로 다시 고른다.
- projection에서는 **묶인 변수가 있거나 변수가 없는 동적 literal**을 무엇보다 먼저, 작성 순서로 증명한다. 비용 모델은 나머지의 순서만 정한다.
  - 이유: 건너뛰기 판정이 ADR-027과 같은 단위로 남는다. 그래서 projection의 내용이 순서 때문에 커지지 않는다.
- 건너뛰기 규칙(완전한 바인딩에 이른 답이 없는 동적 literal은 하위 목표로 남긴다)은 ADR-027 그대로다.

### 후보 순서

- 후보 순서는 action 정의 순서, 그다음 DNF 연언 순서, 그다음 이 ADR의 join 순서로 구한 satisfier 순서다. 결과는 같은 problem에서 결정적이다.
- 계획이 이전과 달라지는 것은 허용한다. 테스트의 기대값은 지금처럼 "계획을 적용한 마지막 state가 목표를 만족하는가"와 계획 길이로 정한다(ADR-023, ADR-027).

## Code references

- `src/Shop3.Hybrid/Classical/JoinOrder.cs` — `JoinOrder.Order`(순서 하나), `JoinLiterals.Next`(바인딩하며 다음 literal, memo), `Estimate.Prove`(비용 모델), `JoinStats`(사실 수와 값의 수).
- `src/Shop3.Hybrid/Classical/ClassicalGoalSearch.cs` — `Plans`가 `JoinStats.Of(state)`를 한 번 만들어 세 곳에 넘긴다.
- `src/Shop3.Hybrid/Classical/LiftedSuccessors.cs` — `Prepare`가 action 연언의 순서를 시작 state의 사실 수로 정한다.
- `src/Shop3.Hybrid/Classical/RelaxedReachability.cs` — `Prepare`, `Lookahead.GroundDynamic`.
- `src/Shop3.Hybrid/Classical/GoalProjection.cs` — `Join`이 `JoinLiterals.Next`로 다음 literal을 고른다(`boundDynamicFirst`).
- `tests/Shop3.Hybrid.Tests/Classical/JoinOrderTests.cs` — 비용 모델의 순서(랙 `!pick-tube`의 `slot-of`는 확인으로만, 묶인 변수가 순서를 바꿈, memo).
- `tests/Shop3.Hybrid.Tests/Classical/GoalProjectionTests.cs` — `Achiever_PlaceThatReachesTheTarget_IsNotSkipped`(건너뛰기 단위).
- `tests/Shop3.Hybrid.Tests/Classical/PickLab.cs` — 이슈 #24의 `!Pick` 모양을 재현하는 합성 실험실.
- `docs/evaluation/benchmark.md` — "join 순서 (ADR-030, 이슈 #24)" 측정.

## Consequences

- 이슈 #24 모양의 도메인에서 노드당 비용과 도달 검사가 수십 배 줄었다. 랙 실험실도 노드당 비용이 줄었다(16랙 약 5.2 ms → 1.4 ms). 수치는 `docs/evaluation/benchmark.md`에 있다.
- 순서가 시작 state의 사실 수에 따라 달라진다. 같은 domain이라도 problem이 다르면 후보 순서와 계획이 다를 수 있다. 같은 problem에서는 결정적이다.
- 비용 모델은 추정이다. 값이 고르게 퍼져 있다는 가정(독립성)이 크게 틀린 도메인에서는 더 나쁜 순서를 고를 수 있다. 그럴 때는 측정을 근거로 모델을 고친다. 고정 순서로 되돌리지 않는다.
- projection의 시간은 여전히 목표 수에 비례한다. projection 자체가 목표 수에 비례해 커지기 때문이다. 정적 join 캐시는 측정으로 효과가 드러날 때 다시 검토한다.
