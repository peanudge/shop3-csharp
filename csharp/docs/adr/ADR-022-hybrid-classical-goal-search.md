# ADR-022: goal task는 기본으로 고전 해결기(grounding + GBFS + h_FF)로 풀고, 풀 수 없으면 깊이 우선으로 푼다 — SUPERSEDED by ADR-023

- 날짜: 2026-12-10
- 설계: [2026-12-10-hybrid-classical-goal-search-design.md](../superpowers/specs/2026-12-10-hybrid-classical-goal-search-design.md)
- 대체: [ADR-019](ADR-019-hybrid-search-guidance.md)
- 대체됨: [ADR-023](ADR-023-action-schema-goal-tasks.md) — goal task는 선언된 `:action`만으로 푼다. 깊이 우선 경로는 없다. 해결기 결정(grounding, GBFS, h_FF, 생성기, `OptimizeCost` 무시, 걸음 한도)은 ADR-023이 이어받는다.
- 관련: [ADR-018](ADR-018-goal-tasks-only-in-hybrid.md)(goal task 처리 규칙 1~5), [ADR-021](ADR-021-goal-task-definition.md)(goal task의 정의), 근거 이슈 [#14](https://github.com/peanudge/shop3-csharp/issues/14)

## Context

APL의 고전 계획은 두 가지 이유로 빠르다. 첫째, type hierarchy로 grounding을 감당할 크기로 줄인다. 둘째, ground action 위에서 GBFS와 h_FF로 탐색한다. HTN의 goal task `(:goal g)`도 같은 방식으로 풀고 싶다.

ADR-019의 탐색은 이와 다르다.

| | 고전 계획 | ADR-019의 hybrid |
|---|---|---|
| 탐색 | GBFS: 본 state 전체에서 h가 가장 작은 것을 펼친다 | 깊이 우선: 형제 후보끼리만 h로 정렬하고 막히면 되돌아간다 |
| h_FF 계산 | ground action + 카운터. 거의 선형 | lifted. 층마다 모든 operator의 precondition을 prover로 처음부터 다시 증명 |

개념을 먼저 풀어 쓴다(ADR-014).

- **정적 predicate** — "이 사실은 계획하는 동안 절대 바뀌지 않나?" 어떤 operator의 delete list나 add list에도 나오지 않는 predicate다(예: `(room r1)`). PDDL의 type `r1 - room`과 같은 정보다.
- **grounding** — "operator의 variable에 실제 값을 넣은 action을 미리 다 만들어 두면 몇 개인가?" 정적 atom이 각 variable의 후보를 줄인다. type이 하는 일과 같다.
- **GBFS** — "지금까지 본 state 중 목표에 가장 가까워 보이는 것은?" 그 state를 펼치고, 막혀도 되돌아가지 않고 다음으로 좋은 state로 건너뛴다.
- **h_FF** — "delete를 무시하면 목표까지 action이 몇 개 필요한가?" 지우는 효과가 없다고 치고 목표까지 가는 계획을 하나 만들어 그 action 수를 센다. GBFS가 "목표에 가까워 보이는" 정도를 이 수로 잰다.
- **DNF(선언 표준형)** — "이 식을 '이 atom들이 모두 참' 목록 몇 개 중 하나로 쓸 수 있나?" 예: `(or (at a) (and (at b) (not (wet))))`는 연언 `[(at a)]`와 `[(at b), not (wet)]` 두 개다. 해결기는 precondition과 `g`를 이 꼴로 펼쳐서 ground action과 목표 판정을 만든다.

고려한 대안(사용자가 1을 골랐다):

1. **goal task 안에 고전 해결기를 둔다 (선택).** 두 성능 요소를 모두 가져온다. 대가는 grounding할 수 없는 domain을 위한 전환 경로, ADR-019 대체, `Which.All`이 내는 계획 집합의 변화다.
2. 깊이 우선을 두고 h_FF만 빠르게 한다(정적 atom 미리 계산, 부분 grounding, semi-naive 평가): 범위가 작고 ADR-019를 지키지만, GBFS의 "건너뛰기"를 얻지 못해 목표를 절반만 채운다.
3. 깊이 우선 안에서 GBFS를 흉내낸다: 복잡도는 1에 가깝고 이점은 2에 가까워서 뺐다.

ADR-019가 이 대안을 고르지 않은 이유(상태 복사가 ADR-010과 충돌, 계획 하나만 냄)는 다음과 같이 풀었다. 해결기의 state 복사는 해결기 전용 표현이라 탐색 state를 바꾸지 않으므로 ADR-010과 충돌하지 않는다(ADR-010도 best-first 탐색에는 복사가 맞다고 적고 있다). 계획이 하나뿐인 문제는 해결기를 생성기로 만들어 푼다.

사용자 결정(2026-12-10):

1. **기본값은 `Classical`이다.** 기본 동작이 바뀐다.
2. **goal task는 `OptimizeCost`를 고려하지 않는다.** 해결기는 `OptimizeCost`가 켜져 있어도 단위 비용으로 탐색한다.

## Constraint

### 해결기와 전환

- goal task는 `HybridOptions.GoalSearch`로 푸는 방식을 고른다. 값은 `Classical`과 `DepthFirst`이고, **기본값은 `Classical`이다.**
- `Classical`에서 다음 중 하나면 그 goal task는 깊이 우선 경로(아래 "깊이 우선 경로")로 푼다. 오류를 내거나 틀린 답을 내지 않는다. 이유는 내부 진단 값으로 남긴다.
  - 허용된 operator(`HybridOptions.Operators`) 중 하나라도 grounding할 수 없다.
  - `g`를 grounding할 수 없다.
  - 상한에 닿았다.
  - 해결기가 계획을 다 냈는데(open list를 다 썼는데), 그 사이에 모호한 적용(아래 "해결기 state와 적용") 때문에 후속 state를 건너뛴 적이 있다. 이유는 `Ambiguous`다. 건너뛴 경로로만 목표에 닿을 수 있으므로, 이때 "계획이 더 없다"는 도달 불가의 증명이 아니다.
- 해결기가 포기한 pursuit("이 goal task를 이루려고 지금까지 한 일")는 끝날 때까지 깊이 우선 경로에 머문다. 그 pursuit의 다시 건 goal이 새 state에 있어도 해결기를 다시 부르지 않고, 전환 이유도 goal task마다 한 번만 남긴다(2026-12-10 Task 8 결정).
  - 이 표시는 탐색이 그 pursuit의 앞선 state로 되돌아가도 남는다. 그래서 더 깊은 state에서 그 state에만 해당하는 이유(상한, ground가 아닌 효과 등)로 전환했으면, 해결기가 풀 수 있었던 앞선 state도 깊이 우선으로 푼다. 계획은 여전히 맞다(깊이 우선은 완전하다). 대신 `Which.First`로 처음 찾는 계획이 달라질 수 있고, 시간이 더 걸릴 수 있다.
- **grounding할 수 있는 operator**: precondition이 atom, `and`, `or`, `not`(안이 atom), `exists`, bounds가 정적인 `forall`, 정적 axiom만으로 이루어진다. delete list와 add list는 ground atom 또는 정적 조건을 가진 `forall` 효과다. 다음이 하나도 없다: `eval`, `call`, `assign`, `assign*`, `:external`, `setof`, `bagof`, `:sort-by`, `:first`, `:random`, `enforce`, `imply`, `%cut%`, 동적 axiom. cost 식은 제약하지 않는다. 정의된 함수는 따로 검사하지 않는다. precondition에서 함수는 `eval`, `call`, `assign`으로만 부르므로 이것들을 막으면 함께 막힌다.
- **grounding할 수 있는 goal `g`**: 위 precondition 조건과 같다. `g`의 variable은 존재 조건이므로(ADR-021) `g`를 ground 연언들의 선언(DNF)으로 펼친다.
- 상한은 내부 상수로 둔다. 하나라도 넘으면 깊이 우선으로 전환한다.
  - `MaxGroundActions = 200_000`
  - `MaxDynamicAtoms = 100_000`
  - `MaxGoalConjunctions = 1_000`
- `Shop3.Hybrid.Classical`에 새로 만드는 것은 모두 `internal`이다. 테스트는 기존 `InternalsVisibleTo("Shop3.Hybrid.Tests")`로 접근한다.
- 코어(`src/Shop3`)를 바꾸지 않는다(ADR-018). 코어를 꼭 바꿔야 하면 멈추고 새 ADR을 쓴다.

### 정적 분석과 grounding

- 정적 분석은 domain당 한 번 한다.
  - 동적 predicate는 어떤 operator의 delete list나 add list(`forall` 효과 안쪽 포함)에 나오는 predicate다. 나머지는 정적 predicate다.
  - 정적 axiom은 본문이 정적 predicate와 정적 axiom만 쓰고 단조인 axiom이다.
  - 정적 사실 표는 처음 grounding할 때 그때 state에서 한 번 계산한다.
- type 선언 문법(PDDL `:types` 등)을 DSL이나 JSON에 더하지 않는다. 대신 정적 predicate를 domain에서 자동으로 찾는다.
- grounding은 현재 state에서 delete를 무시한 도달 가능 사실을 고정점까지 계산하고, 그 고정점에서 각 operator의 precondition satisfier를 ground action으로 삼는다. 정적 atom을 먼저 join한다. 고정점 계산에는 `RelaxedAnalysis` 방식(prover 사용)을 한 번만 쓰고 매 평가마다 쓰지 않는다. head가 ground가 되지 않는 satisfier는 버린다.
- 만든 grounding은 "그 고정점 안의 사실로만 된 state"에 대해 유효하다. 새 goal task의 state에 고정점 밖의 사실이 있으면 다시 grounding하고, 그렇지 않으면 재사용한다.

### 해결기 state와 적용

- 해결기 state는 동적 ground atom의 id 집합(비트 집합)이다. 정적 atom은 state에 넣지 않는다.
- 탐색 state(`MixedState`)는 읽기만 한다. 해결기는 자기 표현으로 복사한다(ADR-010).
- ground action은 양의 precondition id, 음의 precondition id, delete id, add id로 구성한다. `or`와 `exists`가 든 precondition은 선언(DNF)의 연언마다 head가 같은 별도 ground action으로 나눈다.
- effect는 delete 먼저, add 다음 순서로 적용한다. `OperatorApplication`과 같다.
- **모호한 적용**: 한 state에서 head가 같고 effect가 다른 적용 가능한 ground action이 둘 이상이면, 그 state에서 그 head의 action은 후속 state로 쓰지 않는다. Planner는 첫 satisfier 하나만 쓰므로(`justOne: true`) 어느 쪽을 고를지 알 수 없기 때문이다. h_FF 계산에서는 모두 쓴다(과대 근사).

### GBFS + h_FF

- GBFS는 operator cost를 무시한다(단위 비용). `OptimizeCost`가 켜져 있어도 같다. 목표 state마다 처음 찾은 경로 하나만 낸다. 최적 계획이 필요하면 `GoalSearch = DepthFirst`를 쓴다.
- open list는 (h, 넣은 순서) 순서다. 후보 순서는 operator 정의 순서, 그다음 satisfier 순서다. 결과는 결정적이다.
- 깊이 상한은 `MaxStepsPerGoal`에서 그 pursuit가 이미 쓴 단계를 뺀 값이다. closed에는 state마다 도달한 최소 깊이를 기록하고, 더 짧은 경로로 다시 닿으면 다시 연다. 이렇게 해야 "open list를 다 썼다"가 "남은 단계 안에 도달 불가"의 증명이 된다. 단, 모호한 적용으로 건너뛴 후속 state가 하나도 없을 때만 증명이다. 건너뛴 적이 있으면 깊이 우선 경로로 전환한다(위 "해결기와 전환").
- h_FF는 ground action 위에서 카운터 방식으로 계산한다. `not`은 완화할 때 참으로 둔다. 도달 불가면 h = ∞이고 그 state는 open에 넣지 않는다.
- 목표 판정은 `g`의 ground 선언 중 하나라도 state에서 참인 것이다.
- `TimeLimit`과 취소는 GBFS 펼침마다 한 번, grounding 중 operator마다 한 번 `checkLimits()`로 확인한다.

### GoalTaskReducer 연결

- 규칙 1(`g`가 이미 참이면 `GOAL-HOLDS`)은 바꾸지 않는다.
- 규칙 2(goal method)는 해결기보다 먼저 시도한다. goal method는 사용자가 준 지식이다. goal method의 분해 뒤에 다시 건 goal은 새 state에서 규칙 1, 2, 해결기 순으로 처리한다.
- **해결기가 낸 계획 안에는 method를 끼워 쓰지 않는다.** 규칙 3·4 대신, 해결기가 계획 `a1 … an`을 찾을 때마다 후보 하나를 낸다: `(:ordered (:task a1) … (:task an) (:goal g))`, label `GOAL-PLAN`. 끝에 다시 건 `(:goal g)`는 `rePosted`로 같은 pursuit에 묶는다. 보통은 규칙 1로 끝나며 `g`의 variable binding을 내보낸다.
- `GOAL-PLAN` 뒤에 다시 건 goal에서 `g`가 거짓일 수 있다. `:unordered` 안에서 Planner가 계획의 action과 다시 건 goal 사이에 형제 task를 넣어 `g`를 깨뜨린 경우다. 이때 실패로 보지 않고 pursuit를 이어 간다(2026-12-10 Task 8 결정, 설계 §4.6의 전제를 고침): goal method를 먼저, 그다음 해결기를 남은 단계(`MaxStepsPerGoal` − 이미 쓴 단계)로 부른다. 그 pursuit가 전환했으면 깊이 우선 경로로 간다. pursuit의 단계는 엄격하게 늘어나므로 끝난다. 형제 task가 없는데도 `g`가 거짓이면 해결기와 Planner가 어긋난 것이다. 테스트는 그런 경우가 없음을 내부 카운터로 확인한다.
- 해결기는 생성기다. Planner가 다음 후보를 요청하면 멈춘 지점부터 open list를 이어서 다음 목표 state를 찾는다. open list를 다 쓰면 후보가 끝난다. 단, 모호한 적용으로 건너뛴 적이 있으면 이어서 깊이 우선 경로(규칙 3·4)의 후보를 낸다.
- 한 `FindPlans` 호출에 reducer와 그 캐시를 하나씩 만든다. 정적 가변 상태를 두지 않는다(ADR-007).
- `PruneUnreachableGoals`는 깊이 우선 경로에만 쓴다. 해결기는 h = ∞로 같은 일을 한다.

### 깊이 우선 경로 (ADR-019에서 그대로 옮김)

- 깊이 우선 경로의 goal task 탐색은 깊이 우선과 trail(ADR-010)로 한다. 안쪽에 다른 탐색(GBFS, BFS)을 두지 않는다. `GoalSearch.DepthFirst`를 고르거나 전환됐을 때의 결과는 ADR-019 때와 같아야 한다.
  - 대신 탐색을 돕는 정보는 완화 분석(`RelaxedAnalysis`)으로 얻어 **후보를 내지 않을지**(가지치기)와 **후보의 순서**(`ActionOrdering`)에만 쓴다.
- 완화 분석은 자기 `MixedState`를 새로 만들어 쓴다. 탐색 state는 읽기만 하고 바꾸지 않는다.
- 완화 분석은 domain의 **모든** operator를 쓴다. `!!` internal operator와 `HybridOptions.Operators`에 없는 operator도 포함한다. goal method와 다른 task가 이들을 쓸 수 있기 때문이다.
- 완화한 식은 원래 식보다 항상 같거나 더 잘 참이 되어야 한다(과대 근사). 이렇게 만들 수 없는 경우를 만나면 "도달 불가"를 증명으로 쓰지 않는다.
  - 대상: `setof`·`bagof`, 비단조 axiom 본문, ground가 아닌 add 효과, 상한(층 64개, 새 atom 10,000개).
  - 새 논리 연산자를 prover에 더하면 `RelaxedAnalysis.Relax`와 `NonMonotone`에도 그 연산자의 완화 규칙을 정한다.
- 가지치기(`HybridOptions.PruneUnreachableGoals`, 기본 `true`)는 완화 분석이 도달 불가를 **증명**할 때만 한다. 찾는 계획을 바꾸지 않는다. 걸리는 시간만 바꾼다.
  - 대신 추정치(h_FF)만으로는 자르지 않는다.
- `ActionOrdering`의 기본값은 `DefinitionOrder`로 둔다. `RelaxedPlan`(h_FF)은 사용자가 고를 때만 쓴다.
- 실패 기억(memo)을 두지 않는다. 대신 state만으로 정해지는 완화 분석 결과만 (state, `g`)로 캐시한다. 캐시는 `FindPlans` 호출마다 새로 만든다(ADR-007).
- 새 `RelaxedAnalysis` 호출은 prover의 비용이 선형이라는 ADR-020에 기댄다.

### 기본 동작 변경

- `Classical`이 기본이므로 plans와 `Which.All` 목록이 `DepthFirst`와 다르다. 해결기는 목표 state마다 계획 하나만 낸다.
- 깊이 우선만의 동작(정확한 계획, `Which.All` 목록, 단계 수)을 확인하는 테스트는 `GoalSearch = DepthFirst`를 명시한다. 의미(풀리는가, 끝 state에서 `g`가 참인가)를 확인하는 테스트는 두 모드로 돌린다.
- 샘플과 `docs/hybrid.md`의 출력은 새 기본값으로 다시 실행해서 고친다.

## Code references

- `src/Shop3.Hybrid/Classical/StaticAnalysis.cs` — 동적·정적 predicate, 정적 axiom, 정적 사실 표
- `src/Shop3.Hybrid/Classical/FormulaCompiler.cs` — precondition·`g`를 DNF 연언으로 펼침, grounding 가능 판정
- `src/Shop3.Hybrid/Classical/Grounder.cs` — 고정점과 ground action 생성, 상한
- `src/Shop3.Hybrid/Classical/SolverState.cs` — 동적 atom id의 비트 집합 state
- `src/Shop3.Hybrid/Classical/GoalTest.cs` — `g`의 ground 선언 판정
- `src/Shop3.Hybrid/Classical/RelaxedPlanHeuristic.cs` — 카운터 방식 h_FF
- `src/Shop3.Hybrid/Classical/GbfsSearch.cs` — GBFS, closed의 최소 깊이, 모호한 적용, 생성기
- `src/Shop3.Hybrid/Classical/ClassicalGoalSearch.cs` — 해결기 진입점, grounding 재사용, 전환 이유
- `src/Shop3.Hybrid/Classical/FallbackReason.cs` — 전환 이유(`Ambiguous` 포함)
- `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs` — 규칙 2 뒤 해결기 연결, `GOAL-PLAN` 후보, 깊이 우선 경로 전환, 거짓인 다시 건 goal의 pursuit 이어 가기
- `src/Shop3.Hybrid/Goals/GoalPursuit.cs` — `FellBack`(전환한 pursuit는 깊이 우선에 머문다), `Steps`
- `src/Shop3.Hybrid/HybridOptions.cs` — `GoalSearch`
- `src/Shop3.Hybrid/Heuristics/RelaxedAnalysis.cs`, `RelaxedEstimates.cs`, `RelaxedPlan.cs` — 깊이 우선 경로(ADR-019 코드, 그대로)
- `src/Shop3/Planning/OperatorApplication.cs` — 해결기가 따라야 할 적용 순서와 `justOne: true`
- Lisp 원본: `../shop3/theorem-prover/theorem-prover.lisp` — 정적 분석과 완화의 대상인 prover 연산자

## Consequences

- type 역할의 정적 predicate로 줄인 grounding 위에서 GBFS가 본 state 전체를 비교하므로, 상관없는 action부터 시도하거나 도달 불가를 증명하느라 오래 걸리는 문제가 줄어든다. 같은 크기의 문제에서 깊이 우선 + `RelaxedPlan`보다 빨라야 하며, 기준은 `docs/evaluation/benchmark.md`에 측정해 기록한다.
- 기본 동작이 바뀐다. `DepthFirst`와 달리 plans와 `Which.All` 목록이 다르고, 목표 state마다 계획이 하나다. 같은 목표 state로 가는 더 싼 경로는 후보로 나오지 않는다. 최적 계획이 필요하면 `GoalSearch = DepthFirst`를 쓴다. 결과가 최적이 아닐 수 있다.
- 해결기의 계획 하나는 한 후보이므로 그 중간에 goal method를 끼워 쓸 수 없다. method와 action이 번갈아 나오는 계획은 `Classical`에서 덜 찾아진다. 필요하면 `DepthFirst`를 쓴다.
- grounding할 수 없는 domain(`eval`, `setof`, 동적 axiom 등)은 goal task마다 조용히 깊이 우선으로 넘어간다. 그 경우 ADR-019 때와 같은 성능과 한계(`TimeLimit`, `MaxStepsPerGoal` 필요)를 가진다.
- 모호한 적용 때문에 해결기는 head에 없는 variable을 effect가 쓰는 operator에서 일부 계획을 놓칠 수 있다. 계획을 다 냈는데 건너뛴 적이 있으면 깊이 우선 경로로 전환하므로, 풀 수 있는 goal을 "계획 없음"으로 끝내지는 않는다. 대신 그 goal task는 깊이 우선의 속도로 풀린다. 흔한 경우(`?from`이 하나뿐)는 영향이 없다.
- 전환한 pursuit는 끝까지 깊이 우선에 머문다(위 "해결기와 전환"). 처음 찾는 계획이 달라지고 느려질 수 있다.
- 해결기는 두 경로(해결기, Planner)의 의미가 같아야만 맞다. effect 순서나 적용 규칙이 바뀌면 의미 일치 테스트가 깨져야 한다.
- 이 해결기는 landmark를 얹을 바탕이다. landmark는 별도 설계 문서로 다룬다.
