# ADR-033: lifted successor의 양의 literal은 prover 대신 인자 색인 join으로 찾는다 — APPROVED

- 날짜: 2026-12-12 (2026-12-12 사용자 승인)
- 대체: [ADR-027](ADR-027-lifted-classical-search.md)의 "successor" 중 "연언의 양의 literal을 join 순서로 늘어놓은 식을 **증명한다**"는 부분(무엇으로 증명하는가), 그리고 [ADR-030](ADR-030-cost-based-join-order.md)의 "후보 순서" 중 successor의 satisfier 순서. 나머지 ADR-027과 ADR-030의 결정은 그대로 유효하다.
- 일부 대체됨: [ADR-034](ADR-034-indexed-join-for-reachability.md)이 도달 검사의 층 join도 색인 join으로 한다.
- 관련: [ADR-025](ADR-025-htn-engine-performance-settled.md)(HTN 엔진의 성능은 고치지 않는다), [ADR-032](ADR-032-state-is-a-set-of-atoms.md)(상태는 atom의 집합이다. 색인은 고전 탐색 안의 사본이다), 근거 이슈 [#24](https://github.com/peanudge/shop3-csharp/issues/24)

## Context

(lifted successor는 노드를 펼칠 때마다 action의 precondition을 그 state에서 증명해 ground head를 찾는다. 이 일을 노드마다 반복하므로 탐색 시간의 대부분이 여기에 든다.)

ADR-030의 비용 모델은 prover가 `MixedState`를 읽는 방식을 가정한다. 인자가 모두 묶인 atom은 해시 확인이고, 그 밖의 atom은 그 술어의 사실을 모두 훑는다. 이슈 #24의 실험실 도메인 재측정에서 두 가지가 드러났다.

- **정적 조건을 노드마다 다시 증명한다.** `!PickFromRackSlot`의 조건 12개 중 9개(`type-of`, `slot-of`, `compatible`, `reachable` 등)는 탐색 내내 같다. 그런데 노드마다 처음부터 다시 join한다.
- **순서가 state의 구조에 묶인다.** 인자 색인이 있는 파생 state에서는 비용 모델이 틀린 순서를 고른다. 실험에서 색인 창고에 Scan 모델의 순서를 쓰면 Index 모델의 순서보다 약 10배 느렸다.

고려한 대안과 측정(2026-12-12, PickLab·RackSlot 합성 도메인, 노드 12개)은 다음과 같다.

- **비용 모델을 옵션으로 바꿔 끼운다(`HybridOptions.FactLookup`):** upstream state에서는 효과가 없다. 잘못 켜면 1.6~3.5배 느려진다. 색인 state의 순서 문제만 고치고, 정적 조건을 반복하는 문제는 남는다. 채택하지 않았다.
- **`MixedState`에 인자 색인을 둔다:** ADR-025가 막는다.
- **고전 탐색 전용 인자 색인 join (채택):** 정적 사실은 `Plans`마다 한 번, 노드의 동적 사실은 펼칠 때마다 색인한다. join만 보면 prover보다 7~37배 빨랐고, 찾는 head의 집합은 모든 노드에서 같았다. 색인을 고전 탐색이 직접 만들므로 planning state의 구조와 무관하다.
- **부모 노드의 successor를 재사용하는 증분 방식:** 큰 실험실에서 successor의 93~100%가 부모와 같아서 잠재력이 크다. 그러나 구현과 검증이 가장 어렵다. 이 ADR 뒤에 남는 비용(effect 적용)을 보고 다시 검토한다.

## Constraint

### 무엇을 색인 join으로 찾는가

- lifted successor(`LiftedSuccessors.Expand`)는 action의 DNF 연언마다 양의 literal의 satisfier를 `IndexedJoin`으로 찾는다. prover(`TheoremProver.FindSatisfiers`)로 찾지 않는다.
  - 대신 연언에 색인이 답할 수 없는 literal이 하나라도 있으면 그 연언만 지금처럼 prover로 증명한다. 그런 literal은 axiom으로 정의된 술어(`StaticAnalysis.IsAxiom`, `:types`의 axiom 포함)의 atom, 그리고 변수가 든 리스트 인자를 가진 atom이다.
- 부정 literal, `forall`, 원래 precondition 전체는 지금처럼 `OperatorApplication.Apply`가 ground head마다 다시 확인한다. 색인 join은 양의 literal만 본다.
- 다음 state는 지금처럼 `OperatorApplication.Apply`로 만든다. 고전 탐색만의 effect 계산을 두지 않는다(ADR-027).
- 도달 검사(`RelaxedReachability`)와 목표 projection(`GoalProjection`)은 이 ADR의 범위가 아니다. 지금처럼 prover로 증명한다.

### 색인

- 색인(`FactIndex`)은 술어별 사실 목록과 (술어, 인자 자리, 값)별 사실 목록을 가진다. 값은 `LispEqualComparer`로 비교한다.
- 정적 술어의 사실은 `LiftedSuccessors`를 만들 때(`Plans`마다) 시작 state에서 한 번 색인한다. 탐색 중에는 다시 만들지 않는다.
- 동적 술어의 사실은 노드를 펼칠 때마다 그 노드의 동적 atom을 id 순서로 색인한다.
- `MixedState`와 prover는 바꾸지 않는다(ADR-025). 색인은 고전 탐색 안에서만 쓴다.

### join

- atom마다, 고정된 인자 자리(상수이거나 앞의 atom이 묶은 변수) 중 사실이 가장 적은 자리의 목록을 읽는다. 고정된 자리가 없으면 그 술어의 사실을 모두 읽는다. 읽은 사실마다 나머지 고정 자리를 비교하고 자유 변수를 묶는다.
- atom의 순서는 ADR-030의 `JoinOrder`로 고른다. 비용은 색인이 읽는 대로 센다. 고정된 자리가 있는 atom은 바인딩 하나당 `1 + n / d`이고, `d`는 그중 가장 선택적인 자리의 값의 수다. 고정된 자리가 없으면 `1 + n`이다(`JoinStats.Indexed`). prover로 증명하는 연언은 ADR-030의 scan 비용 그대로다.

### 후보 순서

- 후보 순서는 action 정의 순서, 그다음 DNF 연언 순서, 그다음 그 연언의 satisfier 순서다.
  - 색인 join의 satisfier 순서: join 순서로 깊이 우선, atom마다 읽은 목록의 순서. 목록은 사실을 넣은 순서다. 정적 사실은 시작 state의 `Atoms()` 순서, 동적 사실은 id 순서(처음 본 순서)다.
  - prover로 증명하는 연언의 순서는 ADR-030 그대로다.
- 결과는 같은 problem에서 결정적이다. 작업용 state가 앞의 적용으로 바뀌어도 색인 join의 순서는 바뀌지 않는다.
- 같은 노드에서 찾는 ground head의 **집합**은 prover로 찾을 때와 같아야 한다. 순서와 그로 인한 계획은 달라져도 된다. 테스트의 기대값은 지금처럼 "계획을 적용한 마지막 state가 목표를 만족하는가"와 계획 길이로 정한다(ADR-023, ADR-027).

## Code references

- `src/Shop3.Hybrid/Classical/IndexedJoin.cs` — `FactIndex`(색인), `IndexedJoin.TryCompile`(색인이 답할 수 있는 연언만 컴파일), `IndexedJoin.Satisfiers`(join).
- `src/Shop3.Hybrid/Classical/LiftedSuccessors.cs` — `Prepare`(연언마다 색인 join 또는 prover 식), 생성자의 정적 색인, `DynamicIndex`(노드의 동적 색인), `Expand`.
- `src/Shop3.Hybrid/Classical/JoinOrder.cs` — `Estimate.Prove`의 색인 비용, `JoinStats.Indexed`.
- `tests/Shop3.Hybrid.Tests/Classical/LiftedSuccessorsTests.cs` — `Expand_IndexedJoin_SameHeadsAsTheProver_InAFixedOrder`, `Expand_IndexedJoin_PickLab_SameHeadsAsTheProver`, `Expand_IndexedJoin_CandidateOrder_IsTheNodesAtomOrder`, 그리고 prover 경로(`indexedJoin: false`)의 순서 테스트.
- `tests/Shop3.Hybrid.Tests/Classical/JoinOrderTests.cs` — `Order_PickLab_ScanStartsFromTheTypePairs_IndexFromThePlacedLabware`(같은 연언이 scan 비용과 색인 비용에서 다른 순서를 고름).
- `docs/evaluation/benchmark.md` — "색인 join successor (ADR-033)" 측정.

## Consequences

- 정적 조건이 많은 도메인에서 노드당 successor 비용이 줄었다. PickLab 20×30/400에서 펼침당 약 90 ms → 14~17 ms, RackSlot 20×30에서 약 490 ms → 250 ms다. 수치는 `docs/evaluation/benchmark.md`에 있다.
- successor의 속도가 planning state의 구조(색인이 있는가)에 좌우되지 않는다. 파생 프로젝트가 색인 있는 state를 써도 순서 문제가 생기지 않는다.
- axiom 술어를 precondition에 쓰는 연언(`:types`, builder type이 axiom이 되는 도메인, 예: 랙 실험실)은 이득이 없다. 지금처럼 prover로 증명한다.
- 남은 successor 비용은 대부분 `OperatorApplication.Apply`다. ground head마다 precondition 전체를 다시 증명하고 effect를 적용한다. 증분 successor로 줄일 수 있으나 이 ADR의 범위가 아니다.
- 노드마다 동적 사실을 색인하는 비용이 든다. 동적 atom 수에 비례한다(PickLab 1,000개에서 노드당 1 ms 안팎).
- 이슈 #24 도메인에서는 이제 도달 검사가 시간의 대부분이다(PickLab 20×30/400 load 1에서 703 ms 중 574 ms). 도달 검사는 prover로 증명하므로 색인 state 문제도 그대로 남는다.
