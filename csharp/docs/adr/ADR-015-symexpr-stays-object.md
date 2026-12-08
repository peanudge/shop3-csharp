# ADR-015: SymExpr 값은 `object`로 담는다 — APPROVED

- 날짜: 2026-12-07

## Context

### 묻는 질문

"SymExpr 하나를 담는 C# 변수, 필드, 매개변수의 타입을 무엇으로 쓰나?"

`OperatorDef`의 다섯 칸, `Cons.Car`/`Cdr`, `Unify(object a, object b)`처럼 SymExpr를 담는 곳은 모두 `object`다. `object`는 "무엇이든"이라는 뜻이라서, "Symbol, Cons, 수, 문자열 중 하나"라는 실제 뜻보다 넓다. C#에는 클래스 계층과 C# 15의 union 타입처럼 이것을 좁혀 줄 도구가 있다. 이 ADR은 그 도구를 쓰지 않고 `object`를 유지하기로 한 결정과 그 논리를 적는다. 선택지 조사는 [`docs/references/symexpr-representation-csharp.md`](../references/symexpr-representation-csharp.md)에 있다. ADR-012가 "다시 검토할 조건"으로 미뤄 둔 안 ②(전용 타입으로 감싸기)를 이 조사로 검토한 결과다.

### 왜 `object`밖에 없었나

SymExpr는 여덟 개의 .NET 타입으로 이루어진다. `Symbol`, `Cons`, `long`, `BigInteger`, `Ratio`, `float`, `double`, `string`이다(`src/Shop3/Evaluation/Numbers.cs:13`).

- `Symbol`과 `Cons`는 서로 관계없는 클래스다. `long`과 `string`은 .NET 기본 타입이라 부모 클래스를 붙일 수 없다.
- `(at r1 3)` 한 리스트 안에서도 `Car` 자리에 `Symbol`과 `long`이 섞인다. 빈 리스트는 `Cons`가 아니라 심볼 `NIL`이므로 "리스트" 자리조차 `Cons` 또는 `Symbol`이다.
- C#은 자리마다 타입을 하나 적어야 한다. 이 여덟 타입을 모두 받는 기존 타입은 `object`뿐이다.

### 논증: 타입이 해 주는 두 가지 일로 나눠 본다

C# 타입이 주는 이득은 두 가지다. (가) **동작을 붙인다**: 종류마다 메서드를 두고 상속과 가상 호출로 고른다. (나) **들어올 값을 제한한다**: 컴파일러가 엉뚱한 값과 빠진 경우를 잡는다. 둘을 따로 따진다.

**(가) 동작을 붙이는 일은 SymExpr에 맞지 않는다.**

- SymExpr의 종류는 Common Lisp 규격이 정한 집합이라 **바뀌지 않는다**. 반대로 그 위의 연산(unify, substitute, standardize, eval, print, equal, …)은 엔진이 자라며 **늘어난다**.
- 종류가 고정되고 연산이 늘어나는 데이터에는 "종류별로 `switch`하는 함수"가 맞다. 연산 하나를 더할 때 함수 하나만 쓰면 된다. "종류마다 메서드를 단 클래스"로 만들면 연산 하나를 더할 때마다 모든 클래스를 고쳐야 한다. 이것이 ADR-012 판단 1이다.
- 비유: JSON 트리를 다루는 `System.Text.Json.JsonElement`도 종류(`ValueKind`)를 보고 `switch`한다. JSON 값마다 메서드를 단 클래스 계층으로 다루지 않는다.
- 게다가 `long`과 `string`에는 메서드를 붙일 자리가 없다.

**(나) 값을 제한하는 일의 이득(C1~C3)은 작거나, 이미 다른 수단으로 얻고 있다.**

| 이득 | 따져 보면 |
|---|---|
| C1 빠진 경우 경고 | 이 경고가 쓸모 있는 때는 "종류를 새로 더했는데 처리하지 않은 곳"을 찾을 때다. 종류가 바뀌지 않으므로 그런 때가 오지 않는다. 모든 종류를 다뤄야 하는 함수는 출력(`SExprPrinter`), 같음(`Lisp.Eql`/`Equal`), 수 연산 몇 곳뿐이다. 트리 연산 대부분은 일부러 `default`로 "그 밖의 원자는 그대로"를 쓴다(`Unifier.cs:74`, `:97`) |
| C2 엉뚱한 값 차단 | 막아야 할 곳은 엔진 전체가 아니라 **값이 들어오는 입구**다. 텍스트 리더와 JSON 변환은 SymExpr 타입만 만든다. C# 빌더는 `Term`의 암시적 변환으로 컴파일 시점에 이미 `string`/`long`/`int`/`double`/`float`만 받는다(`Dsl.cs:25-33`). 남은 입구, 곧 `object`를 직접 받는 API(`CreateProblem`, `PlanOptions.Tasks`, `CostBound`)와 사용자 함수의 반환값은 모두 `Lisp.Canonicalize`를 거친다(`Shop3Library.cs:151-159`, `:185-191`, `FunctionRegistry.cs:52`). 입구 몇 곳을 검사하면 엔진 안은 타입이 주는 것과 같은 보장을 얻는다 |
| C3 의도 표시 | 역할 이름은 이미 모델 레코드의 필드 이름(`Precondition`, `Delete`)과 바깥 층의 타입(`Atom`, `Cond`, `TaskExpr`)이 붙인다(ADR-012). union으로 바꿔도 `NIL`이 `Symbol`의 한 값이라 "리스트"와 "아무 값"은 타입으로 가를 수 없다 |
| C4 수의 박싱 | 어느 안도 풀지 못한다. C# 15의 `union` 선언도 안에 `object` 필드 하나를 두고 수를 박싱한다 |

**(다) 바꾸는 비용은 확실히 든다.**

- **플랫폼**: C# 15 union과 `closed` 클래스는 .NET 11부터다. 이 프로젝트의 대상인 `net10.0`에서 C# 15를 쓰는 조합은 Microsoft가 지원하지 않는다. 사내 .NET 시스템의 대상 프레임워크를 올리는 일이 먼저다.
- **새 실패 상태**: `default(SymExpr)`는 `null`을 담는다. 지금 엔진에는 없는 "비어 있는 값"이 새로 생긴다.
- **호환성**: 엔진 코드 약 180줄의 타입 검사를 옮겨야 한다. `PlanStep.Action`, `OperatorDef`, `Cons.Car` 같은 공개 API의 타입이 바뀌어 사용하는 쪽 코드가 깨진다. struct인 `SymExpr`를 `object` 자리에 넘기면 다시 박싱된다.
- **Lisp 원본과의 대응**: Lisp 원본도 값에 타입을 적지 않는다. `object`와 `x is Cons c`는 원본의 `(consp x)`와 한 줄씩 대응한다. 원본과 나란히 읽으며 결과를 맞추는 작업(ADR-001)이 그만큼 쉽다(ADR-012 판단 3).

**결론.** 동작을 붙이는 일은 맞지 않고, 값을 제한하는 이득은 작거나 입구 검사와 바깥 층 타입으로 이미 얻는다. 바꾸는 비용(플랫폼, 호환성, 원본과의 대응)은 확실하다. 그래서 `object`를 유지한다.

객체지향 도구는 맞는 곳에서 쓴다. 바깥 층(`Shop3.Building`의 `Term`, `Atom`, `Cond`, `TaskExpr`, `DomainBuilder`), 진입점(`Shop3Library`), 결과(`PlanResult`), 모델 레코드가 그곳이다. 경계는 "바깥은 C# 타입, 안은 SymExpr 데이터"다(ADR-012).

## Constraint

- SymExpr 값을 담는 필드, 매개변수, 반환값의 타입은 `object`로 쓴다. SymExpr 전용 클래스 계층, 감싸는 struct, C# `union`, `closed` 클래스, OneOf 같은 라이브러리를 엔진과 모델에 들이지 않는다. 대신 종류에 따른 분기는 `switch`와 `is` 패턴으로 쓴다(ADR-012).
- C# 값이 엔진에 들어오는 새 입구(`object`를 받는 공개 API, 사용자 함수의 반환값)를 만들면, 그 값이 `Lisp.Canonicalize`를 거치게 한다. 엔진 안의 함수에서 C# 값을 따로 변환하거나 검사하지 않는다.
- 컴파일 시점의 타입 검사가 필요하면 바깥 층(`Shop3.Building`)에 역할별 타입을 더한다. 엔진의 시그니처를 바꾸지 않는다.
- 아래 조건 중 하나가 생기면 이 결정을 새 ADR로 다시 검토한다. 그 전에는 위 규칙을 따른다.
  1. 대상 프레임워크가 .NET 11 이상으로 올라가고, 공개 API를 깨는 주 버전 변경을 할 때: C# 15의 직접 쓴 union 타입(`[Union]`)을 다시 검토한다.
  2. 엔진 안에서 SymExpr가 아닌 값 때문에 생긴 버그가 실제로 나올 때: 먼저 `Lisp.Canonicalize`에서 모르는 타입을 거부하도록 바꾸고, 그래도 부족하면 1번을 검토한다.
  3. SymExpr의 종류를 늘려야 할 때(예: Lisp 벡터나 문자 타입 지원): 이때는 C1의 이득이 실제로 생긴다.
  4. 측정에서 수의 박싱이 병목으로 나올 때: union으로는 풀리지 않으므로 별도의 설계를 검토한다.

## Code references

- `src/Shop3/Syntax/Cons.cs:11` — `Car`/`Cdr`가 `object`인 `Cons`
- `src/Shop3/Model/Definitions.cs:6` — `OperatorDef`: 역할 이름만 붙이고 내용은 `object`
- `src/Shop3/Evaluation/Numbers.cs:13` — SymExpr의 수 타입 목록(`IsNumber`)
- `src/Shop3/Unification/Unifier.cs:66-98` — 종류별 `switch`와 일부러 쓴 `default`의 예
- `src/Shop3/Building/Dsl.cs:25-33` — 바깥 층 `Term`이 받을 수 있는 C# 타입을 컴파일 시점에 제한하는 곳
- `src/Shop3/Syntax/Cons.cs:63-79` — `Lisp.Canonicalize`: C# 값이 들어오는 입구의 변환
- `src/Shop3/Shop3Library.cs:151-159`, `:185-191`, `src/Shop3/Evaluation/FunctionRegistry.cs:52` — `Canonicalize`를 거치는 입구
- `docs/references/symexpr-representation-csharp.md` — 선택지 조사(C# 15 union, `closed`, 태그 struct, OneOf, 다른 Lisp 구현)
- Lisp 원본: `shop3/decls.lisp:422` — operator도 타입 없는 리스트(`(:type list)`)

## Consequences

- 엔진 코드가 Lisp 원본과 한 줄씩 대응하는 모양을 유지한다. .NET 10에 그대로 머물 수 있고, 공개 API도 바뀌지 않는다.
- 엔진 안에서는 컴파일러가 SymExpr의 모양을 검사하지 않는다. 모양 검사는 입구(`DomainParser`, JSON 스키마, 빌더 타입, `Canonicalize`)가 맡는다.
- 알려진 빈틈: 지금 `Lisp.Canonicalize`는 모르는 타입(예: `DateTime`)을 거부하지 않고 그대로 통과시킨다(`Cons.cs:77`의 `default`). 그런 값은 엔진 안에서 "어느 것과도 맞지 않는 원자"로 다뤄져 plan 없음이나 엉뚱한 출력으로만 드러난다. 다시 검토할 조건 2가 생기면 이 자리에서 막는다.
- C# 15를 쓰지 않으므로 `Directory.Build.props`의 `LangVersion latest`는 .NET 11 SDK가 있는 기계에서 C# 15를 켤 수 있다. 이 결정과 맞추려면 언어 버전을 고정해야 한다(별도 결정).
