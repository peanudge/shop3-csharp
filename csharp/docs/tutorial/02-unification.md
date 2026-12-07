# 2장. unification: `(at ?r ?x)`와 `(at r1 hall)`은 어떻게 맞춰지는가

[← 전체 지도](README.md) · [← 1장 SymExpr](01-symexpr.md) · 테스트: [`tests/Shop3.Tests/Tutorial/Ch02_UnificationTests.cs`](../../tests/Shop3.Tests/Tutorial/Ch02_UnificationTests.cs)

```bash
dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Tutorial.Ch02" --logger "console;verbosity=detailed"
```

이 장은 [ADR-014](../adr/ADR-014-explain-by-plain-question.md)에 따라 쉬운 설명을 먼저 하고, 용어와 코드는 뒤에서 다룬다.

## 쉽게 말하면

unification은 다음 질문에 답하는 일이다.

> **"두 식을 같게 만들 수 있나? 있다면 빈칸에 무엇이 들어가야 하나?"**

SHOP3에서 빈칸은 `?`로 시작하는 이름(variable)으로 쓴다. 두 식을 위아래로 놓고 같은 자리끼리 맞대 본다.

```
(at  ?robot  hall)        "로봇 [  ?  ] 이(가) hall 에 있다"
(at  r1      hall)        "로봇   r1    이(가) hall 에 있다"
 ↕     ↕      ↕
같음  빈칸    같음
```

두 식이 같아지려면 빈칸 `?robot`에는 `r1`이 들어가야 한다. 그래서 답은 `?robot = r1`이다. 이렇게 찾은 "빈칸 = 값"의 쌍 하나를 **binding**이라고 부른다.

### 방정식과 같다

```
x + 2 = 5     →  x = 3
```

`x`에 1, 2, 3을 차례로 넣어 보지 않아도, 양쪽이 같아야 한다는 조건 때문에 `x = 3`이 정해진다. unification도 그렇다. `?robot`에 로봇 이름을 하나씩 넣어 보지 않는다. 두 식이 같아야 하므로 맞은편에 있는 `r1`이 곧 답이다. 그래서 planner는 로봇 목록을 미리 몰라도 된다.

### "비교"는 `==`가 아니다

`==`는 "같은가?"만 묻고 참이나 거짓을 돌려준다. unification은 "**같게 만들 수 있나?**"를 묻고, 만들 수 있으면 그 방법(binding)까지 돌려준다.

자리마다 하는 일은 넷뿐이다.

| 맞댄 두 칸 | "같게 만들 수 있나?" | 결과 |
|---|---|---|
| `hall` / `hall` | 이미 같다 | 통과 |
| `?robot` / `r1` | 빈칸이니 `r1`로 정하면 같아진다 | `?robot = r1` |
| `(box ?y)` / `(box b)` | 둘 다 리스트다. 안으로 들어가 같은 일을 한다 | `?y = b` |
| `hall` / `office` | 둘 다 정해진 값인데 다르다. 바꿀 방법이 없다 | 실패 |

빈칸은 아직 값이 정해지지 않았으니 상대에 맞출 수 있다. 정해진 값끼리는 맞출 수 없으니 다르면 실패다. 코드도 이 표 그대로다(`src/Shop3/Unification/Unifier.cs:32`, 안전장치인 occurs check는 빼고 줄였다).

```csharp
if (Lisp.Equal(e1, e2)) return Bindings.Empty;         // 이미 같으면 통과
if (IsVar(e1)) return Bindings.Empty.Bind(e1, e2);     // 왼쪽이 빈칸이면 오른쪽 값으로 정한다
if (IsVar(e2)) return Bindings.Empty.Bind(e2, e1);     // 오른쪽이 빈칸이면 왼쪽 값으로 정한다
return null;                                           // 정해진 값끼리 다르면 실패
```

### C# 패턴 매칭과 비슷하지만, 양쪽에 빈칸이 있어도 된다

```csharp
if (atom is ("at", var robot, "hall"))   // robot = "r1"
```

`var robot`이 빈칸이다. 차이는 하나다. 패턴 매칭은 패턴 쪽에만 빈칸이 있지만, unification은 **양쪽 모두** 빈칸을 가질 수 있다.

```
(at ?robot hall)
(at r1     ?room)     →  ?robot = r1,  ?room = hall
```

### 제네릭 타입 추론과 같은 원리다

C# 컴파일러가 제네릭 메서드의 타입 인자를 알아내는 일도 unification과 거의 같다.

```csharp
T Max<T>(T a, T b)

Max(3, 5)       // T ~ int, T ~ int     → 같게 만들 수 있다. T = int
Max(3, "a")     // T ~ int, T ~ string  → 같은 T에 다른 값 → 실패 (컴파일 오류 CS0411)
```

| 타입 추론 | unification |
|---|---|
| 타입 매개변수 `T` | 빈칸(variable) `?x` |
| 선언 `Max<T>(T a, T b)`와 호출 `Max(3, 5)`를 맞댄다 | operator head `(!move ?r ?from ?to)`와 task `(!move r1 hall office)`를 맞댄다 |
| `T = int` | `?r = r1` |
| 두 `T`가 같은 타입이어야 한다 | 같은 이름의 빈칸에는 같은 값이 들어간다 |
| 결과: "이 호출이 맞나?" + "`T`는 무엇인가?" | 결과: "이 정의를 써도 되나?" + "빈칸에는 무엇이 들어가나?" |

마지막 줄이 unification의 쓰임새를 요약한다. 컴파일러가 타입 추론 한 번으로 **호출이 맞는지 판단하면서 동시에 `T`를 알아내듯**, planner는 unification 한 번으로 **"이 operator나 method를, 이 대상으로 써도 되나?"를 판단하면서 동시에 그 대상이 무엇인지** 알아낸다.

차이도 하나 있다. C#은 암시적 변환을 허용하므로 `Max(3, 5L)`은 `int`를 `long`으로 바꿔 `T = long`으로 성공한다. unification은 변환하지 않는다. 값을 `EQUAL`로만 비교하므로 `37`과 `37.0`은 맞지 않는다(2.5). F#이나 Haskell의 타입 추론(Hindley–Milner)은 변환이 없어서 unification을 그대로 쓴다.

### 같은 이름의 빈칸에는 같은 값이 들어간다

```
(at ?x ?x)            "?x 가 ?x 에 있다"
(at r1 hall)          →  ?x = r1 로 정했는데 뒤에서 hall 과 맞대야 한다 → 실패
```

앞에서 정한 값은 뒤에서도 그대로 쓴다. 이 규칙 덕분에 "집어 든 로봇과 옮기는 로봇이 같은 로봇"이라는 연결을 표현할 수 있다.

### "값을 채운다"는 다음 단계다

unification은 빈칸의 값을 **알아내는** 일까지만 한다. 알아낸 값을 다른 식에 **채워 넣는** 일은 substitution(대입)이라는 별도 단계다.

```
unification:   (!move ?r ?from ?to) ~ (!move r1 hall office)   →  ?r=r1, ?from=hall, ?to=office
substitution:  add list (at ?r ?to) 에 채움                      →  (at r1 office)
```

## planner에서 어디에 쓰나

"빈칸이면 상대 값으로 정한다"는 규칙 하나로, planner는 **"이 빈칸에 들어갈 값을 어디서 받아 오나?"** 에 답한다. 값을 받아 오는 상대에 따라 쓰임이 셋이다.

**1. task의 인자를 받는다: 함수 호출과 같다**

```
operator head:  (!move ?r  ?from ?to)        ← void Move(r, from, to)        함수 선언
task:           (!move r1  hall  office)     ← Move("r1", "hall", "office")  함수 호출
unification:    ?r = r1, ?from = hall, ?to = office                          매개변수에 인자가 들어감
```

method의 head와 compound task도 같다(`src/Shop3/Planning/OperatorApplication.cs:44`, `TaskReduction.cs:335`).

**2. state에 질문하고 답을 받는다**

```
precondition:   (at ?r hall)      "hall 에 있는 로봇은 누구?"
state의 사실:    (at r1 hall)
unification:    ?r = r1           ← 이번에는 답이 state 쪽에서 온다
```

1번과 방향이 반대지만 같은 규칙으로 처리된다(`src/Shop3/Proving/TheoremProver.cs:435`).

**3. 아직 모르는 두 빈칸을 묶어 둔다**

```
?x ~ ?y   →  ?x = ?y      "둘은 같은 것"이라고만 적어 둔다. 하나가 정해지면 다른 하나도 정해진다.
```

**operator 하나가 처리되는 흐름**

```
task (!move r1 hall office)
   │ ① head와 unification         → ?r=r1, ?from=hall, ?to=office      인자 받기
   ▼
precondition ((at r1 hall) (connected hall office))
   │ ② state에 질문: 둘 다 사실인가?                                   답 받기
   ▼
delete list (at r1 hall), add list (at r1 office)
   │ ③ 알아낸 값을 채워 state를 고친다                                 substitution
   ▼
plan step (!move r1 hall office)
```

빈칸 하나가 한 번 정해지면 precondition, delete list, add list, plan step에 똑같이 퍼진다. 같은 이름의 빈칸에는 같은 값이 들어가기 때문이다.

## 용어

이제 위의 설명에 SHOP3 매뉴얼의 이름을 붙인다("The SHOP Unifier" 장, `../shop3/docs/shop3-manual.texinfo:2659`, [ADR-013](../adr/ADR-013-shop3-terminology.md)).

| 쉬운 말 | SHOP3 용어 | C# |
|---|---|---|
| 빈칸 | variable (`?`로 시작하는 symbol) | `Symbol.IsVariable` |
| "빈칸 = 값" 한 쌍 | binding | `Bindings`의 한 칸 |
| 그 쌍들의 목록 | binding list (= substitution) | `Bindings` |
| 두 식을 같게 만드는 binding list 찾기 | unification. 찾은 binding list를 unifier라고 한다 | `Unifier.Unify` |
| 알아낸 값을 식에 채우기 | (apply) substitution | `Unifier.Substitute`, `Substitution.Apply` |

## 코드 위치

| 하는 일 | C# | Lisp 원본 (`../shop3/unification/unify.lisp`) |
|---|---|---|
| 두 식 맞추기 | `Unifier.Unify` (`src/Shop3/Unification/Unifier.cs:16`), 본체 `UnifyRaw`(`:19`) | `unify` (`:318`) |
| 칸 하나 맞추기 | `Unify1` (`Unifier.cs:32`) | `unify1` (`:340`) |
| 자기 자신을 품는 값 막기(occurs check) | `Occurs` (`Unifier.cs:42`) | `occurs` (`:352`) |
| 앞뒤에서 찾은 binding 합치기 | `Compose` (`Unifier.cs:50`) | `compose-substitutions` (`:249`) |
| 값 채우기 | `Unifier.Substitute` (`Unifier.cs:63`) | `real-apply-substitution` (`:217`) |
| binding list | `Bindings` (`src/Shop3/Unification/Bindings.cs`) | `binding` 구조체 (`:138`)의 리스트 |
| 정의의 빈칸 이름 새로 짓기(standardize) | `Unifier.Standardize` (`Unifier.cs:80`) | `standardize` (`:383`) |
| `?_`를 나올 때마다 다른 빈칸으로 | `Unifier.UniquifyAnonymousVariables` (`Unifier.cs:103`) | `uniquify-anonymous-variables` (`:405`) |
| 빈칸이 없는지(ground), 빈칸 목록 | `IsGround`(`:114`), `Variables`(`:121`) | `groundp` (`:118`) |

`Unifier`는 Lisp의 `unify.lisp`를 함수 단위로 옮긴 것이다.

## 단계별 실행

각 절의 제목은 그 절이 답하는 질문이다. 2.7과 2.8은 엔진 코드를 고칠 사람을 위한 **깊이 읽기**다. 처음에는 건너뛰어도 된다.

### 2.1 결과는 어떻게 생겼나? — `Step1`

```
(at ?robot ?room)        ~ (at r1 hall)             → ?ROBOT=R1, ?ROOM=HALL
(at r1 hall)             ~ (at r1 hall)             → 성공 (binding 없음)
(at r1 hall)             ~ (at r2 hall)             → 실패
```

답은 셋 중 하나다.

| 결과 | 뜻 | C# | Lisp 원본 |
|---|---|---|---|
| binding이 든 목록 | 같게 만들 수 있고, 이렇게 채우면 된다 | binding이 든 `Bindings` | binding의 리스트 |
| 빈 목록 | 이미 같다. 채울 빈칸이 없다 | `Bindings.Empty` | `nil` |
| 없음 | 같게 만들 수 없다 | `null` | symbol `fail` |

둘째 줄은 실패가 아니라 **성공**이다. 빈칸이 없었을 뿐이다. Lisp에서는 빈 리스트 `nil`이 이 성공을 뜻하므로, 실패는 `nil`과 헷갈리지 않게 `fail`이라는 별도 값으로 돌려준다(`unify.lisp:299`의 주석: "It's painful (and bug-inducing) to have to remember to compare the result of unify with 'fail"). C#에서는 `null`이 실패, `IsEmpty`가 "이미 같음"이다.

### 2.2 어떤 모양끼리 맞춰지나? — `Step2`

```
(at ?r hall)             ~ (at r1 ?room)            → ?R=R1, ?ROOM=HALL
(on ?x (box ?y))         ~ (on a (box b))           → ?X=A, ?Y=B
(at ?r)                  ~ (at r1 hall)             → 실패
(at ?r hall)             ~ (in ?r hall)             → 실패
```

- 1줄: 양쪽에 빈칸이 있어도 된다.
- 2줄: 리스트 안의 리스트도 안으로 들어가 같은 방법으로 맞춘다.
- 3줄: 길이가 다르면 한쪽 칸이 남아서 실패한다. 인자 수를 따로 검사하지 않고, 이렇게 실패로만 드러난다(1장 "대가").
- 4줄: predicate(`at`, `in`)도 그냥 첫 칸이다. 서로 다르면 실패다.

### 2.3 같은 빈칸이 두 번 나오면? — `Step3`

```
(at ?x ?x)               ~ (at r1 hall)             → 실패
(at ?x ?x)               ~ (at r1 ?y)               → ?X=R1, ?Y=R1
(p ?x ?y)                ~ (p ?y r1)                → ?X=R1, ?Y=R1
```

왼쪽부터 맞추면서, 정한 값을 뒤쪽 칸에 **먼저 채운 다음** 계속 맞춘다.

- 1줄: `?x = r1`로 정하면 뒤의 `?x`도 `r1`이 된다. 그런데 맞은편은 `hall`이라 실패한다.
- 2줄: `?x = r1`로 정하면 뒤의 `?x`도 `r1`이 되고, 맞은편 빈칸 `?y`가 `r1`로 정해진다.
- 3줄: 먼저 `?x = ?y`("둘은 같은 것")로 적어 둔다. 뒤에서 `?y = r1`이 정해지면, 앞에 적어 둔 `?x = ?y`도 `?x = r1`로 고쳐 둔다. 이렇게 앞뒤의 결과를 합치는 일을 `Compose`가 한다(Lisp `compose-substitutions`).

결과에 binding이 나오는 순서(`?X`가 먼저인지)는 뜻과 상관없다. Lisp 원본과 결과를 글자 그대로 비교하려고 순서까지 맞춰 두었을 뿐이다(ADR-001).

### 2.4 빈칸끼리 만나면? — `Step4`

```
?x                       ~ ?y                       → ?X=?Y
?x                       ~ ?x                       → 성공 (binding 없음)
```

빈칸끼리는 "둘은 같은 것"이라고 묶어 둔다(쓰임 3번). 같은 빈칸끼리는 이미 같으므로 묶을 것이 없다.

### 2.5 `37`과 `37.0`은 같은 값인가? — `Step5`

```
(temp plate1 37)         ~ (temp plate1 37)         → 성공 (binding 없음)
(temp plate1 37)         ~ (temp plate1 37.0)       → 실패
(label "ab")             ~ (label "AB")             → 실패
```

빈칸이 아닌 값은 Lisp의 `EQUAL`로 비교한다(1장 1.5의 세 가지 같음 중 가운데). 정수 `37`과 소수 `37.0`은 타입이 달라서 다른 값이고, 문자열은 대소문자를 구별한다.

실무에서 걸리는 점: state에 `(temp plate1 37.0)`이 있으면 precondition `(temp ?p 37)`은 그 사실을 찾지 못한다. **실험실 domain에서 같은 양을 정수와 소수로 섞어 쓰지 말 것.**

### 2.6 빈칸에 자기 자신이 든 값을 넣으면? — `Step6`

```
?x                       ~ (f ?x)                   → 실패
(p ?x ?x)                ~ (p ?y (f ?y))            → 실패
```

`?x = (f ?x)`로 정하면, 그 안의 `?x`를 또 채워야 해서 `(f (f (f …)))`처럼 끝이 나지 않는다. 그래서 빈칸을 정하기 전에 "정하려는 값 안에 그 빈칸이 들어 있나?"를 본다. 들어 있으면 실패로 처리한다. 이것을 occurs check라고 한다(`Occurs`, `Unifier.cs:42`, Lisp `unify.lisp:343`). 보통의 domain에서는 거의 만나지 않는 안전장치다.

### 2.7 binding list는 어떻게 저장되나? — `Step7` (깊이 읽기)

```
one: ?X=R1
two: ?X=R2, ?X=R1
```

`Bindings`는 한 번 만들면 바뀌지 않는 연결 리스트다. `Bind`를 부르면 기존 목록은 그대로 두고, 새 binding을 앞에 붙인 **새 목록**을 돌려준다(`Bindings.cs:23`). 찾을 때는 앞에서부터 보므로, 같은 빈칸이 두 번 묶이면 나중 것이 이긴다.

바뀌지 않으므로 search의 여러 갈래가 같은 목록을 나눠 써도 서로 영향을 주지 않는다.

> **planner가 들고 다니는 binding list는 다르다.** unifier와 theorem prover는 이 `Bindings`를 쓴다. planner가 task를 분해하면서 들고 다니는 binding list는 `Substitution`/`BindingCell`(`src/Shop3/Planning/Substitution.cs`)이고, Lisp 원본처럼 칸을 공유하고 제자리에서 고친다. 그 동작이 plan 결과를 바꾸는 경우가 있어서 일부러 재현했다([ADR-006](../adr/ADR-006-reproduced-lisp-quirks.md), 8장).

### 2.8 값을 채울 때 몇 번 채우나? — `Step8` (깊이 읽기)

```
손으로 만든 ?X=?Y, ?Y=R1 → (AT ?Y R1)
Unify가 만든 ?X=R1, ?Y=R1 → (AT R1 R1)
```

`Unifier.Substitute`는 **한 번만** 채운다. `?x`를 `?y`로 바꾼 뒤, 바꿔 넣은 `?y`를 다시 들여다보지 않는다(Lisp `real-apply-substitution`, `unify.lisp:217`). 그래서 손으로 만든 첫 줄에는 `?Y`가 남는다.

`Unify`가 돌려주는 binding list는 이 문제가 없다. 2.3의 `Compose`가 `?x = ?y`를 `?x = r1`로 미리 고쳐 두기 때문이다. 한 번만 채우는 것과 미리 고쳐 두는 것이 짝을 이루어 동작한다. binding list를 손으로 만들 때만 조심하면 된다.

### 2.9 이름만 같은 다른 빈칸이 섞이지 않게 하려면? — `Step9`

```
그대로:      (F ?X A) ~ (F B ?X) → 실패
Standardize: (F ?XN1 A) ~ (F B ?X) → ?XN1=B, ?X=A
(at ?r ?r) → (AT ?RN1 ?RN1)
```

(`N1`은 실행할 때마다 바뀌는 번호를 테스트가 가린 것이다. 실제로는 `?X123`처럼 찍힌다.)

operator 정의의 `?x`와 task의 `?x`는 **이름만 우연히 같은 다른 빈칸**이다. C#에서 서로 다른 함수의 지역 변수 이름이 같아도 상관없는 것과 같다. 그런데 그대로 맞추면 2.3의 "같은 이름은 같은 값" 규칙에 걸려 실패한다(1줄).

그래서 엔진은 operator나 method를 쓸 때마다 정의 쪽의 빈칸 이름을 아직 쓰인 적 없는 새 이름으로 모두 바꾼다. 이것을 **standardize**라고 한다(2줄). 매뉴얼도 "unification 전에 variable 이름을 고유하게 바꿔야 할 수 있다"고 적는다(`shop3-manual.texinfo:2713`).

- 같은 이름은 같은 새 이름으로 바뀐다(3줄). 정의 안의 연결은 그대로 남는다.
- head, precondition, delete list, add list, cost를 **한꺼번에** 바꾼다. 따로 바꾸면 head의 `?r`과 precondition의 `?r`이 서로 다른 이름이 되어 연결이 끊긴다(`OperatorApplication.cs:35`, method는 `TaskReduction.cs:327`, axiom은 `TheoremProver.cs:472`).
- 같은 operator를 plan에서 두 번 써도 매번 새 이름이 생기므로 두 번의 `?r`이 섞이지 않는다.

### 2.10 `?_`는 어떻게 "아무거나"가 되나? — `Step10`

```
그대로:   (at ?_ ?_) ~ (at r1 hall) → 실패
Uniquify: (AT ?_N1 ?_N2) ~ (at r1 hall) → ?_N1=R1, ?_N2=HALL
```

`?_`는 "값이 무엇이든 상관없다"는 빈칸이고, 한 식에 두 번 나와도 서로 다른 값이어도 된다(`shop3-manual.texinfo:1100`). 그런데 `Unify`는 `?_`를 특별히 다루지 않는다. 그대로 두면 두 `?_`가 같은 이름이라 2.3의 규칙에 걸려 실패한다(1줄).

이 문제는 **파서**가 미리 막는다. domain을 읽을 때 `?_`가 나올 때마다 서로 다른 새 빈칸으로 바꿔 둔다(`UniquifyAnonymousVariables`, `src/Shop3/Parsing/DomainParser.cs:132`, `:169`, `:193`).

| | 같은 이름이 여러 번 나오면 |
|---|---|
| standardize (2.9) | 모두 **같은** 새 이름으로 바꾼다 |
| uniquify (2.10) | 나올 때마다 **다른** 새 이름으로 바꾼다 |

### 2.11 precondition의 답은 어떻게 모이나? — `Step11`

```
(AT ?R HALL) ~ (AT R1 HALL)       → ?R=R1
(AT ?R HALL) ~ (AT R2 OFFICE)     → 실패
(AT ?R HALL) ~ (AT R3 HALL)       → ?R=R3
(AT ?R HALL) ~ (HOLDING R1 PKG)   → 실패
답 2개: (AT R1 HALL) / (AT R3 HALL)
MixedState.Candidates: (AT R3 HALL) (AT R2 OFFICE) (AT R1 HALL)
실제 plan의 첫 답: (!PICK R1)
```

"hall에 있는 로봇은 누구?"(쓰임 2번)에 답하려면 state의 사실을 하나씩 꺼내 unification을 해 본다. 성공한 것이 모두 답이다(`TheoremProver.DoConjunctFromAtoms`, `src/Shop3/Proving/TheoremProver.cs:429`, Lisp `do-conjunct-from-atoms` `theorem-prover.lisp:873`).

**하나씩 시도하는 대상은 값이 아니라 사실**이라는 점을 눈여겨본다. unification 자체는 한 번 맞대면 끝나고, 사실을 하나씩 꺼내 오는 일은 theorem prover가 한다.

아래 두 줄은 실제 엔진에서 순서가 어떻게 정해지는지 보여 준다.

- `MixedState.Candidates`: state는 predicate가 같은 사실만, **최근에 더한 것부터** 후보로 내준다(`src/Shop3/State/MixedState.cs:154`). `(holding …)`은 처음부터 빠지고, `(at r2 office)`는 후보로 나왔다가 unification에서 걸러진다.
- `실제 plan의 첫 답`: 그런데 theorem prover는 답을 모을 때 **새 답을 앞에 붙인다**(`ShopUnion.Union(newAnswers, answers)`, `src/Shop3/Proving/ShopUnion.cs`, Lisp `shop-union`). 후보를 R3, R1 순서로 맞춰 보면 답 목록은 R1, R3 순서가 된다. 그래서 method의 precondition `(at ?r hall)`로 고른 로봇은 `R1`이다. Lisp 원본(`scripts/lisp/plan.sh`)으로 같은 domain을 돌려도 `(!PICK R1)`이 나온다.

어느 답을 먼저 쓰느냐가 처음 찾는 plan을 정하므로, 이 순서까지 Lisp 원본과 같아야 한다. 순서가 정해지는 자세한 과정은 3장(state)과 4장(theorem prover)에서 본다.

## 바꿔 보기

테스트 파일을 고쳐서 돌려 보고, 예상과 같은지 확인한다.

1. `Step2`에 `(at ?r ?r)` ~ `(at ?x hall)`을 더한다. 빈칸 `?r`과 `?x`에는 각각 무엇이 들어가는가?
2. `Step3`의 `(p ?x ?y)` ~ `(p ?y r1)`을 `(p ?y r1)` ~ `(p ?x ?y)`로 뒤집어 본다. 답이 같은가?
3. `Step5`에 `(temp plate1 1/2)` ~ `(temp plate1 0.5)`를 더한다. 1장 1.4의 수 타입 표를 보고 먼저 예상한다.
4. `Step9`에서 `Standardize`를 operator 쪽이 아니라 task 쪽에 적용하면 결과가 어떻게 되는가? 엔진은 왜 정의 쪽만 바꾸는가?
5. `Step11`의 질문을 `(at ?r ?room)`("누가 어디에 있나?")으로 바꾸면 답은 몇 개인가? `(at ?r ?r)`은?

## 정리

- unification은 **"두 식을 같게 만들 수 있나? 있다면 빈칸에 무엇이 들어가야 하나?"** 에 답한다. 방정식처럼 값을 넣어 보지 않고, 같아야 한다는 조건에서 값을 알아낸다.
- 칸마다 하는 일은 넷이다: 같으면 통과, 빈칸이면 맞은편 값으로 정함, 리스트면 안으로, 정해진 값끼리 다르면 실패. 양쪽 모두 빈칸을 가질 수 있다.
- 같은 이름의 빈칸에는 같은 값이 들어간다. 그래서 한 번 정한 값이 precondition, delete list, add list, plan step에 똑같이 퍼진다.
- planner는 이 규칙으로 task의 인자를 받고(함수 호출처럼), state에 던진 질문의 답을 받는다. C#의 제네릭 타입 추론처럼 "써도 되나?"의 판단과 "무엇으로?"의 답을 한 번에 얻는다.
- 알아낸 값을 식에 채우는 일은 unification이 아니라 substitution이다.
- 엔진은 이름만 같은 빈칸이 섞이지 않게 standardize를 하고, `?_`는 파서가 미리 서로 다른 빈칸으로 바꿔 둔다.
- 값은 `EQUAL`로 비교한다. `37`과 `37.0`은 다른 값이다.

## 다음 장

3장 **state**: 사실들은 어디에 어떤 순서로 저장되는가? operator가 사실을 지우고 더한 뒤, search가 막혀서 되돌아갈 때 그 변경은 어떻게 되돌리는가?([ADR-010](../adr/ADR-010-state-journal-backtracking.md))
