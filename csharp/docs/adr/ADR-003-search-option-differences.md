# ADR-003: 탐색 옵션의 의도적 차이 (시간 제한, :random, :state-type, :verbose) — PROPOSED

- 날짜: 2026-12-04

## Context

`find-plans` 옵션 대부분은 Lisp 원본과 같게 동작한다(저장된 정답 결과로 확인). 다만 몇 가지는 .NET 서비스 안에서 의미가 다르거나 Lisp 원본과 같게 만들 수 없다.
설계 §9에서 설계자 판단으로 정한 항목들이고, ADR-001에 따라 차이를 기록한다.

| # | Lisp 원본 (SBCL) | C# | 이유 |
|---|---|---|---|
| 1 | `:time-limit`은 **CPU 시간** (`get-internal-run-time`) | **경과 시간(wall-clock)**. 시간이 지나면 그때까지 찾은 계획을 `TimedOut = true`로 반환. 별도로 `CancellationToken` 지원 | 서비스에는 응답 시간이 의미 있고, 스레드 CPU 시간 측정은 .NET에서 번거롭다(§9) |
| 2 | `:which :random`, `(:random ...)` 질의는 SBCL `*random-state*`를 쓴다 | `PlanOptions.RandomSeed`로 만든 `System.Random`. 같은 시드면 같은 결과 | SBCL 난수열은 재현할 수 없다 |
| 3 | `:state-type`에 따라 상태 표현이 다르다 | 받아들이되 항상 `:mixed`로 동작 | 상태 표현은 답의 순서에 영향을 준다. 기본값 `:mixed`만 정확히 재현한다(§5.3) |
| 4 | `:verbose`가 통계·계획을 출력한다 | 읽어서 `PlanOptions.Verbose`에 두지만 아무것도 출력하지 않는다 | 서비스 안에서 콘솔 출력은 의미가 없다. 통계는 `PlanResult`(`Elapsed`, `Expansions`, `Inferences`)로 준다 |

## Constraint

- `TimeLimit`은 `Stopwatch` 경과 시간으로 잰다. 만료되면 예외를 던지지 않고 찾은 계획과 `TimedOut = true`를 반환한다. 시간과 취소는 `SEEK-PLANS` 진입마다, 그리고 증명기 안에서 256 추론마다 확인한다. CPU 시간으로 바꾸지 않는다.
- 취소(`CancellationToken`)는 `OperationCanceledException`을 던진다. 시간 제한과 섞지 않는다.
- `:random` 계열은 `PlanOptions.RandomSeed`로 만든 생성기 하나(플래너와 증명기가 공유)만 쓴다. SBCL 결과와 비교할 정답 결과를 저장하지 않는다. 대신 같은 시드가 같은 결과를 내는지 테스트한다.
- `:state-type` 값은 검사만 하고 무시한다. `:mixed` 외 상태 표현을 구현하지 않는다.
- 플래너는 콘솔에 쓰지 않는다. `Verbose`는 파싱만 한다. 진단 정보가 필요하면 `PlanResult`에 필드를 추가한다.

## Code references

- `src/Shop3/Planning/PlanOptions.cs:20` (`TimeLimit`), `:35` (`RandomSeed`), `:45` (`Verbose`), `:80` (`:state-type` 무시)
- `src/Shop3/Planning/Planner.cs:64` — 시드 생성기, `:196-203` — 경과 시간 확인과 취소
- `src/Shop3/Shop3Library.cs` `FindPlans` XML 주석 — 시간 제한·취소 계약
- 테스트: `tests/Shop3.Tests/Planning/SearchModesTests.cs` (시간 제한, 증명 중 시간 제한, 취소, 같은 시드)
- Lisp 원본: `shop3/planning-engine/search.lisp:485` (`time-expired-p`), `shop3/decls.lisp:490-597` (`:random`), `shop3/shop3.lisp:93` (`find-plans`)

## Consequences

- 같은 `:time-limit`이라도 기기 부하에 따라 찾는 계획 수가 달라질 수 있다. 시간 제한이 걸린 결과는 Lisp 원본과 비교하지 않는다.
- `:random` 결과는 Lisp 원본과 비교할 수 없고, 시드로만 재현된다.
- `:verbose`로 디버깅하던 습관은 `PlanResult` 값을 로그로 남기는 것으로 바꿔야 한다.
