# Architecture Decision Records (ADR)

이 프로젝트의 설계 결정을 기록한다. 사람뿐 아니라 **에이전트가 읽고 그대로 따르는 제약**으로 쓰는 것이 목적이다.

## 파일 규칙

- 위치: `docs/adr/ADR-NNN-<kebab-case-title>.md` (번호는 001부터, 재사용하지 않음)
- 새 ADR은 `docs/adr/TEMPLATE.md`를 복사해서 작성한다.
- 기존 결정을 바꿀 때는 기존 ADR을 고치지 말고 새 ADR을 쓴 뒤, 기존 ADR의 상태를 `SUPERSEDED by ADR-NNN`으로 바꾼다.
- 아래 **목록**에 한 줄씩 추가한다.

## 상태 값

| 상태 | 의미 | 에이전트의 취급 |
|---|---|---|
| `PROPOSED` | 검토 중 | 참고만 함. 사용자가 승인하기 전까지 제약으로 쓰지 않음 |
| `APPROVED` | 유효한 결정 | 반드시 따름 |
| `DEPRECATED` | 더 이상 유효하지 않음 | 무시함 |
| `SUPERSEDED by ADR-NNN` | 다른 ADR로 대체됨 | 무시하고 대체한 ADR을 따름 |

## 작성 원칙

1. **제목에 번호와 상태를 함께 적는다** — `# ADR-012: State Management — APPROVED`.
   오래된 ADR을 잘못 읽어도 상태를 보고 바로 걸러낼 수 있다.
2. **맥락은 짧게, 이유는 분명하게** — 이 규칙이 왜 생겼는지 적는다.
   이유를 알아야 규칙에 딱 맞지 않는 상황에서도 결정의 취지에 맞게 판단할 수 있다.
3. **제약은 명령문으로 쓴다(핵심)** — "~하는 편이 좋다", "~를 선호한다"처럼 해석의 여지를 남기지 않는다.
   - 나쁜 예: "가능하면 불변 컬렉션을 쓰는 편이 좋다."
   - 좋은 예: "State는 `ImmutableHashSet<Atom>`으로 표현한다. 탐색 중 State를 제자리에서 수정하지 않는다."
   - 금지 조항을 쓸 때는 "대신 무엇을 하라"를 반드시 함께 쓴다.
4. **코드 참조를 단다** — 결정이 적용되는 파일, 또는 따라 할 예시 코드의 경로(`path/to/File.cs:line`)나 링크를 적는다.
   Lisp 원본에서 가져온 결정이면 Lisp 원본의 파일 경로도 적는다.

## 목록

| ADR | 제목 | 상태 |
|---|---|---|
| [ADR-001](ADR-001-lisp-shop3-as-oracle.md) | Lisp 원본의 실행 결과를 정답으로 사용 | APPROVED |
| [ADR-002](ADR-002-lisp-text-front-end-differences.md) | Lisp 텍스트 입력(읽기·로드)의 의도적 차이 | PROPOSED |
| [ADR-003](ADR-003-search-option-differences.md) | 탐색 옵션의 의도적 차이 (시간 제한, `:random`, `:state-type`, `:verbose`) | PROPOSED |
| [ADR-004](ADR-004-cli-tree-one-line.md) | CLI `--tree`는 계획 트리를 한 줄로 출력 | PROPOSED |
| [ADR-005](ADR-005-id-first-reproduced.md) | `:id-first`/`:id-all`은 반복 사이 상태 유지까지 Lisp 원본대로 재현 | PROPOSED |
| [ADR-006](ADR-006-reproduced-lisp-quirks.md) | Lisp 원본의 특이 동작(공유 바인딩 셀, 중첩 cut, `:all` + `:optimize-cost`)을 그대로 재현 | PROPOSED |
| [ADR-007](ADR-007-library-thread-safety.md) | `Shop3Library`는 준비 후 `FindPlans` 동시 호출을 지원 | PROPOSED |
| [ADR-008](ADR-008-json-domain-language.md) | 도메인 정의는 별도로 설계한 JSON 언어를 주 입력 형식으로 삼는다 | APPROVED |
| [ADR-009](ADR-009-json-plan-output.md) | 계획 결과는 입력 JSON과 같은 값 표기의 JSON으로도 내보낸다 | APPROVED |
| [ADR-010](ADR-010-state-journal-backtracking.md) | 탐색 상태는 하나를 고쳐 쓰고 변경 기록으로 되돌린다 (Prolog trail 방식) | APPROVED |
| [ADR-011](ADR-011-symexpr-term.md) | 문서의 용어는 "S-식" 대신 SymExpr | APPROVED |
| [ADR-012](ADR-012-engine-works-on-symexpr.md) | 엔진은 domain 지식을 SymExpr로 다루고, C# 타입은 바깥 층에만 둔다 | APPROVED |
| [ADR-013](ADR-013-shop3-terminology.md) | 문서의 용어는 SHOP3 원본의 용어를 그대로 쓴다 | APPROVED |
| [ADR-014](ADR-014-explain-by-plain-question.md) | 문서는 개념을 이름만 대지 않고, 그 개념이 묻는 질문으로 풀어서 설명한다 | APPROVED |
| [ADR-015](ADR-015-symexpr-stays-object.md) | SymExpr 값은 `object`로 담는다 (C# 15 union·클래스 계층을 쓰지 않는다) | APPROVED |
| [ADR-016](ADR-016-method-without-branch.md) | 분기가 하나인 메서드는 `Branch` 없이 `Method(head, pre, subtasks)`로 쓴다 | APPROVED |
| [ADR-017](ADR-017-hybrid-goal-tasks.md) | HybridShop3: APL의 goal task를 별도 프로젝트로 더한다 | SUPERSEDED by ADR-018 |
| [ADR-018](ADR-018-goal-tasks-only-in-hybrid.md) | goal task는 `HybridShop3Library`만 푼다 (켜고 끄는 옵션 없음) | SUPERSEDED by ADR-023 |
| [ADR-019](ADR-019-hybrid-search-guidance.md) | goal task 탐색은 깊이 우선 그대로 두고, 완화 분석으로 가지치기와 순서만 더한다 | SUPERSEDED by ADR-022 |
| [ADR-020](ADR-020-linear-shop-union.md) | prover의 답 합치기(`shop-union`)는 결과를 그대로 두고 선형 시간에 계산한다 | APPROVED |
| [ADR-021](ADR-021-goal-task-definition.md) | goal task의 정의 — 지금 state에서 `g`가 증명될 때까지 정제하는 task이고, `g`는 부분 조건이다 | APPROVED |
| [ADR-022](ADR-022-hybrid-classical-goal-search.md) | goal task는 기본으로 고전 해결기(grounding + GBFS + h_FF)로 풀고, 풀 수 없으면 깊이 우선으로 푼다 | SUPERSEDED by ADR-023 |
| [ADR-023](ADR-023-action-schema-goal-tasks.md) | goal task는 선언된 ActionSchema(`:action`)만으로 고전 탐색이 푼다. 깊이 우선 경로는 없다 | APPROVED |
| [ADR-024](ADR-024-classical-search-term.md) | goal task 안의 탐색은 "고전 탐색(classical search)"이라고 부른다 | APPROVED |
| [ADR-025](ADR-025-htn-engine-performance-settled.md) | HTN 엔진의 성능은 지금 수준으로 확정한다. 성능만을 위해 고치지 않는다 | APPROVED (amended by ADR-038) |
| [ADR-026](ADR-026-builder-types.md) | 빌더에서 type 계층을 선언하고 변수에 type을 붙인다 | APPROVED |
| [ADR-027](ADR-027-lifted-classical-search.md) | 고전 탐색은 grounding하지 않는다. successor는 lifted로, h_FF는 목표 projection 위에서 | APPROVED |
| [ADR-028](ADR-028-max-steps-per-goal-default.md) | `MaxStepsPerGoal`의 기본값은 100이다 | APPROVED |
| [ADR-030](ADR-030-cost-based-join-order.md) | 고전 탐색의 join 순서는 술어별 사실 수로 추정한 비용이 가장 작은 순서다 | APPROVED |
| [ADR-032](ADR-032-state-is-a-set-of-atoms.md) | 세계 상태는 사실(ground atom)의 집합이고, effect는 지울 목록과 더할 목록이다 (표현력과 HTN을 위해) | APPROVED |
| [ADR-033](ADR-033-indexed-join-for-successors.md) | lifted successor의 양의 literal은 prover 대신 인자 색인 join으로 찾는다 | APPROVED |
| [ADR-034](ADR-034-indexed-join-for-reachability.md) | 도달 검사의 층 join도 prover 대신 인자 색인 join으로 한다 | APPROVED |
| [ADR-035](ADR-035-fallback-leaves-for-null-h.md) | projection 위의 h가 null이면 시작 state에서 참이던 atom에 대체 잎을 더해 다시 잰다 | APPROVED |
| [ADR-036](ADR-036-helpful-actions-dual-queue.md) | 고전 탐색은 helpful action으로 만든 자식을 두 번째 open list에도 넣고, 두 list에서 번갈아 꺼낸다 | APPROVED |
| [ADR-037](ADR-037-achiever-bindings-true-at-start.md) | 목표 projection은 achiever의 동적 precondition이 시작 state에서 모두 참인 binding이 있으면 그 binding만 넣는다 | APPROVED |
| [ADR-038](ADR-038-state-argument-index.md) | 대화형 상태 질의에 응답 시간 목표를 두고, 그 근거로 MixedState에 인자별 색인을 둔다 | APPROVED |
| [ADR-039](ADR-039-applicable-actions.md) | 상태에서 적용 가능한 ground action은 `ApplicableActions`가 prover로 나열한다 | APPROVED |
| [ADR-040](ADR-040-try-apply-failure-cause.md) | `OperatorApplication.TryApply`가 operator를 적용하지 못한 원인을 돌려준다 | APPROVED |
| [ADR-041](ADR-041-fluent-atoms-copy.md) | 상태의 가벼운 사본은 동적 atom만 복사한다 (`FluentPredicates`, `MixedState.FluentAtoms`) | APPROVED |
| [ADR-042](ADR-042-public-state-api.md) | 엔진 밖에서 상태를 묻고 바꾸는 공개 API는 `ShopState` 하나로 감싼다 | APPROVED |
| [ADR-043](ADR-043-shopstate-view-and-search.md) | reducer의 상태 view와 고전 탐색의 시작점도 `ShopState`로 한다 | APPROVED (amended by ADR-044) |
| [ADR-044](ADR-044-search-progress-and-states-reached.md) | 고전 탐색은 도달한 상태 수를 세고, 호출자가 그 수로 한도를 걸 수 있게 한다 | APPROVED |
