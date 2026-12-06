# ADR-010: 탐색 상태는 하나를 고쳐 쓰고 변경 기록으로 되돌린다 — APPROVED

- 날짜: 2026-12-06

## Context

책(Ghallab·Nau·Traverso, *Automated Planning and Acting*)은 상태 전이를 함수 γ(s,a) → s′로 정의한다. 단계마다 새 상태를 만든다는 뜻인데, 이것은 **의미**를 정의한 것이지 구현 방법이 아니다.

SHOP3(Lisp 원본)는 깊이 우선 백트래킹의 두 성질을 이용한다.

- 한 번에 살아 있는 탐색 경로는 하나다.
- 되돌아가는 곳은 항상 가장 최근의 선택점이다. 즉 되돌리는 순서가 후입선출(LIFO)이다.

그래서 상태 객체 하나를 직접 고치고, 실제로 바뀐 사실(더함/지움)만 기록해 두었다가, 백트래킹할 때 그 기록을 거꾸로 풀어 되돌린다. Prolog(WAM)가 변수 바인딩을 trail로 되돌리는 것과 같은 구조다. 대응 관계는 다음과 같다.

| Prolog (WAM) | SHOP3 |
|---|---|
| 선택점 | 다른 후보가 남은 탐색 호출 |
| 선택점의 trail 높이 | 태그 |
| trail 항목 | 변경 기록 |
| untrail | 태그까지 되돌리기 |

결과는 책의 정의와 같다. 비용은 상태 크기가 아니라 변경 크기에 비례한다. 실험실 규모(사실 수만 개, 동작당 변경 몇 개)에서는 단계마다 복사하는 방식보다 수천 배 싸다.

검토한 대안은 다음과 같다.

- **단계마다 복사**: 비용이 O(|s|)라 기각했다.
- **영속 자료구조**(`ImmutableHashSet` 등): 변경당 비용이 O(log n)이고 이전 상태가 살아 남는다. 그러나 Lisp 원본과 후보 순서까지 맞추기가 어렵고, 깊이 우선 탐색에는 이점이 없어 기각했다.

복사가 맞는 경우도 있다. A\*나 너비 우선처럼 여러 노드가 동시에 살아 있는 탐색, 병렬 탐색, 탐색 뒤에도 상태를 보관해야 할 때다. Lisp 원본도 탐색 밖으로 상태를 내보낼 때만 복사한다.

## Constraint

- 계획 탐색 중 세계 상태는 `Planner` 호출당 `MixedState` 하나로 표현하고 제자리에서 고친다. 탐색 단계마다 상태를 복사하지 않는다.
- 상태를 바꾸는 곳은 오퍼레이터 적용(`OperatorApplication.Apply`)뿐이다. 메서드 적용과 증명기는 상태를 읽기만 하고, 바인딩만 만든다.
- 오퍼레이터는 상태를 바꾸기 **전에** `state.Tag()`로 되돌릴 지점을 받는다. 실패하면(protection 위반 등) 그 태그로 `RetractTo`한 뒤 실패를 반환한다.
- 백트래킹은 반드시 `RetractTo(tag)`로 한다. 다른 후보가 남은 분기에서 하위 탐색이 돌아오면, 다음 후보를 시도하기 전에 그 분기의 태그로 되돌린다. 남은 후보가 없는 꼬리 호출만 예외다. 이때는 후보가 남은 위쪽 호출이 자기 태그로 한꺼번에 되돌린다. 이 규칙은 Lisp `seek-plans-primitive`의 `*more-tasks-p*` 처리를 그대로 따른다.
- 기록에는 **실제로 바뀐 것만** 남긴다. 이미 있는 사실을 더하거나 없는 사실을 지운 것은 기록하지 않는다. 되돌릴 때 원래 있던 사실을 지우지 않게 하려는 것이다(Lisp의 `redundant-add`/`redundant-delete`).
- 탐색 중의 상태 객체를 참조로 보관하지 않는다. 탐색 밖으로 내보낼 상태(`:collect-state`, 계획 트리)는 그 순간 `state.Atoms()`로 복사해 보관한다.
- 상태 객체를 스레드 간에 공유하지 않는다. 동시 실행은 호출마다 새 `Planner`와 `MixedState`를 만드는 방식으로만 한다(ADR-007).
- 깊이 우선이 아닌 탐색(best-first, A\*, 병렬 탐색)을 추가할 때는 이 ADR을 대체하는 새 ADR을 먼저 쓴다. 그런 탐색에서는 노드별 상태 복사나 영속 자료구조를 쓴다.

## Code references

- `src/Shop3/State/MixedState.cs:178-194` — `Tag()`, `RetractTo()`: 변경 기록과 되돌리기
- `src/Shop3/State/MixedState.cs:134-146` — `Add`/`Delete`: 실제로 바뀐 경우만 기록
- `src/Shop3/Planning/OperatorApplication.cs:72-96` — 변경 전 태그, 지우기 → 더하기, protection 위반 시 되돌리기
- `src/Shop3/Planning/Planner.cs:289-313` — `SeekPlansPrimitive`: 하위 탐색 뒤 되돌리기, 꼬리 호출 예외
- `src/Shop3/Planning/Planner.cs:409` — 내보낼 상태만 복사
- 테스트: `tests/Shop3.Tests/State/MixedStateTests.cs`
- Lisp 원본: `shop3/common/tagged-state.lisp:111` `retract-state-changes`, `:176-200` `add-atom-to-state`/`delete-atom-from-state`, `:133-150` `undo-state-update`
- Lisp 원본: `shop3/planning-engine/task-reductions.lisp:165-188` (`apply-operator`의 태그와 되돌리기), `shop3/planning-engine/search.lisp:204-232` (`seek-plans-primitive`), `:397` (`store-plan!`의 `copy-state`)
- 배경 설명: `../docs/research/htn-book-vs-shop3.md`

## Consequences

- 탐색 비용과 메모리가 상태 크기가 아니라 변경 크기에 비례한다. 사실이 수만 개여도 확장당 비용이 작다.
- 되돌리기를 한 번만 빠뜨려도 이후 탐색이 오염된 상태에서 진행된다. 이때 오류가 나지 않고 틀린 계획이 나온다. 상태를 바꾸거나 탐색 분기를 바꾸는 변경은 반드시 Lisp 원본과 같은 계획이 나오는지 비교 테스트로 확인한다(ADR-001).
- 변경 기록은 시간순 역사이므로, 나중에 중간 상태 재구성(Lisp `state-trajectory`)이나 인과 관계 추적(`last-establisher`), plan repair 같은 기능을 붙일 기반이 된다.
- 깊이 우선이 아닌 탐색이나 탐색 내부 병렬화로 바꾸기는 어렵다. 그때는 새 ADR이 필요하다.
