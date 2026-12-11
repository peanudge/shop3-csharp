# HybridShop3: goal task를 고전 계획 방식(grounding + GBFS + h_FF)으로 푼다 — 설계

- 날짜: 2026-12-10
- 상태: 승인됨 (2026-12-10)
- 근거 이슈: [#14](https://github.com/peanudge/shop3-csharp/issues/14) — type은 정적 단항 predicate다
- 대체할 결정: [ADR-019](../../adr/ADR-019-hybrid-search-guidance.md)의 "goal task 안쪽에 GBFS를 두지 않는다". 새 ADR(ADR-022)로 바꾼다.
- 참고: APL(Ghallab·Nau·Traverso) 2·3장의 GBFS와 h_FF, 5장의 goal task. Fast Downward translator(Helmert 2009)의 grounding.

## 1. 왜 하나

사용자는 APL에서 고전 계획이 빠른 이유를 두 가지로 확인했다.

1. **type hierarchy로 grounding을 감당할 수 있는 크기로 줄인다.**
2. **ground action 위에서 GBFS + h_FF로 탐색한다.**

HTN의 goal task `(:goal g)`도 같은 방식으로 풀고 싶다.

지금 hybrid는 h_FF를 쓰지만 방식이 다르다.

| | 고전 계획 | 지금 hybrid (ADR-019) |
|---|---|---|
| 탐색 | GBFS: 본 state 전체에서 h가 가장 작은 것을 펼친다 | 깊이 우선: 형제 후보끼리만 h로 정렬하고 막히면 되돌아간다 |
| h_FF 계산 | ground action + 카운터. 거의 선형 | lifted. 층마다 모든 operator의 precondition을 prover로 처음부터 다시 증명 |

이 설계는 goal task 안에 **고전 해결기**를 둔다. 해결기는 type 역할을 하는 정적 predicate로 grounding하고, GBFS + h_FF로 탐색한다.

## 2. 쉽게 말하면

- **정적 predicate** — "이 사실은 계획하는 동안 절대 바뀌지 않나?"
  - 어떤 operator의 delete list나 add list에도 나오지 않는 predicate다. 예: `(room r1)`, `(connected hall office)`.
  - PDDL의 type `r1 - room`과 같은 정보다. SHOP3 Lisp 원본의 PDDL 입력부와 Fast Downward 모두 type을 이런 단항 사실로 바꿔 쓴다(#14 근거 1, 2).
- **grounding** — "operator의 variable에 실제 값을 넣은 action을 미리 다 만들어 두면 몇 개인가?"
  - 예: `(!move ?r ?from ?to)` → `(!move r1 hall office)`, ….
  - 정적 atom이 각 variable의 후보를 줄인다. type이 하는 일과 같다.
- **GBFS** — "지금까지 본 state 중 목표에 가장 가까워 보이는 것은?"
  - 그 state를 펼친다. 막혀도 되돌아가지 않고, 목록에 있는 다음으로 좋은 state로 바로 건너뛴다.

## 3. 목표 / 하지 않는 것 / 실패로 보는 것

**목표**
- 다음 조건을 만족하는 goal task는 고전 해결기가 푼다.
  - `HybridOptions.GoalSearch = GoalSearch.Classical`
  - domain과 `g`를 grounding할 수 있다(4.2)
- 해결기의 계획은 Planner의 기존 operator 적용 경로로 그대로 적용되어야 한다. 끝 state에서 `g`가 증명되어야 한다(ADR-021).
- 바깥 HTN이 되돌아와서 다른 답을 원하면, 해결기는 탐색을 **이어서** 다음 계획을 낸다(생성기).
- 같은 크기의 문제에서 깊이 우선 + `RelaxedPlan`보다 빨라야 한다. 기준은 7장의 벤치마크로 측정해 기록한다.

**하지 않는 것**
- **landmark:** 이 설계 다음 단계다. 이 해결기 위에 LAMA처럼 얹는다. 같은 브랜치에서 별도 설계 문서로 다룬다.
- **type 선언 문법:** PDDL `:types` 같은 문법을 DSL이나 JSON에 추가하지 않는다. 정적 predicate는 domain에서 자동으로 찾는다(#14에서 고른 선택지 A).
- **코어 변경:** `src/Shop3`를 바꾸지 않는다(ADR-018). 코어를 꼭 바꿔야 하면 멈추고 따로 ADR을 쓴다.
- **최적 계획(A\*):** GBFS는 최적성을 보장하지 않는다. `OptimizeCost`는 지금처럼 바깥 branch-and-bound가 맡는다.
- **깊이 우선 경로의 동작 변경:** `GoalSearch.DepthFirst`를 고르거나 전환됐을 때의 결과는 지금과 같아야 한다.
- **goal task 안에서 비용 고려:** 해결기는 `OptimizeCost`가 켜져 있어도 비용을 보지 않는다(사용자 결정, 8장).

**실패로 보는 것** (돌아가더라도)
- 해결기가 낸 계획을 Planner가 적용하지 못하는 경우. 두 경로의 의미가 어긋났다는 뜻이고, 버그로 본다.
- 해결기가 `TimeLimit`이나 취소를 따르지 않는 경우.
- grounding할 수 없는 domain에서 오류를 내거나 틀린 답을 내는 경우. 그때는 깊이 우선으로 넘어가야 한다(4.2).

## 4. 설계

### 4.1 정적 분석 (`StaticAnalysis`, domain당 한 번)

1. **동적 predicate:** 어떤 operator의 delete list나 add list(`forall` 효과 안쪽 포함)에 나오는 predicate. 나머지가 정적 predicate다.
2. **정적 axiom:** 본문이 정적 predicate와 정적 axiom만 쓰고 단조(ADR-019의 `IsMonotone`)인 axiom. type 계층 `(:- (place ?x) (room ?x))`가 여기에 해당한다.
3. **정적 사실 표:** 처음 grounding할 때, 그때 state에서 정적 predicate의 사실과 정적 axiom의 답을 한 번 계산해 둔다. 정적이므로 그 `FindPlans` 동안 바뀌지 않는다.

### 4.2 grounding 가능 판정과 grounding (`Grounder`)

**grounding할 수 있는 operator**의 조건:
- precondition이 다음만으로 이루어진다.
  - atom, `and`, `or`, `not`(안이 atom), `exists`
  - bounds가 정적인 `forall`
  - 정적 axiom
- delete list와 add list가 ground atom 또는 정적 조건을 가진 `forall` 효과다.
- 다음이 하나도 없다: `eval`, `call`, `assign`, `assign*`, `:external`, `setof`, `bagof`, `:sort-by`, `:first`, `:random`, `enforce`, 동적 axiom, 정의된 함수 호출.
- cost 식은 제약하지 않는다. 해결기는 단위 비용으로 탐색하고, 실제 cost는 Planner가 적용할 때 계산한다.

**grounding할 수 있는 goal `g`**: 위 precondition 조건과 같다. `g`의 variable은 존재 조건이다(ADR-021). 그래서 `g`를 ground 연언들의 선언(DNF)으로 펼친다.

**전환:** 다음 중 하나면 그 goal task는 깊이 우선 경로(ADR-019)로 푼다. 이유는 내부 진단 값으로 남긴다.
- 허용된 operator(`HybridOptions.Operators`) 중 하나라도 grounding할 수 없다.
- `g`를 grounding할 수 없다.
- 상한(4.5)에 닿았다.

**grounding 방법** (Fast Downward 방식): 현재 state에서 delete를 무시한 도달 가능 사실을 고정점까지 계산한다. 그 고정점에서 각 operator의 precondition satisfier가 ground action이다.
- 정적 atom을 먼저 join한다. type이 하는 필터 역할이다.
- 고정점 계산에는 기존 `RelaxedAnalysis` 방식(prover 사용)을 한 번만 쓴다. 매 평가마다 쓰지 않는다.
- head가 ground가 되지 않는 satisfier는 버린다. 지금 `ActionCandidates`와 같다.

**다시 grounding할 때:** 만들어 둔 grounding은 "그 고정점 안의 사실로만 된 state"에 대해 유효하다. 새 goal task의 state에 고정점 밖의 사실이 있으면 다시 grounding한다. 그런 경우는 바깥 HTN이 다른 가지로 되돌아갔을 때 생긴다. 그렇지 않으면 재사용한다. 캐시는 `FindPlans` 호출마다 새로 만든다(ADR-007).

### 4.3 해결기 state와 ground action

- 해결기 state는 **동적 ground atom의 id 집합**(비트 집합)이다. 정적 atom은 grounding 때 이미 확인했으므로 state에 넣지 않는다.
- ground action의 구성: 양의 precondition id, 음의 precondition id(`not`), delete id, add id. `or`와 `exists`가 들어간 precondition은 선언(DNF)의 각 연언마다 별도 ground action으로 나눈다. head는 같다.
- 적용 순서: delete 다음 add다. `OperatorApplication`(Lisp 원본)과 같다.
- 탐색 state(`MixedState`)는 goal task 시작 때 읽기만 한다. 해결기 안의 state 복사는 해결기 전용 표현이므로 ADR-010과 충돌하지 않는다. ADR-010도 best-first 탐색에는 복사가 맞다고 적고 있다.

### 4.4 GBFS + h_FF

- **open list:** (h, 넣은 순서) 순서다. h가 같으면 먼저 넣은 것이 먼저다. 결과가 결정적이다.
- **closed:** 이미 펼친 state의 집합이다. 같은 state는 한 번만 펼친다(더 짧은 경로로 닿으면 다시 연다. 아래 "closed와 깊이").
- **후속 state:** 허용된 operator의 ground action 중 적용 가능한 것이다. 정의 순서로 낸다.
- **h_FF:** ground action 위에서 카운터 방식으로 계산한다. 단위 비용이다.
  - ground action마다 "아직 참이 아닌 precondition 수"를 두고, 0이 되면 add를 더한다.
  - `g`의 선언 중 하나가 참이 되면 achiever를 거꾸로 따라가 relaxed plan의 action 수를 센다.
  - 도달 불가면 h = ∞이고, 그 state는 open에 넣지 않는다.
  - 완화할 때 `not`은 참으로 둔다(ADR-019와 같은 과대 근사).
- **목표 판정:** `g`의 ground 선언 중 하나라도 state에서 참이다.
- **깊이 상한:** 경로 길이가 "남은 단계"(`MaxStepsPerGoal` − 그 pursuit가 이미 쓴 단계)를 넘는 state는 펼치지 않는다. 옵션의 뜻("한 pursuit의 정제 수")을 유지한다. *(설계자 판단)*
- **closed와 깊이:** closed에는 state마다 도달한 가장 짧은 깊이를 기록한다. 더 짧은 경로로 다시 닿으면 다시 연다. 그래야 "open list를 다 썼다 = 남은 단계 안에 도달 불가"가 증명으로 성립한다. *(설계자 판단)* 단, 모호한 적용(아래)으로 후속 state를 건너뛴 적이 없을 때만 증명이다. *(2026-12-11 final review 결정으로 추가)*
- **head에 없는 variable을 effect가 쓰는 operator** (예: `(!drive ?t ?to)`가 precondition `(at ?t ?from)`의 `?from`을 지움):
  - Planner는 첫 satisfier 하나만 쓴다(`OperatorApplication.cs`, `justOne: true`). 그래서 head가 같은 ground action이 한 state에서 둘 이상 적용 가능하고 effect가 서로 다르면, 해결기는 Planner가 어느 쪽을 고를지 알 수 없다.
  - 이 경우("모호한 적용")에는 그 state에서 그 head의 action을 후속 state로 쓰지 않는다.
  - 흔한 경우(트럭은 한 곳에만 있으므로 `?from`이 하나뿐)는 모호하지 않으므로 그대로 쓴다. domain 전체를 전환시키지 않으면서 3장의 "Planner와 어긋남"을 막는다. *(설계자 판단)*
  - h_FF 계산에서는 모호한 action도 모두 쓴다. 과대 근사이므로 안전하다.
  - *(2026-12-11 final review 결정으로 추가)* 건너뛴 경로로만 목표에 닿는 경우가 있다(예: state `(in p1) (in p2)`에서 `(!unload)`의 instance 둘). 그래서 해결기는 모호해서 건너뛴 적이 있는지 기록한다. 건너뛴 채로 open list를 다 쓰면 그 goal task는 깊이 우선 경로(규칙 3·4)로 이어 가고, 전환 이유 `Ambiguous`를 한 번 남긴다.
- **한도:** 펼칠 때마다 `CheckLimits()`를 부른다.

### 4.5 상한 (내부 상수, 넘으면 깊이 우선으로 전환)

- ground action 수: 200,000
- 동적 ground atom 수: 100,000
- `g`의 DNF 연언 수: 1,000

### 4.6 GoalTaskReducer에 연결

- 새 옵션 `HybridOptions.GoalSearch { Classical, DepthFirst }`. **기본값은 `Classical`이다(사용자 결정).** grounding할 수 없으면 goal task마다 `DepthFirst`로 넘어간다(4.2).
- 규칙 1(`g`가 이미 참이면 `GOAL-HOLDS`)은 그대로다.
- 규칙 2(goal method)도 그대로 먼저 시도한다. goal method는 사용자가 준 지식이므로 해결기보다 앞선다.
  - goal method의 분해 뒤에 다시 건 goal은 새 state에서 다시 규칙 1 → 2 → 해결기 순으로 처리한다. 해결기의 깊이 상한은 그 pursuit의 남은 단계다. *(설계자 판단)*
  - 대가: 해결기의 계획 하나(action n개)는 한 후보이므로, 그 계획 **중간에** goal method를 끼워 쓸 수 없다. 깊이 우선은 매 state에서 goal method를 시도하므로, method와 action이 번갈아 나오는 계획은 `Classical`에서 덜 찾아진다. ADR-022에 적는다.
- 규칙 3·4 대신, 해결기가 계획 `a1 … an`을 찾을 때마다 후보 하나를 낸다.
  - 후보: `(:ordered (:task a1) … (:task an) (:goal g))`, label `GOAL-PLAN`
  - 끝에 다시 건 `(:goal g)`는 계획 적용 뒤 규칙 1로 끝나며, 그때 `g`의 variable binding을 내보낸다.
  - 다시 건 goal이 해결기를 새로 부르지 않도록, 기존 `rePosted` 장치로 표시한다. ~~이 goal에서 `g`가 거짓이면 4.3과 Planner가 어긋났다는 뜻이다. 후보를 내지 않고, 테스트에서는 실패로 잡는다.~~
  - *(2026-12-10 Task 8 결정으로 변경)* 위 전제는 틀렸다. `:unordered` 안에서 Planner가 계획의 action과 다시 건 goal 사이에 형제 task를 넣어 `g`를 깨뜨릴 수 있다. 그러면 다시 건 goal은 보통의 pursuit처럼 이어 간다: goal method 먼저, 그다음 해결기를 남은 단계(`MaxStepsPerGoal` − 이미 쓴 단계)로 부른다. 단계가 엄격하게 늘어나므로 끝난다. 형제 task 없이 `g`가 거짓이면 4.3과 Planner가 어긋난 것이며, 테스트는 내부 카운터로 그런 경우가 없음을 확인한다.
  - *(2026-12-10 Task 8 결정)* 해결기가 포기해 깊이 우선으로 넘어간 pursuit는 끝날 때까지 깊이 우선에 머문다. 해결기를 다시 부르지 않고 전환 이유도 한 번만 남긴다. 이 표시는 탐색이 그 pursuit의 앞선 state로 되돌아가도 남으므로, 처음 찾는 계획이 달라지고 느려질 수 있다.
- Planner가 다음 후보를 요청하면, 해결기는 멈춘 지점부터 open list를 이어서 다음 목표 state를 찾는다. 서로 다른 목표 state마다 계획이 하나씩 나온다.
- 해결기가 open list를 다 쓰면 후보가 끝난다. 상한에 닿지 않았고 모호한 적용으로 건너뛴 적도 없다면 그 goal은 이 깊이 안에서 도달할 수 없다는 증명이다. 건너뛴 적이 있으면 깊이 우선 경로로 이어 간다(4.4). *(2026-12-11 final review 결정으로 고침)*
- `PruneUnreachableGoals`는 깊이 우선 경로에만 쓴다. 해결기는 h = ∞로 같은 일을 한다.

### 4.7 ADR

- ADR-022를 새로 쓴다. 그리고 ADR-019를 `SUPERSEDED by ADR-022`로 바꾼다.
- ADR-022에는 ADR-019의 나머지 결정을 그대로 옮긴다: 깊이 우선 경로의 완화 가지치기, `RelaxedPlan` 순서, 캐시, memo 없음.
- ADR-022에 더할 것은 고전 해결기, 그 전환 조건, 생성기 방식이다.

## 5. 고려한 방식 (사용자가 1을 골랐다)

1. **goal task 안에 고전 해결기를 둔다 (선택).** 고전 계획의 두 성능 요소(type으로 줄인 grounding, GBFS)를 모두 가져온다. 대가는 다음과 같다.
   - grounding할 수 없는 domain을 위한 전환 경로가 필요하다.
   - ADR-019를 대체해야 한다.
   - `Which.All`이 내는 계획의 집합이 달라진다.
2. **깊이 우선을 두고 h_FF만 빠르게 한다.** 정적 atom 미리 계산, 부분 grounding, semi-naive 평가를 쓴다. 범위가 작고 ADR-019를 지킨다. 하지만 GBFS의 "건너뛰기"를 얻지 못해 사용자의 목표를 절반만 채운다.
3. **깊이 우선 안에서 GBFS를 흉내낸다.** 복잡도는 1에 가깝고 이점은 2에 가까워서 뺐다.

## 6. 남은 판단 (구현자 몫)

- 클래스 이름과 파일 배치(`src/Shop3.Hybrid/Classical/` 아래를 제안한다).
- 비트 집합, open list 자료구조, id 배정 방식.
- DNF 펼침 방식과 중복 제거.
- 진단 값(전환 이유)을 어떻게 테스트에서 읽을지. `InternalsVisibleTo`는 이미 있다.

## 7. 테스트와 측정

- **의미 일치:** 무작위로 만든 작은 domain/state에서, 해결기의 ground action 적용 결과가 `OperatorApplication.Apply` 결과와 같은 atom 집합을 만든다(정적 atom 제외).
- **계획 유효성:** 기존 hybrid 통합 테스트의 goal 문제를 `Classical`로 풀었을 때, 같은 문제를 풀고, 계획을 적용한 끝 state에서 `g`가 증명된다. 계획 자체는 달라도 된다.
- **생성기:** 바깥 task가 첫 계획 뒤에 실패하게 만든 domain에서, 두 번째 목표 state를 거치는 계획을 찾는다.
- **전환:** `eval`이 든 operator, `setof`가 든 `g`, 동적 axiom 각각에서 깊이 우선과 같은 결과를 낸다.
- **한도:** `TimeLimit`과 취소가 해결기 안에서도 동작한다.
- **정적 분석:** type 계층 axiom이 정적으로 판정되고 grounding에서 필터로 쓰인다.
- **벤치마크:** 전등 N개, 방·복도가 있는 배달(type 계층 포함) N개를 `DepthFirst + RelaxedPlan`과 `Classical`로 풀어 시간, 펼친 state 수, grounding 시간을 `docs/evaluation/benchmark.md`에 기록한다.

## 8. 사용자 결정 (2026-12-10)

1. **기본값은 `Classical`이다.**
   - 기존 hybrid 테스트 가운데 깊이 우선만의 동작(정확한 계획, `Which.All` 목록, 단계 수)을 확인하는 것은 `GoalSearch = DepthFirst`를 명시한다.
   - 의미(풀리는가, 끝 state에서 `g`가 참인가)를 확인하는 테스트는 두 모드 모두로 돌린다. *(설계자 판단)*
   - 샘플과 `docs/hybrid.md`의 출력은 새 기본값으로 다시 실행해서 고친다. ADR-022에 "기본 동작이 바뀜"을 적는다.
2. **goal task는 `OptimizeCost`를 고려하지 않는다.**
   - 해결기는 `OptimizeCost`가 켜져 있어도 단위 비용 GBFS로 탐색하고, 목표 state마다 처음 찾은 경로 하나만 낸다.
   - 바깥 branch-and-bound는 전체 계획의 cost로 지금처럼 동작한다. 다만 같은 목표 state로 가는 더 싼 경로는 후보로 나오지 않으므로, 결과가 최적이 아닐 수 있다.
   - `Which.All`도 목표 state마다 계획 하나다.
   - 최적이 필요하면 `GoalSearch = DepthFirst`를 쓴다. ADR-022와 `docs/hybrid.md`에 적는다.

## 9. 설계자 판단 목록 (검토용)

- 4.4: 깊이 상한 = 남은 단계, closed에 최단 깊이 기록(재개방), 모호한 적용은 그 state에서 쓰지 않음
- 4.6: goal method 뒤 다시 건 goal은 규칙 1 → 2 → 해결기, 해결기 계획 중간에는 goal method 없음
- 4.5: 상한 값
- 8.1: 테스트를 모드별로 나누는 방식
