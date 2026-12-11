# ADR-026: 빌더에서 type 계층을 선언하고 변수에 type을 붙인다 — APPROVED

- 날짜: 2026-12-11
- 관련: [ADR-023](ADR-023-action-schema-goal-tasks.md)(`:action`·`:types` 번역 규칙), [ADR-012](ADR-012-engine-works-on-symexpr.md)(C# 타입은 바깥 층에만), [ADR-016](ADR-016-method-without-branch.md)(빌더 DSL 모양)

## Context

goal task의 고전 탐색은 type으로 grounding 후보를 줄인다(ADR-023). `.lisp` 텍스트에서는 PDDL 문법으로 type을 적는다. 파서는 `?v - truck`을 precondition **맨 앞**의 atom `(truck ?v)`로 바꾸고, `(:types truck - vehicle)`을 axiom `(:- (vehicle ?x) (truck ?x))`로 바꾼다(`src/Shop3/Parsing/PddlAction.cs`).

C# 빌더에는 type 문법이 없다. 작성자는 `pre:`에 `Fact("robot", r)`을 직접 적고 계층은 `.Axiom(...)`으로 흉내 낸다(`samples/GettingStarted/Examples/HybridClassicalExample.cs`). 그래서 다음 문제가 있다.

- 같은 domain을 텍스트와 빌더로 쓸 때 모양이 다르다.
- `Fact("robot", r)`이 type인지 조회인지 코드에서 구분되지 않는다.
- type atom의 순서를 작성자가 지켜야 한다. 뒤에 적으면 grounding이 후보를 늦게 줄인다.
- 객체의 type을 problem에 사실로 적을 때 오타가 나도 조용히 "no plan"이 된다.

type을 선언해도 grounding 결과는 같다. 엔진에는 지금과 같은 atom과 axiom이 들어가기 때문이다. 이 결정의 목적은 표현과 일관성이다. type별 객체 목록을 미리 펼쳐 두는 것 같은 grounding 최적화는 정적 predicate를 아는 Grounder에서 할 일이고, 이 ADR의 범위가 아니다.

검토한 대안은 다음과 같다.

- **`.Action`에 `types:` 인자를 더한다.** 변수와 type을 따로 적어야 해서 둘이 어긋날 수 있다.
- **변수 이름마다 type을 등록하는 전역 표를 둔다.** 같은 이름이 action마다 다른 type일 수 있어 맞지 않다(PDDL에서 type은 action의 parameter에 붙는다).
- **`Var`에 type을 붙인다(채택).** 변수를 만드는 곳에서 type이 정해지고, C# 지역 변수라 오타는 컴파일 오류가 된다.

계층을 등록하는 방법도 검토했다. type을 하나씩 나열해 등록하면 problem에만 나오는 하위 type을 빠뜨려도 domain은 알 수 없다. 예를 들어 domain은 `place`만 쓰고 `room`은 problem의 객체에만 쓰면, `(:- (place ?x) (room ?x))`가 빠져도 오류 없이 "no plan"이 된다. 변수에 쓰인 type을 따라 자동으로 등록하는 방법도 같은 이유로 `room`을 보지 못한다. 그래서 type을 계층 객체 하나로만 만들고, 그 계층을 통째로 등록한다(채택).

type을 action에만 적용하는 안도 검토했다. SHOP3 텍스트의 `:operator`와 `:method`에는 type 문법이 없기 때문이다. 하지만 그렇게 하면 같은 변수를 operator나 method head에 썼을 때 type이 조용히 무시되거나, 오류로 막아야 한다. 대신 type을 "그 자리의 조건 맨 앞에 넣는 type atom"으로 바꾸면 모든 자리에 같은 규칙을 쓸 수 있다. 바뀐 결과는 텍스트로도 그대로 쓸 수 있으므로(pre에 `(truck ?v)`를 적으면 된다) 텍스트와의 일치도 유지된다. `Forall`/`Exists`는 텍스트에서도 이미 `(forall (?p - package) …)`를 bound `(package ?p)`로 바꾼다(`PddlAction.cs:139-152`).

자리에 따라 type atom의 역할은 다르다. action에서는 grounding이 parameter 값을 사실에서 만들어 내므로 **생성기**다. operator와 method에서는 task가 head 변수를 이미 묶어 오므로 대개 **검사**다. 그 type이 아닌 값이면 그 operator나 method는 적용할 수 없고, planner는 다음 method나 branch를 시도한다. type이 없는 변수는 지금처럼 아무 값이나 받는다.

## Constraint

### type 계층 객체

- type은 계층 객체 `TypeHierarchy`를 통해서만 만든다: `types.Type(name)` 또는 `types.Type(name, parent: 상위type)`. 결과는 빌더 층의 C# 값(`TypeSpec`)이고, 자기를 만든 계층에 속한다. 엔진에 넘기지 않는다(ADR-012).
- 계층 밖에서 type을 만드는 방법은 두지 않는다. 그래서 type을 하나씩 등록하다가 빠뜨리는 실수가 생기지 않는다.
- `parent`를 생략한 type은 PDDL의 `object` 바로 아래다. `Type("object")`는 만들지 않는다. 이 이름을 주면 `ArgumentException`을 던진다. 대신 `parent`를 생략한다.
- type은 상위 type을 하나만 가진다. 상위 type은 같은 계층에서 먼저 만든 type이어야 한다. 다른 계층의 type을 `parent`로 주면 `ArgumentException`을 던진다. 상위 type을 먼저 만들어야 하므로 순환이 생기지 않는다. PDDL `either`(여러 type 중 하나)는 지원하지 않는다(ADR-023과 같다).
- 한 계층 안에서 type 이름은 겹칠 수 없다. 겹치면 `ArgumentException`을 던진다. type 이름은 symbol 규칙을 따른다(`?`나 `:`로 시작할 수 없음).

### domain에 계층 등록

- `DomainBuilder.Types(TypeHierarchy types)`로 계층 **전체**를 등록한다. 빌더는 계층의 모든 type을 텍스트와 같은 `(:types …)` 항목 하나로 만들어 domain에 넣는다. 상위 type이 있는 type은 만든 순서대로 `name - parent`로 적고, 상위 type이 없는 type은 그 뒤에 이름만 적는다. axiom 생성과 위치(항목 목록 맨 뒤로 옮김)는 파서가 텍스트와 똑같이 처리한다(`DomainParser.cs:36-42`, `PddlAction.TypeAxioms`). 빌더가 axiom을 직접 만들지 않는다.
- `Types`는 domain에 한 번만 부른다. 두 번 부르면 `ArgumentException`을 던진다.
- 변수에 붙은 type은 모두 `Types`로 등록한 계층에 속해야 한다. `Types`를 부르지 않았거나 다른 계층의 type이면 `Build()`가 그 변수, type, 항목을 밝혀 `ArgumentException`을 던진다.

### type이 붙은 변수

- `Dsl.Var(name, type)`은 type이 붙은 변수를 만든다. 엔진에 들어가는 SymExpr는 `Var(name)`과 같은 symbol `?NAME`이다. type 정보는 빌더 층(`Term`, `TaskExpr`의 내부 값)에만 있다. `Task(...)`는 인자들의 type을 모아 `TaskExpr`에 담는다.
- `Term`과 `TaskExpr`의 같음은 `Sexpr`만으로 정한다. `Var("x") == Var("x", room)`은 참이다. 둘 다 엔진에는 같은 `?X`이고, type은 빌더가 붙인 주석이기 때문이다.
- type이 붙은 변수가 **변수를 묶는 자리**에 나오면, 빌더는 그 자리의 조건 **맨 앞**에 `(type ?v)`를 넣는다. 변수가 여럿이면 나온 순서대로 넣는다. type이 없는 변수에는 아무것도 넣지 않는다.

  | 자리 | type atom을 넣는 곳 | 역할 |
  |---|---|---|
  | `.Action` head | `pre:` 맨 앞. 텍스트 `:parameters`와 같은 위치와 순서(`PddlAction.cs:77-85`) | 생성기(grounding) |
  | `.Operator` head | `pre:` 맨 앞 | 검사 |
  | `.Method` head | **모든** branch의 precondition 맨 앞 | 검사. task가 묶지 않은 head 변수라면 생성기 |
  | `Forall`, `Exists`, `ForallEffect`의 변수 목록 | bounds 맨 앞. 텍스트 `(forall (?p - package) …)`와 같은 결과(`PddlAction.cs:139-152`) | 범위 제한 |

- precondition이 `(:first …)`나 `(:sort-by …)`처럼 감싸인 형태면, 감싸인 조건 목록의 맨 앞에 넣는다. 감싸는 형태는 그대로 둔다.
- `.Operator`와 `.Method`에서 type이 맞지 않는 값이 들어오면 오류를 내지 않는다. 그 operator나 그 method의 모든 branch를 적용할 수 없을 뿐이고, planner는 다음 method나 branch를 시도한다. Lisp 원본의 PDDL action은 type을 `enforce`로 검사해 오류를 낸다. 이 차이는 ADR-023의 action 차이와 같은 성격이다.
- head에 같은 변수가 두 번 나오면 기존 규칙대로 오류다. type atom은 한 번만 넣는다.
- 작성자가 조건에 같은 type atom을 또 적어도 오류로 보지 않는다. 빌더가 넣은 atom이 앞에 온다.
- 그 밖의 자리(precondition의 `Fact`, effect, method의 subtask)에서는 보통 변수로 쓰인다. 같은 지역 변수를 action, operator, method와 조건에 함께 쓸 수 있다.

### 객체의 type

- type 계층은 domain의 고정된 정보다. problem은 계층을 등록하지 않는다. `ProblemBuilder`에 `Types` 메서드를 두지 않는다. problem은 객체의 type이 가진 계층(`TypeSpec.Hierarchy`)을 쓴다.
- `ProblemBuilder.Objects(params (Term Obj, TypeSpec Type)[] objects)`는 객체마다 사실 `(type obj)`를 더한다. `Facts(Fact(type, obj))`와 같은 결과이고, 부른 순서대로 사실 목록에 붙는다. 사실의 순서는 후보 순서를 정하므로, 순서를 바꾸지 않는다.
- type이 정의되지 않은 객체는 **등록하는 순간** 오류다. `Objects`는 부를 때 바로 검사하고, 다음 경우 그 객체와 type을 밝혀 `ArgumentException`을 던진다. `Build()`까지 미루지 않는다.
  - type이 `null`이다.
  - type이 그 problem에 먼저 등록한 객체들의 type과 다른 계층에 속한다. 한 problem의 객체는 모두 한 계층의 type을 쓴다. 첫 객체의 계층이 기준이고, 실패한 호출은 기준을 정하지 않는다.
  - "정의되지 않은 type"은 따로 검사할 것이 없다. `TypeSpec`은 `TypeHierarchy.Type`으로만 만들어지므로, 모든 type은 어떤 계층에 정의되어 있다.
- 같은 객체를 `Objects`로 두 번 등록하면 `ArgumentException`을 던진다. 객체 하나는 type 하나다.
- domain의 계층과 problem 객체의 type이 속한 계층이 다른 경우는 이 ADR에서 검사하지 않는다(problem은 domain을 이름으로만 안다). domain과 problem을 같은 `TypeHierarchy`의 type으로 만든다.
- 가장 아래 type만 적는다. 상위 type은 axiom이 증명한다. `(:objects t1 - truck)`을 `(truck t1)`로 바꾸는 Lisp 원본 PDDL 로더와 같다(`pddl.lisp:1149`).

### 일치 보장

- 빌더로 만든 domain은 같은 내용의 `.lisp` 텍스트와 같은 `Domain`이 되어야 한다. action은 `:types`와 `:action :parameters (?v - t …)`로, operator와 method는 type atom을 precondition 맨 앞에 직접 적은 텍스트로 비교한다. precondition, axiom 목록과 순서가 같아야 한다. 이것을 테스트로 고정한다.
- JSON 도메인 언어(ADR-008)는 이 ADR의 범위가 아니다. JSON에는 아직 `:action`과 `:types`가 없다.

## Code references

- `src/Shop3/Building/Dsl.cs` — `Term`(:22), `TaskExpr`(:47), `Var`(:182), `Task`(:384), `Forall`/`Exists`(:229, :233), `ForallEffect`(:444). `Var(name, type)`를 더하고 `Term`/`TaskExpr`의 같음을 정의할 곳
- `src/Shop3/Building/` — `TypeHierarchy`, `TypeSpec`을 새로 둘 곳
- `src/Shop3/Building/DomainBuilder.cs` — `Action`(:98), `Operator`(:76): head의 type을 `pre:` 앞에 넣는 곳. `Method`(:119), `AddMethod`: 모든 branch의 precondition 앞에 넣는 곳. `Types`를 더하고 `Build()`(:191)에서 계층 소속을 검사할 곳
- `src/Shop3/Building/ProblemBuilder.cs` — `Facts`(:35) 옆에 `Objects`, `ObjectsOf`를 더할 곳
- `src/Shop3/Parsing/PddlAction.cs` — 텍스트 경로의 기준: `Translate`(:77-85), `TypeAtom`(:136), `TypeAxioms`(:405)
- `src/Shop3/Parsing/DomainParser.cs:36-42`, `:109` — `:types` 항목을 맨 뒤로 옮기고 axiom으로 펼치는 곳
- `samples/GettingStarted/Examples/HybridClassicalExample.cs` — 이 문법으로 다시 쓸 예제
- Lisp 원본: `../shop3/pddl/pddl.lisp` — `parse-domain-item :types`(:431-438), action parameter type(:483-495), problem `:objects`(:1149)

예시(초안):

```csharp
var types = new TypeHierarchy();
var place = types.Type("place");
var room = types.Type("room", parent: place);
var hallway = types.Type("hallway", parent: place);
var robotT = types.Type("robot");

var robot = Var("robot", robotT);
var from = Var("from", place);
var to = Var("to", place);

new DomainBuilder("hybrid-courier")
    .Types(types)                            // → (:types room - place hallway - place place robot)
    .Action(
        head: Task("!move", robot, from, to), // → pre 앞에 (robot ?robot) (place ?from) (place ?to)
        pre: And(
            Fact("at", robot, from),
            Fact("connected", from, to)),
        delete: [Fact("at", robot, from)],
        add: [Fact("at", robot, to)]);

new ProblemBuilder("deliver", "hybrid-courier")
    .Objects(("r1", robotT), ("room1", room), ("hall1", hallway))  // → (robot r1) (room room1) (hallway hall1)
    .Facts(Fact("at", "r1", "hall1"));
```

## Consequences

- 텍스트와 빌더가 같은 방식으로 type을 적는다. 빌더 domain을 `.lisp`로 옮기거나 그 반대로 옮기기 쉽다.
- type atom이 항상 precondition 맨 앞에 와서, grounding이 후보를 줄이는 순서가 작성자 실수로 나빠지지 않는다.
- type 이름의 오타는 C# 지역 변수라 컴파일 오류가 된다. 계층에 없는 type은 `Build()`에서, type이 없는 객체, 한 problem 안에서 계층이 섞인 객체는 `Objects`를 부르는 순간 오류로 드러난다. 하위 type의 axiom이 빠져 조용히 "no plan"이 되는 경우가 없다.
- 엔진, Grounder, 탐색은 바뀌지 않는다. 같은 atom을 직접 적은 domain과 grounding 결과, 계획이 같다. 성능 이득은 없다.
- operator와 method에 type을 붙이면 domain이 바뀐다. 전에는 성공하던 호출이 type이 맞지 않으면 backtrack이 되어, 기존 domain의 계획이 달라질 수 있다. 의도된 결과다. 추가되는 검사는 대개 변수 없는 atom이라 MixedState의 집합 조회 한 번이다.
- 같은 지역 변수를 action, operator, method에 함께 쓸 수 있고, type이 조용히 무시되는 자리가 없다.
- `Term`과 `TaskExpr`에 빌더 전용 내부 값이 생긴다. 같음은 `Sexpr`만으로 비교하므로 기존 비교 결과는 바뀌지 않는다. 대신 출력이 같은 두 값이 type은 다를 수 있다.
- type 계층은 domain에만 등록한다. problem은 같은 계층을 다시 건네지 않고 객체의 type에서 얻는다. domain과 problem이 서로 다른 `TypeHierarchy`의 type을 쓰면 검사되지 않는다. 계층을 일부러 둘 만들어야 생기는 경우라 범위에서 뺐다.
- 기존 방식(조건에 type atom을 직접 적고 `.Axiom`으로 계층을 적는 것)도 계속 동작한다. 새 문법은 선택 사항이다.
- type 정보는 atom으로 바뀐 뒤에도 빌더 쪽에서 읽을 수 있게 남긴다. `TypeHierarchy`는 type 목록과 상위·하위 관계를, `ProblemBuilder`는 type별 객체 목록을 돌려준다. 나중에 task를 정의할 때 type으로 후보 값을 고르는 기능의 바탕이다. 그 기능 자체는 이 ADR에 없고, 별도 ADR로 정한다.
