# ADR-017: HybridShop3 — APL의 goal task를 별도 프로젝트로 더한다 — SUPERSEDED by ADR-018

- 날짜: 2026-12-08

## Context

Shop3는 Lisp SHOP3처럼 task를 두 종류로 다룬다. primitive task("이 행동을 지금 해도 되나?")는 operator로 수행하고, compound task("이 일을 어떤 작은 일들로 나눠서 하나?")는 method로 분해한다. 그래서 method가 예상하지 못한 상황이면 계획이 없다. 예: 고장 난 전등은 `!repair`를 해야 `!turn-on`할 수 있는데, method가 이를 모르는 경우.

*Acting, Planning, and Learning*(Ghallab, Nau, Traverso) 5장의 total-order HTN은 세 번째 task 종류인 **goal task** `goal(g)`를 정의한다. goal task는 "이 조건 `g`가 참이 되게 하려면 무엇을 해야 하나?"를 묻는다. 플래너는 goal method가 있으면 그것으로, 없거나 실패하면 지금 적용할 수 있는 action을 하나씩 직접 골라 목표에 다가간다.

고려한 대안:

- 위치: 같은 어셈블리의 폴더(경계가 약함), 엔진 타입을 public으로 열고 완전히 분리(코어 변경과 공개 API 부담이 큼). 사용자는 **별도 프로젝트 + 코어의 작은 확장 지점 하나**를 골랐다.
- 푸는 방식: method가 없을 때 state를 복사해 안쪽에서 너비 우선 탐색으로 operator 열을 찾는 방식은 책의 알고리즘과 다르고 ADR-010을 대체해야 한다. 책대로 같은 깊이 우선 탐색 안에서 한 단계씩 정제하고 목표가 참이 될 때까지 goal task를 다시 거는 방식을 골랐다.
- `and` 목표의 자동 분할(GTPyhop `m_split_multigoal`): 나누면 뒤의 목표를 이루다 앞의 목표를 깨는 목표 간섭(Sussman anomaly)이 생긴다. 간섭을 아는 것은 도메인 지식이므로 사용자가 나누도록 했다.
- 표기: SHOP3는 task 종류를 이름의 첫 글자(`!`, `!!`)로 구분하지만, APL의 `goal(g)`에는 이름이 없다. 이름 규칙(예: `@on`) 대신 SHOP3가 task list의 구조 표시에 쓰는 키워드 표기(`:ordered`, `:task`)를 따라 `(:goal g)`로 쓴다. 키워드는 사용자 task 이름과 겹치지 않고, 파서도 바뀌지 않는다.

책과 슬라이드는 goal task의 세부 규칙(이미 참일 때, 정제 뒤 goal task가 남는지, 어떤 action이 후보인지)을 그림으로만 보여 준다. 설계 문서의 규칙 1~5는 GDP와 GTPyhop의 동작을 따른 이 ADR의 결정이다.

## Constraint

- goal task `(:goal g)`와 그 처리 규칙은 `src/Shop3.Hybrid`에만 둔다. hybrid 로직을 `src/Shop3`에 넣지 않는다.
  - 대신 코어에는 `ITaskReducer` 확장 지점(`PlanOptions.TaskReducer`와 `Planner`의 분기 하나)만 두고, 코어는 `Shop3.Hybrid`를 참조하지 않는다.
  - 코어에서 바뀐 것은 확장 지점과, 빌더가 파서처럼 키워드 이름의 method head를 받게 한 것(`DomainBuilder.AddMethod`)뿐이다. 후자는 builder/parser parity이며 `:goal`을 특별히 다루지 않는다. 코어를 더 고쳐야 하면 새 ADR을 쓴다.
- goal task는 APL 5장 TOHTN의 정의를 따른다. 설계 문서의 규칙 1~5(이미 참이면 끝, 정제 뒤 목표를 다시 건다, goal method 다음 action, 적용 가능한 action 전부가 후보, `and`를 나누지 않음)는 이 ADR의 결정이다. 책 본문과 다르면 새 ADR로 책을 따르도록 고친다.
- `and` 목표를 자동으로 나누지 않는다. 대신 사용자가 goal task를 나눠 쓰거나 `and` 전체를 head로 하는 goal method를 쓴다. goal method의 head, action 후보, 휴리스틱은 `g` 전체를 기준으로 판단한다.
- goal task 표기는 `(:goal g)`다. task 이름은 키워드 `:GOAL`이다. `achieve` 같은 다른 이름이나 이름을 바꾸는 옵션을 만들지 않는다. 대신 goal task는 항상 `(:goal g)`로 쓴다. C# 빌더에서는 `HybridDsl.Goal(cond)`로 만든다.
- hybrid는 기본으로 꺼 둔다(`HybridOptions.Enabled = false`). 꺼져 있으면 `Shop3Library.FindPlans`와 같은 결과를 낸다. 켜는 것은 `HybridShop3Library.FindPlans`의 `HybridOptions`로만 한다.
- hybrid 기능의 결과는 Lisp 원본 비교(ADR-001)의 대상으로 삼지 않는다.
  - 대신 기대값은 손으로 따진 값과 "계획을 적용한 마지막 state가 목표를 만족하는가" 검사로 정한다. hybrid가 꺼진 경로는 계속 ADR-001을 따른다.
- state는 ADR-010대로 trail로만 되돌린다. reducer는 state를 복사하거나 보관하지 않는다.
  - 대신 action을 시험 적용할 때는 그 자리에서 `Tag()`를 받고, 후보를 내기 **전에** `RetractTo`로 되돌린다. 실제 적용은 Planner의 기존 primitive 경로가 한다.
- reducer는 `FindPlans` 호출마다 새로 만든다. 정적 가변 상태를 두지 않는다(ADR-007). 대신 reducer와 pursuit 상태는 `FindPlans` 호출마다 새로 만든다.

## Code references

- `src/Shop3/Planning/TaskReducer.cs` — 확장 지점: `ITaskReducer`, `TaskReductionCandidate`, `TaskReductionContext`. 지연 열거와 상태 복원 규칙은 doc comment에
- `src/Shop3/Planning/Planner.cs:320` — `SeekPlansNonprimitive`의 분기: reducer가 맡은 task 이름이면 후보를 차례로 적용한다
- `src/Shop3/Planning/PlanOptions.cs:50` — `internal ITaskReducer? TaskReducer`
- `src/Shop3/Shop3.csproj:11` — `InternalsVisibleTo("Shop3.Hybrid")`
- `src/Shop3/Building/DomainBuilder.cs:116` — `AddMethod`: 키워드 이름의 method head를 받는다(파서와 같게). `tests/Shop3.Tests/Building/KeywordMethodHeadTests.cs`가 빌더 domain과 `LoadText` domain이 같음을 고정한다
- `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs` — 규칙 1~5의 구현
- `src/Shop3.Hybrid/Goals/ActionCandidates.cs` — 시험 적용 뒤 `RetractTo` (ADR-010)
- `src/Shop3.Hybrid/HybridShop3Library.cs` — 꺼짐이 기본인 진입점, 호출마다 reducer 생성
- `src/Shop3.Hybrid/Building/HybridDsl.cs` — `Goal(cond)`
- `tests/Shop3.Hybrid.Tests/` — 손으로 따진 기대값과 목표 만족 검사. `LibraryTests`가 꺼짐 동일성을 확인한다
- `docs/hybrid.md` — 사용 안내서
- 설계: `docs/superpowers/specs/2026-12-08-hybrid-shop3-design.md`
- APL 5장 강의 슬라이드: https://www.cs.umd.edu/~nau/apl/slides/chap5.pdf (3·9·10·11·12쪽)
- Lisp 원본: `shop3/decls.lisp:224` (`primitivep`), `shop3/planning-engine/task-reductions.lisp:467` (`internal-operator-p`) — 이름 첫 글자로 task 종류를 나누는 규칙. `(:goal g)`는 이 규칙상 compound task라서 hybrid를 끄면 보통 method 경로로 간다

## Consequences

- method가 모르는 상황(고장 난 전등)에서도 action을 직접 골라 계획을 찾는다. goal method가 목표를 일부만 이뤄도 action이 나머지를 채운다.
- 코어 변경이 작고, hybrid를 끈 실행은 기존 테스트(Lisp 원본 비교 포함)가 그대로 지킨다.
- 탐색은 반드시 끝나지만(고리 검사와 `MaxStepsPerGoal`), 도달할 수 없는 목표는 오래 걸릴 수 있다. 고리 검사가 지금 경로의 state만 기억하므로 최악의 경우 (적용 가능한 action 수)^`MaxStepsPerGoal`만큼 늘어난다. 측정 예: 전등 domain의 없는 전등 목표는 전등 3개에서 223번 확장(3 ms), 5개에서는 `TimeLimit` 10초에도 끝나지 않았다(64만 번 넘게 확장). 서비스에서는 `PlanOptions.TimeLimit`을 항상 정하고, action이 많은 domain에서는 `MaxStepsPerGoal`을 낮춘다.
- 탐색은 깊이 우선이라 최단 계획을 보장하지 않는다. h_FF 같은 휴리스틱은 없고, `ActionOrdering`으로 갈아 끼울 자리만 있다.
- `and` 목표의 간섭은 사용자가 goal task 설계로 다뤄야 한다. 나눠 쓴 goal task는 이미 이룬 목표를 지켜 주지 않는다.
- hybrid 결과에는 Lisp 원본이라는 정답이 없다. 기대값을 손으로 따져야 한다.
