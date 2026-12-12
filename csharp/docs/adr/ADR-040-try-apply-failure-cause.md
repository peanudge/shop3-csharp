# ADR-040: `OperatorApplication.TryApply`가 operator를 적용하지 못한 원인을 돌려준다 — PROPOSED

- 날짜: 2026-12-12
- 관련: [ADR-001](ADR-001-lisp-shop3-as-oracle.md)(Lisp 원본과 같은 동작), [ADR-039](ADR-039-applicable-actions.md)(상태에서 가능한 행동 나열), 근거 이슈 [#37](https://github.com/peanudge/shop3-csharp/issues/37)

## Context

`OperatorApplication.Apply`(Lisp 원본의 APPLY-OPERATOR)는 실패하면 `null`만 돌려준다. 원인은 세 가지다.

- 과제가 operator head와 단일화되지 않는다.
- precondition이 증명되지 않는다.
- 적용 결과가 protection을 어긴다.

계획 검사기는 "단계 3은 적용할 수 없다"에서 그치지 않고 "어느 조건이 거짓이라서"까지 보여 줘야 한다. 지금은 검사기가 precondition의 literal을 하나씩 따로 prover에 물어서 원인을 다시 찾는다. 그런데 literal을 따로 물으면 변수를 공유하는 conjunction에서 틀린 답을 낸다. 예를 들어 `(at r1 ?from)`과 `(connected ?from c)`는 각각 참이지만, 함께는 거짓일 수 있다.

고려한 대안:

- **`Apply`가 늘 원인을 돌려준다:** 플래너의 탐색은 실패한 `Apply`를 아주 많이 부른다. 원인을 늘 계산하면 탐색이 느려진다.
- **`Apply`가 예외를 던진다:** 실패는 탐색의 정상적인 흐름이라 예외가 맞지 않는다. Lisp 원본의 동작과도 다르다.

## Constraint

- 실패 원인이 필요한 쪽은 `OperatorApplication.TryApply(..., out ApplyFailure? failure)`를 쓴다. 원인을 다시 찾으려고 precondition의 literal을 따로 prover에 묻지 않는다. 대신 이 메서드를 쓴다.
- `TryApply`는 성공하면 `Apply`와 같은 결과를 내고 `failure`는 null이다. 실패하면 null을 돌려주고, `failure`는 다음 셋 중 하나다.
  - `HeadMismatch(Head, Task)`: 도메인에 쓰인 head와 과제.
  - `PreconditionFailed(Literal, Precondition)`: `Literal`은 처음 실패한 conjunct다. prover가 증명하는 순서(쓰인 순서)로 conjunct를 앞에서부터 더해 가며, 앞의 것들과 함께 satisfier가 없어지는 첫 conjunct를 고른다.
    - conjunct는 `(and ...)`, `(:first ...)`, 또는 SHOP3의 암묵적 conjunction(literal의 목록)의 원소다. conjunction이 아닌 precondition(literal 하나, `or`, `not` 등)은 그 전체가 conjunct 하나다.
    - 두 값 모두 head의 binding을 적용해 쓴다.
  - `ProtectionViolated(Protection)`: 어긴 protection atom. 상태는 바뀌지 않는다.
- `Apply`의 동작과 비용은 바꾸지 않는다. 두 메서드는 본문 하나를 같이 쓰고, 원인은 `TryApply`에서 실패한 뒤에만 계산한다.
- `Apply`가 던지는 오류(arity 불일치, ground가 아닌 add, 이미 거짓인 protection 추가)는 `TryApply`도 그대로 던진다. 실패 원인으로 바꾸지 않는다.

## Code references

- `src/Shop3/Planning/OperatorApplication.cs` — `ApplyFailure`(세 원인), `TryApply`, 둘이 함께 쓰는 본문 `Apply(..., diagnose, out failure)`, `FirstFailing`과 `Conjuncts`(처음 실패한 conjunct).
- `tests/Shop3.Tests/Planning/TryApplyTests.cs` — 세 원인, 변수를 공유하는 conjunction, `and`와 단일 literal precondition, 성공하면 `Apply`와 같음, `Apply`는 그대로 null.
- Lisp 원본: `shop3/planning-engine/task-reductions.lisp` APPLY-OPERATOR(:68). 세 실패 지점은 :101(head), :115(precondition), :184(protection)이다.

## Consequences

- 계획 검사기가 실패 원인을 엔진과 같은 방식으로, 한 번에 얻는다. 변수를 공유하는 precondition에서도 원인이 맞다.
- precondition 원인을 찾는 데 conjunct 수만큼 prover를 더 부른다. 이 비용은 `TryApply`가 실패했을 때만 든다.
- `Apply`의 성공·실패 경로는 같다. depots pfile18(1,681단계, Release CLI)이 변경 전 4.83–5.11초, 변경 후 4.91–5.17초였다.
