# ActionSchema: goal task는 action만으로, 깊이 우선 경로 제거 — 설계

- 날짜: 2026-12-11
- branch: `feat/hybrid-landmarks` (PR #15)
- 앞선 설계: `2026-12-10-hybrid-classical-goal-search-design.md` (ADR-022)
- 근거: issue #14 (type = 정적 predicate), 원본 `shop3/pddl/pddl.lisp`의 `:action`·`:types` 처리

## 1. 의도

ADR-022의 고전 해결기는 SHOP3 operator를 action schema로 **추측해서** 쓴다. 그 추측이 맞지 않으면 깊이 우선으로 넘어간다.
추측이 틀리는 경우는 셋이다: grounding할 수 없음, 행동이 0개, 모호함.
그런데 이 경우들은 모두 같은 원인에서 나온다. SHOP3 operator의 이름(head)은 "완전한 행동"이 아니라 "호출 창구"다. head에 없는 변수는 operator가 state에서 찾아 쓴다.

사용자 결정은 다음과 같다. 고전 계획의 action schema를 **별도 종류로 선언**하게 한다. goal task는 **그 action들만으로** 푼다. 깊이 우선 경로는 **코드에서 없앤다.**
그러면 goal task의 의미가 "선언된 action들로 푸는 고전 계획 문제"로 단순해지고, 모호함은 정의상 생길 수 없다.

## 2. 목표 / 비목표

목표
- core `Shop3`에 ActionSchema(`:action`)를 더한다. Lisp 텍스트는 원본 SHOP3의 PDDL `:action`·`:types` 형식이고, builder는 `.Action(...)`이다.
- ActionSchema는 정의할 때 검사한다(§4.3). 어기면 정의 오류를 낸다.
- HybridShop3의 goal task는 goal method를 먼저 시도한 다음, **ActionSchema만** 쓰는 고전 해결기로 푼다.
- 깊이 우선 goal 경로와 그에 딸린 옵션·heuristic을 모두 지운다(§4.6).
- 해결기가 다룰 수 없는 goal이나 한도 초과는 **예외**로 알린다.

비목표
- landmark (다음 설계).
- numeric fluent, 조건부 효과(`when`), PDDL problem 파일(`define (problem ...)`) 읽기.
- `Shop3Library`(core)의 계획 방식 변경. `:action`은 core에서 그냥 primitive task의 정의일 뿐이다.

반목표 (이렇게 되면 실패)
- 기존 `:operator`만 쓰는 core domain의 계획이 하나라도 달라지는 것. Oracle 테스트가 지킨다.
- 해결기가 낸 계획이 Planner에서 다르게 재현되는 것.

## 3. 사용자 결정 (2026-12-11)

1. ActionSchema와 Operator를 나눈다. **goal task 탐색은 ActionSchema만 쓴다.** Operator는 HTN 정제에서만 쓴다.
2. **엄격하게 처리한다.** ActionSchema가 없는 domain의 goal task는 goal method로만 풀린다. 깊이 우선 경로 개념을 코드에서 없앤다. 기존 hybrid 예제와 테스트는 `:action`으로 옮긴다.
3. (추천 채택) ActionSchema는 core에 둔다. ADR-018의 "core는 goal task를 모른다"는 그대로 두고, core가 아는 것은 `:action` 정의뿐이다.
4. (추천 채택) 텍스트는 원본 PDDL `:action` 형식으로, builder는 `.Action(head:, pre:, delete:, add:, cost:)`로 쓴다.
5. (추천 채택) 해결기가 다룰 수 없는 goal이나 한도 초과는 `Shop3Exception`을 던진다.

## 4. 설계

### 4.1 모델 (core)

- `OperatorDef`에 종류를 더한다. `public OperatorKind Kind { get; init; } = OperatorKind.Operator`이고, `enum OperatorKind { Operator, Action }`이다.
- Action도 operators 표에 같은 head 이름으로 들어간다. 원본도 `pddl-action`을 operators 해시에 넣는다.
- method는 `(!drive t1 a c)`처럼 operator와 똑같이 부른다.
- Planner의 operator 적용(`OperatorApplication`)은 바꾸지 않는다. type 조건은 precondition 앞의 보통 atom이기 때문이다.

### 4.2 Lisp 텍스트 (원본 형식)

```lisp
(defdomain delivery
  ((:types truck - vehicle  room hallway - place)
   (:predicates ...)                               ; 무시 (원본과 같음)
   (:action drive
     :parameters (?t - truck ?from ?to - place)
     :precondition (and (at ?t ?from) (connected ?from ?to))
     :effect (and (not (at ?t ?from)) (at ?t ?to)))
   (:operator ...) (:method ...)))
```

- 이름에 `!`가 없으면 붙인다. `drive`는 `!drive`가 된다(원본 `parse-domain-item :action`과 같음).
- head는 `(!drive ?t ?from ?to)`이다. 이름 다음에 parameter를 **전부** 순서대로 적는다.
- parameter의 type `?t - truck`은 precondition **앞에** atom `(truck ?t)`로 들어간다.
  - 원본은 `enforce`로 검사하지만, 여기서는 보통 atom으로 바꾼다. 그래서 ill-typed 호출은 오류가 아니라 operator 불가가 된다. 이 차이는 ADR에 적는다.
  - type이 없거나 `object`이면 atom을 넣지 않는다.
- `:types a b - c`는 원본처럼 정적 axiom `(:- (c ?x) (a ?x))`이 된다. `object`는 건너뛴다.
- `:precondition`은 PDDL 식이다. `and`, `or`, `not`, `exists`, `forall`, `imply`를 SHOP3 식으로 옮긴다. 옮길 수 없으면 §4.3 R3에 걸린다.
- `:effect`에서는 `and`, `(not atom)`(삭제), `atom`(추가), `forall`(§4.3 R3)을 delete/add로 나눈다. `when`은 정의 오류다.
- `:cost`가 있으면 원본처럼 비용 식이고, 기본값은 1.0이다.
- `:action`과 `:types`는 domain의 `:type` 옵션과 상관없이 받는다. 원본은 `pddl-domain` 계열에서만 받는다. C#은 쓰기 쉬운 쪽을 택했다.
- 같은 이름의 operator나 action이 있으면 오류다(원본과 같은 메시지).

### 4.3 정의 시 검사 (ActionSchema 규칙)

정의 오류는 `DomainParseException`이고, builder에서는 `ArgumentException`이다. 검사는 두 곳에서 한다.

core, `:action`을 읽을 때(문법만 보면 되는 것):
- **R1 이름이 완전한 주소:** precondition과 effect에 나오는 자유 변수는 모두 parameter다. `exists`나 `forall`이 묶는 변수는 예외다.
- **R2 parameter마다 조회:** 각 parameter는 precondition의 최상위 `and`에 있는 양의 atom에 나온다. type atom도 여기에 포함된다. 없으면 오류가 나고, 메시지에 "type을 붙이거나 조회 atom을 더하라"를 넣는다.
- **R3a 고정된 사실로만:** `eval`, `call`, `assign`, `assign*`, `:external`, `setof`, `bagof`, `sort-by`, `:first`, `:random`, `%cut%`, `enforce`, 변수 predicate, effect의 `when`과 `assign`을 금지한다.
  - effect의 `forall`은 원본 SHOP3 효과 형식 `(forall vars bounds atoms)`로 옮긴다. 범위 조건(bounds)이 정적 사실인지는 R3b에서 본다.

Hybrid, `FindPlans` 준비 단계(domain 전체를 봐야 아는 것):
- **R3b:** 다음 둘 중 하나라도 있으면 `Shop3Exception`을 던진다.
  - action precondition의 axiom 중 정적이 아닌 것. 동적 axiom이다.
  - effect `forall`의 bounds가 정적이 아닌 것.
- **R4:** 기존 `Grounder`·`FormulaCompiler`의 나머지 검사(예: negative literal의 순서 안전성)를 어기는 action도 같은 예외로 알린다.
  - 정적 판정(`StaticAnalysis`)은 계속 **모든 operator와 action의 효과**를 본다. operator가 바꾸는 predicate는 정적이 아니다.

### 4.4 goal task 규칙 (HybridShop3)

`(:goal g)`를 정제하는 규칙은 다음과 같다.
1. **GOAL-HOLDS:** `g`가 지금 증명되면 빈 정제. 그대로 둔다.
2. **goal method:** 그대로 둔다. method 정제 후 goal을 다시 올리는 방식도 그대로다.
3. **GOAL-PLAN:** domain에 Action이 하나라도 있으면 고전 해결기를 돌린다.
   - grounding 대상은 **Action만**이다(`HybridOptions.Operators`는 없어진다).
   - 계획마다 후보 `(:ordered (:task a1) … (:task an) (:goal g))`를 하나씩, 생성기로 낸다.
   - 계획이 바닥나면 후보는 더 없다. 이제 이것이 "닿을 수 없음"의 증명이다. Action에는 모호함이 없기 때문이다.
4. Action이 없으면 규칙 3은 후보를 내지 않는다.

예외를 던지는 경우(`Shop3Exception`, 메시지에 goal과 이유):
- goal `g`를 grounding할 수 없다(`eval`, 동적 axiom 등).
- grounding이 `ClassicalLimits`를 넘는다(`TooLarge`).
- §4.3의 R3b나 R4 위반.

그대로 남는 것:
- `MaxStepsPerGoal`: 해결기의 깊이 한도이자 pursuit 경로의 걸음 한도다.
- pursuit별 방문 state.
- `:unordered` 형제가 `g`를 깨면 pursuit를 이어 가는 규칙(Task 8 결정). goal method를 먼저 보고, 남은 걸음으로 해결기를 다시 부른다.
- grounding 캐시와 다시 grounding, GBFS(다시 열기, goal state는 펼치지 않음), 카운터 기반 h_FF.

### 4.5 모호함 처리 제거

Action은 R1 때문에 head가 ground action을 하나로 정한다. 그래서 `GbfsSearch`의 모호함 검사(`ambiguous`, `SkippedAmbiguous`)와 `FallbackReason.Ambiguous`를 지운다. 같은 head가 다른 효과를 갖는 일은 정의상 없다.

### 4.6 지우는 것

- `GoalSearch` enum, `HybridOptions.GoalSearch`, `ActionOrdering` enum, `HybridOptions.ActionOrdering`, `HybridOptions.PruneUnreachableGoals`, `HybridOptions.Operators`.
- `Heuristics/` 전체: `RelaxedAnalysis`, `RelaxedEstimates`, `RelaxedPlan`, `GoalCount`, `DefinitionOrder`, `IActionOrdering`.
  - `RelaxedAnalysis.IsMonotone`을 `StaticAnalysis`가 쓰고 있으면 그 함수만 `Classical/`로 옮긴다.
- `Goals/ActionCandidates.cs`, 규칙 3·4의 깊이 우선 코드, `GOAL-ACTION` 라벨.
- `FallbackReason`, `GoalTaskReducer.Fallbacks`, `GoalPursuit.FellBack`, `Grounder.CanCompile`의 fallback 캐시. 이 자리는 예외 경로로 바뀐다.
- 깊이 우선 전용 테스트: `OrderingTests`, `PruningTests`, `SearchGuidanceIntegrationTests`의 변형 비교, DepthFirst Theory 행, `GOAL-ACTION` 검사.
  - 고전 오라클(모든 시나리오의 최종 state가 goal 만족, GOAL-PLAN 재게시가 거짓인 경우 0)은 남긴다.

`HybridOptions`에 남는 것은 `MaxStepsPerGoal` 하나다.

### 4.7 문서와 ADR

- **ADR-023(신규, APPROVED):** "goal task는 선언된 ActionSchema(`:action`)만으로 고전 해결기가 푼다. 깊이 우선 경로는 없다."
  - Constraint: R1–R4, 엄격 처리, 예외, core의 `:action`·`:types`.
  - 원본과의 차이: `enforce` 대신 atom, `:action`은 domain type과 무관.
- **ADR-022:** "SUPERSEDED by ADR-023". 해결기 내부 결정(grounding, GBFS, h_FF, 생성기, OptimizeCost 무시, 걸음 한도)은 ADR-023이 이어받아 다시 적는다.
- **ADR README:** 표를 갱신한다.
- **`docs/hybrid.md`:** 깊이 우선 장을 지우고 "action과 operator" 장을 새로 쓴다(ADR-014, 쉬운 질문부터). 예외 목록을 넣는다.
- **`docs/domain-authoring.md`:** 이 문서는 main checkout에 있고 커밋되지 않았으니 건드리지 않는다. 대신 action 작성 팁을 `hybrid.md`에 넣는다.
- **`docs/evaluation/benchmark.md`:** 기존 Classical vs DepthFirst 표는 측정 당시 커밋(810d7a9)으로 표시해 기록으로 남긴다. 새 측정은 action 버전의 Classical만이다.
- **`csharp/README.md`:** `:action` 한 줄을 더한다.

### 4.8 예제

- `HybridClassicalExample`: `!move`, `!pick`, `!drop`을 `.Action(...)`으로 바꾼다. type 사실은 precondition atom이고, type 계층은 axiom이다.
  - DepthFirst 비교 열은 지운다. 크기별 Classical 결과만 출력한다.
  - 헤더의 "확인해 볼 것"에 "action에 없는 변수를 쓰면 정의 오류"를 더한다.
- `HybridLightExample`: action으로 옮긴다.
- Lisp 텍스트 예제 하나: `:types`와 `:action`을 쓴 delivery domain을 `docs/hybrid.md`와 테스트에 둔다.

### 4.9 원본과의 비교 (Oracle)

`:action`과 `:types`를 쓰는 domain을 core `Shop3Library`로 푼 계획이 원본 `plan.sh`와 같은지 확인하는 Oracle fixture를 하나 더한다.
원본에서는 `(defdomain (name :type pddl-domain) ...)`로 쓰고, method가 well-typed 인자로 action을 부르는 경우만 비교한다.

## 5. 구현자에게 맡기는 것

- PDDL 식을 SHOP3 식으로 옮기는 세부 방식. 원본 `translate-precondition`과 `translate-effect`를 참고한다.
- builder `.Action`은 PDDL `:action` 항목을 만들어도 되고, 검사를 공유하는 다른 경로를 써도 된다. 같은 검사를 거치기만 하면 된다.
  - `.Action`의 head 인자는 parameter 전부이고, type은 `pre:`에 atom으로 쓴다.
- 예외 메시지 문구.
