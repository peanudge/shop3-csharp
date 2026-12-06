# ADR-005: `:id-first`/`:id-all`은 반복 사이 상태 유지까지 Lisp 원본대로 재현 — PROPOSED

- 날짜: 2026-12-04

## Context

설계 §5.3은 `:id-first`가 Lisp 원본 자체에 문제가 있다고 보고(Getting Started §5), Lisp 원본의 동작을 그대로 재현하고 ADR로 기록하라고 정했다.
Lisp 원본의 `ID-SEARCH`(shop3.lisp:318-360)는 깊이 한도 0, 1, 2, …로 `SEEK-PLANS`를 반복하는데, 반복 사이에 아무것도 초기화하지 않는다.

- 상태: 마지막 선택 지점 이후의 변경은 되돌려지지 않은 채 다음 반복으로 넘어간다.
- 찾은 계획, 최적 비용, 공유 바인딩 셀(ADR-006)도 그대로 남는다.
- 사용자의 `:depth-cutoff`는 무시된다(반복 깊이가 덮어씀).
- 한 반복이 이전 반복과 정확히 같은 수의 전개(expansion)와 추론(inference)을 하면 멈춘다.

그 결과 `../docs/getting-started/delivery.lisp`에서 `:which :id-first`는 계획을 찾지 못한다(SBCL `PLANS 0`). 고친 동작은 Lisp 원본과 다른 계획을 내므로 ADR-001에 따라 재현을 택한다.

## Constraint

- `IdSearch`는 반복 사이에 상태, 찾은 계획, 최적 비용, 바인딩 셀을 초기화하지 않는다. Lisp 원본의 반복 종료 조건(시간 만료, 계획을 찾았고 계속할 이유가 없음, 전개·추론 수가 직전 반복과 같음)을 그대로 쓴다.
- 이 동작을 "버그 수정"으로 바꾸지 않는다. 실험실 도메인에서 반복 심화 탐색이 필요하면 `:id-first` 대신 `:which :shallowest`나 `:depth-cutoff`를 쓰게 한다. Lisp 원본과 다른 반복 심화가 꼭 필요하면 새 `Which` 값으로 추가하고 새 ADR을 쓴다.
- 이 동작의 기대값은 저장된 정답 결과에서 가져온다. 손으로 기대값을 정하지 않는다.

## Code references

- `src/Shop3/Planning/Planner.cs:168-193` — `IdSearch`와 그 주석
- 저장된 정답 결과: `tests/fixtures/getting-started/delivery.idfirst.*` (`PLANS 0`), `delivery.idall.*`, `delivery.idfirst-optimize.*`, `tests/fixtures/toy/optimize.p200-idfirst.*`, `optimize.p200-idall.*`, `tests/fixtures/toy/ordering.p3-idfirst.*`, `ordering.p3-idall*`, `tests/fixtures/toy/basic.idfirst.*`
- `../docs/getting-started/README.md` §5 — 사용자에게 알리는 주의 문구
- Lisp 원본: `shop3/shop3.lisp:318-360` (`id-search`)

## Consequences

- `:id-first`가 Lisp 원본과 같은 (이상한) 결과를 낸다. Lisp 원본과 비교 가능하다는 이점이 있지만, 사용자에게는 쓰지 말라고 안내해야 한다.
- `:verbose :plans`와 함께 쓸 때 Lisp 원본이 내는 타입 오류는 재현하지 않는다. C#은 `:verbose`를 출력에 쓰지 않는다(ADR-003).
