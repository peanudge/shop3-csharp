# ADR-041: 상태의 가벼운 사본은 동적 atom만 복사한다 (`FluentPredicates`, `MixedState.FluentAtoms`) — PROPOSED

- 날짜: 2026-12-12
- 관련: [ADR-010](ADR-010-state-journal-backtracking.md)(state journal), [ADR-038](ADR-038-state-argument-index.md)(대화형 상태 질의), 근거 이슈 [#38](https://github.com/peanudge/shop3-csharp/issues/38)

## Context

계획 검사기는 단계마다 "그 단계 뒤의 상태"를 화면에 보여 주려고 사본을 남긴다. 지금 `MixedState.Atoms()`는 정적 atom까지 모든 atom을 새 리스트로 복사한다. 정적 atom은 실험실의 도달 관계나 type처럼 계획 내내 변하지 않는 atom이다.

- #38의 측정: Bioflow에서 사본 한 번에 약 0.13 ms가 들고, 이것이 계획 검사 시간의 약 절반이다.
- 이 저장소의 측정(아래): PickLab 20×30/400은 atom 19,442개 중 동적 atom이 1,000개다. 사본 한 번에 0.12–0.26 ms가 든다.

고려한 대안:

- **구조를 공유하는 불변 사본(journal tag 사이의 차이만 담기):** 사본 수가 많을 때 가장 작다. 하지만 사본을 읽을 때마다 차이를 다시 맞춰야 하고, journal(ADR-010)의 수명과 사본의 수명이 묶인다. 지금 필요한 것은 정적 atom을 빼는 것만으로 충분하다.
- **`Atoms()`가 정적 atom을 빼고 돌려준다:** 플래너의 `:collect-state`(Lisp 원본의 `copy-state`)와 고전 탐색이 모든 atom을 쓰므로 바꿀 수 없다.

## Constraint

- 어떤 predicate가 계획 중에 변할 수 있는지는 `FluentPredicates.Of(domain)`으로 정한다.
  - 동적 predicate는 어떤 operator가 delete하거나 add하는 predicate다. FORALL 효과의 본문 안에 나오는 것도 포함한다. protection은 atom이 아니므로 세지 않는다.
  - 변수로 delete하거나 add하는 operator(예: `(:operator (!!assert ?g) () () ?g)`)가 있으면 모든 predicate를 동적으로 본다(`All`).
- 단계마다 상태 사본을 남기는 쪽은 `MixedState.FluentAtoms(fluents)`로 동적 atom만 복사한다. 정적 atom은 `MixedState.StaticAtoms(fluents)`로 한 번만 꺼낸다. 단계마다 `Atoms()`로 전체를 복사하지 않는다.
- `FluentAtoms`와 `StaticAtoms`는 `Atoms()`의 순서를 그대로 지키며, 둘을 합치면 `Atoms()`와 같은 atom이다. 돌려준 리스트는 새 리스트이고, 이후 상태가 바뀌어도 변하지 않는다.
- `Atoms()`의 동작과 비용은 바꾸지 않는다. 플래너의 `:collect-state`는 지금처럼 `Atoms()`를 쓴다.

## Code references

- `src/Shop3/State/FluentPredicates.cs` — `FluentPredicates.Of`, `Contains`, `All`.
- `src/Shop3/State/MixedState.cs` — `FluentAtoms`, `StaticAtoms`(predicate bucket 단위로 거른다. 정적 predicate의 atom은 훑지 않는다).
- `tests/Shop3.Tests/State/FluentAtomsTests.cs` — 동적 predicate의 정의(FORALL 포함, protection 제외, 변수 효과), 두 목록이 `Atoms()`를 순서대로 나눔, 사본이 이후 변경과 `RetractTo`에 영향을 받지 않음.
- `src/Shop3.Hybrid/Classical/StaticAnalysis.cs` — 고전 탐색의 같은 판정(효과 predicate). 고전 탐색은 정적 axiom까지 다루므로 따로 둔다.

## Consequences

- 단계마다 남기는 사본이 동적 atom 수에 비례한다. 정적 atom이 많은 실험실에서 크게 줄어든다(PickLab 약 1/15).
- 정적 atom을 따로 한 번 꺼내 두어야 화면에 전체 상태를 보일 수 있다. 사본을 쓰는 쪽이 두 목록을 함께 들고 있어야 한다.
- 동적 predicate의 판정이 `StaticAnalysis`와 두 곳에 있다. 규칙을 바꾸면 두 곳을 함께 바꾼다.
