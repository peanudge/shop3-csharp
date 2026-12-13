# ADR-044: 고전 탐색은 도달한 상태 수를 세고, 호출자가 그 수로 한도를 걸 수 있게 한다 — PROPOSED

- 날짜: 2026-12-13
- 일부 대체: [ADR-043](ADR-043-shopstate-view-and-search.md)의 "내부 타입을 받는 `Plans`와 `Stats`는 `internal`로 둔다"와 Consequences의 "고전 탐색의 통계(`Stats`)는 공개하지 않는다" 중 `Stats`에 관한 부분. 승인하면 ADR-043의 제목 상태를 `APPROVED (amended by ADR-044)`로 바꾸고, ADR-043의 머리에 "일부 대체됨(amended by): ADR-044 — `Stats`의 공개" 줄을 더한다(ADR-025와 ADR-038의 선례). 지금은 ADR-043을 고치지 않는다. 내부 타입을 받는 `Plans`는 그대로 `internal`이다.
- 관련: [ADR-007](ADR-007-library-thread-safety.md), [ADR-027](ADR-027-lifted-classical-search.md)(취소와 시간), [ADR-036](ADR-036-helpful-actions-dual-queue.md), [ADR-042](ADR-042-public-state-api.md), 근거 이슈 [#47](https://github.com/peanudge/shop3-csharp/issues/47)

## Context

고전 탐색을 임베드한 쪽은 탐색을 **펼친 횟수(expansion)** 로만 멈출 수 있다. `checkLimits`는 펼칠 때마다 한 번 불리고, 공개된 카운터는 없다(`Stats`는 `internal`이라 SLAB은 `InternalsVisibleTo`로 읽는다).

펼친 횟수는 탐색이 쓰는 자원을 묶지 못한다. 방문 집합(`LiftedGbfs`의 `nodes`)은 **도달한 상태 수**만큼 커지고, 시간도 대부분 자식 생성(`LiftedSuccessors.Expand`)과 새 상태의 평가(h_FF)에 든다. 펼칠 때마다 새 상태가 몇 개 생기는지는 도메인과 상태마다 다르다.

Celltrio/SLAB#202의 측정(2026-12-13, Release): 큰 lab 도메인(정적 atom 1,560개, 동적 atom 156개, lifted 행동 10개)에서 도달할 수 없는 goal task를 탐색했다.

- 펼칠 때마다 자식이 평균 16.4개 생겼고, 그중 새 상태는 6.7개였다.
- 60초 동안 펼친 횟수 87,954번, 생성한 자식 1,484,191개, 도달한 상태 593,443개.
- 호출자는 "상태 200,000"을 한도로 주었지만 펼친 횟수로 세었기 때문에 60초 시간 제한에 먼저 걸렸다.
- 도달한 상태 수로 세도록 바꾸자 21.2초 만에 한도에 닿아 멈췄다(상태 200,007개, 펼친 횟수 30,131번). Lisp 원본(상태 수로 셈)은 같은 사례에 37초가 걸린다.

200,007개처럼 한도를 넘는 것은 펼칠 때만 검사했기 때문이다. 한 번 펼칠 때 새 상태가 여러 개 생기므로, 한도를 정확히 지키려면 새 상태마다 검사해야 한다.

고려한 대안:

- **(a) `ClassicalLimits.MaxStatesReached`와 한도 초과 예외:** 한도 하나만 더하면 된다. 그러나 시간, 취소, 상태 수, 펼친 수를 섞은 호출자만의 규칙(예: "상태 20만 또는 30초")은 여전히 `checkLimits`와 따로 짜야 하고, 한도마다 예외 타입과 이름을 공개 계약으로 정해야 한다.
- **(b) 진행 정보를 받는 콜백 (채택):** 호출자가 진행 정보를 보고 스스로 던진다. 지금 `checkLimits`가 시간과 취소를 다루는 방식 그대로이고, 예외는 호출자의 것이라 그대로 호출자에게 간다. 공개 계약은 값 두 개짜리 구조체와 메서드 하나다.
- **(b)를 `Plans`의 overload로 두기:** 처음 구현은 `Plans(ShopState, object, int, Action<ClassicalProgress> checkLimits)` overload였다. 리뷰에서 두 문제가 나왔다. 첫째, 소스 호환이 깨진다. `Plans(…, null)`, `Plans(…, checkLimits: null)`, `Plans(…, delegate { })`가 두 overload에 모두 맞아 CS0121로 컴파일되지 않는다. 둘째, 같은 이름 `checkLimits` 아래에서 람다의 인자 수(`() =>`와 `_ =>`)만으로 호출 빈도가 말없이 바뀐다. 새 state마다 부르는 콜백은 펼칠 때만 부르는 콜백보다 훨씬 자주 불린다(SLAB 도메인에서 약 6.7배). 그래서 메서드 이름을 따로 둔다(사용자 결정, 2026-12-13).
- **기존 `Plans`도 새 상태마다 부르기:** 기존 호출자(예: `checkLimits` 호출 수를 예산으로 쓰는 코드, 시간 확인 비용)의 동작이 바뀐다. 하지 않는다.

## Constraint

- 진행 정보는 공개 `readonly record struct ClassicalProgress(int Expansions, int StatesReached)`(`Shop3.Hybrid.Classical`)로 넘긴다.
  - `Expansions`: 이 `Plans` 호출에서 펼친 state 수. 펼칠 때 부르는 호출에서는 지금 펼치려는 state를 포함한다.
  - `StatesReached`: 이 `Plans` 호출에서 방문 집합(`nodes`)에 넣은 서로 다른 state 수. 시작 state를 포함해 1부터 센다. 새 state에서 부르는 호출에서는 지금 넣으려는 state를 포함한다.
  - 그래서 "최대 N"은 `if (p.StatesReached > N) throw …`로 쓰고, 던지면 탐색은 정확히 N개의 state를 넣은 채 멈춘다. 펼친 수도 같다(`p.Expansions > N`이면 N번 펼친 뒤 멈춘다).
- 진행 정보를 받는 공개 메서드 `ClassicalGoalSearch.PlansWithProgress(ShopState state, object goal, int maxDepth, Action<ClassicalProgress> onProgress)`를 둔다. `Plans`의 overload로 두지 않는다. 대신 이 이름을 쓴다. 그래서 기존 `Plans` 호출은 `null`과 `delegate { }`를 포함해 소스 그대로 컴파일된다. `onProgress`는 다음에 부른다.
  - 목표 projection과 도달 검사 중, 지금의 `Plans`와 같은 곳에서. 진행 정보는 `default`(0, 0)이다.
  - 펼칠 때마다 한 번, 펼치기 전에.
  - 새 state를 방문 집합에 넣을 때마다 한 번, 넣고 h를 재기 **전에**. 시작 state도 포함한다. 이미 방문 집합에 있는 state(중복, 더 짧은 경로로 다시 연 state)에서는 부르지 않는다.
  - 목표가 시작 state에서 이미 참이거나 도달 검사가 닿을 수 없다고 증명하면 탐색을 하지 않는다. 그때는 새 state 호출이 없고 `StatesReached`는 0이다.
  - `onProgress`가 던진 예외는 바꾸지 않고 호출자에게 그대로 전한다. `ShopPlanningException`으로 감싸지 않는다.
- 기존 `Plans(ShopState, object, int, Action?)`와 내부 `Plans(prover, state, …, Action)`의 호출 시점과 횟수를 바꾸지 않는다. projection, 도달 검사, 펼침마다만 부른다. 새 state마다 부르지 않는다. `Plans`와 `PlansWithProgress`는 같은 내부 경로를 쓰고, `Action`을 받는 `Plans`는 진행 정보를 버리는 어댑터로만 둔다. 같은 계산을 따로 두지 않는다.
- `ClassicalGoalSearch.Stats`와 `ClassicalSearchStats`를 공개한다. getter는 `public`, setter는 `internal`이다.
  - 카운터와 시간은 그 `ClassicalGoalSearch`의 모든 탐색에 걸쳐 **누적**한다. 예외는 `ProjectionActions`로, 마지막 projection의 크기다. 탐색은 `Plans` 결과를 열거할 때 돌므로, 호출 하나의 값은 `Plans()` 호출 전후가 아니라 **결과를 열거하기 전후**의 차로 구하거나 `ClassicalProgress`를 쓴다. 같은 결과를 두 번 열거하면 탐색 카운터가 두 번 더해진다. 이 의미를 XML 문서에 적는다.
  - `StatesReached`(방문 집합에 넣은 서로 다른 state, 시작 state 포함)와 `Generated`(`Expand`가 낸 자식, 중복 포함)를 더한다. `Generated >= StatesReached − (탐색을 한 열거 수)`이다.
  - `Expansions`는 펼친 **횟수**다. 더 짧은 경로로 다시 연 state는 다시 펼치므로(ADR-036) 펼친 state 수보다 클 수 있다.
  - `ClassicalSearchStats`의 생성자는 `internal`이다. 호출자가 만들 수 없다.
  - XML 문서에 각 카운터가 무엇을 세는지와, `ClassicalProgress`의 한도가 `Expansions`와 `StatesReached`를 쓴다는 것을 적는다.
  - 내부 타입을 내보내지 않는다(ADR-042). 그래서 `LastReachability`(`internal enum Reachability`)는 `internal`로 둔다.
- `Stats`는 thread-safe가 아니다. `ClassicalGoalSearch`처럼 한 스레드에서만 쓴다(ADR-007).
- 탐색의 결과(계획과 그 순서), `ClassicalLimits`, 예외 메시지를 바꾸지 않는다.

## Code references

- `src/Shop3.Hybrid/Classical/ClassicalProgress.cs` — 진행 정보.
- `src/Shop3.Hybrid/Classical/LiftedGbfs.cs` — `Plans(maxDepth, onExpansion, onNewState)`: 펼침마다, 그리고 새 state를 `nodes`에 넣기 전마다 부른다. `StatesReached`, `Generated`.
- `src/Shop3.Hybrid/Classical/ClassicalGoalSearch.cs` — 공개 `PlansWithProgress`, `Action`을 받는 `Plans`의 어댑터, 공개 `Stats`와 `ClassicalSearchStats`.
- `tests/Shop3.Hybrid.Tests/Classical/LiftedGbfsTests.cs` — 손으로 센 `StatesReached`와 `Generated`, 진행 정보가 단조 증가. 휴리스틱이 받은 state를 모으는 독립 oracle로, 다시 여는 domain(`Reopen`)·순환·preferred list·BlockerLab에서 새 state 호출이 저장한 state마다 한 번이고 다시 닿은 state에는 없음, 모든 N에서 정확히 N개.
- `tests/Shop3.Hybrid.Tests/Classical/SearchProgressTests.cs` — `PlansWithProgress`로 한도 N = 1, 2, 7, 예외 전달, 탐색 없는 두 경우의 `StatesReached` = 0, `Plans`의 호출 수와 계획이 master와 같다, `Stats`의 누적과 공개 범위.
- `tests/Shop3.Scenarios/ClassicalSearchScenarios.cs` — `InternalsVisibleTo` 없이 `Stats`를 읽고 상태 수로 한도를 건다. `Plans(…, null)`, `checkLimits: null`, `delegate { }`가 컴파일되고 돈다.

## Consequences

- 호출자는 메모리와 시간을 더 가깝게 따라가는 단위(도달한 state)로 탐색을 멈출 수 있고, 한도를 정확히 지킨다.
- 시간, 취소, 상태 수 같은 여러 한도를 콜백 하나에서 함께 다룬다. 한도 초과를 어떻게 알릴지(예외 타입)는 호출자가 정한다.
- 소스 호환이 깨지지 않는다. 기존 `Plans` 호출은 `null`, `checkLimits: null`, `delegate { }`를 포함해 그대로 컴파일되고, 호출 빈도도 같다. 새 메서드를 더했을 뿐이라 바이너리 호환도 된다.
- 공개 표면에 메서드 이름이 하나 더 생긴다(`PlansWithProgress`). 호출 지점에서 어느 계약(펼칠 때만인지, 새 state마다인지)을 골랐는지 이름으로 보인다.
- `PlansWithProgress`는 새 state마다 콜백을 부른다. 콜백은 싸게 짜야 한다(예: 시간은 몇 번에 한 번만 확인).
- `ClassicalSearchStats`의 이름과 의미가 공개 계약이 된다. 카운터를 바꾸거나 없애면 공개 API가 깨진다. 내부 시간 카운터(`ProjectionTicks` 등)도 함께 공개된다.
- `Stats`가 누적이라는 점은 호출 하나의 값을 바로 주지 않는다. 대신 기존 내부 사용(테스트, 벤치마크)의 의미를 바꾸지 않는다.
