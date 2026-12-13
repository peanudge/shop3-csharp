# HybridShop3 — goal task로 "이 조건을 참으로 만들어라"를 맡기기

`src/Shop3.Hybrid`는 Shop3에 **goal task** `(:goal g)`를 더한다. 근거는 *Acting, Planning, and Learning*(Ghallab, Nau, Traverso) 5장의 total-order HTN이 정의한 세 번째 task 종류다([강의 슬라이드](https://www.cs.umd.edu/~nau/apl/slides/chap5.pdf) 3·9·10·11·12쪽). 설계 결정은 [ADR-023](adr/ADR-023-action-schema-goal-tasks.md)(앞선 결정은 [ADR-018](adr/ADR-018-goal-tasks-only-in-hybrid.md), [ADR-017](adr/ADR-017-hybrid-goal-tasks.md)), 처음 설계 문서는 [docs/superpowers/specs/2026-12-08-hybrid-shop3-design.md](superpowers/specs/2026-12-08-hybrid-shop3-design.md)다. goal task가 선언된 action(`:action`)만으로 목표까지 가는 길을 찾는 방법은 [ADR-023](adr/ADR-023-action-schema-goal-tasks.md)과 [설계 문서](superpowers/specs/2026-12-11-action-schema-design.md)가 정한다.

goal task는 **`HybridShop3Library`만 푼다.** 켜고 끄는 옵션은 없고, 어느 라이브러리로 계획을 찾느냐가 곧 스위치다.

- `HybridShop3Library.FindPlans`: goal task를 푼다. problem에 goal task가 없으면 결과가 `Shop3Library.FindPlans`와 완전히 같다.
- `Shop3Library.FindPlans`: goal task를 만나면 `ShopPlanningException`("Goal task … needs HybridShop3Library")을 던진다. 도메인에 goal method가 있어도 마찬가지다. 같은 domain을 두 라이브러리가 함께 쓸 수 있도록 파싱과 빌드는 goal task와 goal method를 그대로 받는다.

여기 나오는 `.lisp` 텍스트와 출력은 `tests/Shop3.Hybrid.Tests/DocsExamplesTests.cs`가 문서와 글자 그대로 같은지 확인하고 실행한다. C# 코드 조각은 그 테스트에 손으로 옮겨 적어 실행하므로, 문서의 C# 코드를 고치면 그 테스트도 함께 고쳐야 한다.

## 1. 쉽게 말하면

SHOP3의 task(할 일)는 지금까지 두 종류였고, 각각 다른 질문에 답한다.

| task 종류 | 답하는 질문 | 예 | 처리 |
|---|---|---|---|
| primitive task | "이 행동을 지금 해도 되나?" | `(!turn-on lamp1)` | operator나 action을 적용한다 |
| compound task | "이 일을 어떤 작은 일들로 나눠서 하나?" | `(light-room)` | method로 분해한다 |
| **goal task** (새로 더함) | **"이 조건이 참이 되게 하려면 무엇을 해야 하나?"** | `(:goal (on lamp1))` | goal method가 있으면 그것으로, 없거나 실패하면 선언된 action으로 목표까지 가는 길을 직접 찾아서 |

compound task는 "요리법"이다. method가 순서를 다 알고 있어야 하고, 요리법에 없는 상황(재료가 상했다)이면 계획이 없다. goal task는 "도착지"다. 내비게이션처럼 아는 경로(goal method)가 있으면 그 길로 가고, 없으면 지도에서 길을 찾아(5장) 도착지에 닿는다. 이때 지도에 그려진 길이 **action**이다(3장).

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
- `!turn-on`과 `!repair`는 `.Operator(...)`가 아니라 `.Action(...)`으로 선언했다. goal task는 action만 쓴다(3장).
- goal method는 head가 `Goal(...)`인 보통 method다. 여기서는 plan tree에 label `switch-on`이 보이도록 `Branch(label: ...)`로 썼다. label이 필요 없으면 `Method(head:, precondition:, subtasks:)`로 쓴다([ADR-016](adr/ADR-016-method-without-branch.md)).
- 같은 problem을 `lib.FindPlans(problem)`(`Shop3Library`)으로 풀면 `ShopPlanningException`이 난다. goal task는 `HybridShop3Library`만 푼다.

같은 domain과 problem을 `.lisp`로 쓰면 다음과 같다. `:action`은 원본 SHOP3의 PDDL 형식이다(3장). `(:goal …)`은 SHOP3가 `:ordered`, `:task`처럼 task list의 구조 표시에 쓰는 키워드 표기다.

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
2. `(:goal (on lamp2))`: goal method의 precondition `(off lamp2)`이 거짓이다. 그래서 고전 탐색(classical search, 5장)이 지금 state에서 목표까지 가는 action 열을 찾는다. 처음에는 `!turn-on`을 쓸 수 없지만(꺼진 전등이 없다), `(!repair lamp2)` 다음에는 쓸 수 있다. 고전 탐색이 찾은 계획 `(!repair lamp2) (!turn-on lamp2)`를 넣고, 그 뒤에 `(:goal (on lamp2))`를 다시 건다.
3. 다시 건 `(:goal (on lamp2))`: 이제 참이라 아무것도 하지 않고 끝난다.

`!repair`는 목표 `(on lamp2)`를 직접 만들지 않는다. 그래도 계획에 들어간다. 고전 탐색은 action을 "목표를 직접 만드는 action"으로 좁히지 않고, 선언된 action 전부에서 길을 찾기 때문이다.

## 3. action과 operator

### 쉽게 말하면

- **"goal task는 어떤 행동으로 목표를 이루나?"** — **action으로 선언한 행동만** 쓴다. `.lisp`의 `:action`, C# 빌더의 `.Action(...)`이다. `:operator`와 `.Operator(...)`로 정의한 operator는 method가 부를 때만 쓰이고, goal task가 길을 찾을 때는 쓰이지 않는다.
  - action은 operators 표에 operator와 나란히 들어가는 primitive task 정의다. method는 action을 operator와 똑같이 `(!drive t1 h1 r1)`처럼 부른다. `Shop3Library`에서는 action과 operator가 다르지 않다.
  - domain에 action이 하나도 없으면 goal task는 goal method로만 풀린다. goal method가 실패하면 계획이 없다.
- **"왜 head에 모든 변수를 적어야 하나?"** — 고전 탐색이 "이 행동을 하면 state가 어떻게 바뀌나?"를 **이름만 보고** 알아야 하기 때문이다.
  - 예: operator `(!drive ?t ?to)`는 precondition `(at ?t ?from)`으로 트럭이 지금 어디 있는지를 state에서 찾아 `?from`을 채운다. 같은 `(!drive t1 r2)`라도 트럭이 `h1`에 있으면 `(at t1 h1)`을 지우고, `r1`에 있으면 `(at t1 r1)`을 지운다. 이름이 결과를 정하지 못한다.
  - action `(!drive ?t ?from ?to)`는 `?from`까지 이름에 있다. `(!drive t1 h1 r2)`가 무엇을 지우고 더하는지는 이름만으로 정해진다. 함수로 비유하면 전역 변수를 읽어 결과가 달라지는 함수가 아니라, 인자만으로 결과가 정해지는 순수 함수다.
  - 그래서 고전 탐색은 state마다 적용할 수 있는 이름(ground head)을 만들고 그 이름으로 다음 state를 정한다(5장). 찾은 계획을 Planner가 그대로 적용하면 같은 state에 닿는다.

### 예제: type과 action으로 쓴 배달 domain

트럭 `t1`이 소포 `p1`을 방 `r1`에서 방 `r2`로 옮긴다. 두 방은 복도 `h1`에 붙어 있다.

```lisp
(defdomain courier
  ((:types truck - vehicle
           room hallway - place)
   (:action drive
    :parameters (?v - vehicle ?from ?to - place)
    :precondition (and (at ?v ?from) (connected ?from ?to))
    :effect (and (not (at ?v ?from)) (at ?v ?to)))
   (:action load-parcel
    :parameters (?p - parcel ?v - truck ?l - place)
    :precondition (and (at ?p ?l) (at ?v ?l))
    :effect (and (not (at ?p ?l)) (in ?p ?v)))
   (:action unload-parcel
    :parameters (?p - parcel ?v - truck ?l - room)
    :precondition (and (in ?p ?v) (at ?v ?l))
    :effect (and (not (in ?p ?v)) (at ?p ?l)))))
(defproblem move-p1 courier
  ((truck t1) (room r1) (room r2) (hallway h1) (parcel p1)
   (at t1 h1) (at p1 r1)
   (connected h1 r1) (connected r1 h1) (connected h1 r2) (connected r2 h1))
  ((:goal (at p1 r2))))
```

`HybridShop3Library`로 푼 계획:

```text
(!DRIVE T1 H1 R1)
(!LOAD-PARCEL P1 T1 R1)
(!DRIVE T1 R1 H1)
(!DRIVE T1 H1 R2)
(!UNLOAD-PARCEL P1 T1 R2)
```

`.lisp` 텍스트는 이렇게 읽힌다.

- **`:action`** — 이름 앞에 `!`를 붙이고(`drive` → `!drive`), head는 이름 다음에 `:parameters`의 변수를 **전부** 순서대로 적은 `(!drive ?v ?from ?to)`다.
- **type** — "이 변수에 들어갈 수 있는 값은 무엇인가?" `?v - vehicle`은 precondition **앞에** atom `(vehicle ?v)`로 들어간다. type은 state의 보통 fact다. problem에 `(truck t1)`, `(room r1)`처럼 적는다. type이 없거나 `object`인 변수는 atom을 더하지 않는다.
- **`:types`** — "truck이면 vehicle인가?" `truck - vehicle`은 axiom `(:- (vehicle ?x) (truck ?x))`이 된다. `room hallway - place`는 axiom 두 개다. 그래서 problem에는 `(truck t1)`만 적어도 `(vehicle t1)`이 증명된다. supertype이 `object`이면 axiom을 만들지 않는다.
- `:precondition`의 `and`, `or`, `not`, `exists`, `forall`과 `:effect`의 `and`, `(not atom)`(지움), atom(더함), `forall`은 SHOP3 operator의 precondition, delete list, add list로 옮긴다. `:cost`가 없으면 비용은 1이다. `:predicates`와 `:requirements`는 읽고 무시한다.
- `:action`과 `:types`는 domain의 `:type` 옵션과 상관없이 쓸 수 있다. 원본 SHOP3는 `(defdomain (name :type pddl-domain) …)`에서만 받는다.

그래서 `drive`는 다음 head, precondition, delete list, add list를 가진 action이 된다(`OperatorDef.Kind`가 `OperatorKind.Action`).

```text
(!DRIVE ?V ?FROM ?TO)
((VEHICLE ?V) (PLACE ?FROM) (PLACE ?TO) (AT ?V ?FROM) (CONNECTED ?FROM ?TO))
((AT ?V ?FROM))
((AT ?V ?TO))
```

C# 빌더에서는 type 계층을 `TypeHierarchy` 하나로 만들고, 변수에 type을 붙인다([ADR-026](adr/ADR-026-builder-types.md)). 위 domain의 `!drive`와 problem은 이렇게 쓴다.

```csharp
var types = new TypeHierarchy();
var vehicleT = types.Type("vehicle");
var truckT = types.Type("truck", parent: vehicleT);
var placeT = types.Type("place");
var roomT = types.Type("room", parent: placeT);
var hallwayT = types.Type("hallway", parent: placeT);
var parcelT = types.Type("parcel");

var v = Var("v", vehicleT);
var from = Var("from", placeT);
var to = Var("to", placeT);

var domain = new DomainBuilder("courier")
    .Types(types)                               // (:types truck - vehicle room - place hallway - place vehicle place parcel)
    .Action(
        head: Task("!drive", v, from, to),      // pre 맨 앞에 (vehicle ?v) (place ?from) (place ?to)
        pre: And(
            Fact("at", v, from),
            Fact("connected", from, to)),
        delete: [Fact("at", v, from)],
        add: [Fact("at", v, to)])
    // !load-parcel, !unload-parcel도 같은 방식이다.
    .Build();

var problem = new ProblemBuilder("move-p1", "courier")
    .Objects(("t1", truckT), ("r1", roomT), ("r2", roomT), ("h1", hallwayT), ("p1", parcelT))
    .Facts(
        Fact("at", "t1", "h1"), Fact("at", "p1", "r1"),
        Fact("connected", "h1", "r1"), Fact("connected", "r1", "h1"),
        Fact("connected", "h1", "r2"), Fact("connected", "r2", "h1"))
    .Tasks(Goal(Fact("at", "p1", "r2")))
    .Build();
```

- `.Types(types)`는 계층 전체를 `(:types …)` 항목 하나로 넣는다. 계층에 없는 type을 변수에 쓰거나 `.Types`를 부르지 않으면 `Build()`가 `ArgumentException`을 낸다.
- type이 붙은 변수를 묶는 자리(action·operator·method head, `Forall`/`Exists`/`ForallEffect`의 변수 목록)마다 type atom이 조건 맨 앞에 들어간다. 만들어진 `!drive`는 위 `.lisp`의 것과 같다.
- operator와 method head에서는 type이 맞지 않는 값이면 그 operator나 method를 적용할 수 없을 뿐이다(backtrack). 원본의 `enforce`처럼 오류를 내지 않는다.
- `Objects`는 객체마다 `(type obj)` 사실을 넣는다. type이 없거나 계층에 없는 객체, 같은 객체를 두 번 넣으면 그 자리에서 `ArgumentException`이 난다.
- `pre:`에 type atom을 직접 쓰고 `.Axiom(...)`으로 계층을 적는 이전 방식도 계속 동작한다.

### 정의할 때의 검사

action은 정의할 때 다음을 검사한다. 어기면 `.lisp`는 `DomainParseException`, 빌더는 `ArgumentException`이 난다. 계획할 때까지 미루지 않는다([ADR-023](adr/ADR-023-action-schema-goal-tasks.md)).

- **R1 "이름이 완전한 주소인가?"** precondition, effect, `:cost` 식의 변수는 모두 parameter(head의 변수)다. `exists`나 `forall`이 묶는 변수만 예외다.
- **R2 "parameter마다 값을 찾을 곳이 있나?"** 각 parameter는 precondition 최상위 `and`의 양의 atom에 나온다. type atom도 센다. `(not (at ?v ?l))`만으로는 `?l`의 값을 찾을 수 없다.
- **R3a "고정된 사실로만 판단하나?"** `eval`, `call`, `assign`, `assign*`, `:external`, `setof`, `bagof`, `sort-by`, `:first`, `:random`, `%cut%`, `enforce`, 변수 predicate, precondition의 비교 atom `=`, `<`, `>`, `<=`, `>=`, precondition의 `imply`, atom 하나가 아닌 식을 감싼 `not`, effect의 `when`과 `assign`을 쓰지 않는다. numeric fluent 갱신(`increase` 등), `either` type, type 없는 `forall` 변수, effect 안의 겹친 `forall`도 받지 않는다.
  - 고전 탐색은 atom 하나의 부정만 다룬다. `(imply a b)`는 `(or (not a) b)`로, `(not (and a b))`는 `(or (not a) (not b))`로 바꿔 쓴다.
  - 비교 atom은 "두 값이 다른가?"를 묻는 것처럼 보이지만, SHOP3 precondition에서는 뜻이 없는 보통 fact 조회다. 그대로 두면 `(not (= ?from ?to))`는 늘 참이 된다. 원본 SHOP3의 `pddl-domain`은 equality axiom으로 뜻을 주지만, C#은 조용히 다른 계획을 내지 않도록 거부한다. 대신 problem에 정적 사실 `(different a b)`를 다른 쌍마다 적고 precondition에 `(different ?from ?to)`를 쓴다.
- **head:** 이름은 `!!`로 시작하지 않는다(`!!`는 고전 탐색이 쓰지 않는 internal operator 표시다). parameter는 head에 한 번씩만 적는다.

예: `?from`을 head에 적지 않은 `!drive`.

```csharp
var truck = Var("truck");
var from = Var("from");
var to = Var("to");

new DomainBuilder("courier")
    .Action(
        head: Task("!drive", truck, to),                 // ?from이 head에 없다
        pre: And(Fact("at", truck, from), Fact("connected", from, to)),
        delete: [Fact("at", truck, from)],
        add: [Fact("at", truck, to)]);
```

`ArgumentException`의 메시지:

```text
action (!DRIVE ?TRUCK ?TO): ?FROM is not a parameter; every variable must be a parameter, or be introduced by EXISTS or FORALL
```

### action 작성 팁

- **type atom을 더한다.** parameter가 precondition의 어떤 atom에도 나오지 않으면 R2에 걸린다. `.lisp`에서는 `?r - room`처럼 type을 붙이고, 빌더에서는 `Var("r", room)`처럼 변수에 type을 붙인다. type은 고전 탐색의 후보도 줄인다. 연결된 장소로만 `!drive`를 만들고, 소포를 장소 자리에 넣은 조합은 만들지 않는다.
- **`eval` 조건은 fact로 바꾼다.** `(eval (< ?a ?b))`, `(call + ?n 1)` 같은 계산은 R3a에 걸린다. 계산 결과를 problem의 fact로 둔다. 예: `(less 1 2) (less 2 3) …`, `(next 1 2) (next 2 3) …`. 이런 fact는 어떤 action도 바꾸지 않으므로 type처럼 정적 사실(5장)이 된다.
- **고르는 변수는 head에 둔다.** operator가 precondition에서 골라 쓰던 변수(어느 트럭, 어느 출발지)는 action에서는 parameter다. 고전 탐색이 그 값마다 다른 action을 만들어 고른다. 위의 `?from`이 그 예다. method가 action을 부를 때도 그 값을 넘겨야 한다. method의 precondition으로 먼저 찾는다. 예: `((at ?t ?from)) ((!drive ?t ?from ?to))`.
- **goal task에 쓰지 않는 행동은 operator로 둬도 된다.** method만 부르는 행동, 계산이 필요한 행동은 그대로 `:operator`다. 다만 operator의 효과도 "이 사실이 바뀌나?"(정적 판정, 5장)에는 들어간다.

## 4. 처리 규칙

플래너는 task list에서 `(:goal g)`를 만나면 다음 규칙으로 후보를 만든다. 각 후보는 backtrack 지점이다. 뒤의 task가 실패하면 다음 후보로 돌아간다. 책과 슬라이드가 세부를 명시하지 않은 부분은 GDP와 GTPyhop의 동작을 따른 이 프로젝트의 결정이다([ADR-023](adr/ADR-023-action-schema-goal-tasks.md)).

1. **이미 참이면 끝 — "할 일이 남았나?"** 현재 state가 `g`를 만족하면 goal task를 지우고 다음 task로 간다. `g`에 variable이 있으면(`(:goal (on ?x))`) 만족하는 binding마다 후보 하나다. 뒤의 task가 다른 `?x`를 필요로 하면 그 binding으로 backtrack한다. label은 `GOAL-HOLDS`다.
2. **목표를 다시 건다 — "방법을 썼는데 아직 아니면?"** goal method나 고전 탐색의 계획을 적용한 뒤에는 같은 `(:goal g)`가 다시 task list에 들어간다. 그래서 goal task는 **`g`가 참이 될 때까지 남는다.** goal method가 목표를 일부만 이뤄도 그 뒤를 고전 탐색이 채운다.
3. **후보 순서 — "무엇부터 해 보나?"** goal method instance가 먼저다(도메인에 정의한 순서). 그다음이 고전 탐색이 action으로 찾은 계획들이다(label `GOAL-PLAN`, 5장). 고전 탐색은 계획을 한꺼번에 다 만들지 않고, 플래너가 다음 후보를 요청할 때마다 하나씩 찾는다.
4. **action이 없으면 — "지도에 길이 하나도 없으면?"** domain에 action이 없으면 규칙 3의 고전 탐색은 후보를 내지 않는다. goal task는 goal method로만 풀린다. operator로 대신 길을 찾지 않는다.
5. **`and` 목표는 나누지 않는다 — "여러 조건을 한꺼번에 원하면?"** `(:goal (and a b))`는 `and` 전체가 한 단위다. goal method는 head가 `g` 전체와 unify될 때만 쓰이고, 고전 탐색도 `g` 전체를 목표로 찾는다. 이유와 설계 방법은 [8장](#8-목표-간섭과-goal-task-설계)에 있다.

다음 두 장치가 탐색을 끝낸다.

- **고리 검사:** goal task 하나를 쫓는 동안(pursuit) 이미 지난 state에 다시 들어오면 그 goal task는 후보를 내지 않는다(실패). 켰다 껐다를 반복하는 계획은 나오지 않는다.
- **단계 상한:** goal task 하나를 위한 정제(goal method 적용 하나, 고전 탐색 계획의 action 하나)가 `MaxStepsPerGoal`개가 되면 더 이상 후보를 내지 않는다. 고전 탐색의 계획도 남은 단계보다 길지 않다.

goal method는 head가 `(:goal <패턴>)`인 보통 SHOP3 method다. precondition, 여러 branch, `:ordered`/`:unordered` subtasks, subtasks 안의 다른 goal task를 모두 쓸 수 있다. goal task도 problem뿐 아니라 method의 subtasks에 쓸 수 있다.

## 5. 고전 탐색

goal method로 풀리지 않으면, goal task는 **고전 탐색(classical search)**이 푼다([ADR-023](adr/ADR-023-action-schema-goal-tasks.md), [ADR-027](adr/ADR-027-lifted-classical-search.md)). 고전 탐색은 "지금 state에서 목표까지 가는 action 열은?"에 답한다.

고전 탐색은 action만으로 하는 forward state-space search다(GBFS + h_FF). 바깥 HTN 탐색도 state를 앞으로 진행시키지만, task를 method로 분해하며 나아간다. 고전 탐색에는 task가 없다. 지금 state에 적용할 수 있는 action 중 목표에 가까워 보이는 것을 고르며 나아간다. 코드에서는 `ClassicalGoalSearch`(`src/Shop3.Hybrid/Classical/`)다.
 action을 미리 grounding하지 않는다. 노드를 펼칠 때마다 그 state에서 적용할 수 있는 action만 만든다(lifted successor). 목표까지의 거리(h_FF)는 목표에 관련된 작은 action 집합(목표 projection) 위에서 잰다. 그래서 객체가 많고 목표가 작은 domain에서도 미리 만드는 action이 객체 수의 곱으로 커지지 않는다.

### 쉽게 말하면

- **정적 predicate** — "이 사실은 계획하는 동안 절대 바뀌지 않나?"
  - 어떤 operator나 action의 delete list나 add list에도 나오지 않는 predicate다. 예: 배달 domain의 `(room r1)`, `(connected h1 r1)`. 트럭은 움직여도 방과 복도의 연결은 바뀌지 않는다. 반면 `(at t1 h1)`은 `!drive`가 바꾸므로 동적이다.
  - type atom(`(truck t1)`)과 `:types`의 axiom(`(vehicle ?x)`)도 정적이다. 정적 fact만으로 증명하는 axiom은 정적 axiom이다.
  - 단, `(:operator (!!assert ?g) () () ?g)`처럼 effect 자리가 변수인 operator가 하나라도 있으면 어떤 사실이든 바뀔 수 있다. 그러면 정적 predicate는 하나도 없다. type이 후보를 거르지 못하므로 탐색이 느려지고, 정적 bounds가 필요한 `forall`은 쓸 수 없다.
- **lifted successor** — "이 state에서 지금 적용할 수 있는 action은?"
  - 노드를 펼칠 때 action마다 precondition을 그 state에서 증명해서 variable에 값을 넣는다. 예: 트럭 `t1`이 `h1`에 있으면 `(!drive ?v ?from ?to)`의 `(at ?v ?from)`이 `?v = t1`, `?from = h1`을 정하고, `(connected h1 ?to)`가 갈 수 있는 곳만 남긴다.
  - precondition은 DNF 연언마다 **join 순서**로 증명한다. "어떤 차례로 증명해야 일이 가장 적은가?"를 시작 state의 술어별 사실 수로 추정해 고른다(ADR-030). 인자가 모두 묶인 atom은 해시 확인 한 번이고, 그 밖의 atom은 그 술어의 사실을 모두 훑는다. 그래서 큰 관계(예: slot 1,536개의 `(slot-of ?s ?r)`)는 변수가 다 묶인 뒤 확인으로만 쓰고, 작은 술어로 먼저 변수를 묶는다.
  - successor는 이 증명을 prover 대신 고전 탐색 전용 **인자 색인 join**으로 한다(ADR-033). 정적 사실은 `Plans`마다 한 번, 노드의 동적 사실은 펼칠 때마다 (술어, 인자 자리, 값)으로 색인한다. 그래서 묶인 인자가 있는 atom은 맞는 사실만 읽고, 정적 조건은 노드마다 술어 전체를 훑지 않는다. axiom 술어가 든 연언만 prover로 증명한다. 부정 조건과 `forall`은 다음 줄의 `Apply`가 확인한다.
  - 다음 state는 Planner와 같은 `OperatorApplication.Apply`로 만든다. 그래서 고전 탐색이 찾은 계획을 Planner가 적용하면 언제나 같은 state에 닿는다.
  - 예전 방식(grounding)은 가능한 action을 미리 다 만들었다. 비유하면 함수를 가능한 인자마다 미리 호출해 표로 만들어 두는 것이다. 객체가 많으면 그 표가 수십만 줄이 되어 계획하지 못했다(`docs/evaluation/benchmark.md`의 랙 실험실).
- **목표 projection** — "목표를 이루는 데 관련된 action은?"
  - `Plans`를 부를 때마다 한 번, 목표의 거짓인 atom에서 거꾸로 그것을 만드는 action을 찾아 작은 ground action 집합을 만든다. h_FF만 이 집합을 쓴다. 탐색 자체는 lifted successor로 하므로, projection에 없는 action도 계획에 쓸 수 있다.
  - 목표가 정해 주지 않는 선택(예: 든 물체를 어디에 놓을지)은 시작 state에서 바로 할 수 있는 것이 있으면 그것만 넣는다. 빈 자리가 있는데 찬 자리까지 넣으면, 자리마다 "그 자리를 비워라"가 하위 목표가 되어 projection이 연쇄로 커진다(ADR-037).
- **GBFS**(greedy best-first search) — "지금까지 본 state 중 목표에 가장 가까워 보이는 것은?"
  - 그 state를 펼쳐 다음 state들을 목록에 넣고, 다시 목록 전체에서 가장 가까워 보이는 state를 고른다.
  - 깊이 우선과 다른 점: 깊이 우선은 막히면 바로 직전 갈림길로 되돌아간다. GBFS는 되돌아가지 않고, 지금까지 본 갈림길 전부 중 가장 유망한 곳으로 건너뛴다. 같은 state는 한 번만 펼친다(더 짧은 경로로 닿으면 다시 펼친다).
- **h_FF** — "delete를 무시하면 목표까지 action이 몇 개 필요한가?" GBFS가 "가까워 보이는" 정도를 이 수로 잰다. 비유하면 "길이 막혀도 상관없다고 치면 몇 걸음인가"이다. 목표 projection 위에서 계산하고, 순서만 정한다. h로 state를 버리지 않는다. projection만으로 목표에 닿지 않으면(예: 목표 자리를 막은 물체를 팔이 들고 있는데, 그것을 내려놓는 action이 projection에 없을 때) 시작 state에서 참이던 atom을 비용 1로 되살릴 수 있다고 치고 다시 잰다(대체 잎, ADR-035). 그래서 그런 state가 무관한 동작들의 평지 뒤로 밀리지 않는다.
- **helpful action과 두 open list** — h는 "얼마나 남았나"만 말한다. 진전하는 이동이 h를 오히려 올리면(예: 두 물체의 자리를 바꾸려고 하나를 임시 자리에 둘 때) h만으로는 그 이동을 먼저 펼칠 수 없다. 그래서 완화된 계획이 첫 층에서 필요로 하는 atom을 실제로 만드는 action(helpful action)의 자식을 두 번째 open list에도 넣고, 두 list에서 번갈아 꺼낸다. 모든 자식은 첫째 list에 있으므로 찾을 수 있는 계획은 그대로이고, 순서만 바뀐다(ADR-036).
- **도달 검사** — "delete를 무시해도 목표에 닿지 못하나?" 탐색 전에 한 번, 지금 state에서 delete를 무시하고 action을 층마다 적용해 본다. 고정점까지 가도 목표가 증명되지 않으면 실제로도 닿지 않으므로 바로 "계획 없음"이다. 예: 어떤 action도 `(on missing)`을 만들지 않으면 `(:goal (on missing))`은 탐색 없이 끝난다. 층마다 precondition은 successor와 같은 인자 색인 join으로 증명하고, 색인은 층이 끝날 때 새 atom을 더해 키운다(ADR-034).
  - 검사는 다음 층이 목표에 닿는지 먼저 싸게 확인하고, 닿으면 그 층의 전체 조인을 하지 않는다.
  - 검사에는 새 atom 20,000개의 예산(`MaxReachabilityAtoms`)이 있다. 예산을 넘는 큰 domain에서는 검사를 그만두고 그대로 탐색한다. 예외가 아니다. 그때 닿을 수 없는 목표는 깊이 상한이나 시간 제한까지 탐색한 뒤 "계획 없음"이 된다.

- **목표에 변수가 있을 때** — `(:goal (and (tube-in t1 ?s) (slot-of ?s rack8)))`("t1을 rack8의 아무 slot에")처럼 변수를 정적 literal이 묶으면 ground 목표만큼 빠르다(랙 8랙 약 45 ms). projection은 목표의 literal을 함께 증명해 `?s`를 rack8의 slot들로 묶고, 도달 검사도 그 묶음마다 지름길을 쓴다. 정적 literal이 묶지 않는 변수(예: `(tube-in ?t ?s)`의 `?t`)는 h 안내와 도달 검사의 지름길이 약해져 느려질 수 있다. 그때는 ground 목표를 쓰거나 goal method로 나눈다(`docs/evaluation/benchmark.md`).

### 후보와 plan tree

고전 탐색이 계획 `a1 … an`을 찾으면 후보 하나를 낸다. `(:ordered a1 … an (:goal g))`이고 plan tree의 label은 `GOAL-PLAN`이다(6장). 끝에 다시 건 goal task는 보통 이미 참이라 바로 끝나며, 그때 `g`의 variable binding을 내보낸다.

- **다음 계획:** 뒤의 task가 실패해서 플래너가 이 goal task로 backtrack하면, 고전 탐색은 멈춘 곳에서 탐색을 이어서 다음 계획을 낸다. 서로 다른 목표 state마다 계획이 하나씩 나온다. 목록을 다 쓰면 후보가 끝난다. 이것은 "남은 단계 안에서는 action으로 목표에 닿을 수 없다"는 증명이다.
- **길이 상한:** 고전 탐색 계획의 길이는 `MaxStepsPerGoal`에서 이 goal task를 쫓느라 이미 쓴 단계를 뺀 값 이하다.
- **다시 건 goal이 거짓이면:** `:unordered` 안의 형제 task가 고전 탐색의 계획 뒤에 `g`를 다시 깰 수 있다. 그러면 그 goal task는 보통처럼 계속 쫓는다. goal method를 먼저 시도하고, 그다음 남은 단계로 고전 탐색을 부른다.

### 고전 탐색이 풀 수 없을 때: 예외

고전 탐색이 다룰 수 없는 goal이나 action을 만나면 `FindPlans`는 `ShopPlanningException`을 던진다. 메시지는 `goal task (:goal …) cannot be planned: …`처럼 goal과 이유를 담는다. 조용히 다른 방법으로 넘어가지 않는다.

- **목표 `g`를 compile할 수 없다.** `g`에 `eval`, `call`, `setof` 같은 R3a의 형식(3장)이나 동적 axiom이 있다. 대신 goal method로 풀거나, 계산을 fact로 바꾼다.
- **크기 상한을 넘었다.** 목표 projection의 ground action 200,000개, 탐색 하나가 만난 서로 다른 동적 atom 100,000개, `g`를 펼친 연언 1,000개. 미리 만드는 ground action이 없으므로 그 수의 상한은 없다. 도달 검사의 예산은 상한이 아니다(위). 대신 type을 더 좁히거나 goal method로 문제를 나눈다.
- **action을 compile할 수 없다.**
  - action precondition이 동적 axiom을 쓴다(axiom이 바뀌는 fact로 증명된다).
  - effect `forall`의 범위 조건이 정적 사실이 아니다.
  - 그 밖에 고전 탐색이 받지 못하는 형식이다. 예: `(exists (?b) (not (broken ?b)))`처럼 양의 atom이 정하지 않는 변수를 `not` 안에서만 쓴다.

예외가 나는 **시점**은 다음과 같다.

- action을 compile할 수 있는지는 `FindPlans`를 시작할 때가 아니라 **처음 만나는 goal task**에서 검사한다. 그 goal이 이미 참이어도 검사한다. goal task에 한 번도 닿지 않으면 검사하지 않으므로 예외도 없다.
- domain에 action이 없으면 고전 탐색을 부르지 않으므로, compile할 수 없는 `g`도 예외가 아니라 "계획 없음"이다.
- 예외는 고전 탐색을 실제로 부를 때 난다. 그래서 탐색 순서에 따라 나지 않을 수 있다. 예: `Which.First`에서 goal method가 먼저 성공하면 계획이 나오고, 같은 goal에서 고전 탐색이 던졌을 예외는 나지 않는다.

### `OptimizeCost`와 `Which.All`

- **고전 탐색은 cost를 보지 않는다.** action 수만 센다. `OptimizeCost = true`여도 같다(사용자 결정). 바깥 branch-and-bound는 전체 계획의 cost로 그대로 동작하지만, 같은 목표 state로 가는 더 싼 길은 후보로 나오지 않으므로 결과가 최적이 아닐 수 있다.
  - 예: 같은 일을 하는 `!turn-on-expensive`(cost 5)가 `!turn-on-cheap`(cost 1)보다 먼저 정의되어 있으면, `(:goal (on lamp1))`의 계획은 `OptimizeCost = true`여도 `(!TURN-ON-EXPENSIVE LAMP1)`이다.
  - 가장 싼 방법이 필요하면 goal method로 방법을 정해 준다.
- **`Which.All`도 목표 state마다 계획 하나다.** 예: 8장의 `both`는 계획이 1개다.

### 고전 탐색의 계획 중간에는 goal method가 없다

고전 탐색의 계획 하나는 후보 하나다. 그래서 그 계획의 **중간에** goal method를 끼워 쓰지 않는다. goal method는 goal task를 처음 만날 때와, 다시 건 goal task가 아직 거짓일 때만 시도한다. method와 action이 번갈아 나와야 하는 계획이 필요하면, 그 순서를 goal method의 subtasks에 담는다.

### 3초 운영 범위

고전 탐색을 더 큰 규모로 키우는 일은 목표가 아니다(2026-12-11 결정). 대신 어느 크기까지 3초 안에 끝나는지를 아래처럼 정한다.

시간 ≈ 펼친 노드 수 × 노드당 비용이다. 노드당 비용은 바뀌는 사실(동적 atom) 수에 거의 비례한다(랙 2개 약 1 ms, 8개 약 4 ms, 16개 약 12 ms, 32개 약 40 ms). 펼친 노드 수는 안내(h_FF)가 잘 맞으면 계획 길이 + 랙 수 정도이고, 안내가 약하면 goal 크기에 따라 폭발한다.

| 경우 | 3초 안에 끝나는 범위 | 시간 |
|---|---|---|
| 랙 실험실, goal 하나 | 랙 ≤ 16개(시험관 720개), goal ≤ 32개(계획 68단계) | 최악 1.1초 |
| 랙 32개(시험관 1,488개) | goal ≤ 8개(계획 20단계) | 2.1초. goal 16개는 2.9초로 경계 |
| 배달처럼 대상이 독립적이고 안내가 약한 domain | goal 하나에 소포 ≤ 8개 | (8,16) 92 ms, (16,32)는 시간 초과 |
| 같은 domain을 소포 1개씩 goal task로 쪼갬 | 소포 16개까지 | (16,32) 2.0초 |
| 변수가 든 goal ("랙 N의 아무 칸에") | 랙 16개까지 | 108 ms |

측정 환경: Apple M2 Pro, .NET 10, Release, 웜업 뒤 중앙값. 랙 실험실은 시험관 수 = 96·(랙 수 − 1)/2이고 계획 길이는 4 + 2×(goal tube 수)다. 자세한 표는 `docs/evaluation/benchmark.md`의 "lifted 고전 탐색 (ADR-027)"에 있다.

**조건: `MaxStepsPerGoal`(기본 100)은 계획 길이 이상이어야 한다.** 기본값 100은 위에서 잰 범위의 계획(최대 68단계)을 모두 덮는다(ADR-028).

- 상한보다 긴 계획이 필요하면 탐색이 빨리 실패하지 않는다. 상한 깊이 안의 공간을 다 훑으려다 시간 제한까지 간다. 랙 실험실에서 goal tube가 16개 이상이면 30초 시간 초과이고, 배달은 "계획 없음"까지 2.5~26초 걸린다.
- 상한에 걸리지 않으면 상한을 올려도 비용이 없다. 랙 8개·goal tube 8개에서 상한 20과 42가 모두 120 ms다.
- 상한을 줄이는 것은 해결책이 아니다. 풀리는 goal이 줄고, 실패가 빨라진다는 보장도 없다.
- 상한과 탐색 깊이의 분리, 결과 구분은 후속 ADR-029에서 다룬다.

**goal 쪼개기:** 상한을 피하는 데는 통하지만 범위를 넓히지는 않는다.

- 랙 실험실은 쪼개도 시간이 비슷하다(−15%~+40%). 한 개씩 쪼개면 조각마다 projection과 도달 검사를 다시 해서 준비 비용이 든다.
- 배달은 한 개씩 쪼개면 효과가 크지만, 두 개씩 쪼개면 크게 나빠질 수 있다((8,16) 92 ms → 17초).
- 앞 조각의 결과를 지키는 장치가 없다. 뒤 조각의 계획이 앞 조각이 이룬 것을 되돌릴 수 있다.

**변수가 든 goal의 한도:** 정적 조건으로 묶이는 칸이 1,000개를 넘으면 goal 대안 한도(`ClassicalLimits.MaxGoalConjunctions`, 1,000)에 걸려 `ShopPlanningException`이 난다.

## 6. 계획 트리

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
| `GOAL-PLAN` | 고전 탐색이 찾은 계획 하나로 정제했다. 자식은 계획의 action들과 다시 건 goal task |
| `NIL`, 자식 없음 | 이미 참이어서 끝났다(`GOAL-HOLDS`) |

`GOAL-HOLDS` label은 트리에 남지 않는다. 빈 분해는 SHOP3의 내부 operator `!!inop`이 되고, 트리를 뽑을 때 `!!inop`이 빠지기 때문이다(Lisp 원본이 subtasks 없는 method를 다루는 방식과 같다). 그래서:

- method의 subtasks 안이나 다시 건 goal task처럼 부모가 있으면, label 없는 잎 `((:GOAL …) NIL NIL)`으로 보인다(위의 두 곳).
- problem의 맨 위 task 목록에 있는 goal task가 처음부터 참이면 트리에서 **아예 빠진다.**

plan tree는 Lisp 원본의 plan tree 규칙을 그대로 따른다(`src/Shop3/Planning/PlanTree.cs`, Lisp 원본 `shop3/planning-tree/tree-reductions.lisp`). 탐색 중 시도한 정제를 기록하고 backtrack해도 지우지 않으며, 노드의 label은 **첫 자식**을 기록한 정제에서 가져온다. 그래서 goal method가 subtasks 안에서 실패한 뒤 고전 탐색이 같은 goal을 풀면, 실패한 goal method의 노드와 label이 남고 고전 탐색의 action과 다시 건 goal task가 그 아래에 붙는다. `GOAL-PLAN` label은 보이지 않는다. 같은 동작을 Lisp 원본에서 확인하는 예가 `tests/fixtures/toy/tree-quirks.lisp`다. 예: goal method `via-relay`가 `(:goal (powered relay))`에서 실패하고 고전 탐색이 `(!turn-on lamp1)`로 푼 경우(`ClassicalScenarioTests.GoalMethodInnerGoalUnreachable_PlanTree`).

```text
(((:GOAL (ON LAMP1)) VIA-RELAY
   (((:GOAL (POWERED RELAY)) NIL NIL)
    ((:GOAL (ON LAMP1)) NIL NIL)
    (1.0 (!TURN-ON LAMP1) 0)
    ((:GOAL (ON LAMP1)) NIL NIL))))
```

계획(`Plans`)은 이 기록과 상관없이 맞다.

## 7. 진입점과 옵션

`HybridShop3Library`는 준비된 `Shop3Library`를 감싼다. 도메인 등록과 `.lisp` 불러오기는 `Shop3Library`에 하고, 계획은 `HybridShop3Library.FindPlans`로 찾는다. `PlanOptions`(`Which`, `TimeLimit`, `OptimizeCost`, `PlanTree`, `CollectState` 등)와 취소 토큰은 그대로 쓴다.

```csharp
var result = hybrid.FindPlans(
    problem,
    options: new PlanOptions { Which = Which.First, TimeLimit = TimeSpan.FromSeconds(5) },
    hybrid: new HybridOptions { MaxStepsPerGoal = 100 });
```

| `HybridOptions` | 기본값 | 뜻 |
|---|---|---|
| `MaxStepsPerGoal` | `100` | goal task 하나를 쫓는 한 탐색 경로에서 하는 정제(goal method 적용 하나, 고전 탐색 계획의 action 하나)의 상한. 고전 탐색 계획의 길이 상한(이미 쓴 단계를 뺀 값)이기도 하다. 1보다 작으면 `ArgumentOutOfRangeException` |

- 옵션은 이것 하나다. goal task가 쓸 행동은 옵션이 아니라 domain에서 `:action`/`.Action`으로 고른다(3장).
- `TimeLimit`과 취소 토큰은 고전 탐색 안에서도 확인한다(목표 projection에서 하위 목표마다, 도달 검사에서 층마다 action마다, GBFS가 state를 펼칠 때마다). 시간이 다 되면 `PlanResult.TimedOut`이 참이고, 취소되면 `OperationCanceledException`이 난다.
- `HybridShop3Library`는 `Shop3Library`처럼 준비 후 여러 스레드에서 동시에 `FindPlans`를 불러도 된다. 호출마다 내부 상태를 새로 만든다([ADR-007](adr/ADR-007-library-thread-safety.md)).

### 고전 탐색을 직접 부르고 한도 걸기

goal task 없이 고전 탐색만 쓰려면, `ShopState`에서 `ClassicalGoalSearch.Plans`를 부른다([ADR-043](adr/ADR-043-shopstate-view-and-search.md)). 계획은 lazy하게, 목표 state마다 하나씩 나온다.

탐색이 너무 오래 걸리거나 메모리를 너무 많이 쓰기 전에 멈추려면 무엇을 세야 할까? 펼친 횟수보다 **도달한 상태 수**가 낫다. 탐색이 기억하는 상태(방문 집합)가 그만큼 커지고, 시간도 대부분 새 상태를 만들고 재는 데 들기 때문이다. 펼칠 때마다 새 상태가 몇 개 생기는지는 domain마다 다르다(큰 lab domain에서 평균 6.7개). 그래서 진행 정보(`ClassicalProgress`)를 받는 `PlansWithProgress`를 쓴다([ADR-044](adr/ADR-044-search-progress-and-states-reached.md)).

```csharp
var search = new ClassicalGoalSearch(domain, goal);
var started = Stopwatch.StartNew();
var plan = search.PlansWithProgress(state, goal, maxDepth: 100, onProgress: p =>
{
    if (p.StatesReached > 200_000) throw new SearchBudgetExceeded();   // 정확히 200,000개에서 멈춘다
    if (started.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException();
}).FirstOrDefault();
```

- `onProgress`는 목표 projection과 도달 검사 중에는 진행 정보 0으로, 그 뒤에는 **펼치기 전마다**와 **새 상태를 넣기 전마다** 한 번씩 불린다. 이미 만난 상태에서는(더 짧은 경로로 다시 닿아도) 불리지 않는다.
- `ClassicalProgress`의 두 값은 그 호출의 결과를 열거하며 도는 탐색 하나의 것이고, 지금 알리는 단계를 포함한다. 시작 상태가 1이다. 그래서 `StatesReached > N`에서 던지면 상태를 정확히 N개 넣은 채 멈춘다.
- 목표가 처음부터 참이거나 도달 검사가 닿을 수 없다고 증명하면 탐색을 하지 않는다. 새 상태 호출이 없고 `StatesReached`는 0이다.
- 던진 예외는 그대로 호출자에게 온다. 어떤 예외로 알릴지는 호출자가 정한다.
- 새 상태마다 불리므로 콜백은 싸야 한다. 시간 확인이 비싸면 몇 번에 한 번만 한다.
- `Plans`(인자 없는 `Action`)는 예전처럼 projection, 도달 검사, 펼침마다만 부른다. 이름이 다르므로 `Plans(…, null)`이나 `delegate { }`도 예전처럼 컴파일된다.

탐색이 한 일은 `search.Stats`(`ClassicalSearchStats`)로 읽는다. 카운터와 시간은 그 `ClassicalGoalSearch`의 **모든 탐색을 더한 값**이다(`ProjectionActions`만 마지막 값). 탐색은 결과를 열거할 때 돌므로, 호출 하나의 값은 `Plans()` 호출 전후가 아니라 **결과를 열거하기 전후**의 차로 구한다.

| `Stats` | 세는 것 |
|---|---|
| `Expansions` | 펼친 횟수. 목표 상태는 펼치지 않고, 더 짧은 경로로 다시 연 상태는 다시 펼친다 |
| `StatesReached` | 방문 집합에 넣은 서로 다른 상태. 시작 상태 포함 |
| `Generated` | 펼쳐서 나온 자식. 이미 만난 상태도 센다. 한도에는 쓰지 않는다 |
| `PreferredExpansions` | `Expansions` 중 helpful action list에서 꺼낸 것(ADR-036) |
| `Projections`, `UnreachableVerdicts` | 목표 projection 수, 도달 검사가 "닿을 수 없음"으로 끝낸 수 |
| `ProjectionActions` | 마지막 projection의 ground action 수. 더하지 않는다 |
| `…Ticks` | 단계별 `Stopwatch` tick. 측정용 |

## 8. 목표 간섭과 goal task 설계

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
- `both`: `and` 전체를 한 목표로 두면 두 조건이 모두 참이 될 때까지 goal task가 남으므로 결과는 맞다. 고전 탐색은 delete까지 반영한 state를 비교하므로 여기서는 짧은 계획을 찾았다. 다만 최단을 보장하지는 않는다(5장).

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

이 method를 더하면 `both`는 고전 탐색을 부르지 않고 method가 정한 순서로 풀린다(goal method가 먼저, 규칙 3). 계획은 다음과 같다. 고전 탐색도 같은 계획을 찾지만, 이제 plan tree의 label이 `GOAL-PLAN`이 아니라 `PAINT-THEN-CARPET`이다.

```text
both:         (!PAINT-WALL) (!LAY-CARPET)
```

- goal method의 head는 목표 식과 **적힌 그대로** unify된다. `(:goal (and (painted) (carpeted)))`처럼 `and` 안의 순서가 다르면 위 method는 쓰이지 않는다(그때는 고전 탐색이 풀고, plan tree의 label이 `GOAL-PLAN`이다).
- 원자 하나짜리 goal method `(:goal (on ?l))`는 `(:goal (and (on lamp1) (on lamp2)))`에 쓰이지 않는다. `and` 목표에는 `and` 목표용 goal method를 따로 쓰거나, goal task를 나눠 쓴다.

## 9. APL과 HybridShop3의 용어

| APL (5장) | HybridShop3 |
|---|---|
| task 세 종류: primitive, compound, goal task `goal(g)`. `g`는 고전 계획의 goal formula (3쪽) | goal task는 `(:goal g)`, task 이름은 키워드 `:GOAL`. `g`는 SHOP3 precondition과 같은 logical expression(`and`, `not`, `forall`, axiom 등) |
| action | `:action`/`.Action`으로 선언한 action의 ground instance. 예: `(!repair lamp2)` |
| method (head, task, pre, subtasks). goal task에도 method를 쓴다 (7쪽) | **goal method**: head가 `(:goal <패턴>)`인 SHOP3 method. 예: `(:method (:goal (on ?l)) ...)` |
| goal task의 정제: "apply method instance or action" (10쪽), 모든 후보를 시도하면 "apply all method instances and actions" (11쪽) | 후보 = goal method instance들 + 고전 탐색이 action으로 찾은 계획들(`GOAL-PLAN`). 각 후보가 backtrack 지점 |
| 정제한 뒤에도 목표가 남는다 (9쪽 그림) | 다시 건 goal task(규칙 2) |
| refinement tree (9쪽) | plan tree. label은 goal method의 branch label, `GOAL-PLAN`, `GOAL-HOLDS`(트리에는 안 보임, 6장) |
| 대부분 깊이 우선. 휴리스틱을 쓸 수 있지만 3장 휴리스틱은 수정이 필요 (11쪽) | task 분해는 SHOP3의 깊이 우선 탐색 그대로. goal task 안의 action 열은 APL 3장의 GBFS와 h_FF(고전 탐색, 5장)로 찾는다 |
| totally-ordered goal task는 down-then-forward(GDP, GoDeL) (12쪽) | SHOP3의 forward 분해에 그대로 들어맞는다 |
| GTPyhop의 multigoal과 `m_split_multigoal` | `and` 목표는 나누지 않는다(규칙 5, 8장) |

## 10. 한계와 주의

- **goal task는 action만 쓴다.** operator로만 정의한 행동은 goal task가 길을 찾을 때 쓰이지 않는다. action이 없는 domain에서 goal method가 실패하면 계획이 없다. 기존 operator를 goal task에 쓰려면 3장의 규칙에 맞춰 `:action`/`.Action`으로 다시 쓴다.
- **최단 계획을 보장하지 않는다.** 고전 탐색의 GBFS는 목표에 가까워 보이는 state부터 펼칠 뿐 최단을 증명하지 않는다. 최단 계획이 필요한 곳은 goal method로 방법을 정해 준다. landmark는 없다.
- **state가 아주 많으면 오래 걸릴 수 있다.** 고전 탐색은 같은 state를 한 번만 펼치므로 경로 수가 아니라 state 수만큼 걸린다. delete 때문에만 막히는 목표(delete를 무시하면 닿지만 실제로는 닿지 않는 목표)는 `MaxStepsPerGoal` 안의 state를 다 봐야 "계획 없음"이 나온다. 그래서 서비스에서는 항상 `PlanOptions.TimeLimit`을 정한다.
- **고전 탐색이 다룰 수 없는 goal이나 action은 예외다**(5장). 검사는 처음 goal task에서, 고전 탐색을 부를 때 한다. 고전 탐색을 한 번도 부르지 않은 실행은 문제를 드러내지 않으므로, domain을 바꾸면 고전 탐색을 부르는 problem으로 시험한다.
- **Lisp 원본과 비교하지 않는다.** goal task는 Lisp 원본에 없는 기능이다. hybrid 결과의 기대값은 손으로 따진 값과 목표 만족 검사로 정한다(ADR-001의 비교 대상이 아니다. ADR-001이 요구하는 대로 이 차이는 [ADR-023](adr/ADR-023-action-schema-goal-tasks.md)에 기록했다). goal task가 없는 problem은 두 라이브러리 모두 계속 Lisp 원본과 같다. `:action`과 `:types`를 쓴 domain도 goal task가 없으면 Lisp 원본과 같은 계획을 낸다.
- **`:action`이 Lisp 원본과 다른 점**([ADR-023](adr/ADR-023-action-schema-goal-tasks.md)):
  - 원본은 type을 `enforce`로 검사해서, 잘못된 type의 인자로 action을 부르면 오류를 낸다. C#은 type이 보통 atom이라 그 action을 적용할 수 없을 뿐이다(backtrack).
  - 원본은 `:action`과 `:types`를 `pddl-domain` 계열에서만 받는다. C#은 어느 domain에서나 받는다.
  - 원본은 type 없는 변수에 `(object ?v)`를 넣고 `object` axiom을 만든다. C#은 넣지 않는다.
  - 원본은 선언하지 않은 supertype을 거부한다. C#은 받는다.
  - 원본은 `!LOAD`처럼 Common Lisp에 이미 있는 이름의 action을 정의하지 못한다(SBCL 패키지 잠금). C#은 된다.
  - numeric fluent 갱신, `either`, type 없는 `forall` 변수, 겹친 effect `forall`은 원본은 받지만 C#은 정의 오류다.
- **`Which.Random`에서도 goal task의 후보는 섞지 않는다.** 보통 method와 그 precondition의 binding은 Lisp 원본처럼 섞지만, goal task의 후보(`GOAL-HOLDS` binding, goal method, 고전 탐색의 계획)는 항상 위 규칙의 순서대로 시도한다.
- **"정의 순서"는 action과 method를 소스(`.lisp` 텍스트나 빌더 호출)에 적은 순서다.** 고전 탐색은 같은 h 값이면 먼저 정의한 action부터 시도한다.
- **고리 검사와 `MaxStepsPerGoal`은 goal task 하나를 쫓는 동안(pursuit)에 적용된다.** 다시 건 goal task는 처음 goal task의 pursuit를 이어받는다. 그 밖의 `(:goal g)`는 `g`가 같아도 새 pursuit를 시작한다. 예: problem에 같은 goal task가 두 번 있거나, 뒤의 task가 목표를 깨서 사용자가 다시 건 경우.
  - goal method의 subtasks가 같은 `g`의 goal task로 재귀하면 그 task도 새 pursuit다. 그래서 이런 재귀는 보통 SHOP3 method의 재귀처럼 `DepthCutoff`나 `TimeLimit`으로만 막힌다.
- **`:unordered` 안에서 pursuit가 바뀌어 붙을 수 있다.** pursuit는 다시 건 goal task 객체를 참조로 알아본다. `:unordered` task list 안에 다시 건 goal task와 같은 모양의 새 goal task가 나란히 있으면, 플래너가 둘 중 어느 것을 먼저 꺼내느냐에 따라 pursuit가 다른 쪽에 이어질 수 있다. 계획이 목표를 만족한다는 점은 같고, 고리 검사와 상한이 어느 task에 적용되는지만 달라진다.
- **JSON 입력과 CLI는 goal task를 지원하지 않는다.** C# 빌더와 `.lisp` 텍스트로 쓴다.
- **`Shop3Library`는 goal task를 거부한다. Lisp 원본과 다른 점이다.** Lisp 원본은 `(:goal …)`을 이름이 `:GOAL`인 보통 compound task로 보고 `:GOAL` method로 분해한다(method가 하나도 없으면 `No method definition` 오류). C# `Shop3Library`는 method가 있든 없든 `ShopPlanningException`을 던진다. goal method는 hybrid를 위해서만 정의하므로, 보통 method로 한 번 분해하고 목표 확인 없이 끝내는 동작은 쓸모가 없고 hybrid를 쓰지 않은 실수를 감추기 때문이다([ADR-023](adr/ADR-023-action-schema-goal-tasks.md), 처음 결정은 [ADR-018](adr/ADR-018-goal-tasks-only-in-hybrid.md)).

## 관련 문서

- [ADR-023](adr/ADR-023-action-schema-goal-tasks.md) — 이 기능의 제약: `HybridShop3Library`만 goal task를 푼다, action과 고전 탐색, 예외, Lisp 원본과의 차이 (이전 결정: [ADR-022](adr/ADR-022-hybrid-classical-goal-search.md), [ADR-019](adr/ADR-019-hybrid-search-guidance.md), [ADR-018](adr/ADR-018-goal-tasks-only-in-hybrid.md), [ADR-017](adr/ADR-017-hybrid-goal-tasks.md))
- [ADR-021](adr/ADR-021-goal-task-definition.md) — goal task의 정의
- [getting-started.md](getting-started.md) — Shop3 C# 버전의 기본 사용법
- 설계: [docs/superpowers/specs/2026-12-08-hybrid-shop3-design.md](superpowers/specs/2026-12-08-hybrid-shop3-design.md), 고전 탐색: [docs/superpowers/specs/2026-12-10-hybrid-classical-goal-search-design.md](superpowers/specs/2026-12-10-hybrid-classical-goal-search-design.md), action: [docs/superpowers/specs/2026-12-11-action-schema-design.md](superpowers/specs/2026-12-11-action-schema-design.md)
