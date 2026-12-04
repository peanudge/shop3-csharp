# Getting Started — C# SHOP3로 도메인을 정의하고 계획 만들기

C# 이식판(`src/Shop3`)으로 도메인을 정의하고 계획을 만들어 보는 안내서다. 순서대로 따라 하면 30분쯤 걸린다.
여기 나오는 출력은 모두 실제로 실행해서 확인했고, 원본 Lisp SHOP3의 결과와 같다.

- 바로 실행해 보기: [1. 예제 실행](#1-예제-실행)
- 도메인 정의 방법 두 가지: [3. 텍스트 파일로](#3-방법-a--텍스트-파일lisp로-정의) / [4. C# 코드로](#4-방법-b--c-빌더로-정의)
- 내 코드를 조건·비용에 쓰기: [7. C# 코드 끼워 넣기](#7-c-코드-끼워-넣기)
- 직접 바꿔 보기: [8. 연습](#8-연습)

원본 Lisp로 해 보는 안내서는 [README.md](README.md)다. 같은 배달 예제를 쓰므로 두 문서를 나란히 보면 비교가 쉽다.

## 0. 준비

- .NET 10 SDK (`dotnet --version`이 `10.`으로 시작)
- 저장소 루트에서 실행한다. Lisp 환경은 필요 없다. [9. 원본과 비교](#9-테스트로-고정하고-원본과-비교하기)에서만 쓴다.

## 1. 예제 실행

```bash
dotnet run --project samples/GettingStarted
```

예제([`samples/GettingStarted`](../../samples/GettingStarted))는 같은 배달 문제를 네 가지 방식으로 푼다.

```
== 1. delivery.lisp, first plan
   plan 1: 11 steps, cost 11.00
     1. !MOVE R1 HALL OFFICE
     2. !PICK-UP R1 LETTER OFFICE
     ...
    11. !DROP R1 PARCEL OFFICE

== 2. C# builder, first plan
   plan 1: 11 steps, cost 11.00          ← 1번과 같은 계획
   ...

== 3a. all plans
   plan 1: 11 steps, cost 11.00
   plan 2: 9 steps, cost 9.00            ← 소포를 먼저 배달하면 더 싸다
   ...

== 3b. cheapest plan
   plan 1: 9 steps, cost 9.00
   ...
```

| 파일 | 내용 |
|---|---|
| `Program.cs` | 불러오기 → 계획 찾기 → 출력. 이 문서 3~6장의 코드 |
| `DeliveryDomain.cs` | [`delivery.lisp`](delivery.lisp)를 C# 빌더로 옮긴 것 |

CLI로도 `.lisp` 파일을 바로 풀 수 있다. 출력은 원본 `plan.sh`와 같은 형식이다.

```bash
dotnet run --project src/Shop3.Cli -- plan docs/getting-started/delivery.lisp
dotnet run --project src/Shop3.Cli -- plan --which all docs/getting-started/delivery.lisp
dotnet run --project src/Shop3.Cli -- --help
```

종료 코드는 원본과 같다. 계획을 찾으면 `0`, 계획이 없거나 오류가 나면 `1`이다.

## 2. 핵심 개념

| 개념 | 뜻 | 텍스트 | C# 빌더 |
|---|---|---|---|
| **상태** | 지금 참인 사실들 | `(at r1 hall)` | `Fact("at", "r1", "hall")` |
| **오퍼레이터** | 더 쪼갤 수 없는 행동. 이름이 `!`로 시작하고 상태를 바꾼다 | `(:operator (!move ...) ...)` | `.Operator(Task("!move", ...), ...)` |
| **메서드** | 작업을 하위 작업으로 쪼개는 규칙 | `(:method (deliver ...) ...)` | `.Method(Task("deliver", ...), Branch(...))` |
| **작업** | 해야 할 일 | `(deliver-all)` | `Task("deliver-all")` |
| **변수** | 전제조건을 상태에 맞춰 보면서 값이 정해진다 | `?robot` | `Var("robot")` |

플래너는 작업 목록을 앞에서부터 꺼낸다. 오퍼레이터면 실행해서 상태를 바꾸고, 메서드면 하위 작업으로 바꿔 넣는다.
막히면 되돌아가서(backtrack) 다른 분기나 다른 변수 값을 시도한다. 자세한 설명은 [Lisp 안내서 3장](README.md#3-핵심-개념-4가지)에 있다.

## 내 프로젝트에서 쓰기

아직 NuGet 패키지는 없다. 프로젝트 참조로 쓴다(예제 프로젝트와 같은 방식).

```xml
<ItemGroup>
  <ProjectReference Include="path/to/shop3/src/Shop3/Shop3.csproj" />
</ItemGroup>
```

공개 API는 다음과 같다.

| 형식 | 용도 |
|---|---|
| `Shop3.Shop3Library` | 도메인·문제 등록, `FindPlans`. **진입점** |
| `Shop3.Building.Dsl`, `DomainBuilder`, `ProblemBuilder` | C#으로 도메인·문제 정의 (`using static Shop3.Building.Dsl;`) |
| `Shop3.Planning.PlanOptions`, `PlanResult`, `Plan`, `PlanStep` | 탐색 옵션과 결과 |
| `Shop3.Evaluation.Numbers` | 비용 출력(`FormatCost`) 같은 수 도우미 |

## 3. 방법 A — 텍스트 파일(.lisp)로 정의

원본 SHOP3 문법 그대로다. 원본 예제와 원본 문서를 그대로 쓸 수 있다.

```csharp
using Shop3;
using Shop3.Planning;

var lib = new Shop3Library();
lib.LoadFile("docs/getting-started/delivery.lisp");   // defdomain + defproblem
PlanResult result = lib.FindPlans("morning-mail");      // 문제 이름 (대소문자 무관)
```

- 문자열에서 바로 읽으려면 `lib.LoadText("(defdomain ...) (defproblem ...)")`를 쓴다.
- 한 라이브러리에 파일을 여러 개 불러와도 된다. 도메인 파일과 문제 파일을 나누는 식이다.
- 문법은 [Lisp 안내서 4장](README.md#4-도메인-직접-작성하기)과 [`delivery.lisp`](delivery.lisp)의 주석을 본다.
- **불러올 때 검사한다.** 지원하지 않는 Lisp 식이나 `defprolem` 같은 오타는 불러오는 순간 `DomainParseException`이 난다(예: `undefined top-level form DEFPROLEM ... (misspelled defdomain/defproblem?)`).
- 보안상 읽는 즉시 코드를 실행하는 `#.`은 막혀 있다.

## 4. 방법 B — C# 빌더로 정의

같은 도메인을 C# 코드로 쓴다. 변수가 C# 지역 변수라서 **변수 이름 오타가 컴파일 오류가 된다.** 텍스트에서는 `?robto`라고 잘못 쓰면 조용히 새 변수가 되어 아무 값과 맞아 버린다.

[`DeliveryDomain.cs`](../../samples/GettingStarted/DeliveryDomain.cs)에서 발췌:

```csharp
using Shop3.Building;
using static Shop3.Building.Dsl;

var robot = Var("robot"); var from = Var("from"); var to = Var("to");
var pkg = Var("pkg");     var room = Var("room");

Domain domain = new DomainBuilder("delivery")
    // (:operator (!pick-up ?robot ?pkg ?room) PRE DELETE ADD)
    .Operator(Task("!pick-up", robot, pkg, room),
        pre: And(Fact("at", robot, room), Fact("at", pkg, room), Fact("hand-empty", robot)),
        delete: [Fact("at", pkg, room), Fact("hand-empty", robot)],
        add: [Fact("holding", robot, pkg)])

    // (:method (go-to ?robot ?to) already-there PRE () one-step PRE (SUBTASKS) ...)
    .Method(Task("go-to", robot, to),
        Branch("already-there", Fact("at", robot, to)),               // 하위 작업 없음
        Branch("one-step",
            And(Fact("at", robot, from), Fact("connected", from, to)),
            Task("!move", robot, from, to)),
        Branch("via-hall",
            And(Fact("at", robot, from), Fact("connected", from, "hall"), Fact("connected", "hall", to)),
            Task("!move", robot, from, "hall"), Task("!move", robot, "hall", to)))

    // 반복: 하위 작업에 자기 자신을 넣는다
    .Method(Task("deliver-all"),
        Branch("next",
            And(Fact("destination", pkg, to), Not(Fact("at", pkg, to))),
            Task("deliver", pkg, to), Task("deliver-all")),
        Branch("done"))                                                // 전제조건 없음 = 항상 참
    .Build();
```

문제도 C#으로 만든다.

```csharp
Problem problem = new ProblemBuilder("morning-mail", "delivery")
    .Facts(Fact("robot", "r1"), Fact("at", "r1", "hall"), Fact("hand-empty", "r1"),
           Fact("connected", "hall", "office"), Fact("connected", "office", "hall") /* ... */)
    .Tasks(Task("deliver-all"))
    .Build();

var lib = new Shop3Library();
lib.AddDomain(domain);
PlanResult result = lib.FindPlans(problem);
```

### 빌더에서 자주 쓰는 것

| 텍스트 | 빌더 |
|---|---|
| `?x` / `?_` | `Var("x")` / `AnonVar()` |
| 기호 `r1`, 정수 `3`, 문자열 `"a"` | `"r1"`, `3`, `Str("a")` |
| `(and ..)` `(or ..)` `(not ..)` | `And(..)`, `Or(..)`, `Not(..)` |
| `(forall (?x) bound cond)` / `(exists ..)` | `Forall([x], bound, cond)` / `Exists(..)` |
| `(:first cond)` — 만족하는 첫 값만 | `First(cond)` |
| `(:sort-by ?k cond)` | `SortBy(k, cond)` |
| 분기 순서대로 시도 | `.Method(head, Branch(..), Branch(..))` |
| `(:ordered ..)` / `(:unordered ..)` | `Ordered(..)` / `Unordered(..)` |
| 비용 (다섯째 자리) | `cost: 5` 또는 `cost: Fn(..)` |
| 공리 `(:- head body)` | `.Axiom(Fact(..), AxiomBranch(body))` |

전체 대응표는 [평가표 §3](../evaluation/scorecard.md#텍스트-문법--빌더-대응표)에 있다. 더 큰 예제는 실험실 로봇 도메인 [`LabRobotDomain.cs`](../../tests/Shop3.Scenarios/Domains/LabRobotDomain.cs)다.

## 5. 결과 읽기

```csharp
if (result.Plans.Count == 0)                       // 계획 없음은 예외가 아니라 빈 목록
    Console.WriteLine(result.TimedOut ? "시간 초과" : "계획 없음");

foreach (var step in result.Plans[0].Steps)
{
    string op = step.Operator.ToString();           // "!MOVE"
    IReadOnlyList<object> args = step.Arguments;    // 기호는 대문자: "R1", "HALL"
    Console.WriteLine($"{op} {string.Join(' ', args)} : {Numbers.FormatCost(step.Cost)}");
}
Console.WriteLine(Numbers.FormatCost(result.Plans[0].Cost));   // "11.00"
```

| `PlanResult` | 뜻 |
|---|---|
| `Plans` | 찾은 계획들. 계획마다 `Steps`(행동 + 비용)와 `Cost` |
| `TimedOut` | `TimeLimit`이 다 돼서 멈췄는지. 그때까지 찾은 계획은 `Plans`에 들어 있다 |
| `Expansions`, `Inferences` | 탐색량. 원본 `Totals` 줄의 같은 이름 값과 같다(예제 `:all`: 42, 114) |
| `Elapsed` | 걸린 시간 |
| `Trees`, `FinalStates` | `PlanTree` / `CollectState` 옵션을 켰을 때만 채워진다 |

`step.Action`은 `(!MOVE R1 HALL OFFICE)` 형태의 Lisp 리스트다. `Shop3.Syntax.SExprPrinter.Print(step.Action)`로 그 문자열을 얻는다. 테스트에서 비교할 때 편하다.

## 6. 탐색 옵션

```csharp
lib.FindPlans(problem, new PlanOptions { Which = Which.All });                 // 가능한 모든 계획
lib.FindPlans(problem, new PlanOptions { OptimizeCost = true });               // 가장 싼 계획
lib.FindPlans(problem, new PlanOptions { TimeLimit = TimeSpan.FromSeconds(30) });
lib.FindPlans(problem, new PlanOptions { PlanTree = true });                   // 작업이 어떻게 쪼개졌는지
lib.FindPlans(problem, options, cancellationToken);                            // 취소 → OperationCanceledException
```

| `PlanOptions` | 원본 `find-plans` | 뜻 |
|---|---|---|
| `Which = First` (기본) / `All` / `Shallowest` / `AllShallowest` / `IdFirst` / `IdAll` / `Random` | `:which` | 탐색 방식 |
| `OptimizeCost = true` | `:optimize-cost t` | 더 싼 계획을 계속 찾는다 |
| `PlanNumLimit` | `:plan-num-limit` | `All`일 때 최대 계획 수 |
| `TimeLimit` | `:time-limit` | 실제 경과 시간 기준 (ADR-003) |
| `DepthCutoff` | `:depth-cutoff` | 탐색 깊이 제한 |
| `PlanTree`, `CollectState` | `:plan-tree`, `:collect-state` | 계획 트리 / 마지막 상태 |

배달 예제에서 보듯 **처음 찾은 계획이 가장 좋은 계획은 아니다.** SHOP3는 메서드 분기와 전제조건을 적힌 순서대로 시도한다. 좋은 계획을 먼저 찾게 하려면 그 순서를 신경 써서 정한다.

## 7. C# 코드 끼워 넣기

### 빌더: 람다를 조건과 비용에

```csharp
.Operator(Task("!move", robot, from, to),
    pre: And(Fact("at", robot, from), Fact("connected", from, to),
             Test((string room) => room != "KITCHEN", to)),           // C# 조건
    delete: [Fact("at", robot, from)],
    add: [Fact("at", robot, to)],
    cost: Fn((string f, string t) => f == "HALL" || t == "HALL" ? 1.0 : 5.0, from, to))   // C# 비용
```

- 람다에 들어오는 기호는 **대문자 문자열**이다(`"KITCHEN"`, `"R1"`). 정수는 `long`으로 들어온다.
- 람다는 도메인에 묶여 있다. `Build()` 뒤에는 바꿀 수 없다.

### 텍스트: C# 함수를 등록해서 `call`로

```csharp
var lib = new Shop3Library();
lib.Functions.Register("door-open", (Func<string, bool>)(room => room != "LAB"));   // 불러오기 전에 등록
lib.LoadText("""
(defdomain doors
  ((:operator (!enter ?r) ((call door-open '?r)) () ((in ?r)))
   (:operator (!wait) () () ())
   (:method (visit ?r) ((call door-open '?r)) ((!enter ?r)) () ((!wait)))))
(defproblem visit-office doors () ((visit office) (visit lab)))
""");
lib.FindPlans("visit-office");   // (!ENTER OFFICE) (!WAIT)
```

> **주의: 기호 인자는 `'?r`처럼 따옴표를 붙인다.** `call`은 인자를 Lisp 식으로 계산한다. 그래서 `?r`에 `OFFICE`가 들어가면 `OFFICE`라는 변수를 찾다가
> `unbound variable: OFFICE` 오류가 난다. 원본 SHOP3도 똑같다(`The variable OFFICE is unbound`). 숫자 인자(`(call < ?n 3)`)는 따옴표가 필요 없다.
> 빌더의 `Test`/`Fn`은 이 처리를 대신 해 준다.

## 8. 연습

`samples/GettingStarted/DeliveryDomain.cs`를 고치고 `dotnet run --project samples/GettingStarted`로 확인한다.

1. `Fact("destination", "letter", "lab")`을 `"roof"`로 바꾼다. 갈 수 없는 곳이라 `no plan`이 나온다(예외가 아니라 빈 결과).
2. `Fact("connected", "office", "lab")`과 `Fact("connected", "lab", "office")`를 추가한다. `one-step` 분기가 쓰여 `!MOVE R1 OFFICE LAB`이 나오고, 계획이 10단계로 줄어든다.
3. `Fact("robot", "r2")`, `Fact("at", "r2", "kitchen")`, `Fact("hand-empty", "r2")`를 추가한다. 소포 바로 옆에 r2가 있는데도 r1이 모든 배달을 한다. `deliver` 메서드는 `(robot ?robot)`을 만족하는 첫 값(r1)으로 계획을 완성하므로 r2를 시도할 일이 없다. 가까운 로봇을 고르게 하려면 `SortBy`나 전제조건을 바꿔야 한다.
4. `!move`의 전제조건에 `Test((string room) => room != "KITCHEN", to)`를 넣는다. 소포를 가지러 갈 수 없으니 `no plan`이 된다. 편지만이라도 배달하는 계획이 나오지 않는 이유는 다음 연습에서 알 수 있다.
5. `deliver-all` 메서드의 두 분기 순서를 바꾼다(`done`을 먼저). 0단계 계획 하나가 나온다. 한 메서드의 분기는 if / else-if처럼 **전제조건이 맞는 첫 분기만** 쓴다. 조건이 없는 `done`이 언제나 먼저 맞으므로 `next`는 시도되지 않는다. 4번에서 `next`가 실패해도 `done`으로 넘어가지 않는 것도 같은 이유다.

## 9. 테스트로 고정하고 원본과 비교하기

### xUnit 테스트로 기대 계획 고정

```csharp
[Fact]
public void MorningMail_DeliversLetterFirst()
{
    var lib = new Shop3Library();
    lib.AddDomain(DeliveryDomain.Build());

    var plan = lib.FindPlans(DeliveryDomain.MorningMail()).Plans.Single();

    string[] firstSteps = ["(!MOVE R1 HALL OFFICE)", "(!PICK-UP R1 LETTER OFFICE)", "(!MOVE R1 OFFICE HALL)"];
    Assert.Equal(firstSteps, plan.Steps.Select(s => SExprPrinter.Print(s.Action)).Take(3));
    Assert.Equal(11, plan.Steps.Count);
    Assert.Equal("11.00", Numbers.FormatCost(plan.Cost));
}
```

저장소의 시나리오 테스트(`tests/Shop3.Scenarios`)는 `ScenarioAssert.Solves`로 같은 일을 한다. 다르면 처음 달라진 단계를 보여 준다.

### 원본과 비교

[ADR-001](../adr/ADR-001-lisp-shop3-as-oracle.md)에 따라 정답은 원본 Lisp SHOP3다. 결과가 이상하면 같은 도메인을 `.lisp`로 써서 원본으로 돌려 본다(Lisp 환경 설치는 [README.md 1장](README.md#1-준비)).

```bash
scripts/lisp/plan.sh my-domain.lisp           # 원본의 계획
scripts/compare-cli.sh my-domain.lisp         # 원본과 C# CLI를 함께 돌려 MATCH / MISMATCH
```

빌더 도메인은 `.lisp` 쌍둥이 파일을 만들어 비교한다. 실험실 예제가 그렇게 한다(`tests/fixtures/lab-robot/`).

## 10. 자주 겪는 문제

| 증상 | 원인과 해결 |
|---|---|
| 계획이 없다(`Plans.Count == 0`) | 전제조건을 만족하는 상태가 없다. 플래너는 이유를 알려 주지 않는다. 작은 문제로 줄이거나 `PlanTree`로 어디까지 갔는지 본다. 실험실 예제의 `FindBlockedRequests`처럼 C#에서 따로 확인하는 것도 방법이다 |
| 불가능한 요청이 하나만 있어도 아주 오래 걸린다 | 요청을 아무 순서로나 처리하게 두면, 실패를 확정하려고 순서 조합 전체를 탐색한다(요청 9건에서 1분 초과, 원본도 같음). `First(...)`로 지금 가능한 요청 하나를 고르는 식으로 쓴다(`LabRobotDomain.cs`의 `move-all`) |
| `unbound variable: ...` | 텍스트 `call`의 기호 인자에 따옴표가 없거나(7장), 식에 값이 정해지지 않은 변수를 썼다. 원본도 같은 오류를 낸다 |
| `.lisp`의 `2.5`와 C# `2.5`가 맞지 않는다 | C# `2.5`(double)는 Lisp `2.5d0`이다. `.lisp`의 `2.5`와 맞추려면 `2.5f`를 쓴다 |
| 같은 문제인데 결과가 원본과 다르다 | 버그다. `.lisp`와 `plan.sh` 출력을 함께 남겨 알려 준다 |

오류는 모두 `Shop3Exception`을 상속한다. 읽기는 `ReaderException`, 불러오기는 `DomainParseException`, 식 계산은 `ShopEvaluationException`이다.
없는 도메인·문제 이름은 `KeyNotFoundException`, 취소는 `OperationCanceledException`이다.

### 서비스에 넣을 때

- `FindPlans`는 전용 스레드에서 탐색하고, 끝날 때까지 호출한 스레드를 막는다. UI나 요청 스레드에서는 `Task.Run`으로 감싼다.
- 도메인을 모두 불러오고 함수를 다 등록한 **뒤에는** 한 라이브러리에서 `FindPlans`를 동시에 여러 개 불러도 된다. 단, 등록한 C# 함수도 동시 호출에 안전해야 한다. 불러오기·등록과 계획 찾기를 동시에 하면 안 된다. 이 계약은 [ADR-007](../adr/ADR-007-library-thread-safety.md)(제안 상태)에 있다.
- 응답 시간을 보장하려면 `TimeLimit`이나 `CancellationToken`을 쓴다.

## 11. 더 보기

- 실험실 로봇 도메인과 시나리오: `tests/Shop3.Scenarios/Domains/LabRobotDomain.cs`, `LabRobotScenarios.cs`
- 원본과 의도적으로 다른 점: [`docs/adr/`](../adr/README.md) (ADR-002~007)
- 기능별 원본 일치 현황과 성능: [평가표](../evaluation/scorecard.md), [벤치마크](../evaluation/benchmark.md)
- 원본 예제 도메인: `shop3/examples/`. `LoadFile`로 불러올 수 있다(예: `shop3/examples/toy/basic-example.lisp`). 파일 안의 `defun`은 실행되지 않고 `lib.Warnings`에 `ignored top-level form DEFUN` 경고만 남는다. 도메인이 그 함수를 쓰면 같은 이름의 함수를 `lib.Functions.Register`로 C#에서 등록한다
