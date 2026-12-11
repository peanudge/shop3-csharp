# ADR-031: 고전 탐색 최적화 후보 (Powerlifted에서 가져올 것) — PROPOSED

- 날짜: 2026-12-11
- 관련: [ADR-027](ADR-027-lifted-classical-search.md)(lifted 고전 탐색), [ADR-023](ADR-023-action-schema-goal-tasks.md)(GBFS 규칙), 조사 요약 [`docs/references/powerlifted.md`](../references/powerlifted.md)

## Context

ADR-027의 lifted successor는 action마다 양의 precondition literal을 고정된 greedy 순서(동적 atom → 인자 둘 이상인 정적 atom → type)로 늘어놓고, SHOP3 theorem prover로 증명한다. 데이터베이스 용어로는 left-deep nested-loop join이다. 비용 기반 순서, semi-join 축소(full reducer, Yannakakis), hash join은 없다.

측정(`docs/evaluation/benchmark.md`의 ADR-027 절)에서 남은 비용은 노드당 successor다.

- 랙 실험실은 노드당 1.6~5.5 ms이고, 그 대부분이 동적 atom끼리의 join이다. 정적 뒷부분의 답을 재사용하는 시도는 오히려 느려져서 되돌렸다.
- 배달 (6,12)는 노드당 70 µs이고, prover의 satisfier 찾기(약 37 µs)와 `OperatorApplication.Apply`(약 19 µs)가 큰 몫이다.
- 3초 운영 범위(`docs/hybrid.md` 5장)는 랙 16개·goal tube 32개, 랙 32개·goal tube 8개, 배달은 goal 하나에 소포 8개까지다. 범위를 정한 이유는 이 노드당 비용과 h_FF의 안내 품질이다.

같은 문제를 다룬 lifted 고전 계획기 Powerlifted(Corrêa 외, ICAPS 2020~2022)와 clique 기반 successor(Ståhlberg, ECAI 2023)를 조사했다. 결과는 `docs/references/powerlifted.md`에 있다. 우리에게 적용할 만한 기법은 아래 후보 다섯이다.

지금은 바꾸지 않는다. 2026-12-11에 "고전 탐색은 더 키우지 않고 3초 운영 범위를 정의한다"고 정했고(ADR-027 Consequences), 실제 실험실 크기가 그 범위를 넘는다는 근거가 아직 없다. 이 ADR은 언제, 어떤 순서로, 무엇을 지키며 검토할지를 남긴다.

## Constraint

### 언제 검토하나

- 다음 중 하나가 생기기 전에는 아래 후보를 구현하지 않는다. 대신 3초 운영 범위 안에서 goal을 나누도록 안내한다(`docs/hybrid.md` 5장).
  - 실제 도메인이나 고객 요구가 3초 운영 범위를 넘고, goal을 나눠도 3초를 넘는다.
  - 노드당 successor 비용이 실제 도메인에서 계획 시간의 절반 이상이고, goal을 나눠도 줄지 않는다.
- 검토를 시작하면 새 ADR을 쓴다. 이 ADR을 APPROVED로 바꾸지 않는다. 새 ADR은 고를 후보, 측정 결과, 받아들이는 기준을 적는다.

### 검토할 후보와 순서

다음 순서로 하나씩 시도하고, 하나마다 측정한다. 앞 후보로 목표를 넘으면 뒤 후보는 하지 않는다.

1. **state마다 정하는 join 순서.** 지금 state에서 후보 tuple이 가장 적은 literal부터, 또는 이미 묶인 변수가 가장 많은 literal부터 증명한다. Powerlifted는 정적 순서만 썼고, 순서 하나로 해결 수가 100개 넘게 갈렸다(ICAPS 2020). 동적 순서는 Powerlifted도 시험하지 않았다.
2. **semi-join 사전 필터.** prover를 돌리기 전에 변수마다 후보 객체 집합을 두고, 그 변수를 쓰는 unary·binary atom(정적과 동적 모두)으로 줄인다. full reducer(ICAPS 2020)와 치환 일관성 그래프(ECAI 2023)의 가장 싼 형태다.
3. **술어·인자별 색인.** 묶인 인자로 atom을 바로 찾는 색인을 작업용 state에 둔다. prover의 satisfier 찾기를 줄인다.
4. **preferred operator와 이중 큐 lazy GBFS.** h_FF가 만든 완화 계획에서 preferred operator를 뽑아 따로 큐에 둔다. Powerlifted 논문 전체에서 가장 꾸준히 큰 효과를 냈다(ICAPS 2021, AAAI 2022). 안내 품질 문제(배달 (16,32) 시간 초과)를 겨냥한다.
5. **novelty(BFWS) 큐를 번갈아 쓰기.** 처음 보는 atom 조합을 만든 state를 먼저 펼치는 큐를 h_FF 큐와 번갈아 쓴다(ICAPS 2022). 4번으로 부족할 때만 본다.

- 1~3은 successor 비용을, 4~5는 안내 품질을 다룬다. 3초 운영 범위를 넘는 원인이 노드 수인지(안내) 노드당 비용인지(successor)를 먼저 재고, 해당 묶음부터 본다.
- 다음은 후보에서 뺀다.
  - Yannakakis projection: effect에 없는 변수가 precondition에만 있는 schema에서만 이득이다. ADR-023에 따라 effect의 변수는 모두 매개변수다. 그런 schema가 실제 도메인에 생기면 다시 본다.
  - lifted h_add·h_FF(Datalog): 노드마다 Datalog 전체를 평가해 비싸다. 우리 목표 projection은 작은 ground 집합 위의 h_FF라 이미 싸다.
  - clique 열거 생성기 자체: 부정 precondition과 등호를 지원하지 않는다. 그 아이디어는 2번 필터로만 가져온다.

### 무엇을 지키나

- ADR-027의 Constraint를 지킨다. 바꿔야 하면 새 ADR로 대체한다.
  - 다음 state는 `OperatorApplication.Apply`로 만든다. 부정 literal과 `forall`은 Apply가 원래 precondition으로 확인한다.
  - 후보 순서는 결정적이다. 같은 노드는 언제 펼쳐도 같은 후보를 같은 순서로 낸다. 1~3번이 satisfier를 찾는 방법을 바꿔도, 후보 순서가 이전 노드의 이력에 따라 달라지면 안 된다.
  - 해결기는 하나다. 후보를 옵션으로 켜고 끄거나 domain 크기로 자동 전환하지 않는다.
- 4~5번은 ADR-023의 GBFS 규칙(open은 (h, 넣은 순서), closed는 최소 깊이로 다시 열기, 목표 state는 펼치지 않음)을 바꾼다. 그래서 ADR-023과 ADR-027의 해당 항목을 대체하는 ADR을 함께 쓴다. 탐색은 완전해야 한다. preferred operator로 노드를 버리지 않고, 이중 큐로 순서만 바꾼다.
- 계획이 지금과 달라지는 것은 허용한다. 테스트의 기대값은 지금처럼 "계획을 적용한 마지막 state가 목표를 만족하는가"와 계획 길이로 정한다(ADR-023).

### 어떻게 재나

- 측정은 ADR-027과 같은 방법으로 한다. Release 빌드, 웜업 뒤 중앙값, `docs/evaluation/benchmark.md`에 기록한다.
- 경우는 ADR-027 받아들이는 기준의 넷(배달 (6,12), 랙 8/96/2, 랙 4/48/6, 랙 16/192/4)과 3초 운영 범위의 경계 경우(랙 32개·goal tube 8개, 배달 goal 하나에 소포 8개와 16개)다.
- 노드 수, 노드당 successor, 노드당 h를 함께 적는다. 어느 후보가 무엇을 줄였는지 보이게 하기 위해서다.
- 받아들이는 기준의 넷이 ADR-027 때보다 느려지면 안 된다(측정 간 흔들림 안은 허용).

## Code references

- `src/Shop3.Hybrid/Classical/JoinOrder.cs` — 지금의 정적 join 순서. 후보 1의 자리
- `src/Shop3.Hybrid/Classical/LiftedSuccessors.cs` — `Expand`(satisfier를 모두 구한 뒤 적용), `Load`(작업용 state 재사용). 후보 2·3의 자리
- `src/Shop3.Hybrid/Classical/LiftedGbfs.cs` — GBFS open list. 후보 4·5의 자리
- `src/Shop3.Hybrid/Classical/GoalProjection.cs` — h_FF와 완화 계획. 후보 4의 preferred operator를 뽑을 곳
- `docs/references/powerlifted.md` — 조사 요약과 논문 링크

## Consequences

- 고전 탐색을 더 빠르게 할 때 어디서 시작할지 정해져 있다. 조사를 다시 하지 않아도 된다.
- 3초 운영 범위가 실제 요구를 덮는 동안에는 코드를 바꾸지 않는다. 그동안 큰 goal은 사용자가 나눠야 한다.
- 1~3번은 지금 구조(prover로 satisfier 찾기) 안의 개선이다. prover 대신 고전 탐색 전용 join 코드를 쓰려면 prover와 같은 satisfier 순서를 내는 증명 코드가 필요하다(ADR-027 측정 절의 결론). 그 비용은 검토 ADR에서 따진다.
- 4~5번은 고르는 계획을 바꾼다. 같은 problem의 계획이 버전마다 달라질 수 있다.
