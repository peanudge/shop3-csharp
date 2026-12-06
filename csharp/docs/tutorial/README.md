# 튜토리얼: C# SHOP3를 바닥부터 읽기

C# SHOP3(`src/Shop3`)를 가장 아래 구성요소부터 한 장씩 따라 읽는 튜토리얼이다. 장마다 문서 하나와 학습 테스트 하나가 짝을 이룬다. 문서를 읽다가 테스트를 돌려 출력을 직접 보고, 값을 바꿔 다시 돌려 본다.

- 사용법(도메인 정의, 계획 만들기)은 [getting-started.md](../getting-started.md)가 다룬다. 이 튜토리얼은 그 안쪽, 엔진이 어떻게 생겼는지를 다룬다.
- 엔진 클래스 대부분은 `internal`이다. 학습 테스트는 `InternalsVisibleTo`가 열려 있는 `tests/Shop3.Tests` 안(`tests/Shop3.Tests/Tutorial/`)에 둔다.

## 실행

`csharp/` 폴더에서 실행한다. `--logger` 옵션이 있어야 테스트가 찍는 출력이 보인다.

```bash
dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Tutorial.Ch01" --logger "console;verbosity=detailed"
```

`Ch01`을 `Ch02`, `Ch03`… 으로 바꾸면 그 장의 테스트가 돈다.

## 전체 지도

아래 장으로 갈수록 위 장의 부품을 쓴다. 1~5장이 "논리 엔진", 6~9장이 "HTN 플래너", 10장이 바깥에서 보이는 API다.

```
10 공개 API·입력 방식      Shop3Library, Building, Json, CLI
 9 탐색                    Planner (DFS + 백트래킹), PlanTree
 8 메서드 분해             TaskReduction
 7 오퍼레이터 적용        OperatorApplication, ProtectionList
 6 도메인·문제 읽기        DomainParser, ProblemParser, TaskNet
 5 식 평가                Evaluator, FunctionRegistry
 4 정리 증명기             TheoremProver (전제조건에 답하기)
 3 상태                    MixedState + 변경 기록(journal)
 2 단일화                  Unifier, Bindings
 1 SymbolicExpr            Symbol, Cons, SExprReader, SExprPrinter
```

| 장 | 주제 | 핵심 질문 | C# 코드 | Lisp 원본 (`../shop3/`) | 상태 |
|---|---|---|---|---|---|
| 1 | [SymbolicExpr](01-sexpr.md) | 도메인 텍스트는 어떤 데이터가 되는가? | `src/Shop3/Syntax/` | Common Lisp 리더 자체, `unification/unify.lisp:83` `variablep`, `decls.lisp:224` `primitivep` | 작성 |
| 2 | 단일화 | `(at ?r ?x)`와 `(at r1 hall)`은 어떻게 맞춰지는가? | `src/Shop3/Unification/` | `unification/unify.lisp` | 예정 |
| 3 | 상태 | 세계의 사실은 어디에 있고, 되돌리기는 어떻게 하는가? | `src/Shop3/State/MixedState.cs` ([ADR-010](../adr/ADR-010-state-journal-backtracking.md)) | `common/state-decls.lisp`, `common/tagged-state.lisp` | 예정 |
| 4 | 정리 증명기 | 전제조건 `(and (at ?r ?x) (not ...))`의 답은 어떻게 나오는가? | `src/Shop3/Proving/` | `theorem-prover/theorem-prover.lisp` | 예정 |
| 5 | 식 평가 | `(call + ?x 1)`, `(eval ...)`은 무엇을 계산하는가? | `src/Shop3/Evaluation/` | `theorem-prover/theorem-prover.lisp`(`call`, `eval`) | 예정 |
| 6 | 도메인·문제 읽기 | `defdomain`은 어떤 객체(`Domain`, 오퍼레이터, 메서드)가 되는가? | `src/Shop3/Parsing/`, `src/Shop3/Model/` | `io/input.lisp` | 예정 |
| 7 | 오퍼레이터 적용 | 작업 하나가 상태를 어떻게 바꾸는가? | `src/Shop3/Planning/OperatorApplication.cs`, `ProtectionList.cs` | `planning-engine/task-reductions.lisp`, `planning-engine/protections.lisp` | 예정 |
| 8 | 메서드 분해 | 복합 작업은 어떻게 하위 작업으로 바뀌는가? | `src/Shop3/Planning/TaskReduction.cs` | `planning-engine/task-reductions.lisp` | 예정 |
| 9 | 탐색 | 막히면 어디로 돌아가고, 계획은 언제 완성되는가? | `src/Shop3/Planning/Planner.cs`, `PlanTree.cs` | `planning-engine/search.lisp`, `planning-tree/` | 예정 |
| 10 | 공개 API·입력 방식 | `FindPlans` 한 번에 무슨 일이 일어나는가? | `src/Shop3/Shop3Library.cs`, `Building/`, `Json/`, `src/Shop3.Cli` | `shop3.lisp`, `io/output.lisp` | 예정 |

각 장은 같은 틀을 따른다: 개념 → 코드 위치 → 단계별 실행(테스트의 `StepN`과 짝) → 바꿔 보기 → 다음 장.

## 예제

모든 장이 [getting-started](../getting-started.md)와 같은 배달 예제 `../docs/getting-started/delivery.lisp`를 기본 재료로 쓴다. 로봇 `r1`이 방 사이를 오가며 편지를 나른다. 뒤쪽 장에서는 실험실 로봇 시나리오(`tests/Shop3.Scenarios/`)도 가져다 쓴다.
