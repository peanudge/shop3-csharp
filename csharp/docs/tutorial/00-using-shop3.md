# 0장. SHOP3 써 보기: domain과 problem을 정의하고 plan을 얻는다

[← 전체 지도](README.md) · [1장 SymExpr →](01-symexpr.md) · 테스트: [`tests/Shop3.Tests/Tutorial/Ch00_UsingShop3Tests.cs`](../../tests/Shop3.Tests/Tutorial/Ch00_UsingShop3Tests.cs)

```bash
dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Tutorial.Ch00" --logger "console;verbosity=detailed"
```

엔진의 속을 보기 전에, 겉에서 SHOP3를 한 번 써 본다. 이 장의 배달 로봇 예제는 뒤의 모든 장에서 계속 쓴다. 쉬운 설명을 먼저 하고 용어는 뒤에 붙인다([ADR-014](../adr/ADR-014-explain-by-plain-question.md)). domain과 problem은 C# 빌더로 정의한다.

## 쉽게 말하면

SHOP3는 다음 질문에 답하는 프로그램이다.

> **"할 줄 아는 일과 지금 상황, 그리고 해 달라는 일을 알려 주면, 그 일을 해낼 동작 순서를 찾아 줄 수 있나?"**

```
domain   할 줄 아는 일        ─┐
problem  지금 상황 + 해 달라는 일 ─┼─▶  SHOP3  ─▶  plan  동작 순서
```

### 함수 호출 트리와 같다

SHOP3의 domain은 C#으로 치면 **함수 몇 개를 정의해 둔 것**과 비슷하다.

```csharp
// 큰 일: 더 작은 일로 나누는 함수 (SHOP3의 method)
void DeliverAll()
{
    if (아직 목적지에 없는 소포 pkg가 있으면) { Deliver(pkg, 목적지); DeliverAll(); }   // next 갈래
    else { }                                                                          // done 갈래
}

void GoTo(robot, to)
{
    if (robot이 이미 to에 있으면) { }                                                  // already-there
    else if (robot이 있는 from과 to가 바로 이어져 있으면) Move(robot, from, to);          // one-step
    else if (from과 to가 hall을 거쳐 이어져 있으면) { Move(robot, from, hall); Move(robot, hall, to); } // via-hall
}

// 기본 동작: 더 나누지 않는 API (SHOP3의 operator)
void Move(robot, from, to)
{
    // 할 수 있는 조건: robot이 from에 있고, from과 to가 이어져 있다
    // 하고 나면: robot은 더 이상 from에 있지 않고, to에 있다
}
```

problem은 "지금 세계가 어떤 상태인지"와 "어떤 함수를 불러 달라는지"(`DeliverAll()`)다. **plan은 이 호출이 끝까지 실행되었을 때 불린 기본 동작(`Move`, `PickUp`, `Drop`)의 기록**이다.

실제 C# 함수와 다른 점이 둘 있다.

- **실제로 움직이지 않는다.** `Move`는 로봇을 움직이지 않고, SHOP3가 머릿속에 들고 있는 세계(state)만 고친다. 그래서 막히면 고친 것을 되돌리고 다른 선택을 해 볼 수 있다.
- **선택지가 여럿이면 하나를 골라 보고, 막히면 다른 것을 고른다.** "아직 목적지에 없는 소포"가 둘이면 하나를 먼저 골라 끝까지 가 보고, 실패하면 다른 소포부터 다시 해 본다. 이 되돌아가기(backtracking)를 SHOP3가 알아서 한다.

이렇게 큰 일을 작은 일로 나무 모양으로 나눠 가며 plan을 찾는 방식을 **HTN**(Hierarchical Task Network) planning이라고 부른다.

### classical planning과 무엇이 다른가 — `Step0`

operator만 정의하고 할 일 하나를 주면 classical planning(STRIPS, PDDL)과 같아 보이지만, **"무엇을 할지 누가 정하느냐"** 가 다르다.

| | classical planning | HTN planning (SHOP3) |
|---|---|---|
| 주는 것 | operator + **목표 상태** ("letter가 lab에 있게 하라") | operator + **method** + **할 일** ("deliver-all을 하라") |
| planner가 푸는 질문 | "어떤 동작을 어떤 순서로 하면 목표 상태가 되나?" | "이 일을 내가 준 방법대로 나누면, 갈래와 빈칸을 어떻게 골라야 끝까지 되나?" |
| 동작을 고르는 주체 | planner가 operator 전체에서 직접 고른다 | method가 정한 동작만 쓴다. planner는 갈래와 빈칸의 값만 고른다 |
| 비유 | 내비게이션: 목적지만 주면 길을 찾는다 | 작업 지시서(SOP): 절차는 사람이 주고, 대상과 분기만 고른다 |

SHOP3에는 "이 상태가 되게 하라"는 입력이 없다. 할 일은 동작이나 일의 이름이지 상태가 아니다.

```
할 일 (!move r1 hall lab):
  1. !MOVE R1 HALL LAB
할 일 (at letter lab): ShopPlanningException: No method definition for task AT
```

동작 `(!move r1 hall lab)`을 할 일로 주면 그 동작 하나를 할 수 있는지만 확인한다. 상태 `(at letter lab)`을 할 일로 주면, `at`이라는 operator도 method도 없으므로 오류가 난다. Lisp 원본도 같은 문구를 낸다. 상태를 목표로 삼으려면 그 상태를 만드는 절차를 method로 써 줘야 한다. 0.3의 `go-to`가 "이미 거기 있으면 아무것도 하지 않음, 아니면 …"으로 시작하는 것이 그 관용구다. SHOP2 논문 §4도 목표 작업이 없는 SHOP에서 목표를 다루는 기본 방식으로 이 꼴을 쓴다([논문 요약](../references/shop-papers.md)).

**그래도 HTN이 classical planning보다 좁은 것은 아니다.** "할 수 있는 operator를 아무거나 하나 하고, 목표가 참이 될 때까지 다시"라는 method를 쓰면 SHOP3로도 classical planning을 흉내 낼 수 있다.

```
(achieve ?goal):
  목표가 이미 참이면 → 끝
  아니면 → 할 수 있는 operator 아무거나 하나 → (achieve ?goal)
```

연구에서도 HTN planning은 classical planning을 포함하고, 표현력이 엄밀히 더 큰 방식이라고 본다. classical planning으로 나타낼 수 있는 문제는 모두 HTN으로 나타낼 수 있지만, 그 반대는 성립하지 않는다(Erol, Hendler, Nau. "HTN Planning: Complexity and Expressivity". *AAAI-94*, 1994). SHOP2 논문 §6.1이 이 결과를 소개한다(Nau 외. "SHOP2: An HTN Planning System". *JAIR* 20, 2003, [논문 요약](../references/shop-papers.md)).

다만 위처럼 흉내 내면 HTN의 장점이 사라진다.

- **HTN이 빠른 이유:** 사람이 준 절차 안에서만 고르므로 따져 볼 경우가 적다. 절차 없이 "아무 operator나"를 고르면 모든 동작 조합을 따지는 탐색이 된다.
- **HTN이 예측 가능한 이유:** plan이 항상 정해 둔 절차를 따른다. 실험실 자동화처럼 정해진 순서를 지켜야 하는 일에 맞는다.
- **대가:** 절차를 사람이 써야 한다. method에 없는 방법은 아무리 좋아도 찾지 못한다. 0.7에서 cost 9인 plan을 찾을 수 있었던 것도 `deliver-all`이 "아무 소포나 하나 골라라"라고 선택을 열어 두었기 때문이다.

정리하면, classical planning은 **어디로 가야 하는지**를 주고 길을 찾게 하는 방식이다. HTN은 **어떻게 하는지**를 주고 그 안의 세부를 채우게 하는 방식이다.

## 예제: 배달 로봇

```
            office
              │
  kitchen ── hall ── lab
```

- 로봇 `r1`은 `hall`에 있고 손이 비어 있다.
- 편지 `letter`는 `office`에 있고 `lab`으로 가야 한다.
- 소포 `parcel`은 `kitchen`에 있고 `office`로 가야 한다.
- 방은 모두 `hall`을 통해서만 이어진다.

할 일: 소포를 모두 목적지로 배달하라(`deliver-all`).

## 0.1 problem: "지금 상황은 무엇이고, 무엇을 해 달라는가?" — `Step1`

```csharp
using static Shop3.Building.Dsl;

Problem problem = new ProblemBuilder("morning-mail", "delivery")
    .Facts(
        Fact("robot", "r1"), Fact("at", "r1", "hall"), Fact("hand-empty", "r1"),
        Fact("connected", "hall", "office"), Fact("connected", "office", "hall"),
        Fact("connected", "hall", "lab"), Fact("connected", "lab", "hall"),
        Fact("connected", "hall", "kitchen"), Fact("connected", "kitchen", "hall"),
        Fact("at", "letter", "office"), Fact("destination", "letter", "lab"),
        Fact("at", "parcel", "kitchen"), Fact("destination", "parcel", "office"))
    .Tasks(Task("deliver-all"))
    .Build();
```

```
사실 13개:
  (ROBOT R1)
  (AT R1 HALL)
  (HAND-EMPTY R1)
  (CONNECTED HALL OFFICE)
  …
  (DESTINATION PARCEL OFFICE)
할 일: (:ORDERED (:TASK DELIVER-ALL))
```

- **지금 상황**은 사실(fact)의 목록이다. `Fact("at", "r1", "hall")`은 "r1이 hall에 있다"는 사실 하나다. 첫 칸(`at`)이 관계의 이름, 나머지가 대상이다.
- **목록에 없는 사실은 거짓이다.** `(connected office lab)`이 없으므로 office와 lab은 바로 이어져 있지 않다. "모르는 것"은 없고, 적히지 않은 것은 모두 거짓으로 본다.
- `connected`를 양쪽 방향으로 모두 적은 것도 그 때문이다. `(connected hall office)`만 적으면 office에서 hall로는 갈 수 없다.
- 관계 이름(`at`, `connected`, `destination`)은 미리 선언하지 않는다. 쓰는 순간 생긴다.
- **해 달라는 일**은 task의 목록이다. 여기서는 `deliver-all` 하나다. 출력의 `(:ORDERED (:TASK …))`는 "적힌 순서대로 하라"는 표시를 SHOP3가 붙인 것이다.

| 쉬운 말 | SHOP3 용어 | C# |
|---|---|---|
| 지금 상황(사실 목록) | initial state, 사실 하나는 logical atom | `ProblemBuilder.Facts`, `Problem.State` |
| 관계의 이름 | predicate | `Fact`의 첫 인자 |
| 해 달라는 일 | task list | `ProblemBuilder.Tasks`, `Problem.Tasks` |

## 0.2 operator: "이 동작은 언제 할 수 있고, 하면 무엇이 바뀌나?" — `Step2`

```csharp
var robot = Var("robot"); var from = Var("from"); var to = Var("to");

new DomainBuilder("delivery")
    .Operator(Task("!move", robot, from, to),
        pre: And(Fact("at", robot, from), Fact("connected", from, to)),   // 언제 할 수 있나
        delete: [Fact("at", robot, from)],                                  // 하면 사라지는 사실
        add: [Fact("at", robot, to)])                                       // 하면 생기는 사실
```

```
head          (!MOVE ?ROBOT ?FROM ?TO)
precondition  ((AT ?ROBOT ?FROM) (CONNECTED ?FROM ?TO))
delete list   ((AT ?ROBOT ?FROM))
add list      ((AT ?ROBOT ?TO))
cost          1.0
```

operator는 더 나누지 않는 **기본 동작**이다. 네 부분으로 이루어진다.

| 부분 | 묻는 질문 | `!move`에서 |
|---|---|---|
| head | "이 동작의 이름과 인자는?" | `(!move ?robot ?from ?to)` |
| precondition | "언제 할 수 있나?" | robot이 from에 있고, from과 to가 이어져 있을 때 |
| delete list | "하면 어떤 사실이 사라지나?" | robot이 from에 있다는 사실 |
| add list | "하면 어떤 사실이 생기나?" | robot이 to에 있다는 사실 |
| cost | "얼마나 드나?" | 적지 않으면 1 |

- `Var("robot")`은 **빈칸**(variable)이다. 실제로 쓸 때 `r1`, `hall` 같은 값이 채워진다(2장). C# 지역 변수라서 이름을 잘못 쓰면 컴파일 오류가 난다.
- 이름이 `!`로 시작하면 기본 동작(primitive task)이다. plan에는 이 동작들만 남는다.
- 출력의 `?ROBOT`은 빈칸의 SHOP3 표기다. 빌더가 만든 것은 SHOP3 원본 문법 `(:operator (!move ?robot ?from ?to) …)`과 같은 데이터다(0.8, 1장).

## 0.3 method: "이 일은 어떤 작은 일들로 나누나? 상황마다 어떻게 다르게 나누나?" — `Step3`

```csharp
.Method(Task("go-to", robot, to),
    Branch("already-there", Fact("at", robot, to)),                     // 이미 있으면: 할 일 없음
    Branch("one-step",
        And(Fact("at", robot, from), Fact("connected", from, to)),      // 바로 이어져 있으면
        Task("!move", robot, from, to)),                                //   한 번 이동
    Branch("via-hall",
        And(Fact("at", robot, from), Fact("connected", from, "hall"), Fact("connected", "hall", to)),
        Task("!move", robot, from, "hall"), Task("!move", robot, "hall", to)))   // hall을 거쳐 두 번 이동
```

```
head (GO-TO ?ROBOT ?TO)
  ALREADY-THERE  조건 ((AT ?ROBOT ?TO))
                 할 일 (:ORDERED (:TASK !!INOP))
  ONE-STEP       조건 ((AT ?ROBOT ?FROM) (CONNECTED ?FROM ?TO))
                 할 일 (:ORDERED (:TASK !MOVE ?ROBOT ?FROM ?TO))
  VIA-HALL       조건 ((AT ?ROBOT ?FROM) (CONNECTED ?FROM HALL) (CONNECTED HALL ?TO))
                 할 일 (:ORDERED (:TASK !MOVE ?ROBOT ?FROM HALL) (:TASK !MOVE ?ROBOT HALL ?TO))
```

method는 **큰 일을 작은 일로 나누는 방법**이다. 상황에 따라 나누는 방법이 다르므로 갈래(branch)를 여럿 둔다. 갈래마다 "언제"(조건)와 "무엇으로 나누나"(할 일 목록)가 있다.

- **갈래는 적힌 순서대로 보고, 조건이 맞는 첫 갈래 하나만 쓴다.** C#의 `if … else if …`와 같다. 앞 갈래의 조건이 맞았는데 그 뒤의 일이 막히면, 다음 갈래로 넘어가지 않고 실패한다(0.6에서 확인한다).
- 조건 안의 `?from`은 head에 없는 빈칸이다. 값은 지금 상황에서 찾아 채운다. "robot은 지금 어디에 있나?"를 state에 묻는 것이다(2장 "planner에서 어디에 쓰나"의 2번).
- `already-there`처럼 할 일이 없는 갈래는 SHOP3가 아무것도 하지 않는 내부 동작 `!!INOP`으로 채워 둔다(1장 1.9.4).

나머지 두 method도 같은 방식이다.

```csharp
.Method(Task("deliver", pkg, to),                                       // 소포 하나 배달하기
    Branch(And(Fact("at", pkg, from), Fact("robot", robot)),
        Task("go-to", robot, from), Task("!pick-up", robot, pkg, from),
        Task("go-to", robot, to), Task("!drop", robot, pkg, to)))
.Method(Task("deliver-all"),                                            // 모두 배달하기
    Branch("next", And(Fact("destination", pkg, to), Not(Fact("at", pkg, to))),
        Task("deliver", pkg, to), Task("deliver-all")),                 //   하나 배달하고 다시 자기 자신
    Branch("done"))                                                     //   남은 것이 없으면 끝
```

`deliver-all`은 할 일 목록에 자기 자신을 넣어 **반복**을 표현한다. 재귀 함수와 같다. `done` 갈래는 조건이 없으므로 항상 맞는다. 재귀의 종료 조건이다.

| 쉬운 말 | SHOP3 용어 | C# |
|---|---|---|
| 기본 동작 | operator, 그 이름은 primitive task | `DomainBuilder.Operator`, `OperatorDef` |
| 큰 일 | compound task | `Task("go-to", …)` |
| 큰 일을 나누는 방법 | method | `DomainBuilder.Method`, `MethodDef` |
| 갈래 | (precondition, tail) 쌍 | `Branch`, `MethodBranch` |
| 갈래의 할 일 목록 | tail | `MethodBranch.TaskNet` |

## 0.4 plan 얻기 — `Step4`

```csharp
var lib = new Shop3Library();
lib.AddDomain(domain);
PlanResult result = lib.FindPlans(problem);

foreach (var step in result.Plans[0].Steps)
    Console.WriteLine($"{step.Operator} {string.Join(' ', step.Arguments)}");
```

```
 1. !MOVE R1 HALL OFFICE
 2. !PICK-UP R1 LETTER OFFICE
 3. !MOVE R1 OFFICE HALL
 4. !MOVE R1 HALL LAB
 5. !DROP R1 LETTER LAB
 6. !MOVE R1 LAB HALL
 7. !MOVE R1 HALL KITCHEN
 8. !PICK-UP R1 PARCEL KITCHEN
 9. !MOVE R1 KITCHEN HALL
10. !MOVE R1 HALL OFFICE
11. !DROP R1 PARCEL OFFICE
cost 11.00
```

로봇이 office에 가서 편지를 집고, hall을 거쳐 lab에 내려놓는다. 다시 hall을 거쳐 kitchen에서 소포를 집어 office에 내려놓는다. operator마다 cost가 1이므로 전체 cost는 11이다.

| `PlanResult` | 뜻 |
|---|---|
| `Plans` | 찾은 plan 목록. 기본 설정은 처음 찾은 plan 하나다 |
| `Plans[i].Steps` | 동작 순서. `step.Operator`는 `!MOVE`, `step.Arguments`는 `[R1, HALL, OFFICE]` |
| `Plans[i].Cost` | 전체 cost |
| `TimedOut` | 시간 제한에 걸려 멈췄는지 |

이름이 대문자로 나오는 것은 SHOP3가 이름을 대문자로 바꿔 저장하기 때문이다(1장 1.1).

## 0.5 plan의 각 줄은 어디서 왔나? — `Step5`

`PlanTree = true`로 찾으면, 각 동작이 어떤 일을 어떤 갈래로 나누다가 나왔는지 나무로 볼 수 있다.

```csharp
var result = lib.FindPlans(problem, new PlanOptions { PlanTree = true });
```

```
(DELIVER-ALL)   ← NEXT 갈래
  (DELIVER LETTER LAB)   ← #:METH-DELIVER/G1 갈래
    (GO-TO R1 OFFICE)   ← ONE-STEP 갈래
      (!MOVE R1 HALL OFFICE)
    (!PICK-UP R1 LETTER OFFICE)
    (GO-TO R1 LAB)   ← VIA-HALL 갈래
      (!MOVE R1 OFFICE HALL)
      (!MOVE R1 HALL LAB)
    (!DROP R1 LETTER LAB)
  (DELIVER-ALL)   ← NEXT 갈래
    (DELIVER PARCEL OFFICE)   ← #:METH-DELIVER/G1 갈래
      (GO-TO R1 KITCHEN)   ← VIA-HALL 갈래
        (!MOVE R1 LAB HALL)
        (!MOVE R1 HALL KITCHEN)
      (!PICK-UP R1 PARCEL KITCHEN)
      (GO-TO R1 OFFICE)   ← VIA-HALL 갈래
        (!MOVE R1 KITCHEN HALL)
        (!MOVE R1 HALL OFFICE)
      (!DROP R1 PARCEL OFFICE)
    (DELIVER-ALL)   ← NIL 갈래
```

0.4의 plan 11줄은 이 나무의 잎(`!`로 시작하는 줄)을 위에서 아래로 읽은 것이다.

- `(GO-TO R1 OFFICE)`는 hall과 office가 바로 이어져 있어서 `one-step` 갈래로 나뉘었다. `(GO-TO R1 LAB)`은 office에서 출발하므로 `via-hall`로 나뉘었다. 같은 일이라도 그때의 상황에 따라 다른 갈래를 쓴다.
- `deliver`의 갈래에는 이름을 붙이지 않았으므로 SHOP3가 `#:METH-DELIVER/G1` 같은 이름을 지어 붙였다.
- 마지막 `(DELIVER-ALL)`은 남은 소포가 없어 `done` 갈래로 끝난 것이다. 할 일이 없는 갈래는 나무에 갈래 이름이 남지 않아 `NIL`로 나온다.

Lisp 원본으로 같은 domain을 풀어도(`scripts/lisp/plan.sh --tree docs/getting-started/delivery.lisp`) 같은 나무가 나온다. SHOP3가 지어 붙인 갈래 이름의 번호만 다르다.

## 0.6 상황을 바꾸면 plan이 바뀐다 — `Step6`

**(a) 로봇이 office에서 시작하면**

```
 1. !PICK-UP R1 LETTER OFFICE
 2. !MOVE R1 OFFICE HALL
 …
10. !DROP R1 PARCEL OFFICE
cost 10.00
```

편지가 있는 곳에서 시작하므로 첫 이동이 없어진다. `(go-to r1 office)`가 `already-there` 갈래로 나뉘었다.

**(b) lab으로 가는 길이 없으면**

```
plan 없음
```

`(connected hall lab)`과 `(connected lab hall)`을 빼면 편지를 lab에 가져갈 수 없다. 이때 결과는 예외가 아니라 **빈 `Plans`** 다(`TimedOut`은 거짓).

`deliver-all`의 `done` 갈래는 조건이 없으니 "아무것도 하지 않는 plan"이 나올 것 같지만 그렇지 않다. 아직 배달할 편지가 있어서 `next` 갈래의 조건이 맞았고, 0.3에서 본 것처럼 조건이 맞은 갈래가 막히면 다음 갈래로 넘어가지 않는다. SHOP3는 `next` 갈래 안에서 고를 수 있는 다른 선택(소포부터 배달하기)을 모두 해 본 뒤 실패를 돌려준다.

## 0.7 처음 찾은 plan이 가장 싼 plan은 아니다 — `Step7`

```csharp
lib.FindPlans(problem, new PlanOptions { Which = Which.All });          // 가능한 plan 모두
lib.FindPlans(problem, new PlanOptions { OptimizeCost = true });        // 가장 싼 plan
```

```
가능한 plan 2개, cost: 11.00, 9.00
가장 싼 plan:
 1. !MOVE R1 HALL KITCHEN
 2. !PICK-UP R1 PARCEL KITCHEN
 3. !MOVE R1 KITCHEN HALL
 4. !MOVE R1 HALL OFFICE
 5. !DROP R1 PARCEL OFFICE
 6. !PICK-UP R1 LETTER OFFICE
 7. !MOVE R1 OFFICE HALL
 8. !MOVE R1 HALL LAB
 9. !DROP R1 LETTER LAB
cost 9.00
```

소포를 먼저 배달하면, office에 소포를 내려놓은 김에 그 자리에서 편지를 집을 수 있어서 두 걸음이 줄어든다.

두 plan의 차이는 `next` 갈래의 조건 "아직 목적지에 없는 소포 `?pkg`가 있나?"의 답을 무엇부터 쓰느냐다. 답이 letter와 parcel 둘이고, SHOP3는 letter부터 써 본다. 그래서 처음 찾은 plan은 cost 11이다. SHOP3는 기본적으로 **처음 찾은 plan**을 돌려준다. 더 나은 plan이 필요하면 `OptimizeCost`를 켜거나, 좋은 plan이 먼저 나오도록 method의 갈래와 조건의 순서를 정한다.

| `PlanOptions` | 뜻 |
|---|---|
| `Which = Which.First` (기본) | 처음 찾은 plan 하나 |
| `Which = Which.All` | 가능한 plan 모두 |
| `OptimizeCost = true` | 가장 싼 plan |
| `TimeLimit` | 찾는 데 쓸 시간의 한도 |
| `PlanTree = true` | 0.5의 나무도 함께 |

## 0.8 빌더로 쓴 domain은 SHOP3 원본 문법과 같은 것이 된다 — `Step8`

같은 domain을 SHOP3 원본 문법으로 쓴 파일이 있다([`../docs/getting-started/delivery.lisp`](../../../docs/getting-started/delivery.lisp)).

```lisp
(:operator (!move ?robot ?from ?to)
           ((at ?robot ?from) (connected ?from ?to))
           ((at ?robot ?from))
           ((at ?robot ?to)))
```

```
operator 4개 같음, plan 같음 (11단계)
```

빌더로 만든 domain과 이 파일을 읽은 domain은 operator의 다섯 부분(head, precondition, delete list, add list, cost)이 모두 같고, 같은 plan을 낸다. 빌더는 이 텍스트와 **같은 데이터**를 C# 코드로 만들어 줄 뿐이다. 이 데이터가 1장의 SymExpr다. JSON으로 쓴 domain(`samples/GettingStarted/delivery.domain.json`)도 마찬가지로 같은 데이터가 된다(1장 1.9.5).

operator는 `!!INOP` 하나가 더 있어 넷이다. SHOP3가 모든 domain에 넣어 두는 "아무것도 하지 않는" 내부 동작이다(0.3의 `already-there`).

## 이 plan이 나오기까지 엔진 안에서 일어난 일

`FindPlans` 한 번 안에서 다음 일들이 일어났고, 1장부터 한 장씩 그 속을 연다.

| 일어난 일 | 예 | 장 |
|---|---|---|
| domain과 problem이 데이터(SymExpr)가 된다 | `Fact("at", "r1", "hall")` → `(AT R1 HALL)` | 1장 |
| 빈칸에 들어갈 값을 알아낸다 | head `(!move ?robot ?from ?to)` ~ task `(!move r1 hall office)` | 2장 |
| 지금 상황을 저장하고, 동작마다 고치고, 막히면 되돌린다 | `(at r1 hall)`을 지우고 `(at r1 office)`를 더함 | 3장 |
| 조건이 맞는지 확인하고 답을 찾는다 | "아직 목적지에 없는 소포는?" → letter, parcel | 4장 |
| 조건 안의 계산을 한다 | (이 예제에는 없음) `(call + ?x 1)` | 5장 |
| 빌더·텍스트·JSON을 `OperatorDef`, `MethodDef`로 읽는다 | 0.8 | 6장 |
| operator를 적용한다 | `!move`의 delete list와 add list | 7장 |
| method로 큰 일을 나눈다 | `go-to` → `one-step` 갈래 | 8장 |
| 고를 것이 여럿이면 하나씩 해 보고, 막히면 되돌아간다 | letter부터 / parcel부터 | 9장 |
| 이 모든 것을 `Shop3Library`가 묶는다 | `AddDomain`, `FindPlans` | 10장 |

## 바꿔 보기

테스트 파일을 고쳐서 돌려 보고, 예상과 같은지 확인한다.

1. `Step4`에서 parcel의 목적지를 `lab`으로 바꾼다. plan은 몇 단계가 되는가?
2. `Map`에 `Fact("connected", "office", "lab")`과 `Fact("connected", "lab", "office")`를 더한다. 0.5의 나무에서 어느 `go-to`의 갈래가 바뀌는가?
3. `go-to`의 갈래 순서를 바꿔 `via-hall`을 `one-step`보다 앞에 둔다. plan이 어떻게 되는가? 갈래 순서가 왜 중요한지 생각해 본다.
4. `Step6` (b)에서 `deliver-all`의 `done` 갈래를 `next`보다 앞에 두면 무엇이 나오는가?
5. `!move`에 `cost: 2`를 주고 `Step7`을 다시 돌린다. 가장 싼 plan이 바뀌는가?

## 정리

- SHOP3는 domain(할 줄 아는 일)과 problem(지금 상황, 해 달라는 일)을 받아 plan(동작 순서)을 찾는다.
- problem의 상황은 사실의 목록이다. 적히지 않은 사실은 거짓이다.
- operator는 기본 동작이다. "언제 할 수 있나"(precondition)와 "하면 무엇이 바뀌나"(delete list, add list)로 정의한다.
- method는 큰 일을 작은 일로 나누는 방법이다. 갈래를 순서대로 보고 조건이 맞는 첫 갈래 하나만 쓴다(`if … else if`).
- plan은 큰 일을 나눠 간 나무의 잎을 순서대로 읽은 것이다. 고를 것이 여럿이면 SHOP3가 하나씩 해 보고 막히면 되돌아간다.
- 기본으로 돌려주는 plan은 처음 찾은 plan이고, 가장 싼 plan이 아닐 수 있다.
- 빌더, 원본 문법 텍스트, JSON은 모두 같은 데이터(SymExpr)가 된다. 1장은 그 데이터에서 시작한다.

## 다음 장

[1장 **SymExpr**](01-symexpr.md): 빌더와 텍스트가 만든 "같은 데이터"는 정확히 무엇이고, planner는 왜 지식을 그 모양으로 다루는가?
