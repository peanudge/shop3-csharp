# ADR-007: `Shop3Library`는 준비 후 `FindPlans` 동시 호출을 지원 — PROPOSED

- 날짜: 2026-12-04
- 대체: 설계 §6.3·§9의 "한 인스턴스에서 동시에 여러 `FindPlans`를 돌리는 것은 지원하지 않는다" (설계 문서 문장이며 ADR은 아님)

## Context

실험실 로봇 서비스는 요청마다 `FindPlans`를 부른다. 설계는 같은 인스턴스의 동시 호출을 지원하지 않는다고 적었지만, 최종 리뷰에서 구현을 확인해 보니 이미 안전했다.

- 호출마다 새 `Planner`, `Evaluator`, `TheoremProver`, `MixedState`, 바인딩 셀, 계획 트리 표를 만든다.
- 작업 목록은 파괴적으로 고치기 전에 복사한다(`DeleteTaskTopList` → `CopyTaskTree`).
- 기호 인터닝(`ConcurrentDictionary`)과 gensym 카운터(`Interlocked`)는 동시 접근에 안전하다.
- 도메인·문제·등록 함수는 계획 중 읽기만 한다.

준비 단계(로드, 등록)는 공유 사전을 고치므로 안전하지 않다.

## Constraint

- 준비 단계(`LoadFile`, `LoadText`, `AddDomain`, `AddProblem`, `CreateProblem`, `Functions.Register`)는 한 스레드에서 하고, 같은 라이브러리의 `FindPlans`와 겹치게 하지 않는다.
- 준비가 끝난 라이브러리에서는 `FindPlans`를 여러 스레드에서 동시에 불러도 된다. 이 보장을 깨는 변경(계획 중 공유 객체 수정, 호출 간 캐시)을 하지 않는다. 캐시가 필요하면 스레드 안전하게 만들고 `ConcurrencyTests`를 통과시킨다.
- 도메인이 부르는 C# 함수는 호스트가 스레드 안전하게 작성한다.
- `FindPlans`는 호출마다 256 MB 스택(예약 주소 공간)의 전용 스레드에서 탐색하고 호출 스레드를 막는다. 호스트는 작업자 스레드(`Task.Run` 등)에서 부른다.

## Code references

- `src/Shop3/Shop3Library.cs:9-28` — 계약 XML 주석
- `src/Shop3/Planning/Planner.cs` — 호출당 상태, `SearchStackBytes`
- `src/Shop3/Planning/TaskReduction.cs:208-223` — 작업 목록 복사
- `src/Shop3/Syntax/Symbol.cs`, `src/Shop3/Unification/Unifier.cs` (`Interlocked` 카운터)
- 테스트: `tests/Shop3.Tests/ConcurrencyTests.cs` — 64번 병렬 실행이 순차 실행과 같은 결과

## Consequences

- 서비스가 라이브러리 하나를 요청 간에 공유할 수 있다.
- 도메인을 운영 중에 다시 로드하려면 새 `Shop3Library`를 만들어 바꿔 끼워야 한다(같은 인스턴스를 고치지 않음).
- 동시 호출마다 스레드를 하나씩 만들므로, 동시 요청 수가 많으면 호스트가 동시 실행 수를 제한해야 한다.
