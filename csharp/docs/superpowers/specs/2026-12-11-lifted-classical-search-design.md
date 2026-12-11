# 고전 탐색을 lifted 방식으로 바꾼다 — 설계

- 날짜: 2026-12-11
- 결정: [ADR-027](../../adr/ADR-027-lifted-classical-search.md) (PROPOSED. 받아들이는 기준을 넘으면 이 작업 끝에 APPROVED로 바꾼다)
- 근거: 이슈 [#21](https://github.com/peanudge/shop3-csharp/issues/21), PR #22의 근본 원인 측정과 시제품

## 1. 의도

goal task의 고전 탐색이 객체가 많은 domain에서도 계획을 내게 한다. 실험실 자동화처럼 랙, slot, tube가 계속 늘어나는 domain이 목표 사용처다.

지금은 탐색 전에 domain 전체를 grounding한다. 그래서 ground action 수가 객체 수의 곱으로 커진다. 합성 랙 실험실 8랙에서 grounding이 42초 걸리고, 결국 `ClassicalLimits`를 넘어 계획하지 못한다.

시제품에서는 grounding을 없애고 lifted successor와 목표 projection h_FF를 썼다. 같은 문제를 0.1~0.4초에 풀었다.

## 2. 목표, 비목표, 실패로 보는 것

**목표**
- 받아들이는 기준 셋을 모두 넘는다(ADR-027).
  1. 배달 예제(`HybridClassicalExample`) (6,12)의 `FindPlans` 전체 시간이 50 ms 미만(Release, 웜업 뒤 중앙값) (2026-12-11 결정: 받아들일 만한 성능이면 배수로 판단하지 않는다). 처음에는 "같은 기계에서 잰 지금 해결기의 2배 이내"였다.
  2. 합성 랙 실험실 8랙(tube 96개, 목표 tube 2개)에서 1초 안에 유효한 계획
  3. 기존 hybrid 테스트 통과. 이 작업이 바꾸는 계약의 테스트는 규칙대로 고친 뒤 통과
- 고전 탐색의 다음 state가 Planner의 적용 결과와 언제나 같다.
- 닿을 수 없는 목표는, 도달 검사가 예산 안에 끝나는 domain에서는 탐색 전에 빠르게 "계획 없음"이 된다. 예산을 넘는 큰 domain에서는 검사를 포기하고 탐색한다(5.6, 사용자 결정).
- 큰 domain에서 새 예외를 만들지 않는다. 도달 검사는 예외를 던지지 않는다.

**비목표**
- 긴 계획의 안내 문제는 다루지 않는다. 배달 예제 (16,32)가 그 예다.
- 깊이 상한을 `MaxStepsPerGoal`과 분리하지 않는다. 진행 상황 callback 같은 API도 더하지 않는다.
- R3a를 풀지 않는다. lifted 방식이 `eval`을 증명할 수 있어도 그대로 거부한다.
- goal method, pursuit, `:unordered` 이어 가기, 생성기 같은 reducer 쪽 규칙은 바꾸지 않는다.

**실패로 보는 것**
- 해결기가 둘이 되는 것. ground 방식을 남겨 두고 크기에 따라 고르는 것도 여기에 든다.
- 고전 탐색만의 effect 계산을 따로 두어, Planner와 어긋날 수 있게 되는 것.
- h로 노드를 버려서 "open list를 다 썼으면 닿을 수 없다"(ADR-023 규칙 3)가 깨지는 것.
- 기준을 넘지 못했는데 ADR-027을 APPROVED로 바꾸는 것. 그때는 멈추고 측정 결과를 보고한다.

## 3. 제약

- ADR-027의 Constraint, 그리고 ADR-027이 대체하지 않은 ADR-023의 Constraint를 따른다.
  - ADR-023에서 그대로 따르는 것: GBFS의 (h, seq) 순서, 최소 깊이로 다시 열기, 목표 state는 펼치지 않기, 깊이 상한, 생성기, 비용, R1~R3a, 검출 시점.
- 형식은 모두 `internal`이다. 정적 가변 상태를 두지 않는다(ADR-007). 탐색 state는 읽기만 한다(ADR-010).
- hybrid 로직은 `src/Shop3.Hybrid`에만 둔다(ADR-023).
- C# 빌더 DSL로 domain을 쓸 때는 CLAUDE.md의 labeled argument 규칙을 따른다.

## 4. 고려한 방법 (요약)

자세한 근거는 ADR-027의 Context에 있다.

| 방법 | 판단 |
|---|---|
| 목표에서 거꾸로 관련성 분석으로 grounding을 줄인다 | 랙 실험실에서 거의 줄지 않는다. 잘라내면 완전성이 깨진다 |
| 목표에 나온 객체만 남긴다 | 건전하지 않다 |
| semi-naive grounding과 h_FF 조기 종료 | N이 그대로라 하한이 남는다 |
| ground 방식과 lifted 방식을 함께 두고 크기로 고른다 | 해결기가 둘이 된다. 사용자가 거부했다(ADR-027 "해결기는 하나다") |
| **lifted successor + 목표 projection h_FF + 탐색 전 relaxed 도달 검사** | **채택.** 도달 검사는 사용자가 고른 "추천 방식"이다 |
| 도달 검사가 예산을 넘으면 (a) 포기하고 탐색 / (b) 예외 / (c) 검사 없음 | **(a) 채택(사용자 결정).** (b)는 큰 domain에서 다시 예외를 낸다. (c)는 작은 domain의 빠른 "계획 없음"을 잃는다 |

## 5. 설계

### 5.1 구성

`src/Shop3.Hybrid/Classical` 안에 다음을 둔다. 이름은 구현자가 바꿔도 된다. 책임의 경계는 지킨다.

| 구성 요소 | 책임 |
|---|---|
| `ClassicalGoalSearch` (기존, 고침) | 진입점. `HasActions`, `Plans(prover, state, goal, maxDepth, checkLimits)`의 시그니처와 결과 형식(`IReadOnlyList<GroundAction>`의 `Head`만 reducer가 씀)은 그대로 둔다. grounding 캐시를 없애고, 호출마다 아래 단계를 차례로 부른다 |
| `JoinOrder` (새로) | DNF 연언의 양의 literal을 join 순서로 늘어놓는다(5.2). 연언마다 한 번 계산해서 캐시한다 |
| `LiftedSuccessors` (새로) | 노드 하나의 후보 (ground head, 다음 state)를 후보 순서대로 낸다(5.3) |
| `SearchState` (새로) | 동적 atom id의 정렬된 배열과 hash. 같음은 배열의 같음이다(5.4) |
| `GoalProjection` (새로) | 시작 state에서 목표 projection(`Grounding`)을 만든다(5.5) |
| `RelaxedReachability` (새로) | 탐색 전에 lifted relaxed 도달 검사를 한다(5.6) |
| `LiftedGbfs` (새로, `GbfsSearch`를 대체) | ADR-023의 GBFS 규칙을 `SearchState`와 `LiftedSuccessors` 위에서 수행한다(5.7) |
| `RelaxedPlanHeuristic` (기존, 그대로) | projection `Grounding` 위의 h_FF |
| `ClassicalLimits` (기존, 고침) | 한도 셋(5.8) |

**지우는 것:** `GbfsSearch`, 그리고 `Grounder.Ground`·`Closure`·`Actions`. 해결기는 하나여야 하기 때문이다.

**남기는 것:** `Grounder.Compile`(R3b·R4 검사와 DNF), `Grounder.Satisfiers`, `Grounder.Literals`(`GoalTest`가 씀), `FormulaCompiler`, `StaticAnalysis`, `GoalTest`, `SolverState`, `AtomTable`, `Grounding`. `Grounding`과 `SolverState`는 projection과 h_FF가 계속 쓴다.

### 5.2 join 순서

- DNF 연언(`LiftedConjunction.Positive`)의 양의 literal을 세 묶음으로 나눠 늘어놓는다.
  1. 동적 atom
  2. 인자가 둘 이상인 정적 atom
  3. 인자가 하나인 정적 atom(type atom과 정적 axiom)
  
  같은 묶음 안에서는 원래 순서를 지킨다.
- DNF의 양의 literal은 이미 `or`/`exists`가 풀린 atom들이다. 부정 literal과 `forall`은 satisfier를 구할 때 쓰지 않는다. 5.3에서 `OperatorApplication.Apply`가 원래 precondition 전체로 다시 확인하기 때문이다.
- ADR-027 Constraint는 "`or`, `exists`, `forall`, `not` 항목을 동적 묶음 뒤에 둔다"고 썼다. 이 설계는 DNF 연언 단위로 순서를 정하므로 그 항목들이 남지 않는다. ADR-027을 APPROVED로 바꿀 때 이 문장을 DNF 기준으로 고친다.

### 5.3 lifted successor

노드 하나를 펼칠 때 다음 순서로 한다.

1. 작업용 `MixedState`를 만든다. 정적 atom(탐색 시작 때 한 번 모은 목록)과 그 노드의 동적 atom으로 채운다. 노드마다 한 번만 만든다.
2. action을 정의 순서로, 각 action의 DNF 연언을 순서대로 본다. 연언마다 join 순서의 양의 literal로 `Grounder.Satisfiers`를 구한다. satisfier마다 action head를 substitute해서 ground head를 만든다. R2 덕분에 head는 늘 ground다.
3. 그 노드에서 이미 본 ground head는 건너뛴다. 연언이 달라도 head가 같으면 한 번만 본다.
4. `OperatorApplication.Apply(prover, working, groundHead, op, null, ProtectionList.Empty)`를 부른다.
   - null이면 후보가 아니다. 원래 precondition의 부정이나 `forall`이 거짓인 경우다.
   - 아니면 바뀐 동적 atom을 구한다. 적용 전에 그 action의 delete/add 목록을 펼쳐 둔다. `OperatorApplication.ProcessEffectList`와 같은 결과다. 그중 적용 전에 있었고 적용 뒤에 없는 atom이 삭제, 적용 전에 없었고 적용 뒤에 있는 atom이 추가다.
   - 그다음 `working.RetractTo(tag)`로 되돌린다.
5. 다음 state는 노드의 동적 atom id 배열에서 삭제를 빼고 추가를 더한 것이다. 노드마다 state 전체를 복사하지 않는다.

- `ProcessEffectList`를 쓰려면 `src/Shop3`의 `OperatorApplication.ProcessEffectList`를 `private`에서 `internal`로 바꿔야 한다. 동작은 바뀌지 않는다. `Shop3.Hybrid`는 이미 `InternalsVisibleTo` 대상이다.
  - 이것은 코어의 가시성 변경이고, hybrid 로직을 코어에 넣는 것이 아니다. **구현자가 정한 것(my call)** 으로 표시한다.
  - 대안은 `MixedState`의 journal을 읽는 API를 더하는 것인데, 코어 표면이 더 커진다.
- 후보 순서는 action 정의 순서, 그다음 연언 순서, 그다음 satisfier 순서다.

### 5.4 탐색 state와 목표 판정

- 탐색 하나(`Plans` 호출 하나)에 `AtomTable` 하나를 두고 동적 atom에 id를 준다. `SearchState`는 그 id의 정렬된 `int[]`다.
- 목표 판정: 노드를 꺼낼 때 작업용 state에서 `prover.FindSatisfiers(goal, working, Bindings.Empty, justOne: true)`가 비어 있지 않으면 목표 state다.
  - 시작 state가 목표이면 빈 계획 하나를 내고 끝낸다. 지금과 같다.
  - 꺼낸 노드가 목표이면 펼치지 않는다. 그 노드를 처음 꺼냈을 때만 계획을 낸다.

### 5.5 목표 projection

`Plans`를 부를 때마다 한 번 만든다(ADR-027 열린 질문 2는 이것으로 정한다).

1. `g`를 `FormulaCompiler.TryToDnf`로 바꾼다. 실패하면 지금과 같은 `ShopPlanningException`(메시지 포함)을 던진다.
2. 각 연언의 양의 동적 atom을 하위 목표로 넣는다.
   - ground atom: 시작 state에서 거짓이면 넣는다.
   - 변수가 있는 atom(예: `(at r1 ?where)`): 변수를 둔 채로 넣는다. 시작 state에 맞는 사실이 있으면 넣지 않는다(이미 참). 3단계에서 add effect와 unify한 뒤 precondition을 묶는 과정에서 ground가 된다. 같은 하위 목표인지는 출력 문자열로 가린다.
   - 연언의 `forall`(`LiftedConjunction.Foralls`): 정적 범위의 satisfier를 시작 state에서 구해, body의 양의 동적 atom을 ground로 펼쳐 넣는다.
   - 부정 literal은 넣지 않는다. h_FF는 지금도 부정을 무시하므로, 순수한 부정 목표에서 h가 0인 것은 지금과 같다(후퇴가 아니다).
   - 위 규칙은 **구현자가 정한 것(my call)** 이다.
3. 하위 목표 atom 하나를 꺼낼 때마다 다음을 한다.
   - action마다 add 목록의 평범한 atom(`forall`이나 `:protection`이 아닌 것) 중 그 atom과 unify되는 것을 찾는다.
   - 그 action의 연언마다, join 순서의 양의 literal을 하나씩 시작 state(정적 포함)에서 증명해서 변수를 묶는다.
     - 시작 state에 맞는 것이 있으면 그 답들로 나눠 진행한다.
     - 맞는 것이 없거나 그 답들로 끝까지 가지 못하면, 동적 literal은 묶지 않고 넘어가서 하위 목표로 남긴다.
     - 정적 literal은 반드시 맞아야 한다.
   - 끝까지 간 바인딩마다 ground head를 만든다. head가 ground가 아니거나 이미 본 head면 버린다.
   - ground action을 하나 만든다. Pre는 동적 양의 literal, Add는 평범한 add atom이고, Neg와 Del은 비운다.
   - 시작 state에서 거짓인 Pre atom은 새 하위 목표로 큐에 넣는다.
4. 큐가 비면, projection 안에서 만드는 action이 없는 atom마다 "잎" action을 더한다. 잎 action은 Pre가 없고 Add가 그 atom 하나다.
5. `Grounding(atoms, actions, closure)`를 만든다. closure는 정적 atom, 시작 state의 동적 atom, projection의 모든 atom이다.
   - 그 위에 `RelaxedPlanHeuristic`와 `GoalTest.Create(goal, projection, …)`를 만든다.
   - `GoalTest.Create`가 `ClassicalSolverException`을 던지면 지금처럼 `ShopPlanningException`으로 바꿔 던진다. `GoalTest`의 "ground 대안 1,000개" 한도도 지금 계약 그대로 둔다.
   - 변수가 있는 목표에서 projection closure에 목표의 ground 대안이 하나도 없으면 h는 모든 노드에서 같은 큰 값이 된다. 탐색은 여전히 정확하고 완전하다(넣은 순서대로 펼친다). 이 경우의 안내 품질은 비목표인 "안내 문제"로 둔다.

h(노드)는 이렇게 계산한다.
- 노드의 동적 atom 중 projection에 있는 것만으로 `SolverState`를 만든다. 탐색 atom id에서 projection id로 가는 표를 캐시한다. `SolverState`에 id 목록으로 만드는 internal 생성 경로를 더해도 된다.
- `RelaxedPlanHeuristic.Evaluate`가 null이면 h는 `int.MaxValue / 2`로 넣는다. 노드를 버리지 않는다.

### 5.6 relaxed 도달 검사

projection을 만든 뒤, 탐색 전에 한 번 한다. 결과는 셋 중 하나다: **도달 가능**(탐색한다), **도달 불가**(계획을 내지 않는다), **모름**(예산을 넘었다. 탐색한다).

1. closure를 시작 state의 복사본(`MixedState`)으로 둔다.
2. 각 층에서 action마다, 연언마다, join 순서의 양의 literal로 closure에서 satisfier를 구한다.
   - satisfier마다 add 효과를 펼친다. `forall` 효과는 그 조건의 satisfier마다 펼친다. `ProcessEffectList`를 closure에 대해 쓰면 된다.
   - 펼친 atom 중 closure에 없는 것을 이번 층의 새 atom으로 모은다.
   - 층이 끝나면 새 atom을 closure에 더한다.
3. 매 층 끝에서, 목표 DNF의 어떤 연언이든 양의 literal 전체가 closure에서 증명되면 도달 가능으로 보고 멈춘다. 그 연언의 양의 literal을 `and`로 묶어 증명한다.
4. 새 atom이 없는 층에 닿으면 도달 불가다. `Plans`는 계획을 하나도 내지 않는다.
5. **예산:** closure에 더한 새 atom 수가 `ClassicalLimits.MaxReachabilityAtoms`(기본 20,000)를 넘으면 그 자리에서 검사를 그만두고 "모름"으로 끝낸다. 예외를 던지지 않는다. 탐색은 h로 노드를 버리지 않으므로 "모름"이어도 완전하다.
   - 예산은 atom 수로만 둔다. 시간으로 두면 같은 problem의 동작이 기계마다 달라진다.
   - 기본값 20,000은 **구현자가 정한 것(my call)** 이다. 6장 측정에서 작은 domain(배달, 테스트 domain)은 예산 안에 끝나고, 랙 실험실 8랙 이상에서 검사가 1초 기준을 잡아먹지 않는 값으로 조정해도 된다. 조정한 값과 이유는 `benchmark.md`에 적는다.
6. action 하나를 처리할 때마다 `checkLimits()`를 부른다. 시간 제한이나 취소는 지금처럼 예외로 탐색 전체를 멈춘다(예산과 다르다).
7. 구현자는 검사를 semi-naive로 만들어도 된다. 예: 층마다 새 atom을 쓰는 join만 다시 증명한다. 결과(도달 가능/불가)는 naive와 같아야 한다.

시작 state가 이미 목표이면 이 검사를 건너뛴다.

### 5.7 GBFS

ADR-023의 규칙을 그대로 따른다.
- open list는 (h, 넣은 순서) 순서다.
- 노드마다 최소 깊이를 두고, 더 짧은 경로로 다시 닿으면 다시 연다.
- 깊이가 `maxDepth` 이상인 노드는 펼치지 않는다.
- `checkLimits()`는 펼침마다 한 번 부른다.
- 결과는 지연 생성이다. 다음 계획을 요청받으면 같은 탐색을 이어 간다.

### 5.8 한도

`ClassicalLimits`를 다음으로 바꾼다. 넘으면 `ClassicalSolverException`을 던지고, `ClassicalGoalSearch`가 지금처럼 `ShopPlanningException`으로 바꾼다.

| 한도 | 값 | 세는 대상 |
|---|---|---|
| `MaxProjectionActions` | 200,000 | projection의 ground action (잎 포함) |
| `MaxDynamicAtoms` | 100,000 | 탐색 `AtomTable`의 서로 다른 동적 atom |
| `MaxReachabilityAtoms` | 20,000 | 도달 검사 closure에 더한 새 atom. **넘어도 예외가 아니다.** 검사를 "모름"으로 끝낸다(5.6) |
| `MaxGoalConjunctions` | 1,000 (const) | `g`를 펼친 연언 |

`MaxGroundActions`는 없앤다.

### 5.9 테스트

- **새 구성 요소의 단위 테스트:** `JoinOrder`, `LiftedSuccessors`, `GoalProjection`, `RelaxedReachability`, `LiftedGbfs`. 테스트 domain은 기존 테스트 domain(전등, 배달 등)을 빌더 DSL 규칙대로 쓴다.
  - `LiftedSuccessors`가 Planner와 같은지: 부정 precondition, `forall` 조건, `forall` 효과, `or`/`exists` precondition이 있는 action 각각에서, 후보의 다음 state가 `OperatorApplication.Apply` 결과와 같은지 확인한다.
- **바꾸는 기존 테스트:**
  - `ClassicalIntegrationTests`의 `Groundings` assert 4개 → 새 카운터로 바꾼다. 예: projection을 만든 횟수(`Plans` 호출 수와 같음), 도달 검사가 "도달 불가"로 끝낸 횟수. `Classical_RegroundsWhenStateLeavesClosure`는 개념이 사라지므로, 계획 결과 assert만 남기고 이름을 바꾼다.
  - `GoalActionTests.GoalInsideMethod`, `GoalWithStaticAxiomAndForall` → 정확한 계획 순서 대신 "계획을 적용한 마지막 state가 목표를 만족한다"와 계획 길이를 확인한다.
  - `ActionGoalTests.TooLarge_Throws` → 새 한도(projection 또는 동적 atom)를 낮춰서 같은 예외를 확인한다.
  - `GbfsSearchTests`, `GrounderTests`의 `Ground` 관련 테스트 → 지운 코드의 테스트는 지운다. 그 테스트가 지키던 동작 중 고전 탐색 결과에 드러나는 것(예: `forall` 효과, `or` precondition의 head별 분리)은 새 구성 요소나 통합 테스트로 옮긴다. `Compile`(R3b·R4) 테스트는 그대로 둔다.
  - `HybridClassicalExampleTests.Example_GroundActionCounts_Unchanged`와 `TypedLabGoalTests`의 grounding 축소 테스트 → ground action 수의 개념이 사라지므로 지운다. 대신 같은 예제의 계획 유효성 테스트는 남긴다.
- **랙 실험실:** 테스트 프로젝트에 합성 랙 실험실 생성기를 둔다. 시제품 `TmpLiftedSpike.cs`의 domain과 problem 생성기를 정식 테스트 코드로 옮긴다. 8랙 문제가 유효한 계획을 내는지 확인하는 테스트를 둔다. 시간 assert는 넉넉하게 10초로 하고, 정밀한 측정은 6장에서 한다.

## 6. 받아들이는 기준의 측정

- Release 빌드에서, 같은 기계에서 지금 해결기(master)와 새 해결기를 잰다.
  - 배달 예제 (6,12)
  - 랙 실험실 8랙 / tube 96 / 목표 2
  - 참고로 4랙 / 48 / 6과 16랙 / 192 / 4
- 이슈 #21의 추가 분석 댓글(노드 수 × 노드당 비용 모델)에 맞춰, 경우마다 다음을 적는다.
  - 준비 시간: projection과 도달 검사를 나눠서. 도달 검사의 결과(가능/불가/모름)도 적는다.
  - 펼친 노드 수
  - 노드당 시간: successor 생성과 h 평가로 나눠서
- 참고값으로 "여러 물체를 옮기는" 경우(랙 실험실 목표 tube 10개, 배달 (16,32))의 펼친 노드 수를 적는다. 안내 품질 지표이므로 기준은 아니다.
- 결과를 `docs/evaluation/benchmark.md`에 새 절로 기록한다.
- 기준을 모두 넘으면 ADR-027을 고쳐 APPROVED로 바꾼다.
  - 열린 질문 두 개의 답과 5.2의 문장을 반영한다.
  - ADR-023에는 해당 항목이 ADR-027로 대체되었다고 표시한다.
- 넘지 못하면 멈추고 결과를 보고한다.

## 7. 문서

- `docs/hybrid.md` 5장(고전 탐색): grounding 설명을 lifted successor, 목표 projection, 도달 검사로 바꾼다. "크기 상한" 설명을 새 한도로 바꾼다.
- 시제품 파일 `tests/Shop3.Hybrid.Tests/TmpLiftedSpike.cs`는 랙 실험실 생성기를 옮긴 뒤 지운다.

## 8. 구현자에게 맡기는 것

- 새 형식의 이름, 파일 나누기, 내부 자료구조. 경계와 규칙은 위를 따른다.
- 노드의 작업용 `MixedState`를 만드는 비용을 줄이는 방법. 기준 1을 넘는 데 필요하면 쓴다. 예: 노드 사이에 하나를 재사용하고 차이만 적용하기.
- 새 내부 카운터의 이름.
- 단위 테스트의 구체적인 domain과 사례.
