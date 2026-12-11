# GettingStarted 예제

C# SHOP3를 한 단계씩 써 보는 예제 모음이다. 예제마다 `Examples/` 안에 파일이 하나 있다. 파일 맨 위 주석은 같은 순서로 적었다: 그 예제가 **묻는 질문**, 써 볼 기능, 세계(domain과 problem) 설명, **확인해 볼 것**(나와야 하는 결과와 "바꿔 보기").

`csharp/` 폴더에서 실행한다.

```bash
dotnet run --project samples/GettingStarted              # 모든 예제를 순서대로
dotnet run --project samples/GettingStarted -- 3 5       # 03번과 05번만
dotnet run --project samples/GettingStarted -- list      # 예제 목록
dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Samples"   # 예제 결과 확인 테스트
```

## 순서

| # | 파일 | 묻는 질문 | 새로 쓰는 기능 |
|---|---|---|---|
| 01 | [LightsExample.cs](Examples/LightsExample.cs) | 동작과 일을 나누는 방법을 주면 plan이 나오나? | `Operator`, `Method(id, head, precondition, subtasks)`, `Not`, 재귀, `FindPlans` |
| 02 | [DeliveryExample.cs](Examples/DeliveryExample.cs) | 상황마다 다르게 나누려면? 빈칸은 누가 채우나? | `Var`, `Branch`(if / else-if), backtracking, C# 데이터로 problem 만들기 |
| 03 | [TravelCostExample.cs](Examples/TravelCostExample.cs) | 가능한 plan을 모두, 또는 가장 싼 plan을 받으려면? | `cost:` 식, 동등한 후보 method, `Which`, `OptimizeCost`, `PlanNumLimit` |
| 04 | [CleaningExample.cs](Examples/CleaningExample.cs) | 조건에 '또는', '모두', 숫자 계산을 쓰려면? | `Or`, `Forall`, `SetOf`, `Call`, `Assign`, 숫자 state, `ForallEffect`, `CollectState` |
| 05 | [DispatchExample.cs](Examples/DispatchExample.cs) | 조건에 이름을 붙이고, 후보를 고르는 순서를 정하려면? | `Axiom`, `AxiomBranch`, `First`, `SortBy` |
| 06 | [BreakfastExample.cs](Examples/BreakfastExample.cs) | 두 일을 섞어 해도 될 때, 바로 이어 해야 할 때, 조건을 지켜야 할 때는? | `Unordered`, `Ordered`, `Immediate`, `Protect` |
| 07 | [LiquidHandlingExample.cs](Examples/LiquidHandlingExample.cs) | 조건과 계산을 C# 코드로 쓰려면? | `Test`, `Fn`, `DomainBuilder.Function` + `Invoke`, `Computed` |
| 08 | [ResultsExample.cs](Examples/ResultsExample.cs) | plan의 출처를 보고, 긴 탐색을 끊고, 오류를 구별하려면? | `PlanTree`, `Expansions`, `TimeLimit`, `CancellationToken`, 예외, 동시 호출 |
| 09 | [TextAndJsonExample.cs](Examples/TextAndJsonExample.cs) | domain을 파일이나 다른 프로그램이 만든 문서로 받으려면? | `LoadText`, `Functions.Register`, `ShopJson.ReadDomain`/`Validate`/`WritePlans`/`ToLisp` |
| 10 | [HybridLightExample.cs](Examples/HybridLightExample.cs) | task 대신 원하는 상태(goal)만 주면? | `Goal(...)`, goal method, `.Action(...)`, `HybridShop3Library` |
| 11 | [HybridClassicalExample.cs](Examples/HybridClassicalExample.cs) | goal을 고전 탐색으로 빠르게 푸나? | `TypeHierarchy`, `Var(name, type)`, `ProblemBuilder.Objects`, `HybridOptions.MaxStepsPerGoal` |
| 12 | [HybridErrandsExample.cs](Examples/HybridErrandsExample.cs) | goal을 여러 개 차례로 주면? | goal task를 subtask로 쓰는 method |

01–09는 HTN(SHOP3 원본과 같은 동작), 10–12는 goal task를 더한 HybridShop3다([docs/hybrid.md](../../docs/hybrid.md)).
02와 04–06의 plan은 같은 domain을 `.lisp`로 써서 Lisp 원본(`../scripts/lisp/plan.sh`, `run.sh`)으로 풀어 본 결과와 같다([ADR-001](../../docs/adr/ADR-001-lisp-shop3-as-oracle.md)).

## 함께 볼 문서

- [docs/getting-started.md](../../docs/getting-started.md): 개념, 빌더 문법표, 결과 읽기, 자주 겪는 문제
- [docs/tutorial/00-using-shop3.md](../../docs/tutorial/00-using-shop3.md): 02번 배달 예제로 HTN을 처음부터 설명한다
- [docs/json-format.md](../../docs/json-format.md): 09번의 JSON 형식
- `Examples/Show.cs`: 예제들이 결과를 찍는 코드. `PlanResult`를 읽는 방법의 예이기도 하다
