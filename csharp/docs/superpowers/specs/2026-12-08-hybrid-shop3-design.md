# HybridShop3 — APL의 goal task를 SHOP3 위에 더한다 — 설계

- 날짜: 2026-12-08
- 상태: 승인됨 (2026-12-08)
- ADR: ADR-017(이 설계와 함께 작성)
- 근거: *Acting, Planning, and Learning*(Ghallab, Nau, Traverso) 5장 "HTN Representation and Planning" 강의 슬라이드(Nau, 2025-03-07, https://www.cs.umd.edu/~nau/apl/slides/chap5.pdf) 3·9·10·11·12·27쪽, 그 구현인 GTPyhop(https://github.com/dananau/GTPyhop)

## 목적

지금의 Shop3는 Lisp SHOP3처럼 task를 두 종류로 다룬다. primitive task는 operator를 적용하고, compound task는 method로 분해한다. 그래서 method가 예상하지 못한 상황이면 계획이 없다. 예: 고장 난 전등은 `!repair`를 해야 `!turn-on`할 수 있는데, method가 이를 모르는 경우.

HybridShop3는 APL 책의 total-order HTN(TOHTN)이 정의한 **세 번째 task 종류인 goal task `goal(g)`**를 더한다. 여기서 `g`는 고전 계획의 goal formula다. goal task는 "이 조건이 참인 상태로 만들어라"를 뜻한다. 플래너는 method가 있으면 method로, 없으면 action을 하나씩 직접 적용해서 목표에 다가간다.

이 프로젝트는 Lisp SHOP3를 토대로 확장하는 전략이다. 엔진(상태, 증명기, operator 적용, 깊이 우선 탐색, 되돌리기)은 Lisp 원본을 재현한 지금의 코드를 그대로 쓴다. 그 위에 APL의 goal task 규칙만 더한다.

## APL에서 가져오는 정의

| APL (5장) | HybridShop3에서 |
|---|---|
| task 세 종류: primitive, compound, **goal task `goal(g)`**, g는 임의의 고전 goal formula (3쪽) | goal task는 SymExpr `(:goal g)`. g는 SHOP3 precondition과 같은 논리식(`and`, `not`, `forall`, 공리 등) |
| method: (head, task, pre, subtasks). goal task에도 method를 쓴다 (7쪽 "We aren't doing classical planning, so we need a method") | **goal method**: head가 `(:goal <패턴>)`인 기존 SHOP3 method. 예: `(:method (:goal (on ?l)) ...)` |
| 계획 알고리즘, goal task: "apply method instance or action" (10쪽). 모든 후보를 시도하는 버전은 "apply all method instances and actions" (11쪽) | 후보 = goal method instance들 + 지금 적용 가능한 action instance들. 각 후보가 backtrack 지점 |
| 대부분 깊이 우선, 휴리스틱을 쓸 수 있지만 3장 휴리스틱은 수정이 필요 (11쪽) | 기존 깊이 우선 그대로. 휴리스틱은 **action 후보의 순서**만 정한다 |
| 탐색 방향: totally-ordered goal task는 down-then-forward(GDP, GoDeL) (12쪽) | SHOP3의 forward 분해에 그대로 들어맞는다 |
| GTPyhop: HTN + HGN, unigoal(원자 하나)·multigoal(원자들의 and). multigoal은 `m_split_multigoal` method로 unigoal들로 나눌 수 있다 | `g`는 원자 하나도, 논리식도 된다. **자동 분할은 하지 않는다**(아래 규칙 5) |

### 이 설계가 정한 것 (책·슬라이드가 명시하지 않은 부분)

슬라이드는 goal task를 처리하는 세부 규칙(이미 참일 때, 적용 후 goal task가 남는지, 어떤 action이 후보인지)을 그림으로만 보여 준다. 책 본문에서 확인하지 못했으므로 다음은 **이 설계의 결정**이다. GDP와 GTPyhop의 동작을 따랐다. 책 본문과 다르면 책을 따르도록 고친다.

1. **이미 참이면 끝:** 현재 상태가 `g`를 만족하면 goal task를 지우고 다음 task로 간다(GTPyhop과 같다).
2. **목표를 다시 건다:** method instance `m`을 적용하면 task 목록은 `⟨sub(m)…, (:goal g), t2…⟩`가 된다. action `a`를 적용하면 `⟨a, (:goal g), t2…⟩`가 된다. 즉 goal task는 **목표가 참이 될 때까지 남는다**. method가 목표를 다 이루지 못해도 그 뒤에 action으로 채울 수 있다. 이것이 hybrid의 핵심이다.
3. **후보 순서:** goal method instance가 먼저다(도메인에 정의한 순서, SHOP3와 같다). 그다음이 action instance다(휴리스틱 순서).
4. **action 후보는 적용 가능한 모든 action instance다.** "목표의 원자를 직접 만드는 action만"(relevance)으로 좁히면, 고장 난 전등의 `!repair`처럼 **목표에 간접으로만 기여하는 action**을 놓친다. 그래서 좁히지 않는다. 대신 휴리스틱으로 순서를 정하고, 아래의 고리 검사와 깊이 상한으로 탐색을 막는다.
5. **`and` 목표를 자동으로 나누지 않는다 (사용자 결정).** goal task `(:goal g)`는 g 전체로 다룬다. goal method는 head가 g 전체와 unify될 때만 쓰이고, action 후보와 휴리스틱도 g 전체를 기준으로 판단한다. 고전 계획이 conjunctive goal을 하나의 목표로 다루는 것과 같다.
   - 이유: 원자별로 나누면 뒤의 목표를 이루다 앞의 목표가 깨지는 **목표 간섭**(예: Sussman anomaly)이 생긴다. 간섭을 아는 것은 도메인 지식이므로 사용자가 goal task를 설계한다.
   - 사용자의 선택지: 독립적인 목표는 problem이나 method의 subtasks에서 `(:goal (on lamp1)) (:goal (on lamp2))`처럼 처음부터 나눠 쓴다. 간섭이 있는 목표는 `and` 전체를 head로 하는 goal method에 이루는 순서를 담는다.

## 결정 (사용자 승인)

- 브랜치: `origin/master`(PR #8 merge 이후 `d96e13e`)에서 딴 `feat/hybrid-shop3`. worktree는 `/Users/sonjiho/Workspace/shop3-hybrid`. 구현은 sub-agent가 한다.
- **별도 프로젝트 `src/Shop3.Hybrid` + 코어에 작은 확장 지점 하나.**
- hybrid는 **기본으로 꺼져 있다.** 켜지 않으면 동작이 기존 Shop3와 완전히 같다.
- **기존 코드 변경은 최소화한다.**
- 설계는 Lisp SHOP3를 토대로 확장하고, APL 책의 정의를 따른다.

## 목표 / 비목표 / 실패 조건

- 목표
  - goal task `(:goal g)`를 problem과 method의 subtasks에 쓸 수 있다.
  - goal method(head가 `(:goal 패턴)`인 method)를 기존 `DomainBuilder.Method`와 `.lisp` `:method`로 정의할 수 있다. 새 DSL은 `Goal(cond)` 하나다.
  - method가 없거나 실패하면 action을 직접 적용해 목표에 도달한다. 위의 규칙 1~4를 따른다.
  - 기존 시간 제한, 취소, `Which`, `OptimizeCost`, plan tree가 그대로 동작한다.
- 비목표 (이번 범위 밖)
  - `and` 목표의 자동 분할(GTPyhop `m_split_multigoal`)과 이룬 목표의 보호(protection). 사용자가 goal task를 설계한다(규칙 5).
  - 3장 휴리스틱(h_add, h_FF)과 landmark(GoDeL). 이번에는 goal-count 하나와 "정의 순서"만 지원한다. 휴리스틱을 갈아 끼울 수 있게만 만든다.
  - JSON 입력에서 goal task를 쓰는 것, CLI 옵션.
  - partially-ordered goal task의 특별 처리. `:unordered` 안의 goal task는 SHOP3의 기존 순서 규칙대로 다른 task와 같이 다룬다.
  - goal task를 위한 Lisp 원본 비교(원본에 없는 기능이다).
- 실패 조건 (동작해도 실패로 본다)
  - hybrid를 켜지 않은 실행의 결과가 기존과 하나라도 다르다. 기존 테스트(Shop3.Tests, Scenarios, OracleTests)가 하나라도 바뀐다.
  - hybrid 로직이 확장 지점 밖에서 `src/Shop3`에 들어간다.
  - 동시 실행 보장(ADR-007)이나 상태 규칙(ADR-010)을 깬다.

## 접근법

| 안 | 내용 | 판단 |
|---|---|---|
| **A (채택)** | 별도 프로젝트 `Shop3.Hybrid` + 코어 확장 지점 하나 + `InternalsVisibleTo("Shop3.Hybrid")` | 사용자 선택. 코어 변경 최소, 경계가 프로젝트 단위 |
| B | 같은 어셈블리의 `Shop3/Hybrid/` 폴더 | 경계가 폴더뿐이라 모듈화에 약함 |
| C | 엔진 타입을 public으로 열고 완전 분리 | 코어 변경과 공개 API 부담이 큼 |

goal task를 푸는 방식도 두 가지를 비교했다.

| 방식 | 내용 | 판단 |
|---|---|---|
| **APL TOHTN (채택)** | goal task를 같은 깊이 우선 탐색 안에서 method나 action **한 단계씩** 정제하고, 목표가 참이 될 때까지 다시 건다 | 책의 정의 그대로다. 상태는 기존 trail(ADR-010)로 되돌리므로 상태 복사가 없고, ADR-010을 바꿀 필요가 없다 |
| 안쪽 BFS 스파이크 | method가 없으면 상태를 복사해 별도의 너비 우선 탐색으로 operator 열을 통째로 찾는다 | worktree 스파이크로 동작은 확인했다. 그러나 책의 알고리즘과 다르고, ADR-010을 대체하는 ADR이 필요하다. 쓸모없는 단계가 붙은 대안을 거르는 문제도 있다 |

APL 방식은 깊이 우선이라 찾은 계획이 최단이 아닐 수 있다. 그 대신 휴리스틱 순서와 고리 검사를 둔다. 최단이 필요한 곳은 goal method로 방법을 정해 주는 것이 HTN의 원칙이다(5장 2쪽: "Experienced human: small number of recipes").

## 구조

```text
src/Shop3/                                   (코어: 변경 최소)
  Planning/TaskReducer.cs           (new)    확장 지점: internal 인터페이스와 레코드
  Planning/PlanOptions.cs                    internal TaskReducer 속성 1개
  Planning/Planner.cs                        SeekPlansNonprimitive에 분기 1개 + 분해 적용 helper
  Shop3.csproj                               InternalsVisibleTo("Shop3.Hybrid")
src/Shop3.Hybrid/                    (new)
  HybridShop3Library.cs                      진입점
  HybridOptions.cs                           켜기/끄기, 휴리스틱, 상한, goal task 이름
  Building/HybridDsl.cs                      Goal(Cond) → TaskExpr (:goal g)
  Goals/GoalTaskReducer.cs                   확장 지점 구현: 규칙 1~4
  Goals/ActionCandidates.cs                  적용 가능한 ground action instance 나열
  Goals/GoalPursuit.cs                       goal task 하나를 쫓는 동안의 경로(고리 검사, 깊이)
  Heuristics/IActionOrdering.cs              action 후보 순서의 교체 지점
  Heuristics/DefinitionOrder.cs, GoalCount.cs
tests/Shop3.Hybrid.Tests/            (new)
docs/hybrid.md                       (new)   사용법 (APL 용어로)
docs/adr/ADR-017-hybrid-goal-tasks.md (new)
Shop3.slnx                                   새 프로젝트 2개 등록
```

`Shop3.Hybrid`는 `Shop3`를 참조한다. 코어는 `Shop3.Hybrid`를 모른다.

## 코어 확장 지점

```csharp
// src/Shop3/Planning/TaskReducer.cs — internal
internal interface ITaskReducer
{
    /// 이 task 이름을 확장이 맡는가. false면 Planner는 기존 경로를 그대로 탄다.
    bool Claims(Symbol taskName);

    /// 맡은 task의 정제 후보를 순서대로, 지연 열거로 낸다. 각 후보는 기존 method 분해 결과와 같은
    /// 정규화된 task net이다. 예: (:ordered (:task !repair lamp2) (:task :goal (on lamp2))).
    IEnumerable<TaskReductionCandidate> Reduce(TaskReductionContext context);
}

internal sealed record TaskReductionCandidate(Symbol Label, object Reduction, Substitution? Unifier);

internal sealed record TaskReductionContext(
    Domain Domain, TheoremProver Prover, MixedState State,
    object Task, object TaskBody, Substitution? InUnifier,
    Action CheckLimits);
```

Planner 변경:

- `SeekPlansNonprimitive` 첫머리에서 `options.TaskReducer?.Claims(taskName) == true`이면 후보를 하나씩 받아 기존 분해 적용 코드(`RecordReduction` → `ReplaceTaskTopList`/`ReplaceTaskMainList` → `SeekPlans`)로 넘긴다. 다음 후보가 있을 수 있으므로 `moreTasksP`는 true로 두고, 후보마다 `Done`이면 멈춘다. 끝나면 열거자를 dispose한다(`foreach`).
- 기존 method 경로의 "분해 하나 적용" 부분을 private helper로 뽑아 두 경로가 함께 쓴다. 기존 경로의 동작(꼬리 호출, `moreTasksP`)은 바꾸지 않는다.
- `TaskReducer`가 null(기본)이면 새 코드는 실행되지 않는다.
- `PlanOptions`에 `internal ITaskReducer? TaskReducer { get; init; }`. 공개 API는 바뀌지 않는다.

**상태 규칙 (ADR-010 그대로):** reducer는 후보를 만들 때 action을 `OperatorApplication.Apply`로 시험 적용할 수 있다. 다음 상태의 키와 휴리스틱 값을 얻기 위해서다. 이때는 그 자리에서 `Tag()`를 받고 후보를 내기 **전에** `RetractTo`로 되돌린다. 후보를 낸 뒤의 실제 적용은 Planner의 기존 primitive 경로가 한다. reducer는 상태를 복사하거나 보관하지 않는다.

## goal task 처리 (GoalTaskReducer)

goal task `(:goal g)`를 만나면(task 이름이 키워드 `:GOAL`인 task):

1. `g`에 `InUnifier`를 적용한다. `FindSatisfiers(g, state, justOne: false)`의 **만족 binding마다** 후보 하나를 낸다. 분해는 빈 task net이고, unifier는 그 binding이며, label은 `GOAL-HOLDS`다. 이미 참이면 2~3번은 하지 않는다.
   - binding마다 후보를 내는 이유: 변수가 든 목표 `(:goal (on ?x))`에서 뒤의 task가 다른 `?x`를 필요로 하면 backtrack할 수 있어야 한다. SHOP3 method precondition이 모든 satisfier를 시도하는 것과 같다. *(구현 판단)*
2. **goal method 후보:** 도메인의 `:goal` method마다 `TaskReduction.ApplyMethod`를 부른다. 결과 분해의 끝에 `(:goal g)`를 붙여 낸다. label은 method의 branch label이다.
3. **action 후보:** `ActionCandidates`가 허용된 operator마다 head와 precondition을 함께 standardize한다. `FindSatisfiers(pre, state, justOne: false)`의 binding마다 head가 ground가 되면 action instance 하나다. head가 ground가 되지 않는 operator(precondition이 binding하지 않는 인자가 있음)는 건너뛴다. 각 instance를 시험 적용해 다음 상태의 키와 휴리스틱 값을 얻고 되돌린다.
   - **고리 검사:** 이 goal task를 쫓는 경로(`GoalPursuit`)에서 이미 지난 상태로 가는 action은 뺀다.
   - **깊이 상한:** 이 goal task를 위해 한 정제(goal method 적용 + action 적용)가 `MaxStepsPerGoal`개면 더 이상 후보를 내지 않는다.
   - 남은 후보를 `IActionOrdering` 순서로 정렬해 `(:ordered (:task <action>) (:task :goal g))`로 낸다. label은 `GOAL-ACTION`이다.
4. 후보마다 `context.CheckLimits()`를 부른다.

**종료 보장 (goal method 경로 포함)** *(구현 판단)*: 다시 건 `(:goal g)`에 들어올 때 현재 상태가 이 추적에서 이미 지난 상태면 후보를 하나도 내지 않는다(실패). 진전 없는 goal method(하위 task가 상태를 그대로 두거나 A→B→A로 돌림)도 이 규칙과 `MaxStepsPerGoal`로 끝난다. 상태 키는 들어올 때와 action 시험 적용 때 모두 기록한다.

**goal task를 쫓는 경로(GoalPursuit):** 다시 건 `(:goal g)`가 처음 goal task와 같은 추적을 이어받아야 고리 검사와 깊이 상한이 동작한다. 구현은 reducer 인스턴스가 실행 하나 동안 "지금 쫓는 goal task들의 스택"을 가진다. 원소는 (g, 지난 상태 키 집합, action 수)다.
- 후보를 낼 때 push한다. 그 후보의 하위 탐색이 돌아와 열거자가 다시 불리거나 dispose되면(`try/finally`) pop한다.
- **추적을 이어받는 것은 reducer가 다시 건 그 task뿐이다.** 그 밖의 `(:goal g)`는 g가 같아도 새 추적을 시작한다. 예: problem에 같은 goal task가 두 번 있는 경우, 뒤의 task가 목표를 깨서 다시 거는 경우, goal method의 subtask로 같은 g가 재귀하는 경우. *(구현 판단)*
- 다시 건 task를 알아보는 방식은 구현자가 정한다(예: 다시 건 task SymExpr의 참조 동일성, 또는 reducer가 만든 task 객체 집합). task net이나 plan tree에 보이는 모양은 `(:goal g)` 그대로여야 한다. 위 규칙(고리 검사, 깊이 상한, 이어받기 범위)은 테스트로 보장한다.

**휴리스틱 (`IActionOrdering`):**
- `DefinitionOrder`(기본): operator 정의 순서, 그 안에서는 증명기가 낸 순서. Lisp SHOP3처럼 "적힌 순서"다.
- `GoalCount`: 적용 후 만족되지 않은 `g`의 최상위 `and` 항이 적은 순서. 같으면 정의 순서.
- 같은 입력이면 항상 같은 순서다.

## goal task와 goal method 선언

```csharp
using static Shop3.Building.Dsl;
using static Shop3.Hybrid.Building.HybridDsl;

var domain = new DomainBuilder("lights")
    .Operator(
        head: Task("!turn-on", light),
        pre: Fact("off", light),
        delete: [Fact("off", light)],
        add: [Fact("on", light)])
    .Operator(
        head: Task("!repair", light),
        pre: Fact("broken", light),
        delete: [Fact("broken", light)],
        add: [Fact("off", light)])
    .Method(                                       // goal method (선택): 원자 하나짜리 목표용
        head: Goal(Fact("on", light)),
        precondition: Fact("off", light),
        subtasks: Task("!turn-on", light))
    .Build();

var problem = new ProblemBuilder("p", "lights")
    .Facts(Fact("off", "lamp1"), Fact("broken", "lamp2"))
    .Tasks(                                        // 독립적인 목표는 나눠 쓴다 (규칙 5)
        Goal(Fact("on", "lamp1")),
        Goal(Fact("on", "lamp2")))
    .Build();
```

- `HybridDsl.Goal(Cond g)`는 `new TaskExpr((:goal g))`를 돌려준다. 코어 DSL은 고치지 않는다.
- `.lisp`에서는 `(:method (:goal (on ?l)) ...)`, `(defproblem p lights (...) ((:goal (and (on lamp1) (on lamp2)))))`처럼 그대로 쓴다. 파서는 바뀌지 않는다.
- hybrid를 끈 상태에서 `:goal`은 보통의 compound task처럼 동작한다(Lisp 원본도 같다, 아래 "표기"). goal method만 있으면 보통 method로 동작하고, method가 없으면 기존처럼 "No method definition" 예외가 난다.

### 표기: 왜 `(:goal g)`인가 (사용자 결정)

- SHOP3는 task 종류를 **이름의 첫 글자**로 구분한다. `!`로 시작하면 primitive(`primitivep`, `shop3/decls.lisp:224`), `!!`로 시작하면 내부 operator(`internal-operator-p`, `shop3/planning-engine/task-reductions.lisp:467`), 그 밖은 compound다.
- APL의 goal task `goal(g)`에는 이름이 없다. task 자체가 목표 식이다. 그래서 이름 규칙(예: `@on`) 대신, SHOP3가 task network의 구조 표시에 쓰는 **키워드 표기**(`:ordered`, `:unordered`, `:immediate`, `:task`)를 따라 `(:goal g)`로 쓴다.
- 키워드는 사용자 task 이름과 겹치지 않으므로 예약어나 이름 옵션이 필요 없다.
- 파서는 바뀌지 않는다(2026-12-08 확인). C# 판은 `(:goal (on lamp1))`을 `(:task :goal (on lamp1))`로 정규화하고 `(:method (:goal (on ?l)) …)`를 받아들인다. 키워드는 primitive가 아니므로(`Symbol.IsPrimitive`) compound 경로로 가서 확장 지점에 닿는다. Lisp 원본(`scripts/lisp/plan.sh`)도 같은 파일을 읽어 `(!TURN-ON LAMP1)`을 낸다.
- 혼동 주의: Lisp의 PDDL 변환은 상태에 `(:goal <goal>)` **사실**을 넣는다(`shop3/pddl/pddl.lisp:1133`). 그것은 상태 원자이고 이 task와는 다른 자리라 충돌하지 않는다.

## 진입점과 옵션

```csharp
var hybrid = new HybridShop3Library(lib);   // 준비된 Shop3Library를 감싼다
var result = hybrid.FindPlans(problem,
    options: new PlanOptions { Which = Which.First },
    hybrid: new HybridOptions { Enabled = true, ActionOrdering = ActionOrdering.GoalCount });
```

| `HybridOptions` | 기본값 | 뜻 |
|---|---|---|
| `Enabled` | **false** | 끄면 `lib.FindPlans(problem, options)`와 같다 |
| `ActionOrdering` | `DefinitionOrder` | `GoalCount` 선택 가능 |
| `MaxStepsPerGoal` | 20 | goal task 하나를 위해 하는 정제(goal method + action) 수의 상한 |
| `Operators` | null(전부, `!!` 내부 operator 제외) | action 후보로 쓸 operator 이름 목록 |

- `Enabled == true`이면 `options with { TaskReducer = new GoalTaskReducer(hybridOptions) }`로 부른다. reducer는 호출마다 새로 만든다(ADR-007).
- `Operators`에 도메인에 없는 이름이 있으면 `ArgumentException`.

## plan tree

label `GOAL-HOLDS`, `GOAL-ACTION`, goal method의 branch label이 그대로 기록된다. APL의 refinement tree(9쪽: task → method instance → subtasks)와 같은 모양이다.

## 검증

- **회귀:** 기존 Shop3.Tests, Scenarios, OracleTests가 바뀌지 않고 모두 통과한다. 기존 테스트 파일은 고치지 않는다.
- **꺼짐 동일성:** goal method가 있는 도메인을 `Enabled = false`의 `HybridShop3Library`와 `Shop3Library`로 각각 돌려 계획 목록이 같다.
- **hybrid 시나리오** (기대값은 손으로 따지고, 계획이 목표를 만족하는지 상태를 다시 돌려 검사한다):
  1. method 없이 고장 난 전등 포함, `and` 목표 하나: `!repair`가 `!turn-on`보다 먼저 오고, 모든 전등이 켜진다.
  2. `GoalCount` 순서는 불필요한 `!turn-off`를 고르지 않는다.
  3. 이미 참: 빈 계획.
  4. goal method 우선: method의 action이 쓰인다.
  5. method가 목표를 일부만 이루면 action이 나머지를 채운다(규칙 2).
  6. 뒤의 task가 실패하면 다음 후보로 backtrack한다(plug-in → battery).
  7. 변수가 든 목표 `(:goal (on ?x))`: 이미 켜진 전등이 여럿이면 각각이 backtrack 후보다.
  8. 도달할 수 없는 목표: 계획 없음, 유한 시간에 끝남(고리 검사 + 상한).
  9. method 안에 goal task가 섞인 경우.
  10. 켜고 끄기를 반복하는 고리가 생기지 않는다.
  11. 진전 없는 goal method(상태를 바꾸지 않음, A→B→A)도 유한 시간에 끝난다.
  12. 원자용 goal method `(:goal (on ?l))`는 `(:goal (and (on lamp1) (on lamp2)))`에 쓰이지 않는다(분할 안 함). action으로 풀린다.
  13. 같은 g의 goal task가 둘(앞의 것을 뒤의 task가 깨고 다시 건 경우)이면 뒤의 것은 새 추적으로 시작한다.
- 추가: 시간 제한과 취소, 동시 호출(`ConcurrencyTests` 방식), `Operators` 제한, plan tree label, `OptimizeCost`와 함께 쓰기, `Which.All`이 유한하게 끝남.

## ADR-017 (함께 작성, APPROVED)

**HybridShop3: APL의 goal task를 별도 프로젝트로 더한다**

- goal task(`(:goal g)`)와 그 처리 규칙은 `src/Shop3.Hybrid`에만 둔다. 코어에는 `ITaskReducer` 확장 지점만 둔다.
- 처리 규칙은 APL 5장 TOHTN의 goal task를 따른다. `and` 목표는 자동 분할하지 않는다. 책이 명시하지 않은 부분(위 규칙 1~5)은 이 ADR의 결정이며, 책 본문과 다르면 책을 따르도록 고친다.
- hybrid는 기본으로 꺼 둔다. 꺼져 있으면 기존과 같은 결과를 낸다.
- hybrid 기능은 Lisp 원본 비교(ADR-001) 대상이 아니다. 기대값은 손으로 따진 값과 목표 만족 검사로 정한다. hybrid가 꺼진 경로는 계속 ADR-001을 따른다.
- 상태는 ADR-010대로 trail로만 되돌린다. reducer는 시험 적용 뒤 바로 `RetractTo`하고 상태를 복사하거나 보관하지 않는다.

## 구현자에게 맡기는 것

- 파일 안의 세부 구조와 helper 이름. 테스트 파일 나눔.
- GoalPursuit 추적의 구체적 구현(위 규칙을 테스트로 보장하는 한).
- `docs/hybrid.md`의 구성: 짧은 사용 예, APL 용어 대응표, 옵션 표.
