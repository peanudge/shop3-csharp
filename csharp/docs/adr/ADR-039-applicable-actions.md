# ADR-039: 상태에서 적용 가능한 ground action은 `ApplicableActions`가 prover로 나열한다 — PROPOSED

- 날짜: 2026-12-12
- 관련: [ADR-001](ADR-001-lisp-shop3-as-oracle.md)(Lisp 원본에 충실한 답 순서), [ADR-027](ADR-027-lifted-classical-search.md)(고전 탐색의 lifted successor), [ADR-038](ADR-038-state-argument-index.md)(이 나열의 속도를 좌우하는 상태 색인), 근거 이슈 [#36](https://github.com/peanudge/shop3-csharp/issues/36)

## Context

엔진을 앱에 임베드해 계획 검사나 행동 추천에 쓰는 쪽은 "이 상태에서 적용할 수 있는 ground action은 무엇인가?"를 묻는다. 지금 이 계산은 고전 탐색 안(`LiftedSuccessors`, `Grounder`)에만 있다. 그런데 거기서는 `MixedState`가 아니라 탐색 전용 `SearchState`(정수 id)를 쓰고, `:action`만 다룬다. 그래서 임베드하는 쪽이 operator마다 precondition을 표준화하고, `TheoremProver`로 satisfier를 모두 구하고, head를 묶는 일을 직접 짠다. #36의 시험 구현은 이 방식으로 상태 715개, 행동 145,418개에서 기존 구현과 같은 집합을 냈다.

고려한 대안:

- **`LiftedSuccessors`를 공개한다:** 탐색 전용 `SearchState`와 색인 join(ADR-033)에 묶여 있고, `:action`만 다룬다. 임베드하는 쪽의 `MixedState`에 바로 쓸 수 없다.
- **답을 정렬해 돌려준다:** 순서가 상태의 이력과 무관해진다. 하지만 prover가 내는 순서(Lisp 원본에 충실한 순서)를 버리고, 정렬 비용을 모두가 낸다. 정렬은 필요한 쪽이 한다.

## Constraint

- 상태에서 적용 가능한 ground action은 `Shop3.Planning.ApplicableActions`로 나열한다. 같은 계산을 다른 곳에 다시 짜지 않는다. 대신 이 클래스를 쓴다. 고전 탐색(`Shop3.Hybrid/Classical`)의 `LiftedSuccessors`와 `Grounder`는 탐색 전용으로 그대로 둔다.
- operator의 표준화(변수 이름 바꾸기)는 `ApplicableActions`를 만들 때 domain당 한 번만 한다. `In(prover, state)`은 증명만 한다.
- 나열의 정의: domain의 operator마다 precondition의 satisfier를 `TheoremProver.FindSatisfiers(justOne: false)`로 모두 구하고, 각 satisfier로 head를 묶는다.
  - 내부 operator(`!!`로 시작, SHOP3가 모든 domain에 넣는 `!!INOP` 포함)는 나열하지 않는다.
  - 같은 head는 처음 satisfier에서 한 번만 낸다.
  - satisfier로도 ground가 되지 않는 head는 내지 않는다.
  - 상태를 바꾸지 않는다.
- 순서: operator는 domain의 정의 순서, 한 operator 안에서는 prover가 satisfier를 내는 순서다. 정렬하지 않는다. 이 순서가 상태에 atom이 들어온 순서에 따라 달라진다는 것과 "정해진 순서가 필요하면 호출하는 쪽이 정렬한다"를 XML 문서에 적는다.
- 지금은 `internal`이다. 공개 API는 #39에서 이 클래스를 감싸 정한다.

## Code references

- `src/Shop3/Planning/ApplicableActions.cs` — `ApplicableActions`(생성자에서 표준화, `In`에서 나열), `ApplicableAction`(head와 operator).
- `tests/Shop3.Tests/Planning/ApplicableActionsTests.cs` — 순서(정의 순서, prover 순서, atom 이력에 따른 차이), 같은 head 한 번, ground가 아닌 head 제외, 정적 atom만 있는 상태, 적용 가능한 행동이 없는 상태, 나열한 행동을 `OperatorApplication.Apply`가 받는지.
- `tests/Shop3.Hybrid.Tests/Classical/ApplicableActionsTests.cs` — 무작위 경로의 모든 상태에서 `LiftedSuccessors`와 같은 ground action 집합(BlockerLab, PickLab, RichDelivery).

## Consequences

- 임베드하는 쪽은 엔진의 prover로 같은 답을 얻는다. 직접 짠 나열과 엔진의 동작이 어긋날 일이 없다.
- 답의 순서가 상태의 이력에 따라 달라진다. 화면에 고정된 순서가 필요한 쪽은 직접 정렬해야 한다.
- 이 나열의 속도는 상태 질의의 속도를 따른다. 묶인 인자가 있는 literal은 ADR-038의 색인이 빠르게 하지만, precondition의 앞쪽 literal에 묶인 인자가 없으면 느리다(예: RackLab).
