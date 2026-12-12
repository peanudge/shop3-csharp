# ADR-042: 엔진 밖에서 상태를 묻고 바꾸는 공개 API는 `ShopState` 하나로 감싼다 — APPROVED

- 날짜: 2026-12-12
- 관련: [ADR-010](ADR-010-state-journal-backtracking.md)(state journal), [ADR-025](ADR-025-htn-engine-performance-settled.md)(`Bindings`/`Substitution`), [ADR-039](ADR-039-applicable-actions.md), [ADR-040](ADR-040-try-apply-failure-cause.md), [ADR-041](ADR-041-fluent-atoms-copy.md), 근거 이슈 [#39](https://github.com/peanudge/shop3-csharp/issues/39)

## Context

엔진을 임베드한 프로그램은 계획 검사, 시뮬레이션, 행동 추천을 엔진과 같은 방식으로 하려고 한다. 그러려면 `MixedState`, `TheoremProver`, `OperatorApplication`, `Bindings`, `Substitution`, `ProtectionList`가 필요하다. 이들은 모두 `internal`이라, 지금은 `InternalsVisibleTo`를 더하거나 복사본의 `Shop3.csproj`를 고쳐야 닿는다.

고려한 대안:

- **내부 타입을 `public`으로 바꾼다:** 공개 범위가 엔진 내부 구조 전체로 넓어진다. 예를 들어 `Bindings`의 연결 리스트, `MixedState`의 bucket, ADR-025와 ADR-038의 최적화가 공개 계약이 된다. 그러면 이후의 성능 작업이 공개 API를 깨게 된다.
- **기능마다 정적 helper를 둔다:** 호출하는 쪽이 prover, 상태, protection을 따로 들고 맞춰야 한다. protection과 journal을 함께 되돌리는 일(`RetractTo`)을 호출하는 쪽이 틀리기 쉽다.

## Constraint

- 엔진 밖에서 상태를 묻고 바꾸는 일은 공개 클래스 `ShopState`로만 한다. 만드는 곳은 `Shop3Library.CreateState(problem)`, `CreateState(domainName, atoms)`, `CreateState(domain, atoms)`다.
- `ShopState`는 엔진의 내부 타입을 감싸기만 한다. 같은 판단을 따로 구현하지 않는다.
  - `Holds`, `Satisfiers`: `TheoremProver`(axiom, 평가, 도메인 함수 포함).
  - `TryApply`: `OperatorApplication.TryApply`(ADR-040). protection은 상태 안에 들고 있다.
  - `Tag`, `RetractTo`: journal(ADR-010). protection도 함께 되돌린다.
  - `FluentAtoms`, `StaticAtoms`: ADR-041.
  - `ApplicableActions`: ADR-039.
- 공개 시그니처에 내부 타입(`MixedState`, `TheoremProver`, `Bindings`, `Substitution`, `ProtectionList`)을 내보내지 않는다. 값은 s-expression(`object`, `Symbol`)으로 주고받는다. `Satisfiers`의 답은 query 변수에서 값으로 가는 사전이다.
  - 예외: 실패 원인 `ApplyFailure`는 공개로 바꿔 그대로 쓴다. 이미 s-expression만 담기 때문이다.
- `Shop3`의 `InternalsVisibleTo`는 테스트와 `Shop3.Hybrid`에만 둔다. 공개 API의 동작은 `InternalsVisibleTo`가 없는 프로젝트(`tests/Shop3.Scenarios`)에서 검사한다.

## Code references

- `src/Shop3/ShopState.cs` — `ShopState`, `ApplyResult`.
- `src/Shop3/Shop3Library.cs` — `CreateState` 세 개.
- `src/Shop3/Planning/OperatorApplication.cs` — `ApplyFailure`(공개로 바꿈).
- `tests/Shop3.Scenarios/ShopStateScenarios.cs` — 공개 API만 쓴다. 상태 만들기, 단계 적용, 목표 확인, 실패 원인, 변수 binding과 비용, axiom이 있는 satisfier, 되돌리기, 사본, 가능한 행동, protection과 되돌리기를 검사한다.

## Consequences

- 임베드하는 쪽이 `InternalsVisibleTo` 없이 엔진과 같은 방식으로 묻고 적용하고 되돌린다.
- 내부 구조(ADR-010, ADR-025, ADR-038)는 공개 계약에 들어가지 않으므로, 이후에 바꿔도 `ShopState`만 맞추면 된다.
- `ShopState`는 한 스레드에서 쓴다. prover와 journal이 상태를 가지기 때문이다.
- `Satisfiers`는 답마다 사전을 만든다. 답이 아주 많은 질의에서는 내부 `Bindings`보다 비싸다.
