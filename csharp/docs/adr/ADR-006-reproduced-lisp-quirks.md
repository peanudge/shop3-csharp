# ADR-006: Lisp 원본의 특이 동작(공유 바인딩 셀, 중첩 cut, `:all` + `:optimize-cost`)을 그대로 재현 — PROPOSED

- 날짜: 2026-12-04

## Context

ADR-001은 Lisp 원본과 다른 결과를 버그로 본다. Lisp 원본 엔진에는 "버그처럼 보이지만 결과를 바꾸는" 동작이 몇 가지 있고, C# 버전은 이를 일부러 재현했다. 재현이 의도라는 것을 남겨 두지 않으면 나중에 누군가 "고칠" 위험이 있어 기록한다. 차이가 아니라 재현이지만, 같은 이유로 ADR로 둔다.

| 동작 | Lisp 원본 | 결과 |
|---|---|---|
| 공유 바인딩 셀 | `COMPOSE-SUBSTITUTIONS`(unify.lisp:249)가 바인딩 셀 값을 제자리에서 바꾸고, 계획기의 바인딩 목록이 셀을 공유한다 | 자손 작업이 만든 바인딩이 조상이 쥔 셀을 바꾸고, 되돌아가도 남는다. 예: `MUT`은 계획 없음, mut3(가리는 변수 이름)은 `(!OK A)`. 오퍼레이터 머리 단일화는 조상 셀을 바꾸지 않는다(mut4) |
| 중첩 공리의 cut | 바깥 공리의 `%cut%`이 안쪽 공리의 `handler-bind` 안에서 실행된다 | 안쪽 공리가 확정(commit)되고 바깥 공리는 다음 분기를 시도한다 |
| `:which :all` + `:optimize-cost` | 더 싼 계획을 찾으면 그보다 비싼 계획만 버린다 | 결과에 마지막(가장 싼) 계획만 남는 경우가 많다 |
| `:id-first` 반복 사이 상태 유지 | ADR-005 | ADR-005 |

## Constraint

- 계획기의 바인딩 목록은 `Substitution`/`BindingCell`(공유·변경 가능한 셀)로 표현한다. `Compose`는 SUB1 셀의 값을 제자리에서 바꾸고 SUB2 셀을 앞에 붙인다. 불변 `Bindings`로 바꾸거나 셀을 복사하지 않는다. 죽은 셀을 정리하는 최적화도 하지 않는다(계획 트리가 마지막 단일화자를 적용하므로).
- 공리 cut은 동적으로 활성인 가장 안쪽 처리기를 확정한다. 정적 범위(cut이 쓰인 공리)로 바꾸지 않는다.
- `:all` + `:optimize-cost`의 계획 정리는 Lisp 원본의 `dump-higher-cost-plans`/`dump-previous-plans` 순서를 따른다.
- 이 동작들을 바꾸려면 새 ADR을 먼저 쓰고, 고정 테스트(아래)를 같이 바꾼다.

## Code references

- `src/Shop3/Planning/Substitution.cs:63` — `Compose` (셀 제자리 변경), 클래스 주석에 이유
- `src/Shop3/Proving/TheoremProver.cs:407` — `%CUT%` 처리
- `src/Shop3/Planning/Planner.cs:362-395` — `SeekPlansNull` (최적 비용 계획 정리)
- 테스트: `tests/Shop3.Tests/Planning/PlannerTests.cs` (`ComposeMutatesSharedBindings_AsInLisp`, `ComposeMutation_ThroughShadowingVariable_SurvivesBacktracking`, `OperatorUnification_DoesNotMutateAncestorCells`), `tests/Shop3.Tests/Proving/TheoremProverTests.cs` (`Axiom_OuterCut_CommitsInnermostActiveAxiom`), 저장된 정답 결과 `tests/fixtures/toy/optimize.p*-all*`
- Lisp 원본: `shop3/unification/unify.lisp:249-277`, `shop3/theorem-prover/theorem-prover.lisp:455-467, 958-1020`, `shop3/planning-engine/search.lisp:313-389`

## Consequences

- 첫 계획이 Lisp 원본과 같다. 대신 도메인 작성자가 이 동작을 모르면 놀랄 수 있다(예: 되돌아간 뒤에도 변수가 묶여 있음).
- 공유 셀 때문에 `Substitution.Apply`가 계획 깊이에 비례해 느려진다(Lisp 원본도 같은 복잡도). 수천 단계 계획에서만 드러난다(`docs/evaluation/benchmark.md` "큰 탐색").
