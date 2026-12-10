# HybridShop3 — goal task로 "이 조건을 참으로 만들어라"를 맡기기

`src/Shop3.Hybrid`는 Shop3에 **goal task** `(:goal g)`를 더한다. 근거는 *Acting, Planning, and Learning*(Ghallab, Nau, Traverso) 5장의 total-order HTN이 정의한 세 번째 task 종류다([강의 슬라이드](https://www.cs.umd.edu/~nau/apl/slides/chap5.pdf) 3·9·10·11·12쪽). 설계 결정은 [ADR-018](adr/ADR-018-goal-tasks-only-in-hybrid.md)(처음 결정은 [ADR-017](adr/ADR-017-hybrid-goal-tasks.md)), 설계 문서는 [docs/superpowers/specs/2026-12-08-hybrid-shop3-design.md](superpowers/specs/2026-12-08-hybrid-shop3-design.md)다. goal task 안에서 action을 찾는 고전 탐색(기본)은 [ADR-022](adr/ADR-022-hybrid-classical-goal-search.md)와 [설계 문서](superpowers/specs/2026-12-10-hybrid-classical-goal-search-design.md)가 정한다.

goal task는 **`HybridShop3Library`만 푼다.** 켜고 끄는 옵션은 없고, 어느 라이브러리로 계획을 찾느냐가 곧 스위치다.

- `HybridShop3Library.FindPlans`: goal task를 푼다. problem에 goal task가 없으면 결과가 `Shop3Library.FindPlans`와 완전히 같다.
- `Shop3Library.FindPlans`: goal task를 만나면 `ShopPlanningException`("Goal task … needs HybridShop3Library")을 던진다. 도메인에 goal method가 있어도 마찬가지다. 같은 domain을 두 라이브러리가 함께 쓸 수 있도록 파싱과 빌드는 goal task와 goal method를 그대로 받는다.

여기 나오는 `.lisp` 텍스트와 출력은 `tests/Shop3.Hybrid.Tests/DocsExamplesTests.cs`가 문서와 글자 그대로 같은지 확인하고 실행한다. C# 코드 조각은 그 테스트에 손으로 옮겨 적어 실행하므로, 문서의 C# 코드를 고치면 그 테스트도 함께 고쳐야 한다.

## 1. 쉽게 말하면

SHOP3의 task(할 일)는 지금까지 두 종류였고, 각각 다른 질문에 답한다.

| task 종류 | 답하는 질문 | 예 | 처리 |
|---|---|---|---|
| primitive task | "이 행동을 지금 해도 되나?" | `(!turn-on lamp1)` | operator를 적용한다 |
| compound task | "이 일을 어떤 작은 일들로 나눠서 하나?" | `(light-room)` | method로 분해한다 |
| **goal task** (새로 더함) | **"이 조건이 참이 되게 하려면 무엇을 해야 하나?"** | `(:goal (on lamp1))` | goal method가 있으면 그것으로, 없거나 실패하면 목표까지 가는 action을 직접 찾아서 |

compound task는 "요리법"이다. method가 순서를 다 알고 있어야 하고, 요리법에 없는 상황(재료가 상했다)이면 계획이 없다. goal task는 "도착지"다. 내비게이션처럼 아는 경로(goal method)가 있으면 그 길로 가고, 없으면 지도에서 길을 찾아(4장) 도착지에 닿는다.

예: 전등을 켜는 method는 "꺼진 전등은 `!turn-on`한다"만 안다. 고장 난 전등은 `!repair`를 해야 꺼진 상태가 되고, 그래야 `!turn-on`할 수 있다. compound task로는 계획이 없다. goal task `(:goal (on lamp2))`이면 플래너가 `!repair`를 직접 골라 넣는다.

## 2. 예제: 고장 난 전등

`lamp1`은 꺼져 있고 `lamp2`는 고장 났다. 둘 다 켜는 것이 목표다.

프로젝트 참조에 `src/Shop3.Hybrid/Shop3.Hybrid.csproj`를 더한다(`Shop3.csproj`도 함께 참조된다).

```csharp
using Shop3;
using Shop3.Building;
using Shop3.Hybrid;
using Shop3.Planning;
using static Shop3.Building.Dsl;
using static Shop3.Hybrid.Building.HybridDsl;   // Goal(...)

var light = Var("light");

var domain = new DomainBuilder("lights")
    .Action(
        head: Task("!turn-on", light),
        pre: Fact("off", light),
        delete: [Fact("off", light)],
        add: [Fact("on", light)])
    .Action(
        head: Task("!repair", light),
        pre: Fact("broken", light),
        delete: [Fact("broken", light)],
        add: [Fact("off", light)])
    .Method(                                     // goal method: "꺼진 전등은 켜서 켠다"
        head: Goal(Fact("on", light)),
        branches: Branch(
            label: "switch-on",
            precondition: Fact("off", light),
            subtasks: Task("!turn-on", light)))
    .Build();

var problem = new ProblemBuilder("two-lamps", "lights")
    .Facts(
        Fact("off", "lamp1"),
        Fact("broken", "lamp2"))
    .Tasks(
        Goal(Fact("on", "lamp1")),
        Goal(Fact("on", "lamp2")))
    .Build();

var lib = new Shop3Library();
lib.AddDomain(domain);
var hybrid = new HybridShop3Library(lib);
var result = hybrid.FindPlans(problem);           // HybridOptions를 빼면 기본 옵션
```

계획(`result.Plans[0].Steps`의 `Action`):

```text
(!TURN-ON LAMP1)
(!REPAIR LAMP2)
(!TURN-ON LAMP2)
```

- 새 DSL은 `HybridDsl.Goal(cond)` 하나다. `(:goal cond)` task를 만든다. problem의 task와 method의 head, subtasks 어디에나 쓴다.
- goal method는 head가 `Goal(...)`인 보통 method다. 여기서는 plan tree에 label `switch-on`이 보이도록 `Branch(label: ...)`로 썼다. label이 필요 없으면 `Method(head:, precondition:, subtasks:)`로 쓴다([ADR-016](adr/ADR-016-method-without-branch.md)).
- 같은 problem을 `lib.FindPlans(problem)`(`Shop3Library`)으로 풀면 `ShopPlanningException`이 난다. goal task는 `HybridShop3Library`만 푼다.

같은 domain과 problem을 `.lisp`로 쓰면 다음과 같다. 파서는 바뀌지 않았다. `(:goal …)`은 SHOP3가 `:ordered`, `:task`처럼 task list의 구조 표시에 쓰는 키워드 표기다.

```lisp
(defdomain lights
  ((:action turn-on
    :parameters (?light)
    :precondition (off ?light)
    :effect (and (not (off ?light)) (on ?light)))
   (:action repair
    :parameters (?light)
    :precondition (broken ?light)
    :effect (and (not (broken ?light)) (off ?light)))
   (:method (:goal (on ?light))
     switch-on
     ((off ?light))
     ((!turn-on ?light)))))
(defproblem two-lamps lights
  ((off lamp1) (broken lamp2))
  ((:goal (on lamp1)) (:goal (on lamp2))))
```

```csharp
var lib = new Shop3Library();
lib.LoadText(lispText);                          // lispText: 위의 .lisp 텍스트
var hybrid = new HybridShop3Library(lib);
var result = hybrid.FindPlans(lib.GetProblem("two-lamps"));
```

계획은 위와 같다.

### 플래너가 한 일

1. `(:goal (on lamp1))`: 아직 참이 아니다. goal method `switch-on`의 precondition `(off lamp1)`이 참이므로 `(!turn-on lamp1)`을 넣고, 그 뒤에 `(:goal (on lamp1))`을 **다시 건다**. 다시 건 goal task는 이제 참이라 아무것도 하지 않고 끝난다.
2. `(:goal (on lamp2))`: goal method의 precondition `(off lamp2)`이 거짓이다. 그래서 고전 해결기(4장)가 지금 state에서 목표까지 가는 action 열을 찾는다. 처음에는 `!turn-on`을 쓸 수 없지만(꺼진 전등이 없다), `(!repair lamp2)` 다음에는 쓸 수 있다. 해결기가 찾은 계획 `(!repair lamp2) (!turn-on lamp2)`를 넣고, 그 뒤에 `(:goal (on lamp2))`를 다시 건다.
3. 다시 건 `(:goal (on lamp2))`: 이제 참이라 아무것도 하지 않고 끝난다.

`!repair`는 목표 `(on lamp2)`를 직접 만들지 않는다. 그래도 계획에 들어간다. 해결기는 action을 "목표를 직접 만드는 action"으로 좁히지 않고, 적용할 수 있는 action 전부에서 길을 찾기 때문이다.

`HybridOptions.GoalSearch = GoalSearch.DepthFirst`(6장)로 풀면 같은 계획이 다른 과정으로 나온다. 2에서 `(!repair lamp2)`를 action 후보 하나로 고르고(아래 규칙 4), 다시 건 `(:goal (on lamp2))`에서 `(off lamp2)`가 참이 되었으므로 goal method가 `(!turn-on lamp2)`를 넣는다.

## 3. 처리 규칙

플래너는 task list에서 `(:goal g)`를 만나면 다음 규칙으로 후보를 만든다. 각 후보는 backtrack 지점이다. 뒤의 task가 실패하면 다음 후보로 돌아간다. 책과 슬라이드가 세부를 명시하지 않은 부분은 GDP와 GTPyhop의 동작을 따른 이 프로젝트의 결정이다([ADR-018](adr/ADR-018-goal-tasks-only-in-hybrid.md)).

규칙 3·4의 action 후보는 **깊이 우선 경로**(`GoalSearch.DepthFirst`를 고르거나, 고전 탐색이 깊이 우선으로 넘어간 goal task)의 동작이다. 기본인 고전 탐색은 action을 하나씩 후보로 내지 않고, 목표까지 가는 계획 하나를 후보 하나로 낸다(4장). 규칙 1·2·5와 "goal method가 먼저"는 두 방식에 같다.

1. **이미 참이면 끝 — "할 일이 남았나?"** 현재 state가 `g`를 만족하면 goal task를 지우고 다음 task로 간다. `g`에 variable이 있으면(`(:goal (on ?x))`) 만족하는 binding마다 후보 하나다. 뒤의 task가 다른 `?x`를 필요로 하면 그 binding으로 backtrack한다. label은 `GOAL-HOLDS`다.
2. **목표를 다시 건다 — "방법을 썼는데 아직 아니면?"** goal method나 action을 적용한 뒤에는 같은 `(:goal g)`가 다시 task list에 들어간다. 그래서 goal task는 **`g`가 참이 될 때까지 남는다.** goal method가 목표를 일부만 이뤄도 그 뒤를 action이 채운다.
3. **후보 순서 — "무엇부터 해 보나?"** goal method instance가 먼저다(도메인에 정의한 순서). 그다음이 action instance다(`ActionOrdering` 순서). 고전 탐색에서는 action instance 대신 해결기가 찾은 계획들이다.
4. **action 후보 — "지금 할 수 있는 것 중 무엇이 쓸모 있나?"** 허용된 operator의 적용 가능한 ground instance 전부다. 목표의 atom을 직접 더하는 action으로 좁히지 않는다. 좁히면 `!repair`처럼 간접으로만 기여하는 action을 놓친다. 대신 다음 두 장치가 탐색을 끝낸다.
   - **고리 검사:** 이 goal task를 쫓는 동안 이미 지난 state로 돌아가는 action은 후보에서 뺀다. 다시 건 goal task에 들어올 때의 state가 이미 지난 state면 후보가 없다(실패). 켰다 껐다를 반복하는 계획은 나오지 않는다.
   - **단계 상한:** goal task 하나를 위해 한 정제(goal method 적용과 action 적용)가 `MaxStepsPerGoal`개가 되면 더 이상 후보를 내지 않는다.
   - 이 두 장치 덕분에 탐색은 **반드시 끝난다.** 다만 오래 걸릴 수 있다. 도달할 수 없는 목표("계획 없음")를 증명하려면 `MaxStepsPerGoal` 단계 안의 모든 경로를 살펴야 하고, 고리 검사는 지금 경로의 state만 기억하므로 최악의 경우 (적용 가능한 action 수)^`MaxStepsPerGoal`만큼 늘어난다. [9장](#9-한계와-주의)을 본다.
5. **`and` 목표는 나누지 않는다 — "여러 조건을 한꺼번에 원하면?"** `(:goal (and a b))`는 `and` 전체가 한 단위다. goal method는 head가 `g` 전체와 unify될 때만 쓰이고, action 순서도 `g` 전체를 기준으로 정한다. 이유와 설계 방법은 [7장](#7-목표-간섭과-goal-task-설계)에 있다.

goal method는 head가 `(:goal <패턴>)`인 보통 SHOP3 method다. precondition, 여러 branch, `:ordered`/`:unordered` subtasks, subtasks 안의 다른 goal task를 모두 쓸 수 있다. goal task도 problem뿐 아니라 method의 subtasks에 쓸 수 있다.

## 4. 고전 탐색(기본)

goal method로 풀리지 않으면, goal task는 기본으로 **고전 해결기**가 푼다(`HybridOptions.GoalSearch = GoalSearch.Classical`, [ADR-022](adr/ADR-022-hybrid-classical-goal-search.md)). 해결기는 "지금 state에서 목표까지 가는 action 열은?"에 답한다. 고전 계획(classical planning)의 빠른 방법 두 가지를 goal task 안에서 쓴다. 하나는 정적 predicate로 grounding의 크기를 줄이는 것이고, 다른 하나는 GBFS로 탐색하는 것이다.

### 쉽게 말하면

- **정적 predicate** — "이 사실은 계획하는 동안 절대 바뀌지 않나?"
  - 어떤 operator의 delete list나 add list에도 나오지 않는 predicate다. 예: 배달 domain의 `(room r1)`, `(connected hall office)`. 로봇은 움직여도 방과 복도의 연결은 바뀌지 않는다. 반면 `(at robot hall)`은 `!move`가 바꾸므로 동적이다.
  - PDDL의 type `r1 - room`과 같은 정보다. type을 선언하는 문법은 따로 없다. domain을 보고 자동으로 찾는다.
- **grounding** — "operator의 variable에 실제 값을 넣은 action을 미리 다 만들어 두면 몇 개인가?"
  - 예: `(!move ?from ?to)`의 precondition에 `(connected ?from ?to)`가 있으면, 연결된 방 쌍마다 `(!move hall office)` 같은 action을 하나씩만 만든다. 연결되지 않은 쌍은 처음부터 만들지 않는다. 정적 사실이 type처럼 후보를 걸러 준다.
  - 비유하면 함수를 가능한 인자마다 미리 호출해 표로 만들어 두는 것이다. 탐색 중에는 매번 precondition을 증명하지 않고 표에서 꺼내 쓴다.
  - 만드는 방법: 지금 state에서 delete를 무시하고 닿을 수 있는 사실을 모두 구한 뒤, 그 사실들로 precondition을 만족하는 instance를 만든다.
- **GBFS**(greedy best-first search) — "지금까지 본 state 중 목표에 가장 가까워 보이는 것은?"
  - 그 state를 펼쳐 다음 state들을 목록에 넣고, 다시 목록 전체에서 가장 가까워 보이는 state를 고른다. "가까움"은 완화 분석(6장)이 센 action 수(h_FF)다.
  - 깊이 우선과 다른 점: 깊이 우선은 막히면 바로 직전 갈림길로 되돌아간다. GBFS는 되돌아가지 않고, 지금까지 본 갈림길 전부 중 가장 유망한 곳으로 건너뛴다. 같은 state는 한 번만 펼친다(더 짧은 경로로 닿으면 다시 펼친다).

### 후보와 plan tree

해결기가 계획 `a1 … an`을 찾으면 후보 하나를 낸다. `(:ordered a1 … an (:goal g))`이고 plan tree의 label은 `GOAL-PLAN`이다(5장). 끝에 다시 건 goal task는 보통 이미 참이라 바로 끝나며, 그때 `g`의 variable binding을 내보낸다.

- **다음 계획:** 뒤의 task가 실패해서 플래너가 이 goal task로 backtrack하면, 해결기는 멈춘 곳에서 탐색을 이어서 다음 계획을 낸다. 서로 다른 목표 state마다 계획이 하나씩 나온다. 목록을 다 쓰면 후보가 끝난다. 이것은 "남은 단계 안에서는 목표에 닿을 수 없다"는 증명이다. 단, 모호한 적용(9장)으로 건너뛴 다음 state가 하나도 없을 때만 증명이다. 건너뛴 적이 있으면 후보를 끝내지 않고 깊이 우선 경로로 넘어간다(아래).
- **길이 상한:** 해결기 계획의 길이는 `MaxStepsPerGoal`에서 이 goal task를 쫓느라 이미 쓴 단계를 뺀 값 이하다.
- **다시 건 goal이 거짓이면:** `:unordered` 안의 형제 task가 해결기의 계획 뒤에 `g`를 다시 깰 수 있다. 그러면 그 goal task는 보통처럼 계속 쫓는다. goal method를 먼저 시도하고, 그다음 남은 단계로 해결기를 부른다.

### 깊이 우선으로 넘어갈 때

다음 중 하나면 그 goal task는 오류 없이 깊이 우선 경로(규칙 3·4)로 푼다. 한 번 넘어간 goal task는 그 pursuit가 끝날 때까지 깊이 우선이다. 탐색이 그 pursuit의 앞선 state로 되돌아가도 그렇다. 그래서 더 깊은 state에서만 생긴 이유(상한 등)로 넘어갔으면, 해결기가 풀 수 있었던 앞선 state도 깊이 우선으로 푼다. 계획은 맞지만, 처음 찾는 계획이 달라질 수 있고 더 느릴 수 있다.

- 허용된 operator(`Operators`) 중 하나라도 grounding할 수 없다. precondition은 atom, `and`, `or`, `not`(안이 atom), `exists`, bounds가 정적인 `forall`, 정적 axiom만으로, delete list와 add list는 atom이나 조건이 정적인 `forall` 효과만으로 되어 있어야 한다. `eval`, `call`, `assign`, `:external`, `setof`, `bagof`, `:sort-by`, `:first`, `:random`, `enforce`, `imply`, `%cut%`, 동적 axiom이 있으면 grounding할 수 없다. 정의된 함수는 `eval`, `call`, `assign` 안에서만 부르므로 함께 막힌다. cost 식은 상관없다.
- 목표 `g`를 grounding할 수 없다(조건은 위와 같다).
- 상한을 넘었다: ground action 200,000개, 동적 ground atom 100,000개, `g`를 펼친 연언 1,000개.
- 해결기가 계획을 다 냈는데, 그 사이에 모호한 적용(9장)으로 다음 state를 건너뛴 적이 있다. 건너뛴 쪽으로만 목표에 닿을 수 있으므로, 남은 길은 깊이 우선이 찾는다.

### `OptimizeCost`와 `Which.All`

- **해결기는 cost를 보지 않는다.** action 수만 센다. `OptimizeCost = true`여도 같다(사용자 결정). 바깥 branch-and-bound는 전체 계획의 cost로 그대로 동작하지만, 같은 목표 state로 가는 더 싼 길은 후보로 나오지 않으므로 결과가 최적이 아닐 수 있다.
  - 예: 같은 일을 하는 `!turn-on-expensive`(cost 5)가 `!turn-on-cheap`(cost 1)보다 먼저 정의되어 있으면, `(:goal (on lamp1))`의 계획은 `OptimizeCost = true`여도 `(!TURN-ON-EXPENSIVE LAMP1)`이다. `DepthFirst`에서는 `(!TURN-ON-CHEAP LAMP1)`이다.
  - 가장 싼 계획이 필요하면 `GoalSearch = GoalSearch.DepthFirst`를 쓴다.
- **`Which.All`도 목표 state마다 계획 하나다.** 그래서 깊이 우선보다 계획이 적게 나온다. 예: 7장의 `both`는 기본 옵션에서 1개, `DepthFirst`에서 2개다.

### 해결기의 계획 중간에는 goal method가 없다

해결기의 계획 하나는 후보 하나다. 그래서 그 계획의 **중간에** goal method를 끼워 쓰지 않는다. goal method는 goal task를 처음 만날 때와, 다시 건 goal task가 아직 거짓일 때만 시도한다. 깊이 우선은 action 하나마다 goal method를 다시 시도하므로, method와 action이 번갈아 나오는 계획은 `Classical`에서 덜 찾아진다. 그런 계획이 필요하면 `DepthFirst`를 쓴다.

## 5. 계획 트리

`PlanOptions.PlanTree = true`면 goal task가 어떻게 처리됐는지 plan tree(계획 트리)에 남는다. APL의 refinement tree(task → method instance → subtasks)와 같은 모양이다.

```csharp
var result = hybrid.FindPlans(
    problem,
    options: new PlanOptions { PlanTree = true });
string tree = SExprPrinter.Prin1(result.Trees![0]);
```

2장 예제의 트리(읽기 쉽게 줄을 나눴다):

```text
(((:GOAL (ON LAMP1)) SWITCH-ON
   ((1.0 (!TURN-ON LAMP1) 0)
    ((:GOAL (ON LAMP1)) NIL NIL)))
 ((:GOAL (ON LAMP2)) GOAL-PLAN
   ((1.0 (!REPAIR LAMP2) 1)
    (1.0 (!TURN-ON LAMP2) 2)
    ((:GOAL (ON LAMP2)) NIL NIL))))
```

| 노드의 label | 뜻 |
|---|---|
| goal method의 branch label (`SWITCH-ON`) | goal method로 정제했다. 자식은 method의 subtasks와 다시 건 goal task |
| `GOAL-PLAN` | 고전 탐색(기본)의 해결기가 찾은 계획 하나로 정제했다. 자식은 계획의 action들과 다시 건 goal task |
| `GOAL-ACTION` | 깊이 우선 경로에서 action 하나를 직접 골랐다. 자식은 그 action과 다시 건 goal task |
| `NIL`, 자식 없음 | 이미 참이어서 끝났다(`GOAL-HOLDS`) |

`GOAL-HOLDS` label은 트리에 남지 않는다. 빈 분해는 SHOP3의 내부 operator `!!inop`이 되고, 트리를 뽑을 때 `!!inop`이 빠지기 때문이다(Lisp 원본이 subtasks 없는 method를 다루는 방식과 같다). 그래서:

- method의 subtasks 안이나 다시 건 goal task처럼 부모가 있으면, label 없는 잎 `((:GOAL …) NIL NIL)`으로 보인다(위의 두 곳).
- problem의 맨 위 task 목록에 있는 goal task가 처음부터 참이면 트리에서 **아예 빠진다.**

## 6. 진입점과 옵션

`HybridShop3Library`는 준비된 `Shop3Library`를 감싼다. 도메인 등록과 `.lisp` 불러오기는 `Shop3Library`에 하고, 계획은 `HybridShop3Library.FindPlans`로 찾는다. `PlanOptions`(`Which`, `TimeLimit`, `OptimizeCost`, `PlanTree`, `CollectState` 등)와 취소 토큰은 그대로 쓴다.

```csharp
var result = hybrid.FindPlans(
    problem,
    options: new PlanOptions { Which = Which.First, TimeLimit = TimeSpan.FromSeconds(5) },
    hybrid: new HybridOptions
    {
        GoalSearch = GoalSearch.DepthFirst,
        ActionOrdering = ActionOrdering.GoalCount,
        MaxStepsPerGoal = 20,
        Operators = ["!turn-on", "!repair"],
    });
```

| `HybridOptions` | 기본값 | 뜻 |
|---|---|---|
| `GoalSearch` | `Classical` | goal method 다음에 action을 찾는 방식. `Classical`: 고전 해결기가 목표까지 가는 계획을 찾는다(4장). `DepthFirst`: action을 하나씩 후보로 내는 깊이 우선(규칙 3·4) |
| `ActionOrdering` | `DefinitionOrder` | 깊이 우선 경로의 action 후보 순서. `DefinitionOrder`: operator를 소스에 적은 순서, 그 안에서는 theorem prover가 낸 순서. `GoalCount`: 적용한 뒤 만족되지 않은 `g`의 최상위 `and` 항이 적은 것부터(`and`가 아니면 0 또는 1), 같으면 정의 순서. `RelaxedPlan`: 적용한 뒤 완화 계획(아래)의 action 수가 적은 것부터(h_FF), 같으면 정의 순서 |
| `MaxStepsPerGoal` | `20` | goal task 하나를 쫓는 한 탐색 경로에서 하는 정제(goal method 적용 + action 적용)의 상한. 고전 탐색에서는 해결기 계획의 길이 상한(이미 쓴 단계를 뺀 값)이다. 1보다 작으면 `ArgumentOutOfRangeException` |
| `Operators` | `null` | action 후보로 쓸 operator 이름. `null`이면 `!!`로 시작하는 internal operator를 뺀 전부. 빈 목록이면 goal method만 쓴다 |
| `PruneUnreachableGoals` | `true` | 깊이 우선 경로에서, 완화 분석이 "이 state에서는 목표에 닿을 수 없다"를 증명하면 goal task의 후보를 하나도 내지 않는다. 찾는 계획은 같고 시간만 줄어든다. 고전 해결기는 이 옵션과 상관없이 같은 일을 한다(h = ∞) |

- `ActionOrdering`과 `PruneUnreachableGoals`는 깊이 우선 경로에만 쓴다. 위 코드가 `GoalSearch = GoalSearch.DepthFirst`를 함께 준 이유다. 기본(`Classical`)에서는 깊이 우선으로 넘어간 goal task(4장 "깊이 우선으로 넘어갈 때")에만 쓰인다.
- `ActionOrdering`은 action 후보의 **순서**만 정한다. 후보를 줄이지 않는다. 같은 입력이면 항상 같은 순서다.
- **완화 분석**은 "delete를 모두 무시하면 지금 state에서 목표까지 갈 수 있나? 간다면 action 몇 개로?"라는 질문에 답한다. 예: 꺼진 전등만 있는 domain에서 `(:goal (on missing))`은 어떤 operator도 `(on missing)`을 만들지 않으므로 delete를 무시해도 닿지 않는다. 그러면 실제로도 닿지 않는다. 비유하면 "길이 막혀도 상관없다고 쳐도 갈 수 없는 곳이면, 실제로도 갈 수 없다"이다.
  - `PruneUnreachableGoals`는 이 증명이 있을 때만 자른다. `not`, `forall`, 비단조 axiom처럼 delete를 무시하는 계산으로 증명할 수 없는 식이 있으면 자르지 않는다(규칙: [ADR-022](adr/ADR-022-hybrid-classical-goal-search.md)의 "깊이 우선 경로", 처음 결정은 [ADR-019](adr/ADR-019-hybrid-search-guidance.md)).
  - `RelaxedPlan`은 같은 계산에서 "delete를 무시했을 때 필요한 action 수"를 세어 순서를 정한다. 예: `lamp1`이 켜져 있고 `lamp2`가 고장 났을 때 `(:goal (on lamp2))`를 쫓으면, 정의 순서로는 `!turn-off lamp1`을 먼저 시도하지만 `RelaxedPlan`은 완화 계획을 1개로 줄이는 `!repair lamp2`를 먼저 고른다. delete를 보지 않으므로 7장의 `both`처럼 delete 때문에 생기는 간섭은 피하지 못한다(두 action 모두 완화 계획 1개로 같아 정의 순서가 된다).
- `HybridShop3Library`는 `Shop3Library`처럼 준비 후 여러 스레드에서 동시에 `FindPlans`를 불러도 된다. 호출마다 내부 상태를 새로 만든다([ADR-007](adr/ADR-007-library-thread-safety.md)).

## 7. 목표 간섭과 goal task 설계

`(:goal (and a b))`를 `(:goal a)`, `(:goal b)`로 자동으로 나누지 않는다. 나누면 **목표 간섭**이 생기기 때문이다. 목표 간섭은 "뒤의 목표를 이루다가 앞에서 이룬 목표를 깨면?"이라는 문제다(고전 계획의 Sussman anomaly가 그 예다).

예: 방에 카펫을 깔고 벽을 칠하려 한다. 벽을 칠하려면 카펫을 걷어 내야 한다(`!paint-wall`이 `(carpeted)`를 지운다).

```lisp
(defdomain room
  ((:action lay-carpet
    :effect (carpeted))
   (:action paint-wall
    :effect (and (not (carpeted)) (painted)))))
(defproblem carpet-first room () ((:goal (carpeted)) (:goal (painted))))
(defproblem paint-first room () ((:goal (painted)) (:goal (carpeted))))
(defproblem both room () ((:goal (and (carpeted) (painted)))))
```

기본 옵션으로 푼 결과:

```text
carpet-first: (!LAY-CARPET) (!PAINT-WALL)        마지막 상태 (PAINTED)
paint-first:  (!PAINT-WALL) (!LAY-CARPET)        마지막 상태 (CARPETED) (PAINTED)
both:         (!PAINT-WALL) (!LAY-CARPET)
```

- `carpet-first`: 계획은 나오지만 마지막 상태에 카펫이 없다. goal task는 **그 task 차례에** 목표가 참인지만 본다. 이미 이룬 목표를 지켜 주지 않는다(protection 없음).
- `paint-first`: 간섭을 아는 사람이 순서를 정해 나눠 썼다. 짧고 맞다.
- `both`: `and` 전체를 한 목표로 두면 두 조건이 모두 참이 될 때까지 goal task가 남으므로 결과는 맞다. 고전 해결기는 delete까지 반영한 state를 비교하므로 여기서는 짧은 계획을 찾았다. 다만 최단을 보장하지는 않는다(4장). `GoalSearch = GoalSearch.DepthFirst`로 풀면 action을 하나씩 시도하는 깊이 우선이라 최단이 아닌 계획이 나온다.

```text
both (DepthFirst): (!LAY-CARPET) (!PAINT-WALL) (!LAY-CARPET)
```

간섭을 아는 것은 도메인 지식이다. 그래서 goal task는 사용자가 설계한다.

- **독립적인 목표는 처음부터 나눠 쓴다.** problem이나 method의 subtasks에 `(:goal (on lamp1)) (:goal (on lamp2))`처럼 쓴다(2장 예제).
- **간섭이 있는 목표는 `and` 전체를 head로 하는 goal method에 이루는 순서를 담는다.**

```lisp
(:method (:goal (and (carpeted) (painted)))
  paint-then-carpet
  ()
  ((!paint-wall) (!lay-carpet)))
```

C# 빌더로는 다음과 같다.

```csharp
var domain = new DomainBuilder("room")
    .Action(
        head: Task("!lay-carpet"),
        add: [Fact("carpeted")])
    .Action(
        head: Task("!paint-wall"),
        delete: [Fact("carpeted")],
        add: [Fact("painted")])
    .Method(
        head: Goal(And(Fact("carpeted"), Fact("painted"))),
        branches: Branch(
            label: "paint-then-carpet",
            subtasks: [Task("!paint-wall"), Task("!lay-carpet")]))
    .Build();

var problem = new ProblemBuilder("both", "room")
    .Tasks(Goal(And(Fact("carpeted"), Fact("painted"))))
    .Build();
```

이 method를 더하면 `both`는 해결기를 부르지 않고 method가 정한 순서로 풀린다(goal method가 먼저, 규칙 3). 계획은 다음과 같다. 기본 옵션에서는 해결기도 같은 계획을 찾지만, 이제 plan tree의 label이 `GOAL-PLAN`이 아니라 `PAINT-THEN-CARPET`이고, `DepthFirst`에서도 3단계가 아니라 이 계획이 나온다.

```text
both:         (!PAINT-WALL) (!LAY-CARPET)
```

- goal method의 head는 목표 식과 **적힌 그대로** unify된다. `(:goal (and (painted) (carpeted)))`처럼 `and` 안의 순서가 다르면 위 method는 쓰이지 않는다(그때는 action으로 풀린다. 기본 옵션이면 plan tree의 label이 `GOAL-PLAN`이다).
- 원자 하나짜리 goal method `(:goal (on ?l))`는 `(:goal (and (on lamp1) (on lamp2)))`에 쓰이지 않는다. `and` 목표에는 `and` 목표용 goal method를 따로 쓰거나, goal task를 나눠 쓴다.

## 8. APL과 HybridShop3의 용어

| APL (5장) | HybridShop3 |
|---|---|
| task 세 종류: primitive, compound, goal task `goal(g)`. `g`는 고전 계획의 goal formula (3쪽) | goal task는 `(:goal g)`, task 이름은 키워드 `:GOAL`. `g`는 SHOP3 precondition과 같은 logical expression(`and`, `not`, `forall`, axiom 등) |
| action | 적용 가능한 ground operator instance. 예: `(!repair lamp2)` |
| method (head, task, pre, subtasks). goal task에도 method를 쓴다 (7쪽) | **goal method**: head가 `(:goal <패턴>)`인 SHOP3 method. 예: `(:method (:goal (on ?l)) ...)` |
| goal task의 정제: "apply method instance or action" (10쪽), 모든 후보를 시도하면 "apply all method instances and actions" (11쪽) | 후보 = goal method instance들 + 적용 가능한 action instance들. 각 후보가 backtrack 지점 |
| 정제한 뒤에도 목표가 남는다 (9쪽 그림) | 다시 건 goal task(규칙 2) |
| refinement tree (9쪽) | plan tree. label은 goal method의 branch label, `GOAL-PLAN`, `GOAL-ACTION`, `GOAL-HOLDS`(트리에는 안 보임, 5장) |
| 대부분 깊이 우선. 휴리스틱을 쓸 수 있지만 3장 휴리스틱은 수정이 필요 (11쪽) | task 분해는 SHOP3의 깊이 우선 탐색 그대로. goal task 안의 action은 기본으로 APL 3장의 GBFS와 h_FF(고전 해결기, 4장)로 찾는다. `DepthFirst`에서는 휴리스틱(`ActionOrdering`, h_FF를 쓰는 `RelaxedPlan` 포함)이 action 후보의 순서만 정하고, delete relaxation은 닿을 수 없는 goal task를 자르는 데 쓴다 |
| totally-ordered goal task는 down-then-forward(GDP, GoDeL) (12쪽) | SHOP3의 forward 분해에 그대로 들어맞는다 |
| GTPyhop의 multigoal과 `m_split_multigoal` | `and` 목표는 나누지 않는다(규칙 5, 7장) |

## 9. 한계와 주의

- **깊이 우선 경로에서, delete 때문에만 막히는 목표는 끝나기까지 오래 걸릴 수 있다.** 어떤 operator도 만들지 않는 fact가 필요한 목표는 완화 분석이 바로 잘라 낸다(`PruneUnreachableGoals`). 하지만 delete를 무시하면 닿는데 실제로는 닿지 않는 목표는 자를 수 없다. 이때 종료는 보장되지만(고리 검사와 `MaxStepsPerGoal`), 계획이 없음을 증명하려면 `MaxStepsPerGoal` 단계 안의 모든 경로를 살펴야 한다. 고리 검사는 지금 경로의 state만 기억하므로 최악의 경우 (적용 가능한 action 수)^`MaxStepsPerGoal`만큼 늘어난다. 측정 예(가지치기를 끈 경우): `!turn-on`/`!turn-off`만 있는 전등 domain에서 없는 전등의 `(:goal (on l99))`는 전등 3개에서 223번 확장, 3 ms였지만, 5개에서는 `TimeLimit` 10초에도 끝나지 않았다. 그래서 서비스에서는 항상 `PlanOptions.TimeLimit`을 정하고, action이 많은 domain에서는 `MaxStepsPerGoal`을 필요한 만큼만(기본 20보다 작게) 낮춘다.
  - 고전 탐색은 같은 state를 한 번만 펼치므로(더 짧은 경로로 닿으면 다시 펼친다) 경로 수가 아니라 state 수만큼 걸린다. 위의 전등 예는 바로 끝난다. 그래도 state가 아주 많으면 오래 걸릴 수 있으므로 `TimeLimit`은 여전히 정한다.
- **최단 계획을 보장하지 않는다.** 고전 해결기의 GBFS는 목표에 가까워 보이는 state부터 펼칠 뿐 최단을 증명하지 않고, 깊이 우선은 처음 찾은 계획에 불필요한 단계가 있을 수 있다(7장의 `both`). 최단 계획이 필요한 곳은 goal method로 방법을 정해 준다. `RelaxedPlan`(h_FF)은 순서를 정할 뿐 최단을 보장하지 않는다. landmark는 없다.
- **Lisp 원본과 비교하지 않는다.** goal task는 Lisp 원본에 없는 기능이다. hybrid 결과의 기대값은 손으로 따진 값과 목표 만족 검사로 정한다(ADR-001의 비교 대상이 아니다. ADR-001이 요구하는 대로 이 차이는 [ADR-018](adr/ADR-018-goal-tasks-only-in-hybrid.md)에 기록했다). goal task가 없는 problem은 두 라이브러리 모두 계속 Lisp 원본과 같다.
- **`Which.Random`에서도 goal task의 후보는 섞지 않는다.** 보통 method와 그 precondition의 binding은 Lisp 원본처럼 섞지만, goal task의 후보(`GOAL-HOLDS` binding, goal method, action)는 항상 위 규칙의 순서대로 시도한다.
- **`Operators` 이름은 goal task를 처음 계획할 때 검사한다.** 도메인에 없는 operator 이름이나 `!!`로 시작하는 이름이 있으면 `FindPlans`가 `ArgumentException`(매개변수 이름 `"hybrid"`)을 던진다. problem이 goal task에 닿지 않으면 검사하지 않으므로 예외도 없다.
- **"정의 순서"는 operator를 소스(`.lisp` 텍스트나 빌더 호출)에 적은 순서다.**
- **action 후보가 되려면 precondition이 head의 variable을 모두 정해야 한다.** `(:operator (!lay-carpet ?r) () () ((carpeted ?r)))`처럼 precondition이 `?r`를 정하지 않으면 ground instance를 만들 수 없어 후보가 되지 않는다. `((room ?r))` 같은 precondition을 둔다.
- **고리 검사와 `MaxStepsPerGoal`은 goal task 하나를 쫓는 동안(pursuit)에 적용된다.** 다시 건 goal task는 처음 goal task의 pursuit를 이어받는다. 그 밖의 `(:goal g)`는 `g`가 같아도 새 pursuit를 시작한다. 예: problem에 같은 goal task가 두 번 있거나, 뒤의 task가 목표를 깨서 사용자가 다시 건 경우.
  - goal method의 subtasks가 같은 `g`의 goal task로 재귀하면 그 task도 새 pursuit다. 그래서 이런 재귀는 보통 SHOP3 method의 재귀처럼 `DepthCutoff`나 `TimeLimit`으로만 막힌다.
- **`:unordered` 안에서 pursuit가 바뀌어 붙을 수 있다.** pursuit는 다시 건 goal task 객체를 참조로 알아본다. `:unordered` task list 안에 다시 건 goal task와 같은 모양의 새 goal task가 나란히 있으면, 플래너가 둘 중 어느 것을 먼저 꺼내느냐에 따라 pursuit가 다른 쪽에 이어질 수 있다. 계획이 목표를 만족한다는 점은 같고, 고리 검사와 상한이 어느 task에 적용되는지만 달라진다.
- **고전 해결기는 "모호한 적용"인 action을 그 state에서 쓰지 않는다.** head에 없는 variable을 effect가 쓰는 operator(예: `(!drive ?t ?to)`가 precondition의 `(at ?t ?from)`을 지운다)는, 한 state에서 head가 같고 effect가 다른 instance가 둘 이상이면 Planner가 어느 쪽을 적용할지 해결기가 알 수 없다. 그래서 그 state에서는 그 head의 action을 쓰지 않으며, 그 때문에 해결기가 계획을 놓칠 수 있다. 이렇게 건너뛴 채로 계획이 바닥나면 그 goal task는 깊이 우선으로 넘어가므로(4장), 풀 수 있는 goal을 "계획 없음"으로 끝내지는 않는다. 대신 깊이 우선의 속도로 풀린다. 트럭이 한 곳에만 있는 것처럼 `?from`이 하나뿐인 흔한 경우는 영향이 없다.
- **완화 분석은 사용자 정의 함수가 state와 무관하다고 본다.** `call`, `eval`, `assign`의 함수가 부수 효과를 내거나 바깥 상태를 읽으면 가지치기가 틀릴 수 있다. 그런 domain은 `PruneUnreachableGoals = false`로 끈다. 완화 분석은 goal task를 정제할 때마다 한 번 하며(같은 state와 목표는 캐시), operator와 fact가 아주 많으면 비용이 이득보다 클 수 있다.
- **JSON 입력과 CLI는 goal task를 지원하지 않는다.** C# 빌더와 `.lisp` 텍스트로 쓴다.
- **`Shop3Library`는 goal task를 거부한다. Lisp 원본과 다른 점이다.** Lisp 원본은 `(:goal …)`을 이름이 `:GOAL`인 보통 compound task로 보고 `:GOAL` method로 분해한다(method가 하나도 없으면 `No method definition` 오류). C# `Shop3Library`는 method가 있든 없든 `ShopPlanningException`을 던진다. goal method는 hybrid를 위해서만 정의하므로, 보통 method로 한 번 분해하고 목표 확인 없이 끝내는 동작은 쓸모가 없고 hybrid를 쓰지 않은 실수를 감추기 때문이다([ADR-018](adr/ADR-018-goal-tasks-only-in-hybrid.md)).

## 관련 문서

- [ADR-018](adr/ADR-018-goal-tasks-only-in-hybrid.md) — 이 기능의 제약 (처음 결정: [ADR-017](adr/ADR-017-hybrid-goal-tasks.md))
- [ADR-022](adr/ADR-022-hybrid-classical-goal-search.md) — 고전 탐색(기본)과 깊이 우선 경로의 완화 분석: 가지치기와 `RelaxedPlan` (처음 결정: [ADR-019](adr/ADR-019-hybrid-search-guidance.md))
- [getting-started.md](getting-started.md) — Shop3 C# 버전의 기본 사용법
- 설계: [docs/superpowers/specs/2026-12-08-hybrid-shop3-design.md](superpowers/specs/2026-12-08-hybrid-shop3-design.md), 고전 탐색: [docs/superpowers/specs/2026-12-10-hybrid-classical-goal-search-design.md](superpowers/specs/2026-12-10-hybrid-classical-goal-search-design.md)
