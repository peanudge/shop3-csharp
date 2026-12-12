# ADR-025: HTN 엔진의 성능은 지금 수준으로 확정한다. 성능만을 위해 고치지 않는다 — APPROVED

- 날짜: 2026-12-11
- 일부 대체됨(amended by): [ADR-038](ADR-038-state-argument-index.md)이 대화형 상태 질의 목표를 더하고, 그 근거로 `src/Shop3/State/MixedState.cs`에 인자별 색인을 허용한다. 그 범위에서는 ADR-038을 따른다.

## Context

HTN 엔진(TheoremProver, Unifier, MixedState, planner의 `Substitution`)은 Lisp 원본을 거의 줄 단위로 옮긴 것이다. 그래서 "더 빠르게 만들 수 있는가"라는 질문이 반복해서 나왔다. 측정 결과는 다음과 같다(`docs/evaluation/benchmark.md`, Release 빌드).

- 실험실 규모(위치 16,384개, 32단계 계획): Lisp 원본 1.16초, C# 0.14초.
- 큰 탐색: blocks p300은 Lisp 6.9초, C# 4.8초. depots pfile18은 4.2초와 5.0초, logistic 60은 1.3초와 1.8초. C#은 Lisp 원본의 0.7–1.4배 시간이 걸린다.
- 남은 병목은 `Substitution.Apply`/`Compose`이다(p300 프로파일). 계획 깊이만큼 길어지는 unifier 구조를 Lisp 원본에서 그대로 옮긴 것이라 Lisp 원본도 복잡도가 같다. 수천 단계짜리 계획에서만 드러난다.

검토한 대안은 두 가지다.

- **unifier의 `Bindings`를 가변으로 바꾸기.** atom은 짧아서 unify 한 번에 바인딩 노드가 1–3개뿐이다. 이득이 거의 없다.
- **Prolog(WAM)식 가변 변수 셀과 trail.** `Substitute`가 만드는 새 Cons와 compose를 없앨 수 있다. 하지만 Lisp의 대입 모델과 달라져서 답 순서와 공유 바인딩 셀 동작(ADR-006)을 맞추기 어렵다. 그러면 Lisp 원본과 같은 계획을 내야 한다는 결정(ADR-001)이 위태로워진다. 변수 셀이 식 안에 들어가므로 SymExpr 표현(ADR-012)도 바꿔야 한다.

사용자는 지금 성능이면 충분하다고 보고, HTN 엔진의 성능을 더 손대지 않기로 정했다.

## Constraint

- `src/Shop3/Proving/`, `src/Shop3/Unification/`, `src/Shop3/State/`, `src/Shop3/Planning/Substitution.cs`를 성능만을 위해 고치지 않는다. 대신 정확성, Lisp 원본과의 일치, 읽기 쉬움을 위한 변경만 한다.
- unifier와 prover의 불변 `Bindings`, planner의 가변 `BindingCell`/`Substitution`을 지금 구조 그대로 둔다. Prolog(WAM)식 가변 변수 셀과 trail을 들이지 않는다.
- 성능 개선을 제안하거나 시작하지 않는다. 다시 검토하려면 다음 조건을 모두 갖춘 뒤 새 ADR을 쓴다.
  - 실제 사용하는 작업이 Release 빌드에서 목표(30단계 계획을 1분 이내)를 넘는다.
  - `dotnet-trace` 같은 프로파일로 병목 위치를 숫자로 보인다.
- 성능을 잴 때는 Release 빌드로 잰다. Debug 빌드 값(Release보다 약 3.5–4배 느림)으로 판단하지 않는다.
- 이 결정은 HTN 엔진에만 적용한다. HybridShop3의 고전 탐색(`src/Shop3.Hybrid/Classical/`)의 성능은 이 ADR과 별개로 다룬다.

## Code references

- `src/Shop3/Proving/TheoremProver.cs` — prover. `FindSatisfiers`(:105)
- `src/Shop3/Unification/Unifier.cs`, `src/Shop3/Unification/Bindings.cs` — 불변 바인딩을 쓰는 unifier
- `src/Shop3/Planning/Substitution.cs` — Lisp처럼 가변 셀을 공유하는 planner 바인딩. 남은 병목이 있는 곳
- `src/Shop3/State/MixedState.cs` — state
- `docs/evaluation/benchmark.md` "큰 탐색", `docs/evaluation/scorecard.md` §2 — 근거 수치
- Lisp 원본: `shop3/unification/unify.lisp` (`unify` :318, `compose-substitutions` :249), `shop3/theorem-prover/`

## Consequences

- 엔진 코드가 Lisp 원본과 1:1에 가깝게 남는다. Lisp 원본과 비교하며 고치기 쉽고, 같은 계획이 나온다는 보장이 유지된다.
- 수천 단계짜리 계획에서는 Lisp 원본과 같은 복잡도(계획 깊이에 비례하는 unifier 비용)가 계속 남는다.
- ADR-020(선형 시간 `shop-union`)처럼 이미 들어간 성능 변경은 그대로 둔다. 이 ADR은 앞으로의 변경에만 적용한다.
