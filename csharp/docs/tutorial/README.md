# 튜토리얼: C# SHOP3를 바닥부터 읽기

C# SHOP3(`src/Shop3`)를 먼저 겉에서 한 번 써 보고(0장), 그 다음 가장 아래 구성요소부터 한 장씩 따라 읽는 튜토리얼이다. 장마다 문서 하나와 학습 테스트 하나가 짝을 이룬다. 문서를 읽다가 테스트를 돌려 출력을 직접 보고, 값을 바꿔 다시 돌려 본다.

- 0장은 C# 빌더로 domain과 problem을 정의해 plan을 얻고, 그 plan을 읽는다. 1장부터는 그 안쪽, 엔진이 어떻게 생겼는지를 다룬다. 0장의 배달 로봇 예제를 모든 장에서 쓴다.
- 입력 방식 셋(`.lisp`, C# 빌더, JSON)과 옵션 전체는 [getting-started.md](../getting-started.md)가 다룬다.
- 각 장은 "쉽게 말하면" 절로 시작한다. 개념이 답하는 질문을 먼저 쓰고 용어와 코드는 뒤에 쓴다([ADR-014](../adr/ADR-014-explain-by-plain-question.md)).
- 용어는 SHOP3 매뉴얼의 것을 그대로 쓴다([ADR-013](../adr/ADR-013-shop3-terminology.md)). 아래 [용어](#용어) 절과 ADR-013의 용어표를 본다.
- 엔진 클래스 대부분은 `internal`이다. 학습 테스트는 `InternalsVisibleTo`가 열려 있는 `tests/Shop3.Tests` 안(`tests/Shop3.Tests/Tutorial/`)에 둔다.

## 실행

`csharp/` 폴더에서 실행한다. `--logger` 옵션이 있어야 테스트가 찍는 출력이 보인다.

```bash
dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Tutorial.Ch01" --logger "console;verbosity=detailed"
```

`Ch01`을 `Ch00`, `Ch02`, `Ch03`… 으로 바꾸면 그 장의 테스트가 돈다.

## 전체 지도

0장에서 겉을 써 본 뒤, 1장부터 아래에서 위로 올라간다. 위 장은 아래 장의 부품을 쓴다. 1~5장이 "논리 엔진", 6~9장이 "HTN planner", 10장이 바깥에서 보이는 API다.

```
10 공개 API·입력 방식         Shop3Library, Building, Json, CLI
 9 search                      Planner (DFS + backtracking), PlanTree
 8 method와 task reduction     TaskReduction
 7 operator 적용               OperatorApplication, ProtectionList
 6 domain·problem 파싱         DomainParser, ProblemParser, TaskNet
 5 eval·call term 평가         Evaluator, FunctionRegistry
 4 theorem prover              TheoremProver (precondition에 답하기)
 3 state                       MixedState + 변경 기록(journal)
 2 unification                 Unifier, Bindings
 1 SymExpr                     Symbol, Cons, SExprReader, SExprPrinter
───────────────────────────────────────────────────────────────────
 0 SHOP3 써 보기               DomainBuilder, ProblemBuilder, Shop3Library.FindPlans
```

| 장 | 주제 | 핵심 질문 | C# 코드 | Lisp 원본 (`../shop3/`) | 상태 |
|---|---|---|---|---|---|
| 0 | [SHOP3 써 보기](00-using-shop3.md) | domain과 problem을 어떻게 정의하고, plan은 어떻게 읽는가? | `src/Shop3/Building/`, `src/Shop3/Shop3Library.cs` | `docs/getting-started/delivery.lisp`(같은 예제), `scripts/lisp/plan.sh` | 작성 |
| 1 | [SymExpr](01-symexpr.md) | domain 텍스트는 어떤 데이터가 되는가? | `src/Shop3/Syntax/` | Common Lisp 리더 자체, `unification/unify.lisp:83` `variablep`, `decls.lisp:224` `primitivep` | 작성 |
| 2 | [unification](02-unification.md) | `(at ?r ?x)`와 `(at r1 hall)`은 어떻게 맞춰지는가? | `src/Shop3/Unification/` | `unification/unify.lisp` | 작성 |
| 3 | state | atom은 어디에 저장되고, 되돌리기는 어떻게 하는가? | `src/Shop3/State/MixedState.cs` ([ADR-010](../adr/ADR-010-state-journal-backtracking.md)) | `common/state-decls.lisp`, `common/tagged-state.lisp` | 예정 |
| 4 | theorem prover | precondition `(and (at ?r ?x) (not ...))`의 답은 어떻게 나오는가? | `src/Shop3/Proving/` | `theorem-prover/theorem-prover.lisp` | 예정 |
| 5 | eval·call term 평가 | `(call + ?x 1)`, `(eval ...)`은 무엇을 계산하는가? | `src/Shop3/Evaluation/` | `theorem-prover/theorem-prover.lisp`(`call`, `eval`) | 예정 |
| 6 | domain·problem 파싱 | `defdomain`은 어떤 객체(`Domain`, `OperatorDef`, `MethodDef`)가 되는가? | `src/Shop3/Parsing/`, `src/Shop3/Model/` | `io/input.lisp` | 예정 |
| 7 | operator 적용 | primitive task 하나가 state를 어떻게 바꾸는가? | `src/Shop3/Planning/OperatorApplication.cs`, `ProtectionList.cs` | `planning-engine/task-reductions.lisp`, `planning-engine/protections.lisp` | 예정 |
| 8 | method와 task reduction | compound task는 어떻게 tail의 task들로 바뀌는가? | `src/Shop3/Planning/TaskReduction.cs` | `planning-engine/task-reductions.lisp` | 예정 |
| 9 | search | 막히면 어디로 돌아가고, plan은 언제 완성되는가? | `src/Shop3/Planning/Planner.cs`, `PlanTree.cs` | `planning-engine/search.lisp`, `planning-tree/` | 예정 |
| 10 | 공개 API·입력 방식 | `FindPlans` 한 번에 무슨 일이 일어나는가? | `src/Shop3/Shop3Library.cs`, `Building/`, `Json/`, `src/Shop3.Cli` | `shop3.lisp`, `io/output.lisp` | 예정 |

각 장은 같은 틀을 따른다: 개념 → 코드 위치 → 단계별 실행(테스트의 `StepN`과 짝) → 바꿔 보기 → 다음 장.

## 용어

이 튜토리얼에서 자주 나오는 SHOP3 용어다. 전체 표와 C# 대응은 [ADR-013](../adr/ADR-013-shop3-terminology.md)에 있다.

| 용어 | 한 줄 뜻 | 예 |
|---|---|---|
| planning domain / planning problem | operator·method·axiom의 모음 / initial state와 task list | `defdomain` / `defproblem` |
| logical atom (atom) | predicate와 term들. state를 이루는 단위 | `(at r1 hall)` |
| state | ground atom의 집합 | `((at r1 hall) (connected hall office))` |
| task / task list | 수행할 일 / 그 목록 | `(deliver letter office)` |
| primitive task / compound task | `!`로 시작해 operator로 수행 / method로 분해 | `(!move r1 hall office)` / `(deliver ?p ?to)` |
| operator | head, precondition, delete list, add list, cost | `(:operator (!move …) …)` |
| method | head와 (precondition, tail) 쌍들 | `(:method (go-to …) …)` |
| plan | ground operator instance의 head와 cost를 늘어놓은 것 | `((!move r1 hall office) 1.0 …)` |

교재와 이름이 다를 수 있다. 예를 들어 operator는 AIMA의 action schema에, delete list와 add list는 effect의 negative·positive 부분에, method는 HLA의 refinement에 해당한다.

## 예제

모든 장이 [getting-started](../getting-started.md)와 같은 배달 예제 `../docs/getting-started/delivery.lisp`를 기본 재료로 쓴다. 로봇 `r1`이 방 사이를 오가며 편지를 나른다(`!move`, `!pick-up`, `!drop` operator와 `go-to`, `deliver`, `deliver-all` method). 뒤쪽 장에서는 실험실 로봇 시나리오(`tests/Shop3.Scenarios/`)도 가져다 쓴다.
