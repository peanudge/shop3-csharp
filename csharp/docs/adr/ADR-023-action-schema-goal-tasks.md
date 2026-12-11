# ADR-023: goal task는 선언된 ActionSchema(`:action`)만으로 고전 탐색이 푼다. 깊이 우선 경로는 없다 — APPROVED

- 날짜: 2026-12-11
- 설계: [2026-12-11-action-schema-design.md](../superpowers/specs/2026-12-11-action-schema-design.md)
- 대체: [ADR-022](ADR-022-hybrid-classical-goal-search.md), [ADR-018](ADR-018-goal-tasks-only-in-hybrid.md)(아직 유효한 결정은 아래 "ADR-018에서 이어받는 결정"에 다시 적었다)
- 관련: [ADR-021](ADR-021-goal-task-definition.md)(goal task의 정의), [ADR-001](ADR-001-lisp-shop3-as-oracle.md)(Lisp 원본과의 차이를 기록), 근거 이슈 [#14](https://github.com/peanudge/shop3-csharp/issues/14)

## Context

(고전 탐색(classical search)은 goal task 안에서 action만으로 하는 forward state-space search, 곧 grounding + GBFS + h_FF다. 코드에서는 `ClassicalGoalSearch`다. 용어는 [ADR-024](ADR-024-classical-search-term.md)가 정한다.)

ADR-022의 고전 탐색은 SHOP3 operator를 고전 계획의 action schema로 **추측해서** 썼다. 추측이 맞지 않으면(grounding할 수 없음, action이 0개, 모호한 적용) 깊이 우선 경로로 넘어갔다. 세 경우는 원인이 같다. SHOP3 operator의 head는 "완전한 행동"이 아니라 "호출 창구"다. head에 없는 변수는 operator가 state에서 찾아 쓴다. 그래서 head가 같아도 effect가 다른 적용이 생기고, 고전 탐색은 Planner가 어느 쪽을 고를지 알 수 없었다.

개념을 먼저 풀어 쓴다(ADR-014).

- **ActionSchema(action)** — "이 행동은 이름만 보면 무엇을 하는지 다 정해지나?" 정해지도록 선언한 operator다. head `(!drive ?t ?from ?to)`에 쓰는 모든 변수가 들어 있어서, head에 값을 넣으면 precondition과 effect가 하나로 정해진다. 함수로 비유하면 전역 변수를 읽지 않고 인자만으로 결과가 정해지는 순수 함수다. 원본 SHOP3의 PDDL `:action`이 이것이다.
- **operator** — 지금까지의 SHOP3 operator다. head에 없는 변수를 precondition이 state에서 찾아 채울 수 있다. HTN method가 부르는 데는 문제가 없지만, 고전 탐색이 "이 head를 적용하면 무엇이 되나?"를 미리 알 수는 없다.
- **type** — "이 변수에 들어갈 수 있는 값은 무엇인가?" PDDL `?t - truck`은 `?t`가 truck이라는 뜻이다. 여기서는 정적 atom `(truck ?t)`으로 바꾼다. 정적 atom은 grounding의 후보를 줄인다(ADR-022의 "정적 predicate"와 같다).

사용자 결정(2026-12-11):

1. ActionSchema와 operator를 나눈다. **goal task 탐색은 ActionSchema만 쓴다.** operator는 HTN 정제에서만 쓴다.
2. **엄격하게 처리한다.** action이 없는 domain의 goal task는 goal method로만 풀린다. 깊이 우선 경로는 코드에서 없앤다. 기존 hybrid 예제와 테스트는 `:action`으로 옮긴다.
3. ActionSchema는 core에 둔다. core가 아는 것은 `:action` 정의뿐이고, goal task는 계속 모른다(ADR-018).
4. 텍스트는 원본 PDDL `:action` 형식이고, builder는 `.Action(head:, pre:, delete:, add:, cost:)`이다.
5. 고전 탐색이 다룰 수 없는 goal이나 한도 초과는 예외를 던진다.

고려한 대안: ADR-022를 두고 operator의 head 추측과 전환을 다듬는다. 전환 경로가 남고, "계획이 없다"가 도달 불가의 증명이 되지 않는 경우(모호한 적용)를 없앨 수 없어서 고르지 않았다.

## Constraint

### core: `:action`과 `:types`

- `:action`은 `OperatorKind.Action` 종류의 `OperatorDef`로 operators 표에 넣는다. head 이름이 같은 operator나 action이 이미 있으면 정의 오류다. Planner의 operator 적용(`OperatorApplication`)은 바꾸지 않는다.
  - 대신 goal task와 관련된 로직을 core에 넣지 않는다(ADR-018).
- `:action` 형식은 원본 PDDL을 따른다. `(:action name :parameters (…) :precondition … :effect … [:cost …])`.
  - 이름에 `!`가 없으면 붙인다. 이름은 `!!`로 시작하지 않는다. `!!`는 internal operator 표시이고, 고전 탐색은 그런 이름을 쓰지 않는다.
  - head는 `(!name ?p1 … ?pn)`이다. parameter를 **전부** 순서대로, 한 번씩 적는다. 같은 변수가 두 번 나오면 정의 오류다.
  - type이 있는 parameter `?x - t`는 atom `(t ?x)`로 precondition **앞에** 넣는다. type이 없거나 `object`이면 atom을 넣지 않는다.
  - `:precondition`의 `and`, `or`, `not`, `exists`, `forall`은 SHOP3 식으로 옮긴다. `imply`는 R3a가 거부한다. `:effect`의 `and`, `(not atom)`, atom, `forall`은 delete list와 add list로 나눈다.
  - `:cost`가 없으면 비용은 1.0이다.
- `:types a b - c`는 subtype마다 정적 axiom `(:- (c ?x) (a ?x))`로 바꾼다. supertype이 `object`이면 axiom을 만들지 않는다. `:predicates`와 `:requirements`는 무시한다.
  - 원본처럼(`pddl.lisp:318-329`) 첫 `:types` 항목을 항목 목록의 맨 뒤로 옮긴 뒤 거꾸로 읽는다. 그래서 `:types` axiom은 어디에 적었든 같은 predicate의 사용자 axiom보다 뒤에 온다.
- `:action`과 `:types`는 domain의 `:type` 옵션과 상관없이 받는다.
- builder `.Action(head:, pre:, delete:, add:, cost:)`는 `:action`과 같은 검사를 거친다. head 인자는 parameter 전부이고, type은 `pre:`에 atom으로 쓴다.
- 내부 항목 `(:%action head pre delete add [cost])`는 builder가 만드는 내부 형식이다. 공개 문법이 아니다. 사용자 domain과 테스트에 쓰지 않는다.
  - 대신 `.lisp`에서는 `:action`, C#에서는 `.Action(...)`을 쓴다. parser는 `:%action`에도 R1/R2/R3a를 똑같이 검사한다.

### 정의할 때의 검사 (R1, R2, R3a)

action을 정의할 때 아래를 검사한다. 어기면 parser는 `DomainParseException`, builder는 `ArgumentException`을 던진다. 정의를 받아들이고 나중에 실패하게 하지 않는다.

- **R1 이름이 완전한 주소:** precondition, effect, `:cost` 식의 자유 변수는 모두 parameter다. `exists`나 `forall`이 묶는 변수만 예외다.
- **R2 parameter마다 조회:** 각 parameter는 precondition의 최상위 `and`에 있는 양의 atom에 나온다. type atom도 센다. 비교 atom(`=`, `<` 등)은 세지 않는다(R3a가 먼저 거부한다). 오류 메시지는 "type을 붙이거나 조회 atom을 더하라"를 알려 준다.
- **R3a 고정된 사실로만:** 다음을 쓰지 않는다. `eval`, `call`, `assign`, `assign*`, `:external`, `setof`, `bagof`, `sort-by`, `:first`, `:random`, `%cut%`, `enforce`, 변수 predicate, precondition의 비교 atom `=`, `<`, `>`, `<=`, `>=`, precondition의 `imply`와 atom 하나가 아닌 식을 감싼 `not`, effect의 `when`과 `assign`.
  - `imply`와 복합식을 감싼 `not`은 고전 탐색이 다루지 못한다. 정의는 통과하고 첫 goal task에서 실패하는 대신, 정의할 때 거부한다. `(imply a b)`는 `(or (not a) b)`로, `(not (and a b))`는 `(or (not a) (not b))`로 쓴다.
  - 비교 atom은 SHOP3 precondition에서 뜻이 없다. 그대로 두면 `(not (= ?a ?b))`는 늘 참, `(= ?a ?b)`는 늘 거짓인 보통 fact 조회가 된다. 그래서 거부한다. 대신 정적 사실을 쓴다. 예: `(not (= ?a ?b))` 대신 problem에 다른 쌍마다 적은 `(different ?a ?b)`.
  - 그 밖에 SHOP3 operator로 옮길 수 없는 PDDL 형식도 정의 오류다: numeric fluent 갱신(`increase`, `decrease`, `scale-up`, `scale-down`), `either` type, type 없는 `forall` 변수, effect 안에 겹친 `forall`.
  - 대신 계산이 필요한 조건은 사실로 바꿔 state에 둔다. 예: `(eval (< ?a ?b))` 대신 정적 사실 `(less ?a ?b)`.

### goal task 규칙 (HybridShop3)

`(:goal g)`는 다음 순서로 후보를 낸다.

1. **GOAL-HOLDS:** `g`가 지금 state에서 증명되면 satisfier마다 빈 정제 하나.
2. **goal method:** domain에 정의한 순서대로. 정제 뒤에 같은 `(:goal g)`를 다시 건다.
3. **GOAL-PLAN:** domain에 action이 하나라도 있으면 고전 탐색이 **action만** grounding해서 찾은 계획마다 후보 `(:ordered (:task a1) … (:task an) (:goal g))` 하나.
   - operator(`OperatorKind.Operator`)와 `!!` internal operator는 쓰지 않는다. 쓸 action을 고르는 옵션을 두지 않는다.
   - 계획이 바닥나면 후보는 끝이다. 이것은 "남은 단계 안에 action으로는 닿을 수 없다"의 증명이다.
4. domain에 action이 없으면 규칙 3은 후보를 내지 않는다. 깊이 우선 경로나 다른 대체 경로를 두지 않는다.
   - 대신 action이 없는 domain의 goal task는 goal method로만 풀린다.

다음은 `ShopPlanningException`(`Shop3Exception`)을 던진다. 메시지에 goal과 이유를 넣는다. 조용히 다른 경로로 넘어가지 않는다.

- `g`를 grounding할 수 없다. `g`에 R3a의 형식이나 동적 axiom이 있다. (→ ADR-027: grounding하지 않으므로 "`g`를 compile할 수 없다". 조건과 메시지는 같다.)
- → ADR-027이 대체. grounding이 `ClassicalLimits`를 넘는다: ground action 200,000개, 동적 ground atom 100,000개, `g`를 펼친 연언 1,000개.
- **R3b:** action precondition이 쓰는 axiom이 정적이 아니다(동적 axiom). 또는 effect `forall`의 bounds가 정적 사실이 아니다.
- **R4:** 그 밖에 고전 탐색이 action을 compile하지 못한다. 예: `(exists (?b) (not (broken ?b)))`처럼 양의 atom이 정하지 않는 변수를 `not` 안에서만 쓴다.

### ADR-018에서 이어받는 결정

ADR-018의 규칙 3·4("goal method 다음 action", "적용 가능한 action 전부가 후보")와, `and` 목표에서 action 후보와 휴리스틱을 쓰는 부분은 위의 goal task 규칙이 대체한다. 나머지는 바꾸지 않고 여기에 다시 적는다.

- goal task `(:goal g)`는 `HybridShop3Library.FindPlans`만 푼다. 켜고 끄는 옵션(`HybridOptions.Enabled` 같은 것)을 두지 않는다.
  - 대신 hybrid를 원하지 않으면 `Shop3Library`를 쓴다. `HybridShop3Library.FindPlans`의 `hybrid` 인자를 빼면 기본 `HybridOptions`로 푼다.
  - problem에 goal task가 없으면 `HybridShop3Library.FindPlans`는 `Shop3Library.FindPlans`와 같은 결과를 낸다.
- `Shop3Library.FindPlans`는 goal task를 계획하지 않는다. `:GOAL` task를 맡은 reducer 없이 goal task를 꺼내면 `ShopPlanningException`("Goal task … needs HybridShop3Library …")을 던진다. 도메인에 `:GOAL` method가 있어도 마찬가지다.
  - 대신 파싱과 빌드는 goal task와 goal method를 그대로 받는다. 같은 domain을 두 라이브러리가 함께 쓰기 때문이다. 거부는 계획할 때만 한다.
  - 이것은 Lisp 원본과의 의도적 차이다(ADR-001). Lisp 원본은 `(:goal …)`을 보통 compound task로 분해한다. goal task가 없는 problem은 계속 Lisp 원본과 같아야 한다.
- goal task의 처리 규칙은 `src/Shop3.Hybrid`에만 둔다. hybrid 로직을 `src/Shop3`에 넣지 않는다.
  - 대신 코어에는 `ITaskReducer` 확장 지점(`PlanOptions.TaskReducer`와 `Planner`의 분기 하나), 빌더가 파서처럼 키워드 이름의 method head를 받게 한 것(`DomainBuilder.AddMethod`), goal task 거부(`Planner`의 `:GOAL` 이름 확인 하나)만 둔다. 이 ADR이 코어에 더한 것은 `:action`·`:types` 정의뿐이다. 코어는 `Shop3.Hybrid`를 참조하지 않는다.
- `and` 목표를 자동으로 나누지 않는다. 대신 사용자가 goal task를 나눠 쓰거나 `and` 전체를 head로 하는 goal method를 쓴다. goal method의 head와 고전 탐색의 목표는 `g` 전체를 기준으로 한다.
- goal task 표기는 `(:goal g)`다. task 이름은 키워드 `:GOAL`이다. `achieve` 같은 다른 이름이나 이름을 바꾸는 옵션을 만들지 않는다. C# 빌더에서는 `HybridDsl.Goal(cond)`로 만든다.
- hybrid 결과는 Lisp 원본 비교(ADR-001)의 대상으로 삼지 않는다. 대신 기대값은 손으로 따진 값과 "계획을 적용한 마지막 state가 목표를 만족하는가" 검사로 정한다.
- 탐색 state는 ADR-010대로 trail로만 되돌린다. reducer는 탐색 state를 바꾸거나 보관하지 않는다. 고전 탐색은 자기 표현으로 복사해서 읽기만 한다.
- 정적 가변 상태를 두지 않는다(ADR-007). reducer와 pursuit 상태는 `FindPlans` 호출마다 새로 만든다.

### ADR-021과의 관계

ADR-021(goal task의 정의)의 Constraint는 그대로 유효하다. 다만 ADR-021의 Consequences에서 "어느 목표 state에 먼저 닿을지는 탐색 순서(`ActionOrdering`)에 따라 달라진다"의 `ActionOrdering`과, Code references의 "적용 가능한 action으로 정제하고 `(:goal g)`를 다시 건다(규칙 3~4)"는 이 ADR이 대체한다. 지금은 goal method 순서와 고전 탐색의 GBFS 순서가 어느 목표 state에 먼저 닿을지를 정하고, 규칙 3·4는 위의 "goal task 규칙"이다.

### 검출 시점 (구현 결과, 2026-12-11 결정)

- R3b와 R4는 `FindPlans`를 시작할 때가 아니라 **처음 만나는 goal task**에서 검사한다. 그 goal task의 `g`가 이미 참이어도 검사한다. goal task를 한 번도 꺼내지 않는 problem에서는 검사하지 않으므로 예외도 없다.
  - core에는 reducer가 domain을 미리 볼 지점이 없고, 그 지점을 더하는 것은 이 결정의 범위 밖이다.
- action이 없는 domain에서는 규칙 4가 `g`의 compile보다 먼저다. 그래서 grounding할 수 없는 `g`도 예외가 아니라 "계획 없음"이 된다.
- 예외는 고전 탐색이 실제로 불릴 때 난다. 탐색 순서에 따라 나지 않을 수 있다. 예: `Which.First`에서 goal method가 먼저 성공해 계획이 나오면, 고전 탐색이 같은 goal에서 던졌을 예외는 나지 않는다.
- 테스트는 이 시점들을 그대로 확인한다. 시점을 바꾸려면 새 ADR을 쓴다.

### ADR-022에서 이어받는 고전 탐색 결정

아래는 ADR-022의 결정을 바꾸지 않고 옮긴 것이다. "→ ADR-027이 대체"가 붙은 항목은 [ADR-027](ADR-027-lifted-classical-search.md)이 대체한다(GBFS 항목은 후보 순서만 대체하고, open list·closed·깊이 상한 규칙은 ADR-027이 그대로 이어받는다). ADR-022의 전환(깊이 우선 경로), `GoalSearch`, `ActionOrdering`, `PruneUnreachableGoals`, `Operators`, 모호한 적용 처리는 이어받지 않는다.

- **정적 분석:** 동적 predicate는 domain의 **모든** operator와 action의 delete list나 add list(`forall` 효과 안쪽 포함)에 나오는 predicate다. 나머지는 정적이다. 단, effect 자리가 변수인 operator가 하나라도 있으면(`(:operator (!!assert ?g) () () ?g)`처럼) 어떤 predicate든 바뀔 수 있으므로 모든 predicate를 동적으로 본다. 정적 axiom은 본문이 정적 predicate와 정적 axiom만 쓰고 단조인 axiom이다. 정적 사실 표는 처음 grounding할 때 그때 state에서 한 번 계산한다.
- → ADR-027이 대체. **grounding:** 지금 state에서 delete를 무시한 도달 가능 사실을 고정점까지 구하고, 그 고정점에서 각 action의 precondition satisfier를 ground action으로 만든다. 정적 atom을 먼저 join한다. `or`와 `exists`는 DNF의 연언마다 head가 같은 ground action으로 나눈다. 만든 grounding은 state가 그 고정점 안에 있는 동안 재사용하고, 밖의 사실이 있으면 다시 grounding한다.
- → ADR-027이 대체. **고전 탐색 state:** 동적 ground atom id의 비트 집합이다. 탐색 state(`MixedState`)는 읽기만 한다(ADR-010). effect는 delete 먼저, add 다음이다(`OperatorApplication`과 같다).
- → ADR-027이 대체. **GBFS:** open list는 (h, 넣은 순서) 순서이고, 후보 순서는 action 정의 순서, 그다음 satisfier 순서다. 결과는 결정적이다. closed에는 state마다 도달한 최소 깊이를 두고, 더 짧은 경로로 다시 닿으면 다시 연다. 목표 state는 펼치지 않는다. 깊이 상한은 `MaxStepsPerGoal`에서 그 pursuit가 이미 쓴 단계를 뺀 값이다.
- → ADR-027이 대체. **h_FF:** ground action 위에서 카운터 방식으로 계산한다. `not`은 완화할 때 참으로 둔다. 도달 불가면 h = ∞이고 open에 넣지 않는다.
- **생성기:** 고전 탐색은 목표 state마다 처음 찾은 계획 하나를 낸다. Planner가 이 goal task로 backtrack하면 멈춘 곳부터 이어서 다음 목표 state를 찾는다.
- **비용:** 고전 탐색은 단위 비용으로 탐색한다. `OptimizeCost`가 켜져 있어도 cost를 보지 않는다. 결과는 최적이 아닐 수 있다.
  - 대신 가장 싼 방법이 필요하면 goal method로 방법을 정해 준다.
- **`MaxStepsPerGoal`:** 고전 탐색 계획의 길이 상한이자 pursuit("이 goal task를 이루려고 지금까지 한 일")의 정제 상한이다. `HybridOptions`에 남는 옵션은 이것 하나다(기본 20 → ADR-028이 기본값을 100으로 바꿈).
- **pursuit:** 다시 건 goal task는 처음 goal task의 pursuit를 이어받는다. pursuit는 지나간 state를 기억하고, 이미 지난 state에 들어오면 후보를 내지 않는다.
- **`:unordered` 이어 가기:** `GOAL-PLAN` 뒤에 다시 건 goal이 거짓이면(형제 task가 `g`를 깬 경우) 실패로 보지 않고 pursuit를 이어 간다. goal method를 먼저, 그다음 남은 단계로 고전 탐색을 다시 부른다. 형제 task가 없는데 거짓이면 고전 탐색과 Planner가 어긋난 것이며, 테스트가 내부 카운터로 그런 경우가 없음을 확인한다.
- → ADR-027이 대체. **취소와 시간:** `TimeLimit`과 취소는 grounding 중과 GBFS 펼침마다 `checkLimits()`로 확인한다.
- **상태:** 한 `FindPlans` 호출에 reducer와 고전 탐색, grounding 캐시를 하나씩 만든다(→ ADR-027: grounding 캐시는 없다. projection은 `Plans` 호출마다 만든다). 정적 가변 상태를 두지 않는다(ADR-007). `Shop3.Hybrid.Classical`의 형식은 모두 `internal`이다.

### Lisp 원본과의 차이 (ADR-001)

`:action`·`:types`를 쓰고 goal task가 없는 domain은 `Shop3Library`로 풀어도 Lisp 원본과 계획이 같아야 한다. 다음은 의도한 차이다.

- **type 검사:** 원본은 typed parameter를 `enforce`로 검사해서, 잘못된 type의 인자로 부르면 오류를 낸다. C#은 type을 보통 atom으로 넣으므로 그 호출은 오류가 아니라 action을 적용할 수 없음(backtrack)이 된다.
- **domain type:** 원본은 `:action`과 `:types`를 `pddl-domain` 계열 domain에서만 받는다. C#은 domain의 `:type`과 상관없이 받는다.
- **`object`:** 원본은 type이 없는 변수에 `(object ?v)`를 넣고 `object`의 axiom도 만든다. C#은 type이 없거나 `object`인 변수에 atom을 넣지 않고, `object` axiom도 만들지 않는다.
- **선언하지 않은 supertype:** 원본은 `:types`의 supertype이 따로 선언되어 있지 않으면 거부한다. C#은 받는다.
- **이름:** 원본은 `!LOAD`처럼 Common Lisp 패키지에 이미 있는 이름의 action을 정의하지 못한다(SBCL 패키지 잠금). C#에는 이 제약이 없다.
- **R3a 밖의 거부:** numeric fluent 갱신, `either`, type 없는 `forall` 변수, 겹친 effect `forall`은 원본이 받지만 C#은 정의 오류로 거부한다. SHOP3 operator로 옮길 수 없거나 옮기는 방법이 모호하기 때문이다. `!!`로 시작하는 action 이름도 거부한다. precondition의 `imply`와 복합식을 감싼 `not`도 원본은 받지만 C#은 거부한다(고전 탐색이 다루지 못한다).
- **비교 atom:** 원본 `pddl-domain`은 `equality-mixin`으로 equality axiom `(:- (= ?x ?x) nil)`을 더해 `=`에 뜻을 준다(`pddl.lisp:306-316`). C#은 그 axiom을 더하지 않고, action precondition의 `=`, `<`, `>`, `<=`, `>=`를 정의 오류(R3a)로 거부한다. 같은 domain 텍스트가 원본과 다른 계획을 조용히 내지 않게 하기 위해서다. 대신 정적 사실 `(different ?a ?b)`를 쓴다.
- **`:predicates`와 `:requirements`:** 원본은 `simple-pddl-domain` 계열에서만 둘을 무시한다. C#은 domain의 `:type`과 상관없이 무시한다.

goal task의 결과는 계속 Lisp 원본 비교의 대상이 아니다(ADR-018).

## Code references

- `src/Shop3/Model/Definitions.cs:6` — `OperatorKind { Operator, Action }`, `OperatorDef.Kind`
- `src/Shop3/Parsing/PddlAction.cs` — `:action` 번역(`Translate`), `:types` axiom(`TypeAxioms`), R1/R2/R3a(`CheckActionRules`)
- `src/Shop3/Parsing/DomainParser.cs:104` — `:action`, `:types`, `:predicates`, `:requirements`, 내부 `:%action` 항목. domain `:type`과 무관
- `src/Shop3/Parsing/DomainParser.cs:38` — 첫 `:types` 항목을 맨 뒤로 옮긴다(`pddl.lisp:318-329`)
- `src/Shop3/Building/DomainBuilder.cs:98` — `.Action(head:, pre:, delete:, add:, cost:)`, 위반은 `ArgumentException`
- `src/Shop3/Planning/Planner.cs` — `GoalTaskName`(`:GOAL`), reducer가 맡지 않은 goal task 거부, `ITaskReducer` 분기(ADR-018에서 이어받음)
- `src/Shop3.Hybrid/HybridShop3Library.cs` — 스위치 없는 진입점. 호출마다 reducer를 만든다
- `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs:60` — 규칙 1~4. `Prepare`(처음 goal task에서 고전 탐색 준비, R3b/R4 검사), `HasActions`(규칙 4)
- `src/Shop3.Hybrid/Classical/ClassicalGoalSearch.cs` — action만 compile, grounding 재사용, 예외를 goal 이름을 넣은 `ShopPlanningException`으로 바꿈
- `src/Shop3.Hybrid/Classical/Grounder.cs:46` — `Compile`: `OperatorKind.Action`만, R3b/R4 검출
- `src/Shop3.Hybrid/Classical/StaticAnalysis.cs` — 동적·정적 predicate(모든 operator와 action의 효과), 정적 axiom
- `src/Shop3.Hybrid/Classical/GbfsSearch.cs` — GBFS, 다시 열기, 목표 state 펼치지 않음, 생성기
- `src/Shop3.Hybrid/Classical/RelaxedPlanHeuristic.cs` — 카운터 방식 h_FF
- `src/Shop3.Hybrid/Classical/GoalTest.cs` — `g`의 ground DNF 판정, `MaxGoalConjunctions`
- `src/Shop3.Hybrid/Classical/ClassicalLimits.cs` — 상한
- `src/Shop3.Hybrid/HybridOptions.cs` — `MaxStepsPerGoal` 하나
- `tests/Shop3.Hybrid.Tests/Classical/ActionGoalTests.cs` — 규칙 3·4와 예외, 검출 시점
- `tests/Shop3.Hybrid.Tests/Classical/ClassicalScenarioTests.cs` — 모든 시나리오의 계획이 목표를 만족, 거짓인 `GOAL-PLAN` 재게시 0
- `tests/Shop3.OracleTests` + `tests/fixtures/actions/typed-delivery.lisp` — `:types`·`:action` domain이 Lisp 원본과 같은 계획
- `docs/hybrid.md` 3장 — action과 operator, 작성 팁
- Lisp 원본: `../shop3/pddl/pddl.lisp` — `parse-domain-item :action`, `process-action`, `translate-precondition`, `translate-effect`, `parse-domain-item :types`(431–438행)

## Consequences

- goal task의 의미가 "선언된 action으로 푸는 고전 계획 문제"로 단순해진다. 모호한 적용은 정의상 생기지 않으므로, 고전 탐색이 계획을 다 냈으면 그것이 도달 불가의 증명이다.
- 깊이 우선 경로가 없어서, 목표에 닿지 못하는 goal task가 (action 수)^`MaxStepsPerGoal`만큼 걸리는 일이 없다. 고전 탐색은 state 수만큼만 펼친다.
- 기존 hybrid domain은 goal task에 쓰는 행동을 `:action`이나 `.Action`으로 다시 써야 한다. head에 모든 변수를 적고, 변수마다 type이나 조회 atom을 둬야 한다. `eval` 조건은 사실로 바꿔야 한다.
- action이 없는 domain은 조용히 "계획 없음"이 될 수 있다. goal method가 실패하면 다른 길이 없기 때문이다.
- 고전 탐색이 다룰 수 없는 action이나 goal은 예외로 드러난다. 대신 검출이 처음 goal task 시점이고 탐색 순서에 따라 달라서, 한 번도 고전 탐색을 부르지 않은 실행에서는 드러나지 않는다.
- ADR-022처럼 고전 탐색의 계획 중간에 goal method를 끼워 쓰지 않고, `OptimizeCost`를 보지 않으며, 최단 계획을 보장하지 않는다.
- core는 `:action` 정의만 안다. goal task 규칙은 여전히 `Shop3.Hybrid`에만 있다(ADR-018에서 이어받음).
- ADR-018은 이 ADR로 대체된다. ADR-018의 유효한 결정은 이 ADR에 다시 적었으므로 ADR-018을 따로 읽지 않아도 된다.
