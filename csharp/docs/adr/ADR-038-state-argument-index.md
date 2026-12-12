# ADR-038: 대화형 상태 질의에 응답 시간 목표를 두고, 그 근거로 MixedState에 인자별 색인을 둔다 — PROPOSED

- 날짜: 2026-12-12
- 일부 대체: [ADR-025](ADR-025-htn-engine-performance-settled.md)의 "`src/Shop3/State/`를 성능만을 위해 고치지 않는다"와 "성능 개선을 제안하거나 시작하지 않는다". 이 ADR의 범위(대화형 상태 질의와 `MixedState`의 인자별 색인)에서만 대체한다. 나머지 ADR-025의 결정(prover, unifier, `Substitution`의 구조를 그대로 둔다 등)은 그대로 유효하다.
- 관련: [ADR-001](ADR-001-lisp-shop3-as-oracle.md)(Lisp 원본과 정답 비교), [ADR-010](ADR-010-state-journal-backtracking.md)(state journal), [ADR-032](ADR-032-state-is-a-set-of-atoms.md)(답 순서가 바뀌는 변경의 확인), 근거 이슈 [#35](https://github.com/peanudge/shop3-csharp/issues/35)

## Context

ADR-025는 HTN 엔진의 성능 목표를 "Release에서 30단계 계획을 1분 안에"로 두고, 그 목표를 넘지 않으면 엔진을 성능만을 위해 고치지 않는다고 정했다.

엔진을 앱에 임베드해 계획 검사와 행동 추천에 쓰는 경우가 생겼다(#35, #36). 사용자가 계획의 한 단계를 열면, 앱은 그 상태에서 적용 가능한 행동을 모두 보여 준다. 그 상태에서 operator precondition의 satisfier를 모두 구하는 일이다. 이것은 HTN 탐색이 아니라 대화형 응답 시간이 중요한 작업이고, ADR-025의 목표로는 잴 수 없다.

`MixedState.Candidates(goal)`는 goal에 묶인 인자가 있어도 그 predicate의 atom을 모두 내준다. prover는 그 atom마다 unify를 시도한다. 큰 상태에서는 이 선형 훑기가 비용의 대부분이다.

- 프로파일(2026-12-12, Release, `dotnet-trace collect --profile cpu-sampling`, PickLab 20×30/400 load 2의 계획 경로 7개 상태에서 행동 나열): `TheoremProver.Dispatch` 포함 90.7%, 그 아래 `Unifier.UnifyRaw` 포함 59.3%(자체 32.2%). `MixedState.Candidates` 자체는 0.26%다. 곧 비용은 `Candidates`가 내준 후보 전체에 대한 unify다. 색인을 넣은 뒤에는 prover 함수가 자체 시간 상위 8개에서 사라졌다.
- 측정(같은 날, Release, 계획 경로의 모든 상태에서 가능한 행동을 prover로 나열, 3회 중앙값):

| 문제 | 상태 / 행동 | 원본 `MixedState` | 색인 | 배수 |
|---|--:|--:|--:|--:|
| PickLab 20×30/400 load 1 | 4 / 1,917 | 1,365 ms | 45 ms | ×30 |
| PickLab 20×30/400 load 2 | 7 / 3,416 | 2,508 ms | 63 ms | ×40 |
| BlockerLab 자리 바꾸기, 바쁜 팔 4 | 7 / 133 | 2.1 ms | 0.9 ms | ×2.3 |
| RackLab 4랙 / 4 tube | 13 / 910 | 5,748 ms | 5,870 ms | 같음 |

- #35가 이 엔진을 복사해 쓰는 쪽(SLAB shop3-lwr)에서 잰 값: 계획 하나의 모든 상태에서 행동 나열이 전체 중앙값 232 → 16–20 ms(×12), 가장 느린 경우(ScaleLab) 2,202–2,249 → 77–89 ms(×28), Bioflow passage 547 → 36–40 ms(×14). 계획 검사(단계 적용과 목표 검사)와 HTN refinement는 차이가 없었다.
- RackLab에서 차이가 없는 것은 precondition의 앞쪽 literal에 묶인 인자가 없어 색인을 쓸 수 없기 때문이다. 이 경우 비용은 literal 순서에서 온다. 이 ADR의 범위 밖이다.

고려한 대안:

- **첫 인자만 색인한다:** 작지만 `(reachable ?to ?from)`처럼 묶인 인자가 첫 자리가 아닌 literal을 놓친다.
- **임베드하는 쪽이 prover를 우회하는 matcher를 직접 짠다:** 엔진은 그대로지만, "엔진과 같은 방식으로 증명한다"는 임베드의 목적을 잃는다.
- **prover가 literal 순서를 바꾼다:** 답 순서가 바뀌어 Lisp 원본과 같은 계획을 낸다는 보장(ADR-001)이 위태롭다. 채택하지 않았다.

## Constraint

- **대화형 상태 질의 목표:** 엔진을 임베드해 대화형으로 쓸 때, 계획 경로의 한 상태에서 적용 가능한 행동을 모두 나열하는 일은 Release에서 100 ms 안에 끝나야 한다. 이 목표는 ADR-025의 HTN 계획 시간 목표와 별개다. (숫자는 사용자의 승인을 기다린다.)
- `MixedState`는 (predicate, 인자 위치, 인자 값)마다 atom 목록(색인)을 둔다.
  - 각 색인 목록은 그 predicate bucket과 같은 위치에서 같은 순서로 넣고 뺀다. 그래서 색인 목록은 언제나 bucket에서 그 인자를 가진 atom만 순서를 지켜 고른 부분열이다. 색인 목록의 순서를 따로 정하거나 정렬하지 않는다.
  - `Candidates(goal)`은 goal에 묶인 인자(변수도 리스트도 아닌 인자)가 있으면, 그 인자들의 색인 목록 중 가장 짧은 것을 내준다. 묶인 인자의 색인 목록이 비어 있으면 빈 목록을 내준다. 묶인 인자가 없으면 지금처럼 bucket 전체를 내준다.
  - 색인이 답할 수 없는 atom(인자에 변수가 있거나, 꼬리가 변수이거나 dotted인 atom)은 predicate마다 센다. 그런 atom이 하나라도 있는 동안은 그 predicate의 bucket 전체를 내준다.
  - `Add`, `Delete`, `RetractTo`는 색인을 함께 갱신한다. journal(ADR-010)의 구조는 바꾸지 않는다. `Candidates`가 내준 사본은 이후의 변경에 영향을 받지 않는다(copy-on-write).
- 이 변경이 답의 순서를 바꾸지 않음을 ADR-001의 정답 비교로 확인한다. `dotnet test Shop3.slnx`의 Oracle 테스트 전체가 통과해야 한다. `MixedState`를 다시 고칠 때도 같다.
- ADR-025의 나머지 제약은 그대로 따른다. prover, unifier, `Substitution`의 구조를 성능만을 위해 고치지 않는다. 대신 새 성능 변경은 이 ADR처럼 목표, 프로파일, 측정을 갖춘 새 ADR로 한다.

## Code references

- `src/Shop3/State/MixedState.cs` — `IndexKey`(:69), `IndexAdd`(:91), `IndexRemove`(:104), `Bucket.Unindexed`(:21), `Candidates`(:187, 가장 짧은 색인 목록).
- `tests/Shop3.Tests/State/MixedStateTests.cs` — `Index_AfterRetract_IsBucketFiltered`, `Index_NonGroundAtom_ScansWholePredicateUntilRemoved`, `Index_SnapshotUnchangedWhenIndexListChanges`. `GroundGoal_HitAndMiss_PartialVarReturnsAll`은 묶인 인자가 있는 goal이 그 인자의 atom만 받는다고 바꿨다.
- `tests/Shop3.Tests/Tutorial/Ch02_UnificationTests.cs` — `Step11_GoalAgainstStateAtoms`(같은 이유로 바꿨다).
- 같은 구현을 먼저 쓴 곳: SLAB `shop3-lwr/src/Shop3/State/MixedState.cs`, 설계 설명 SLAB `docs/adr/0196-shop3-lwrs-state-indexes-atoms-by-argument.md`.
- Lisp 원본: `shop3/theorem-prover/` — 원본의 state는 predicate별 목록만 둔다. 이 색인은 그 목록을 순서를 지켜 거르기만 한다.

## Consequences

- 묶인 인자가 있는 literal은 predicate 전체를 훑지 않고 색인에서 찾는다. 행동 나열이 큰 상태에서 수십 배 빨라진다(위 표).
- 답의 순서는 원본과 같다. Oracle 테스트 481개가 그대로 통과한다.
- atom 하나를 인자 수만큼 더 저장한다. 메모리와 `Add`/`Delete` 비용이 arity에 비례해 는다.
- 묶인 인자가 없는 literal이 앞에 오는 precondition(예: RackLab)은 빨라지지 않는다.
- `Candidates`의 결과가 "변수가 있는 goal은 predicate 전체를 받는다"는 Lisp 원본의 동작과 달라진다. 내준 atom 중 unify에 실패할 것만 빠지므로 prover의 답은 같다. 이 동작을 직접 고정한 테스트 2개를 바꿨다.
