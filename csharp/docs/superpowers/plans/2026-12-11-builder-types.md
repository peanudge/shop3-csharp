# 빌더 type 계층 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** C# 빌더에서 type 계층을 선언하고 변수에 type을 붙이면, 변수를 묶는 자리마다 type atom이 조건 맨 앞에 들어가게 한다(ADR-026).

**Architecture:** 모든 변경은 빌더 층(`src/Shop3/Building/`)에 있다. type은 빌더가 SymExpr(`(type ?v)` atom, `(:types …)` 항목)로 바꿔 넘기므로 파서·엔진·Grounder는 바뀌지 않는다. type 정보는 `Term`/`TaskExpr`의 내부 값과 수량자 form에 대한 약한 참조 표로 빌더 안에서만 이동한다.

**Tech Stack:** C# / .NET 10, xUnit. 명령은 `csharp/`에서 실행한다.

**Spec:** `docs/superpowers/specs/2026-12-11-builder-types-design.md`, 규칙의 기준은 `docs/adr/ADR-026-builder-types.md`.

## Global Constraints

- 파서, 엔진(`Proving`, `Unification`, `State`, `Planning`), `Shop3.Hybrid`는 고치지 않는다(ADR-012, ADR-025). 예외: Task 6의 예제·문서.
- 빌더 DSL로 operator·method·action을 정의하는 코드(테스트, 예제)는 인자마다 이름(`head:`, `pre:`, `delete:`, `add:`, `precondition:`, `subtasks:`)을 붙이고 한 줄에 하나씩 쓴다(`CLAUDE.md`).
- type atom 위치: 조건 **맨 앞**, head(또는 수량자 변수 목록)에 나온 순서, 변수당 한 번.
- `(:types …)` 항목: 상위 type이 있는 type을 만든 순서대로 `name - parent`, 그 뒤 상위 type이 없는 type 이름. 계층이 비면 항목을 넣지 않는다.
- type 이름 `object`(대소문자 무관)는 거부한다. 오류는 모두 `ArgumentException`이며 메시지에 대상(type·변수·객체·항목 이름)과 이유를 밝힌다.
- 기존 테스트는 모두 통과해야 한다: `dotnet test tests/Shop3.Tests --filter "Category!=OracleLarge"`, `dotnet test tests/Shop3.Hybrid.Tests`.

## Review Focus

- method head에 type이 붙었는데 task가 다른 type의 상수로 불리는 경우: 그 method는 건너뛰고 다음 method가 쓰여야 한다(오류 아님). → Task 6 테스트 `TypedMethodHead_WrongType_FallsThroughToNextMethod`.
- 같은 typed 지역 변수를 action head와 operator head에 함께 쓰는 경우: 둘 다 type atom을 받는다. → Task 3 `SameTypedVar_InActionAndOperator_BothGetTypeAtom`.
- `:first`/`:sort-by`/`:random`으로 감싼 precondition에 typed head: 감싼 형태는 유지되고 안쪽 맨 앞에 들어간다. → Task 3 `WrappedPrecondition_TypeAtomGoesInside`.
- 3단계 이상 계층(조부모 type 변수, 손자 type 객체): axiom이 연쇄로 증명해 계획이 나와야 한다. → Task 6 `ThreeLevelHierarchy_GrandchildObject_SatisfiesGrandparentType`.
- `Objects`에 같은 객체 두 번, 숫자·변수·keyword 객체: 등록 순간 오류. → Task 5 `Objects_Duplicate_Throws`, `Objects_NonSymbol_Throws`.

---

### Task 1: `TypeHierarchy`와 `TypeSpec`

**Files:**
- Create: `src/Shop3/Building/TypeHierarchy.cs`
- Modify: `tests/Shop3.Tests/PublicApiTests.cs` (`HostType_IsPublic`에 두 타입 추가)
- Test: `tests/Shop3.Tests/Building/TypeHierarchyTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class TypeHierarchy { public TypeSpec Type(string name, TypeSpec? parent = null); public IReadOnlyList<TypeSpec> Types { get; } public IReadOnlyList<TypeSpec> SubtypesOf(TypeSpec type); public bool Contains(TypeSpec type); }`
  - `public sealed class TypeSpec { public string Name { get; } public TypeSpec? Parent { get; } public TypeHierarchy Hierarchy { get; } internal Symbol Symbol { get; } }` — 참조 비교(같음을 재정의하지 않는다). `Name`은 Lisp symbol 이름(대문자, 예 `"ROOM"`). `ToString()`은 `Name`.

- [ ] **Step 1: 실패하는 테스트 작성** — `TypeHierarchyTests`:
  - `Type_RecordsNameParentAndOrder`: `place`, `room(parent: place)`, `robot` → `Types`의 `Name` 순서 `["PLACE","ROOM","ROBOT"]`, `room.Parent == place`, `robot.Parent == null`, `room.Hierarchy == types`.
  - `SubtypesOf_IsTransitive_InCreationOrder`: `place` ← `room` ← `lab`, `place` ← `hallway` → `SubtypesOf(place)`가 `[room, lab, hallway]`(만든 순서), `SubtypesOf(lab)`는 비어 있음.
  - `Type_Object_Throws` (`"object"`, `"OBJECT"` 둘 다), `Type_DuplicateName_Throws`, `Type_ParentFromOtherHierarchy_Throws`, `Type_BadSymbolName_Throws` (`"?x"`, `":k"`, `"a b"`).
  - `Contains_FalseForOtherHierarchy`.
- [ ] **Step 2: 실행해서 실패 확인** — `dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~TypeHierarchyTests"` → 컴파일 오류(`TypeHierarchy` 없음).
- [ ] **Step 3: 구현** — 이름 검사는 `Dsl.ToSymbol(name, "type name")`을 쓰고, keyword·NIL·`OBJECT`를 거부한다. `PublicApiTests.HostType_IsPublic`에 `typeof(TypeHierarchy)`, `typeof(TypeSpec)` 추가.
- [ ] **Step 4: 통과 확인** — 같은 명령 + `--filter "FullyQualifiedName~PublicApiTests"` → PASS.
- [ ] **Step 5: 커밋** — `feat(building): add TypeHierarchy and TypeSpec (ADR-026)`

### Task 2: type이 붙은 `Var`, `Term`/`TaskExpr`의 같음

**Files:**
- Modify: `src/Shop3/Building/Dsl.cs` (`Term` :22, `TaskExpr` :47, `Var` :182 옆, `Task` :384)
- Test: `tests/Shop3.Tests/Building/TypedVarTests.cs`

**Interfaces:**
- Consumes: `TypeSpec` (Task 1)
- Produces:
  - `public static Term Var(string name, TypeSpec type)` — `type`이 null이면 `ArgumentNullException`.
  - `Term`: `internal TypeSpec? Type { get; init; }`, `Equals(Term)`/`GetHashCode`는 `Sexpr`만 본다.
  - `TaskExpr`: `internal IReadOnlyList<(Symbol Var, TypeSpec Type)> ParamTypes { get; init; }`(기본 빈 목록), 같음은 `Sexpr`만.
  - `Task(...)`는 type이 붙은 변수 인자를 나온 순서대로, 변수당 한 번 `ParamTypes`에 담는다. 같은 변수에 서로 다른 type이면 `ArgumentException`.

- [ ] **Step 1: 실패하는 테스트 작성** — `TypedVarTests`:
  - `TypedVar_SameSexprAsPlainVar`: `Prin1(Var("to", place).Sexpr) == "?TO"`.
  - `TypedVar_EqualsPlainVar`: `Assert.Equal(Var("x"), Var("x", room))`, 해시도 같음.
  - `Task_CollectsParamTypes_InOrder_Once`: `Task("!m", r, x, r)`(r: robot, x: 타입 없음) → `ParamTypes == [(?R, robot)]`.
  - `Task_SameVarTwoTypes_Throws`: `Task("!m", Var("x", room), Var("x", hallway))`.
  - `TaskExpr_EqualityIgnoresTypes`.
- [ ] **Step 2: 실패 확인** — `dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~TypedVarTests"` → 컴파일 오류.
- [ ] **Step 3: 구현** — record struct에 `Equals(T other)`와 `GetHashCode()`를 직접 선언한다(비교는 `EqualityComparer<object>.Default`).
- [ ] **Step 4: 통과 확인** — 같은 명령 + `--filter "FullyQualifiedName~Building"` 전체 PASS.
- [ ] **Step 5: 커밋** — `feat(building): typed Var; Term/TaskExpr equality by Sexpr (ADR-026)`

### Task 3: domain 쪽 — `Types`, head의 type atom, 계층 소속 검사

**Files:**
- Create: `src/Shop3/Building/TypeAtoms.cs` (internal 헬퍼)
- Modify: `src/Shop3/Building/DomainBuilder.cs` (`Operator` :76, `Action` :98, `AddMethod`, `Build` :191, 새 `Types`)
- Modify: `tests/Shop3.Tests/Building/BuilderTests.cs` (`DumpDomain`을 `internal static`으로)
- Test: `tests/Shop3.Tests/Building/DomainBuilderTypesTests.cs`

**Interfaces:**
- Consumes: Task 1, Task 2.
- Produces:
  - `public DomainBuilder Types(TypeHierarchy types)` — 두 번 부르면 `ArgumentException`.
  - `internal static class TypeAtoms { static object Prepend(object goalList, IReadOnlyList<(Symbol Var, TypeSpec Type)> typed); }` — Task 4가 쓴다.
  - `DomainBuilder` 안에 쓰인 type 기록(항목 설명과 함께)을 `Build()`가 검사한다. Task 4가 같은 기록에 수량자 type을 더한다.

`Prepend` 규칙(목록이 비면 그대로):
- NIL → `(atoms…)`
- `(:first . goals)` → `(:first atoms… . goals)`
- `(:sort-by key goals)` / `(:sort-by key cmp goals)` → 마지막 요소 goals 앞에
- `(:random g)` → `(:random (and atoms… g))`
- 그 밖의 목록 → `(atoms… . list)`

- [ ] **Step 1: 실패하는 테스트 작성** — `DomainBuilderTypesTests`(계층: `place`, `room(place)`, `hallway(place)`, `robot`):
  - `Types_EmitsTypesItem_SameAsText`: `.Types(types)`만 있는 domain의 axiom 덤프가 `.lisp` `(:types room - place hallway - place place robot)` domain과 같다(`BuilderTests.DumpDomain`).
  - `Action_TypedHead_EqualsTextAction`: 빌더 `.Action(head: Task("!move", robot, from, to), pre: And(Fact("at", robot, from), Fact("connected", from, to)), …)`(robot: robot, from/to: place)과 텍스트 `(:action move :parameters (?robot - robot ?from ?to - place) …)`의 `DumpDomain`이 같다.
  - `Action_TypedHead_SatisfiesR2_WithoutOtherLookup`: 파라미터가 type atom에만 나와도 오류가 없다.
  - `Operator_TypedHead_PrependsTypeAtom`: precondition 덤프 `((ROBOT ?R) (AT ?R ?L))`.
  - `Method_TypedHead_PrependsToEveryBranch`: branch 두 개(하나는 precondition 없음) 모두 맨 앞에 `(PLACE ?L)`.
  - `SameTypedVar_InActionAndOperator_BothGetTypeAtom`.
  - `WrappedPrecondition_TypeAtomGoesInside`: `First(...)` → `(:FIRST (ROBOT ?R) …)`, `SortBy(...)` → 마지막 목록 맨 앞, `PickRandom(...)` → `(:RANDOM (AND (ROBOT ?R) …))`.
  - `Build_TypeNotInRegisteredHierarchy_Throws`, `Build_TypedVarWithoutTypes_Throws`(메시지에 변수와 type 이름), `Types_CalledTwice_Throws`.
  - `UntypedVars_Unchanged`: type 없는 기존 domain의 덤프가 변경 전과 같다(`DeliveryDomain.Build()`가 parsed와 계속 같음).
- [ ] **Step 2: 실패 확인** — `dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~DomainBuilderTypesTests"` → 컴파일 오류.
- [ ] **Step 3: 구현** — `Action`은 `Prepend`를 R1/R2/R3a 검사(`PddlAction.CheckActionRules`) **전에** 적용한다. `Types`는 위 Global Constraints의 형식으로 `(:types …)` 항목을 `items`에 넣는다(파서가 맨 뒤로 옮긴다).
- [ ] **Step 4: 통과 확인** — `dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Building"` PASS.
- [ ] **Step 5: 커밋** — `feat(building): Types and head type atoms for action/operator/method (ADR-026)`

### Task 4: 수량자 변수의 type

**Files:**
- Modify: `src/Shop3/Building/Dsl.cs` (`Forall` :229, `Exists` :233, `ForallEffect` :444), `src/Shop3/Building/DomainBuilder.cs` (`Build`)
- Test: `tests/Shop3.Tests/Building/DomainBuilderTypesTests.cs`(이어서)

**Interfaces:**
- Consumes: `TypeAtoms.Prepend` (Task 3), `Term.Type` (Task 2).
- Produces: `internal static ConditionalWeakTable<Cons, TypeSpec[]> QuantifierTypes`(Dsl 안) — 만든 수량자 form을 키로 쓰인 type을 기록한다. `Build()`는 `NameLambdas`로 복사하기 **전의** `items`를 훑어 이 표의 type도 계층 소속을 검사한다.

- [ ] **Step 1: 실패하는 테스트 작성**:
  - `Forall_TypedVar_PrependsToBounds`: `Forall([Var("p", package)], And(Fact("in", p, t)), …)` → bounds `((PACKAGE ?P) (IN ?P ?T))`.
  - `ForallEffect_TypedVar_EqualsTextForall`: 텍스트 `(forall (?p - package) (at ?p ?l))` effect를 가진 action과 덤프가 같다.
  - `Exists_TypedVar_PrependsToBounds`.
  - `Build_QuantifierTypeNotInHierarchy_Throws`.
- [ ] **Step 2: 실패 확인** — 같은 필터로 FAIL.
- [ ] **Step 3: 구현.**
- [ ] **Step 4: 통과 확인** — `--filter "FullyQualifiedName~Building"` PASS.
- [ ] **Step 5: 커밋** — `feat(building): typed quantifier variables (ADR-026)`

### Task 5: problem 쪽 — `Types`, `Objects`, `ObjectsOf`

**Files:**
- Modify: `src/Shop3/Building/ProblemBuilder.cs` (`Facts` :35 옆)
- Test: `tests/Shop3.Tests/Building/ProblemBuilderTypesTests.cs`

**Interfaces:**
- Consumes: Task 1.
- Produces:
  - `public ProblemBuilder Types(TypeHierarchy types)` — 두 번이면 `ArgumentException`.
  - `public ProblemBuilder Objects(params (Term Obj, TypeSpec Type)[] objects)` — 객체마다 사실 `(type obj)`를 `Facts`와 같은 목록에 등록 순서대로 붙인다.
  - `public IReadOnlyList<Term> ObjectsOf(TypeSpec type)` — 그 type과 하위 type의 객체, 등록 순서.

- [ ] **Step 1: 실패하는 테스트 작성**:
  - `Objects_AddsTypeFacts_InCallOrder`: `.Facts(Fact("at","r1","hall1")).Objects(("r1", robot), ("room1", room))` → `Problem.State` 덤프 `((AT R1 HALL1) (ROBOT R1) (ROOM ROOM1))`.
  - `Objects_BeforeTypes_Throws`, `Objects_NullType_Throws`, `Objects_TypeFromOtherHierarchy_Throws` — 모두 `Objects` 호출 시점(Build 전)에 던진다.
  - `Objects_Duplicate_Throws`(두 번째 호출에서), `Objects_NonSymbol_Throws`(`5`, `Var("x")`, `":k"`).
  - `ObjectsOf_IncludesSubtypes_InRegistrationOrder`: `ObjectsOf(place)`가 `[room1, hall1, room2]`.
  - `Types_CalledTwice_Throws`.
- [ ] **Step 2: 실패 확인** — `dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~ProblemBuilderTypesTests"` → 컴파일 오류.
- [ ] **Step 3: 구현.**
- [ ] **Step 4: 통과 확인** — `--filter "FullyQualifiedName~Building"` PASS.
- [ ] **Step 5: 커밋** — `feat(building): ProblemBuilder Types/Objects/ObjectsOf (ADR-026)`

### Task 6: 계획 동작, 예제 재작성, 문서

**Files:**
- Test: `tests/Shop3.Tests/Building/TypedPlanningTests.cs`
- Modify: `samples/GettingStarted/Examples/HybridClassicalExample.cs`
- Test: `tests/Shop3.Hybrid.Tests/HybridClassicalExampleTests.cs` (grounding 수 테스트 추가)
- Modify: `docs/hybrid.md` (빌더로 type을 적는 방법), `docs/getting-started/` 중 빌더 type을 언급하는 곳이 있으면 그곳

**Interfaces:**
- Consumes: Task 1–5 전부.

- [ ] **Step 1: 실패하는 테스트 작성**:
  - `TypedMethodHead_WrongType_FallsThroughToNextMethod`: method A `(deliver ?p)`(p: package) → `!a`, method B `(deliver ?x)`(type 없음) → `!b`. 문제 `(deliver box9)`, `box9`는 package 아님 → 계획 `(!B BOX9)`. `p1`(package)이면 `(!A P1)`.
  - `TypedOperatorHead_WrongType_NoPlan_NotError`.
  - `ThreeLevelHierarchy_GrandchildObject_SatisfiesGrandparentType`: `place` ← `room` ← `lab`, operator head `(!enter ?l)`(l: place), 객체 `lab1: lab` → 계획 `(!ENTER LAB1)`.
  - Hybrid: `ClassicalExample_GroundActionCounts_Unchanged`: `(2,4)`에서 `!MOVE` 10, `!PICK` 8, `!DROP` 8(Grounder 직접 호출, `GrounderTests`의 헬퍼 방식).
- [ ] **Step 2: 실패 확인** — 앞의 셋은 Task 1–5가 끝났다면 바로 통과할 수 있다. 통과하면 그대로 두고(회귀 테스트), grounding 수 테스트는 예제 재작성 전에 먼저 통과하는지 확인한다(기준값 고정).
- [ ] **Step 3: 예제 재작성** — `HybridClassicalExample`을 `TypeHierarchy`(`place`, `room(place)`, `hallway(place)`, `robot`, `package`), typed `Var`, `.Types`, `ProblemBuilder.Types/Objects`로 바꾼다. `.Axiom`으로 적던 계층과 `pre:`의 type `Fact`는 지운다. 머리말 주석의 설명도 새 문법에 맞춘다. `docs/hybrid.md`에 빌더 문법 예를 더한다.
- [ ] **Step 4: 통과 확인** — `dotnet test tests/Shop3.Tests --filter "Category!=OracleLarge"`와 `dotnet test tests/Shop3.Hybrid.Tests` 전체 PASS(`HybridClassicalExampleTests`는 목표 달성만 본다), grounding 수 테스트 PASS. `dotnet run -c Release --project samples/GettingStarted`를 돌려 classical 출력의 단계 수를 확인한다. type atom이 precondition 앞으로 옮겨져 ground action 순서가 바뀌면 GBFS가 고르는 계획과 단계 수(지금 14/36/88)가 달라질 수 있다. 달라지면 예제 머리말 주석과 `docs/evaluation/benchmark.md`의 해당 수치를 새 값으로 고치고, 보고에 바뀐 값을 적는다.
- [ ] **Step 5: 커밋** — `samples: rewrite classical example with builder types; docs (ADR-026)`
