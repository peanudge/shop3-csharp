# ADR-013: 문서의 용어는 SHOP3 원본의 용어를 그대로 쓴다 — APPROVED

- 날짜: 2026-12-06

## Context

같은 개념을 자료마다 다르게 부른다.

- AIMA는 행동의 틀을 action schema(precondition, effect)라고 부른다.
- Ghallab·Nau·Traverso의 교재는 같은 것을 planning operator라고 부른다.
- 지금까지 이 프로젝트의 문서는 "오퍼레이터", "전제조건", "지울 사실", "더할 사실", "작업망"처럼 한국어 번역어를 섞어 썼다.

SHOP3의 소스, 매뉴얼, 오류 메시지, Lisp 원본의 출력은 모두 SHOP3 자신의 용어를 쓴다. 예를 들어 `:operator`, `precondition`, `delete-list`, `add-list`, `task list`가 그렇다. 문서가 다른 이름을 쓰면 독자는 문서와 코드와 Lisp 원본 사이에서 매번 이름을 바꿔 읽어야 한다. 사용자는 SHOP3에 있는 용어를 최대한 그대로 쓰기로 정했다.

용어의 기준은 SHOP3 매뉴얼의 "The SHOP3 Formalism" 장이다(`shop3/docs/shop3-manual.texinfo:1042`). 이 장이 domain과 problem을 이루는 구조를 아래에서 위로 정의한다.

## Constraint

- 아래 표의 개념은 SHOP3 용어(영어)를 그대로 쓴다. 한국어 번역어나 음역(오퍼레이터, 전제조건, 지울 사실, 작업망 등)으로 쓰지 않는다. 교재의 다른 이름(action schema, effect, high-level action, refinement, goal)으로도 쓰지 않는다.
  - 대신 문서에서 처음 나올 때 한국어 풀이를 괄호로 한 번 붙일 수 있다. 예: `precondition(전제조건)`.
- C# 식별자가 SHOP3 용어와 다르면 문서에는 SHOP3 용어를 쓰고 C# 이름을 함께 적는다. 예: method의 `tail`(C# `MethodBranch.TaskNet`).
- 교재 용어와 비교해야 할 때는 SHOP3 용어를 주어로 쓰고, 교재 용어는 "AIMA의 action schema에 해당한다"처럼 대응 관계로만 적는다.
- 적용 범위는 `docs/tutorial/`, 그리고 이후에 새로 쓰는 ADR과 문서다. 기존 문서(`docs/getting-started.md`, `docs/json-format.md` 등)는 그 문서를 고칠 때 함께 바꾼다. `docs/superpowers/`는 기록용이므로 고치지 않는다.
- SymExpr라는 용어(ADR-011)는 이 ADR의 예외다. SHOP3 매뉴얼에는 이 개념의 이름이 따로 없다.

| SHOP3 용어 | 뜻 | 형태 | C# |
|---|---|---|---|
| planning domain (domain) | operator, method, axiom의 모음 | `(defdomain name (items…))` | `Domain` |
| planning problem (problem) | initial state와 task list | `(defproblem name domain (atoms…) tasks)` | `Problem` |
| symbol | 이름. 종류는 첫 글자가 정한다 | `r1`, `?x`, `!move` | `Symbol` |
| variable symbol (variable) | `?`로 시작하는 symbol | `?robot`, 익명 `?_` | `Symbol.IsVariable` |
| constant symbol (constant) | variable이 아닌 값 이름 | `r1`, `hall` | `Symbol` |
| term | variable, constant, 수, list 등 atom의 인자 | `r1`, `?x`, `37` | SymExpr |
| ground | variable이 하나도 없음 | `(at r1 hall)` | `Unifier.IsGround` |
| predicate (predicate symbol) | logical atom의 첫 symbol | `at`, `incubated` | `Symbol` |
| logical atom (atom) | predicate와 term들 | `(at r1 hall)` | SymExpr |
| logical expression | atom을 `and`, `or`, `not`, `forall` 등으로 묶은 식 | `(and (at ?r ?x) (not …))` | SymExpr |
| state / initial state | ground atom의 집합 | `((at r1 hall) …)` | `MixedState`, `Problem.State` |
| task atom (task) | task symbol과 term들 | `(deliver letter office)` | SymExpr |
| primitive task | `!`로 시작하는 task. operator로 수행 | `(!move r1 hall office)` | `Symbol.IsPrimitive` |
| compound task | 그 밖의 task. method로 분해 | `(deliver ?pkg ?to)` | — |
| task list | task atom의 목록. `:ordered`/`:unordered`로 순서를 정함 | `(:ordered (:task …) …)` | `Problem.Tasks`, `TaskNet` |
| operator | primitive task를 수행하는 방법 | `(:operator head pre del add [cost])` | `OperatorDef` |
| head | operator·method가 맞추는 task atom | `(!move ?r ?from ?to)` | `.Head` |
| precondition | 성립해야 하는 logical expression | `((at ?r ?from) …)` | `.Precondition` |
| delete list | operator가 state에서 지우는 atom들 | `((at ?r ?from))` | `OperatorDef.Delete` |
| add list | operator가 state에 더하는 atom들 | `((at ?r ?to))` | `OperatorDef.Add` |
| cost | operator의 비용 식. 기본 1 | `1.0` | `OperatorDef.Cost` |
| internal operator | `!!`로 시작하는 operator. 장부 정리용 | `!!inop` | `Symbol.IsInternal` |
| method | compound task를 task list로 분해하는 방법 | `(:method head [n1] C1 T1 …)` | `MethodDef` |
| tail | method에서 precondition 다음에 오는 task list | `((go-to ?r ?from) …)` | `MethodBranch.TaskNet` |
| (precondition, tail) 쌍과 그 이름 | method 안의 한 갈래 | `one-step ((…)) ((…))` | `MethodBranch` |
| axiom | head atom이 언제 참인지 logical expression으로 정하는 규칙 | `(:- a [name1] E1 …)` | `AxiomDef` |
| plan | ground operator instance의 head와 cost를 늘어놓은 것 | `((!move r1 hall office) 1.0 …)` | `Plan`, `PlanStep` |
| unifier / unification | 두 식을 같게 만드는 변수 값 찾기 | `unify.lisp` | `Unifier`, `Bindings` |
| binding | variable 하나와 그 값의 쌍 | `?r = r1` | `Bindings`의 한 칸, `BindingCell` |
| binding list (substitution) | binding의 목록. 식에 대입(apply-substitution)한다 | `((?r . r1) (?x . hall))` | `Bindings`, `Substitution` |
| standardize | unification 전에 정의의 variable 이름을 새것으로 바꾸기 | `?x` → `?x123` | `Unifier.Standardize` |
| theorem prover | precondition을 state에서 증명 | `theorem-prover.lisp` | `TheoremProver` |
| task reduction | task를 operator나 method로 처리 | `task-reductions.lisp` | `TaskReduction` |

## Code references

- 용어의 원천: `shop3/docs/shop3-manual.texinfo` "The SHOP3 Formalism" 장(1042행~). 특히 Symbols(1084), Terms(1147), Logical Atoms(1282), Task Atoms(1663), Task Lists(1684), Operators(1742), Methods(1965), Planning Problem(2207), Plans(2247)
- `src/Shop3/Model/Definitions.cs` — `OperatorDef(Head, Precondition, Delete, Add, Cost)`, `MethodBranch(Label, Precondition, TaskNet)`
- `src/Shop3/Model/Problem.cs` — `Problem(Name, DomainName, State, Tasks)`
- `docs/tutorial/` — 이 용어를 처음 적용한 문서

## Consequences

- 문서, C# 코드, Lisp 원본, SHOP3 매뉴얼을 같은 이름으로 오가며 읽을 수 있다.
- 한국어 문장 속에 영어 용어가 섞인다. 처음 나올 때 붙이는 한국어 풀이로 읽기 부담을 줄인다.
- 기존 문서는 고칠 때까지 옛 번역어가 남아 문서마다 용어가 다를 수 있다.
