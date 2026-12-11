# ADR-034: 도달 검사의 층 join도 prover 대신 인자 색인 join으로 한다 — APPROVED

- 날짜: 2026-12-12 (2026-12-12 사용자 승인)
- 대체: [ADR-033](ADR-033-indexed-join-for-successors.md)의 "무엇을 색인 join으로 찾는가" 중 "도달 검사(`RelaxedReachability`)는 이 ADR의 범위가 아니다"는 부분. 목표 projection은 여전히 범위 밖이다. 나머지 ADR-033의 결정은 그대로 유효하다.
- 관련: [ADR-025](ADR-025-htn-engine-performance-settled.md)(HTN 엔진의 성능은 고치지 않는다), [ADR-027](ADR-027-lifted-classical-search.md)(도달 검사), [ADR-030](ADR-030-cost-based-join-order.md)(join 순서), 근거 이슈 [#24](https://github.com/peanudge/shop3-csharp/issues/24)

## Context

(도달 검사는 탐색 전에 한 번, delete를 무시하고 action을 층마다 적용해 닿을 수 있는 atom을 모은다. 층마다 action의 precondition을 그때까지 모인 atom 전체(closure)에서 증명한다.)

ADR-033 뒤에 PickLab 20×30/400에서 도달 검사가 총 시간의 약 80%가 되었다(Release, 703 ms 중 574 ms). 잰 결과, 도달 검사 시간의 약 97%가 층 join이었다. prover가 closure를 훑으며 satisfier 13,856개를 찾는 데 쓴 시간이다. effect 펼치기, 목표 확인, lookahead는 합쳐 수십 ms였다. closure는 층마다 커지기만 하므로 ADR-033과 같은 색인이 그대로 맞는다.

- **고려한 대안: 정적 색인을 `LiftedSuccessors`와 공유한다.** 색인을 만드는 시간은 PickLab 20×30/400에서 약 5 ms였다. API를 늘릴 만큼의 이득이 아니라 채택하지 않았다.
- **고려한 대안: 사실 단위 semi-naive(새 atom이 하나라도 쓰인 바인딩만 찾기).** 층 수가 적은 도메인(PickLab은 3층)에서는 색인 join만으로 join이 20 ms대로 줄었다. 층이 많은 도달 불가능 증명에서 남은 비용을 보고 다시 검토한다.

## Constraint

- 도달 검사(`RelaxedReachability.Check`)는 층마다 action의 DNF 연언의 양의 literal의 satisfier를 `IndexedJoin`으로 찾는다. prover로 찾지 않는다.
  - 연언을 컴파일할 수 없으면(ADR-033과 같은 조건: axiom 술어의 atom, 변수가 든 리스트 인자) 그 연언만 지금처럼 prover로 closure에서 증명한다.
  - 연언의 join 순서는 컴파일되는 연언이면 색인 비용(`JoinStats.Indexed`), 아니면 ADR-030의 scan 비용으로 고른다.
- 색인은 `Check` 한 번마다 시작 state에서 만든다. 정적 술어의 사실과 동적 술어의 사실을 따로 색인한다(ADR-033의 `FactIndex` 두 개). 층이 끝나 closure에 atom을 더할 때 그 atom을 동적 색인에도 더한다. 층 도중에는 색인을 바꾸지 않는다.
- 판정은 prover로 할 때와 같아야 한다. 예산이 있을 때도 같다.
  - 한 층이 더하는 atom의 집합은 satisfier 순서와 무관하다. 예산은 층 안에서 새 atom의 누적 수로 확인하므로, "알 수 없음"이 나오는지도 순서와 무관하다.
- 목표 확인(`GoalHolds`), lookahead, `forall` effect의 bounds는 지금처럼 prover로 증명한다.
- `MixedState`와 prover는 바꾸지 않는다(ADR-025).

## Code references

- `src/Shop3.Hybrid/Classical/RelaxedReachability.cs` — `Prepare`(연언마다 색인 join 또는 prover 식), `Check`의 정적·동적 색인과 층 끝의 색인 갱신, `Index`.
- `src/Shop3.Hybrid/Classical/IndexedJoin.cs` — `FactIndex`, `IndexedJoin`(ADR-033).
- `tests/Shop3.Hybrid.Tests/Classical/RelaxedReachabilityTests.cs` — `PickLab_IndexedJoin_SameVerdictAsTheProver_AtEveryBudget`, `RackLab_IndexedJoin_SameVerdictAsTheProver_AtEveryBudget`(예산을 바꿔 가며 prover 경로 `indexedJoin: false`와 같은 판정).
- `docs/evaluation/benchmark.md` — "색인 join 도달 검사 (ADR-034)" 측정.

## Consequences

- PickLab 20×30/400에서 도달 검사가 약 575 ms → 35 ms, 총 시간이 약 705 → 155 ms로 줄었다. 도달할 수 없는 목표(PickLab 10×20/120, w120 → z10n2)를 증명하는 시간은 약 19.7 s → 1.1 s다.
- 랙 실험실은 대부분의 연언이 axiom 때문에 prover로 남는다. 원래 수 ms라 차이가 없다.
- 이제 PickLab에서 남은 비용은 펼침당 successor(대부분 `OperatorApplication.Apply`)와 목표 projection이다. 목표 projection은 아직 prover로 증명한다.
- 도달 불가능 증명에 남은 1.1 s의 내역은 아직 재지 않았다. closure를 고정점까지 키우므로 층마다 전체 join을 다시 하는 비용이 후보다. 그렇다면 사실 단위 semi-naive로 줄일 수 있다. 이 ADR의 범위가 아니다.
