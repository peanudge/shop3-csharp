# ADR-036: 고전 탐색은 helpful action으로 만든 자식을 두 번째 open list에도 넣고, 두 list에서 번갈아 꺼낸다 — APPROVED

- 날짜: 2026-12-12
- 대체: [ADR-027](ADR-027-lifted-classical-search.md)이 이어받은 ADR-023의 GBFS 규칙 중 "open list는 (h, 넣은 순서) 순서"라는 부분. 이제 open list가 둘이고 둘 다 그 순서다. 나머지 GBFS 규칙(더 얕은 깊이로 다시 열기, 목표 state는 펼치지 않음, 깊이 상한, h로 노드를 버리지 않음)은 그대로다.
- 관련: [ADR-035](ADR-035-fallback-leaves-for-null-h.md)(대체 잎. 이 ADR은 그것이 공급한 atom을 첫 층 하위 목표로 쓴다), 근거 이슈 [#24](https://github.com/peanudge/shop3-csharp/issues/24)

## Context

(h_FF는 목표 projection 위의 완화된 계획의 길이다. GBFS는 h가 작은 state부터 펼치고, h가 같으면 open list에 먼저 넣은 것부터 펼친다.)

ADR-035의 대체 잎은 목표 자리를 막은 물체를 든 state의 h를 null에서 평지와 같은 값으로 올린다. 그 state가 일찍 펼쳐지는 것은 먼저 넣은 순서 덕일 뿐이다. 진전하는 이동이 h를 오히려 올리는 문제에서는 그것으로도 모자란다. 그런 문제의 예가 두 물체의 자리 바꾸기다. 물체 하나를 임시 자리에 두면 projection이 모르는 자리에 가므로 h가 4에서 5가 된다. 그러면 바쁜 팔이 만드는 h 4짜리 평지가 모두 먼저 펼쳐진다.

작은 합성 문제 네 개(막는 물체, 자리 바꾸기, 막힌 중계 자리, 막는 물체 사슬)의 모든 state를 펼쳐 조사했다(2026-12-12). projection 위의 h는 진전이 아닌 이동의 5~23%에서 h를 줄였다. 전체 grounding 위의 h_FF는 0%였다. 정답 경로에서 h가 올라가는 진전은 어느 h로도 보이지 않았다(26~50%). h만으로는 이 이동을 앞으로 끌어올 수 없다.

Preferred operators는 h 대신 "완화된 계획이 지금 무엇을 필요로 하나"로 자식을 고른다. 두 가지 정의를 비교했다. 지표는 "진전하는 자식이 하나라도 추천되는 state의 비율"이다.

| 정의 | projection | projection + 대체 잎 | 전체 h_FF |
|---|--:|--:|--:|
| FD 방식: 완화된 계획의 action 중 지금 적용 가능한 것 | 29~64% | 29~69% | 82~97% |
| FF 방식(helpful action): 완화된 계획의 첫 층 하위 목표를 add하는 적용 가능한 action | 29~64% | **79~92%** | 97~100% |

FD 방식은 action 이름으로 고르므로 projection에 없는 action(막는 물체를 아무 데나 놓기)을 추천할 수 없다. 대체 잎은 실제 action이 아니므로 그것을 쓴 계획도 추천을 만들지 못한다. FF 방식은 atom으로 고른다. successor는 domain 전체의 lifted action에서 나오므로, 대체 잎이 공급한 `(occupied arm1 false)`를 실제로 add하는 "놓기"가 추천된다.

바쁜 팔(nest 8개, 물건 4개)을 더한 탐색의 확장 수(예산 20,000회):

| 문제 | GBFS, master | GBFS, 대체 잎 | 두 list, FF, master | 두 list, FD, 대체 잎 | 두 list, FF, 대체 잎 |
|---|--:|--:|--:|--:|--:|
| 막는 물체 | 6,052 | 8 | 4 | — | **4** |
| 자리 바꾸기 | 3,029 | 9,076 | 9,076 | 9,076 | **19** |
| 막힌 중계 자리 | 9,077 | 10 | — | — | **6** |
| 막는 물체 사슬 | 9,090 | 39 | — | — | **19** |

9,000회 안팎은 평지를 거의 다 펼친 뒤에 계획을 찾은 것이다. 모든 계획은 가장 짧은 길이였다. LAMA의 boost(h가 좋아지면 추천 list에 우선권을 더 준다)는 이 문제들에서 차이가 거의 없었다.

고려한 대안:

- **추천된 자식만 넣는다(가지치기):** 추천의 커버율이 100%가 아니므로 완전성을 잃는다. ADR-023 규칙 3("open list를 다 쓰면 닿을 수 없다")이 깨진다.
- **추천된 자식의 h를 낮춘다:** 다른 h와 섞이면 언제 무엇이 먼저인지 설명하기 어렵다. 두 list는 그 순서가 명확하다.
- **전체 grounding 위에서 h_FF를 잰다:** 가장 정확하지만 ADR-027이 피한 비용이다(랙 16/720/16에서 grounding 1.9초).

## Constraint

- h_FF(`RelaxedPlanHeuristic.Evaluate`)는 요청받으면 **첫 층 하위 목표**를 함께 돌려준다. 첫 층 하위 목표는 완화된 계획이 쓰는 atom(목표 atom과 계획 action의 precondition) 중 지금 state에서 action 하나로 닿는 것이다. 대체 잎으로 다시 잰 경우(ADR-035)에는 그 계획의 것이다. h가 null이나 0이면 비어 있다.
- successor(`LiftedSuccessors.Expand`)는 자식마다 그 action이 참으로 만든 dynamic atom의 id(`Successor.Added`)를 함께 낸다.
- 고전 탐색(`LiftedGbfs`)은 open list를 둘 둔다. 둘 다 (h, 넣은 순서) 순서다.
  - 모든 자식은 첫째 list에 넣는다.
  - 펼친 state의 첫 층 하위 목표 중 하나를 add한 자식(helpful action으로 만든 자식)은 둘째 list에도 넣는다.
  - 두 list에서 번갈아 꺼낸다. 첫째 list가 먼저이고, 한쪽이 비면 다른 쪽에서 꺼낸다.
  - 한 state는 한 깊이에서 한 번만 펼친다. 다른 list에서 이미 그 깊이로 펼친 state는 건너뛴다.
- 추천으로 자식을 버리거나 h를 바꾸지 않는다. 모든 자식이 첫째 list에 있으므로, open list를 다 쓰는 것은 여전히 "남은 단계 안에 닿을 수 없다"의 증명이다(ADR-023 규칙 3).
- 첫 층 하위 목표는 자식의 h를 잴 때 함께 구해 두고, 그 state를 펼칠 때 꺼내 쓴다. 추천을 위해 h_FF를 다시 재지 않는다. 더 얕은 깊이로 다시 열린 state만 다시 잰다.

## Code references

- `src/Shop3.Hybrid/Classical/RelaxedPlanHeuristic.cs` — `Evaluate(s, goal, firstLayer)`. 완화된 계획을 거꾸로 훑을 때 층 1의 atom을 모은다.
- `src/Shop3.Hybrid/Classical/LiftedSuccessors.cs` — `Successor(Head, Next, Added)`.
- `src/Shop3.Hybrid/Classical/LiftedGbfs.cs` — `Plans`(두 list, 번갈아 꺼내기, `ExpandedAt`), `PreferredExpansions`.
- `src/Shop3.Hybrid/Classical/ClassicalGoalSearch.cs` — `ProjectedHeuristic.Helpful`(projection의 atom id로 옮긴 첫 층 하위 목표와 자식의 `Added`를 맞춰 본다), `ClassicalSearchStats.PreferredExpansions`.
- `tests/Shop3.Hybrid.Tests/Classical/LiftedGbfsTests.cs` — `PreferredChild_ExpandedBeforeTheTiedPlateau`, `PreferringEverything_SameOrderAsPlainGbfs_NoStateExpandedTwice`, `PreferringNothing_IsPlainGbfs`.
- `tests/Shop3.Hybrid.Tests/Classical/BlockerLabTests.cs` — `HoldingTheBlocker_FirstLayerNeedsTheArmFree`, `Swap_WithBusyArms_WithinASmallSearch`(이 ADR 전에는 실패).
- `tests/Shop3.Hybrid.Tests/Classical/LiftedSuccessorsTests.cs` — `Added_AreTheIdsTheChildHasAndTheParentLacks`.
- `docs/evaluation/benchmark.md` — "helpful action과 두 open list (ADR-036)" 측정.

## Consequences

- 자리 바꾸기처럼 진전이 h를 올리는 문제가 평지에 갇히지 않는다. 바쁜 팔 2개/4개의 자리 바꾸기는 확장 12회, 6단계로 푼다. ADR-035만으로는 5초 안에(확장 약 5만 회) 풀지 못했다. 막는 물체 문제는 확장 12/20 → 4회가 된다.
- 다른 도메인도 확장이 줄거나 같다: 랙 실험실 18/26/50 → 13/13/37회. PickLab과 RackSlot은 같다. 시간은 측정 잡음 범위다.
- 펼친 state 둘 중 하나는 추천 list에서 오므로, 추천이 틀리는 문제에서는 확장이 최대 두 배가 될 수 있다. 완전성과 찾는 계획의 집합은 그대로다.
- 첫 층 하위 목표를 state마다 펼칠 때까지 보관하므로 메모리가 조금 는다(state마다 int 몇 개).
- projection이 모르는 자리 문제는 추천으로도 다 풀리지 않는다(대체 잎 기준 커버율 79~92%). 남은 후보는 탐색이 시작 state에서 멀어지면 projection을 다시 만들기, 자원 소모를 보는 부분 완화(red-black planning), 평지를 새로움으로 탐색하는 novelty(BFWS)다.
- Bioflow 25문제에서의 효과는 이 저장소에서 잴 수 없다. 이슈 #24에서 확인한다.
