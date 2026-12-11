# Getting Started — C# SHOP3로 도메인을 정의하고 계획 만들기

C# 버전(`src/Shop3`)으로 도메인을 정의하고 계획을 만들어 보는 안내서다. 순서대로 따라 하면 30분쯤 걸린다.
여기 나오는 출력은 모두 실제로 실행해서 확인했고, Lisp 원본의 결과와 같다.

- 바로 실행해 보기: [1. 예제 실행](#1-예제-실행)
- 도메인 정의 방법: [3. 텍스트 파일로](#3-방법-a--텍스트-파일lisp로-정의) / [4. C# 코드로](#4-방법-b--c-빌더로-정의) / [JSON으로](#json으로-정의하기)
- 내 코드를 조건·비용에 쓰기: [7. C# 코드 끼워 넣기](#7-c-코드-끼워-넣기)
- 직접 바꿔 보기: [8. 연습](#8-연습)

Lisp 원본으로 해 보는 안내서는 저장소 루트의 [docs/getting-started/README.md](../../docs/getting-started/README.md)다. 같은 배달 예제를 쓰므로 두 문서를 나란히 보면 비교가 쉽다.

## 0. 준비

- .NET 10 SDK (`dotnet --version`이 `10.`으로 시작)
- `csharp/` 폴더에서 실행한다(`cd csharp`). Lisp 환경은 필요 없다. [9. Lisp 원본과 비교](#9-테스트로-고정하고-lisp-원본과-비교하기)에서만 쓴다.

## 1. 예제 실행

```bash
dotnet run --project samples/GettingStarted              # 01~12번 예제를 순서대로
dotnet run --project samples/GettingStarted -- 2         # 02번(배달)만
dotnet run --project samples/GettingStarted -- list      # 예제 목록
```

예제([`samples/GettingStarted`](../samples/GettingStarted))는 기능을 한 단계씩 써 보는 예제 12개다. 순서와 각 예제가 묻는 질문은 [예제 README](../samples/GettingStarted/README.md)에 있다. 09번(텍스트·JSON)을 빼면 domain과 problem을 **C# 코드로 직접 정의**하고 푼다. 이 문서는 02번 배달 예제를 따라간다.

```
##### 02. delivery: variables, branches, problems from C# data

== morning mail
   plan 1: 11 steps, cost 11.00
     1. !MOVE R1 HALL OFFICE   ; cost 1.00
     2. !PICK-UP R1 LETTER OFFICE   ; cost 1.00
     ...
    11. !DROP R1 PARCEL OFFICE   ; cost 1.00

== robot starts in the office
   plan 1: 10 steps, cost 10.00          ← 같은 domain, 다른 problem
   ...

== lab not connected
   no plan                               ← 할 수 없으면 예외가 아니라 빈 결과
```

| 파일 | 내용 |
|---|---|
| `Program.cs` | 예제 목록. 번호를 주면 그 예제만 실행한다 |
| `Examples/DeliveryExample.cs` | 02번. domain(`BuildDomain`)과 problem(`MorningMail`, `Problem`)을 C# 빌더로 정의. `Problem`은 방 목록과 `Package` 레코드 같은 C# 데이터에서 사실 목록을 만든다. 같은 domain을 텍스트로 쓴 것이 [`delivery.lisp`](../../docs/getting-started/delivery.lisp)이고, 같은 계획을 낸다 |
| `Examples/Show.cs` | 결과 출력. 이 문서 5장의 코드 |
| `delivery.domain.json`, `morning-mail.problem.json` | 같은 domain과 problem을 JSON으로 쓴 것. 09번 예제와 CLI, [JSON으로 정의하기](#json으로-정의하기)에서 쓴다 |

CLI로도 `.lisp` 파일을 바로 풀 수 있다. 출력은 `plan.sh`(Lisp 원본)와 같은 형식이다.

```bash
dotnet run --project src/Shop3.Cli -- plan ../docs/getting-started/delivery.lisp
dotnet run --project src/Shop3.Cli -- plan --which all ../docs/getting-started/delivery.lisp
dotnet run --project src/Shop3.Cli -- --help
```

종료 코드는 Lisp 원본과 같다. 계획을 찾으면 `0`, 계획이 없거나 오류가 나면 `1`이다.

## 2. 핵심 개념

| 개념 | 뜻 | 텍스트 | C# 빌더 |
|---|---|---|---|
| **상태** | 지금 참인 사실들 | `(at r1 hall)` | `Fact("at", "r1", "hall")` |
| **오퍼레이터** | 더 쪼갤 수 없는 행동. 이름이 `!`로 시작하고 상태를 바꾼다 | `(:operator (!move ...) ...)` | `.Operator(Task("!move", ...), ...)` |
| **메서드** | 작업을 하위 작업으로 쪼개는 규칙 | `(:method (deliver ...) ...)` | `.Method(Task("deliver", ...), Branch(...))` |
| **작업** | 해야 할 일 | `(deliver-all)` | `Task("deliver-all")` |
| **변수** | 전제조건을 상태에 맞춰 보면서 값이 정해진다 | `?robot` | `Var("robot")` |

플래너는 작업 목록을 앞에서부터 꺼낸다. 오퍼레이터면 실행해서 상태를 바꾸고, 메서드면 하위 작업으로 바꿔 넣는다.
막히면 되돌아가서(backtrack) 다른 분기나 다른 변수 값을 시도한다. 자세한 설명은 [Lisp 안내서 3장](../../docs/getting-started/README.md#3-핵심-개념-4가지)에 있다.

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

Lisp 원본의 문법 그대로다. Lisp 원본의 예제와 문서를 그대로 쓸 수 있다.

```csharp
using Shop3;
using Shop3.Planning;

var lib = new Shop3Library();
lib.LoadFile("../docs/getting-started/delivery.lisp");   // defdomain + defproblem
PlanResult result = lib.FindPlans("morning-mail");      // 문제 이름 (대소문자 무관)
```

- 문자열에서 바로 읽으려면 `lib.LoadText("(defdomain ...) (defproblem ...)")`를 쓴다.
- 한 라이브러리에 파일을 여러 개 불러와도 된다. 도메인 파일과 문제 파일을 나누는 식이다.
- 문법은 [Lisp 안내서 4장](../../docs/getting-started/README.md#4-도메인-직접-작성하기)과 [`delivery.lisp`](../../docs/getting-started/delivery.lisp)의 주석을 본다.
- **불러올 때 검사한다.** 지원하지 않는 Lisp 식이나 `defprolem` 같은 오타는 불러오는 순간 `DomainParseException`이 난다(예: `undefined top-level form DEFPROLEM ... (misspelled defdomain/defproblem?)`).
- 보안상 읽는 즉시 코드를 실행하는 `#.`은 막혀 있다.

## 4. 방법 B — C# 빌더로 정의

같은 도메인을 C# 코드로 쓴다. 변수가 C# 지역 변수라서 **변수 이름 오타가 컴파일 오류가 된다.** 텍스트에서는 `?robto`라고 잘못 쓰면 조용히 새 변수가 되어 아무 값과 맞아 버린다.

[`DeliveryExample.cs`](../samples/GettingStarted/Examples/DeliveryExample.cs)에서 발췌:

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

실제 앱에서는 사실을 하나씩 적지 않고 C# 데이터에서 만든다. 예제의 `DeliveryExample.Problem`이 그렇게 한다. domain은 한 번 등록해 두고, 상황이 바뀔 때마다 새 problem을 만들어 푼다.

```csharp
public sealed record Package(string Name, string At, string Destination);

List<Atom> facts = [Fact("robot", "r1"), Fact("at", "r1", robotAt), Fact("hand-empty", "r1")];
foreach (var room in rooms)
    facts.AddRange([Fact("connected", "hall", room), Fact("connected", room, "hall")]);
foreach (var p in packages)
    facts.AddRange([Fact("at", p.Name, p.At), Fact("destination", p.Name, p.Destination)]);
Problem problem = new ProblemBuilder(name, "delivery").Facts([.. facts]).Tasks(Task("deliver-all")).Build();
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
| 분기가 하나인 메서드 `(:method [id] head pre subtasks)` | `.Method([id,] head, pre, subtasks..)` (조건이 없으면 `Always`) |
| `(:ordered ..)` / `(:unordered ..)` | `Ordered(..)` / `Unordered(..)` |
| 비용 (다섯째 자리) | `cost: 5` 또는 `cost: Fn(..)` |
| 공리 `(:- head body)` | `.Axiom(Fact(..), AxiomBranch(body))` |

전체 대응표는 [평가표 §3](evaluation/scorecard.md#텍스트-문법--빌더-대응표)에 있다. 더 큰 예제는 실험실 로봇 도메인 [`LabRobotDomain.cs`](../tests/Shop3.Scenarios/Domains/LabRobotDomain.cs)다.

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
| `Expansions`, `Inferences` | 탐색량. Lisp 원본 `Totals` 줄의 같은 이름 값과 같다(예제 `:all`: 42, 114) |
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

| `PlanOptions` | Lisp 원본 `find-plans` | 뜻 |
|---|---|---|
| `Which = First` (기본) / `All` / `Shallowest` / `AllShallowest` / `IdFirst` / `IdAll` / `Random` | `:which` | 탐색 방식 |
| `OptimizeCost = true` | `:optimize-cost t` | 더 싼 계획을 계속 찾는다 |
| `PlanNumLimit` | `:plan-num-limit` | `First`(와 `Random`)일 때 찾을 계획 수. 기본 1. `All`에는 적용되지 않는다 |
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
> `unbound variable: OFFICE` 오류가 난다. Lisp 원본도 똑같다(`The variable OFFICE is unbound`). 숫자 인자(`(call < ?n 3)`)는 따옴표가 필요 없다.
> 빌더의 `Test`/`Fn`은 이 처리를 대신 해 준다.

## JSON으로 정의하기

도메인과 문제를 **프로그램으로 생성**해서 넘기는 경우에는 JSON이 가장 편하다. Lisp 문법 문자열을 조립할 필요가 없고, 플래너를 돌리기 전에 실수를 잡아 준다.
같은 내용의 JSON과 `.lisp`는 똑같은 계획을 만든다. 모든 구문의 표기는 [JSON 형식 참고](json-format.md)에 있다.

배달 예제의 JSON은 [`delivery.domain.json`](../samples/GettingStarted/delivery.domain.json)과 [`morning-mail.problem.json`](../samples/GettingStarted/morning-mail.problem.json)이다. 일부만 보면 다음과 같다.

```json
{ "task": ["deliver-all"],
  "branches": [
    { "name": "next",
      "pre": [["destination", {"var": "pkg"}, {"var": "to"}], {"not": ["at", {"var": "pkg"}, {"var": "to"}]}],
      "subtasks": [["deliver", {"var": "pkg"}, {"var": "to"}], ["deliver-all"]] },
    { "name": "done", "pre": [], "subtasks": [] }
  ] }
```

도메인에서는 변수를 `{"var": "pkg"}`, 상수를 `{"const": "hall"}`로 **반드시 표시**한다. 표시 없는 문자열은 오류다(변수 표시를 빠뜨려 조용히 상수가 되는 실수를 막는다). 문제의 사실과 작업에서는 변수가 없으므로 `["at", "r1", "hall"]`처럼 맨 문자열을 쓴다.

### 불러오기

```csharp
using Shop3;
using Shop3.Json;

var lib = new Shop3Library();
var warnings = new List<JsonDiagnostic>();
var domain = ShopJson.ReadDomain(File.ReadAllText("delivery.domain.json"), lib.Functions, warnings);
lib.AddDomain(domain);
var problem = ShopJson.ReadProblem(File.ReadAllText("morning-mail.problem.json"), domain, warnings);
foreach (var w in warnings) Console.WriteLine($"{w.Path}: {w.Message}");
var result = lib.FindPlans(problem);   // 이후는 3~6장과 같다
```

- `ReadDomain`에는 `lib.Functions`를 넘긴다. 도메인이 `functions`로 선언한 C# 함수가 등록됐는지 읽을 때 확인한다. 함수는 7장처럼 `lib.Functions.Register`로 **먼저 등록**해 둔다.
- `ReadProblem`에 도메인을 넘기면 `tasks`의 작업 이름과 인자 개수도 검사한다. `domain` 인자를 생략하면 이 검사는 건너뛴다.
- 경고는 문서를 거부하지 않는다. `warnings`에 담긴 것을 로그로 남기거나 테스트에서 비어 있는지 확인한다.

### 경고

| 경고 | 뜻 |
|---|---|
| 변수가 한 번만 나옴 | 변수 이름 오타이거나 상수를 변수로 잘못 표시했을 가능성이 크다. 일부러 안 쓰는 변수는 `_`로 시작하는 이름을 쓴다 |
| head의 상수 | operator, method, axiom의 head 인자에 변수가 하나도 없다. 문법은 맞지만 생성 실수인 경우가 많다 |

```
operators[0].pre[0][2]: variable 'from' occurs only once in operator '!move'
methods[0].task[1]: argument 1 in the head of method 'go' is a constant (it contains no variable)
```

### 읽기 전에 확인하기: `Validate`

`Validate`는 예외를 던지지 않고 오류와 경고를 모두 돌려준다. 생성 쪽 단위 테스트에 알맞다.

```csharp
var r = ShopJson.Validate(json, lib.Functions);
Assert.True(r.IsValid, string.Join("\n", r.Errors.Select(e => $"{e.Path}: {e.Message}")));
Assert.Empty(r.Warnings);
```

### 오류는 JSON 경로와 함께

`ReadDomain`/`ReadProblem`은 문서에 오류가 있으면 `JsonFormatException`을 던진다. `Errors`에 **모든** 오류가 들어 있다(첫 오류만이 아니다).

```csharp
try { ShopJson.ReadDomain(json, lib.Functions); }
catch (JsonFormatException e)
{
    foreach (var d in e.Errors) Console.WriteLine($"{d.Path}: {d.Message}");
}
```

```
methods[0].branches[0].subtasks[0]: task '!move' has 1 argument, but its definitions take 2
methods[0].branches[0].subtasks[1]: task '!mvoe' is not defined by any operator or method
```

경로(`methods[0].branches[0].subtasks[1]`)는 JSON 문서 안의 위치다. 정의되지 않은 작업과 인자 개수 불일치는 `.lisp` 입력에서는 Lisp 원본처럼 "계획이 없다"로만 나타나지만, JSON에서는 오류로 거부한다.

### `.lisp`로 바꾸기와 CLI

JSON을 Lisp 원본으로 돌려 보려면 `.lisp`로 바꾼다.

```csharp
string lisp = ShopJson.ToLisp(File.ReadAllText("delivery.domain.json"));   // (DEFDOMAIN ...)
```

```bash
dotnet run --project src/Shop3.Cli -- to-lisp samples/GettingStarted/delivery.domain.json samples/GettingStarted/morning-mail.problem.json > delivery-from-json.lisp
../scripts/lisp/plan.sh delivery-from-json.lisp   # 같은 문서를 Lisp 원본으로 푼다
dotnet run --project src/Shop3.Cli -- validate samples/GettingStarted/delivery.domain.json samples/GettingStarted/morning-mail.problem.json
dotnet run --project src/Shop3.Cli -- plan samples/GettingStarted/delivery.domain.json samples/GettingStarted/morning-mail.problem.json
dotnet run --project src/Shop3.Cli -- plan --json samples/GettingStarted/delivery.domain.json samples/GettingStarted/morning-mail.problem.json   # 결과도 JSON으로
```

`validate`는 문서마다 오류와 경고를 경로와 함께 출력하고, 오류가 있으면 종료 코드 1을 돌려준다. `plan`은 `.json`과 `.lisp`를 섞어 받는다. `--json`을 주면 계획 결과를 JSON으로 출력한다(라이브러리에서는 `ShopJson.WritePlans(result, problem)`). 자세한 형식은 [JSON 형식 참고](json-format.md)를 본다.

## 8. 연습

`samples/GettingStarted/Examples/DeliveryExample.cs`를 고치고 `dotnet run --project samples/GettingStarted -- 2`로 확인한다.

1. `Mail`에서 letter의 `Destination: "lab"`을 `"roof"`로 바꾼다. 갈 수 없는 곳이라 `no plan`이 나온다(예외가 아니라 빈 결과).
2. `Problem`의 사실 목록(`facts`)에 `Fact("connected", "office", "lab")`과 `Fact("connected", "lab", "office")`를 추가한다. `one-step` 분기가 쓰여 `!MOVE R1 OFFICE LAB`이 나오고, 계획이 10단계로 줄어든다.
3. `facts`에 `Fact("robot", "r2")`, `Fact("at", "r2", "kitchen")`, `Fact("hand-empty", "r2")`를 추가한다. 소포 바로 옆에 r2가 있는데도 r1이 모든 배달을 한다. `deliver` 메서드는 `(robot ?robot)`을 만족하는 첫 값(r1)으로 계획을 완성하므로 r2를 시도할 일이 없다. 가까운 로봇을 고르게 하려면 `SortBy`나 전제조건을 바꿔야 한다.
4. `!move`의 전제조건에 `Test((string room) => room != "KITCHEN", to)`를 넣는다. 소포를 가지러 갈 수 없으니 `no plan`이 된다. 편지만이라도 배달하는 계획이 나오지 않는 이유는 다음 연습에서 알 수 있다.
5. `deliver-all` 메서드의 두 분기 순서를 바꾼다(`done`을 먼저). 0단계 계획 하나가 나온다. 한 메서드의 분기는 if / else-if처럼 **전제조건이 맞는 첫 분기만** 쓴다. 조건이 없는 `done`이 언제나 먼저 맞으므로 `next`는 시도되지 않는다. 4번에서 `next`가 실패해도 `done`으로 넘어가지 않는 것도 같은 이유다.

## 9. 테스트로 고정하고 Lisp 원본과 비교하기

### xUnit 테스트로 기대 계획 고정

```csharp
[Fact]
public void MorningMail_DeliversLetterFirst()
{
    var lib = new Shop3Library();
    lib.AddDomain(DeliveryExample.BuildDomain());

    var plan = lib.FindPlans(DeliveryExample.MorningMail()).Plans.Single();

    string[] firstSteps = ["(!MOVE R1 HALL OFFICE)", "(!PICK-UP R1 LETTER OFFICE)", "(!MOVE R1 OFFICE HALL)"];
    Assert.Equal(firstSteps, plan.Steps.Select(s => SExprPrinter.Print(s.Action)).Take(3));
    Assert.Equal(11, plan.Steps.Count);
    Assert.Equal("11.00", Numbers.FormatCost(plan.Cost));
}
```

저장소의 시나리오 테스트(`tests/Shop3.Scenarios`)는 `ScenarioAssert.Solves`로 같은 일을 한다. 다르면 처음 달라진 단계를 보여 준다.

### Lisp 원본과 비교

[ADR-001](adr/ADR-001-lisp-shop3-as-oracle.md)에 따라 정답은 Lisp 원본이다. 결과가 이상하면 같은 도메인을 `.lisp`로 써서 Lisp 원본으로 돌려 본다(Lisp 환경 설치는 [Lisp 안내서 1장](../../docs/getting-started/README.md#1-준비)).

```bash
../scripts/lisp/plan.sh my-domain.lisp           # Lisp 원본의 계획
scripts/compare-cli.sh my-domain.lisp         # Lisp 원본과 C# CLI를 함께 돌려 MATCH / MISMATCH
```

빌더 도메인은 `.lisp` 쌍둥이 파일을 만들어 비교한다. 실험실 예제가 그렇게 한다(`tests/fixtures/lab-robot/`).

## 10. 자주 겪는 문제

| 증상 | 원인과 해결 |
|---|---|
| 계획이 없다(`Plans.Count == 0`) | 전제조건을 만족하는 상태가 없다. 플래너는 이유를 알려 주지 않는다. 작은 문제로 줄이거나 `PlanTree`로 어디까지 갔는지 본다. 실험실 예제의 `FindBlockedRequests`처럼 C#에서 따로 확인하는 것도 방법이다 |
| 불가능한 요청이 하나만 있어도 아주 오래 걸린다 | 요청을 아무 순서로나 처리하게 두면, 실패를 확정하려고 순서 조합 전체를 탐색한다(요청 9건에서 1분 초과, Lisp 원본도 같음). `First(...)`로 지금 가능한 요청 하나를 고르는 식으로 쓴다(`LabRobotDomain.cs`의 `move-all`) |
| `unbound variable: ...` | 텍스트 `call`의 기호 인자에 따옴표가 없거나(7장), 식에 값이 정해지지 않은 변수를 썼다. Lisp 원본도 같은 오류를 낸다 |
| `.lisp`의 `2.5`와 C# `2.5`가 맞지 않는다 | C# `2.5`(double)는 Lisp `2.5d0`이다. `.lisp`의 `2.5`와 맞추려면 `2.5f`를 쓴다 |
| 같은 문제인데 결과가 Lisp 원본과 다르다 | 버그다. `.lisp`와 `plan.sh` 출력을 함께 남겨 알려 준다 |

오류는 모두 `Shop3Exception`을 상속한다. 읽기는 `ReaderException`, 불러오기는 `DomainParseException`, 식 계산은 `ShopEvaluationException`이다.
없는 도메인·문제 이름은 `KeyNotFoundException`, 취소는 `OperationCanceledException`이다.

### 서비스에 넣을 때

- `FindPlans`는 전용 스레드에서 탐색하고, 끝날 때까지 호출한 스레드를 막는다. UI나 요청 스레드에서는 `Task.Run`으로 감싼다.
- 도메인을 모두 불러오고 함수를 다 등록한 **뒤에는** 한 라이브러리에서 `FindPlans`를 동시에 여러 개 불러도 된다. 단, 등록한 C# 함수도 동시 호출에 안전해야 한다. 불러오기·등록과 계획 찾기를 동시에 하면 안 된다. 이 계약은 [ADR-007](adr/ADR-007-library-thread-safety.md)(제안 상태)에 있다.
- 응답 시간을 보장하려면 `TimeLimit`이나 `CancellationToken`을 쓴다.

## 11. 더 보기

- 실험실 로봇 도메인과 시나리오: `tests/Shop3.Scenarios/Domains/LabRobotDomain.cs`, `LabRobotScenarios.cs`
- Lisp 원본과 의도적으로 다른 점: [`docs/adr/`](adr/README.md) (ADR-002~007)
- 기능별 Lisp 원본 일치 현황과 성능: [평가표](evaluation/scorecard.md), [벤치마크](evaluation/benchmark.md)
- Lisp 원본의 예제 도메인: `../shop3/examples/`. `LoadFile`로 불러올 수 있다(예: `../shop3/examples/toy/basic-example.lisp`). 파일 안의 `defun`은 실행되지 않고 `lib.Warnings`에 `ignored top-level form DEFUN` 경고만 남는다. 도메인이 그 함수를 쓰면 같은 이름의 함수를 `lib.Functions.Register`로 C#에서 등록한다
