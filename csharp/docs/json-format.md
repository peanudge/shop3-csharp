# JSON 도메인·문제 형식 참고

SHOP3 도메인과 문제를 JSON으로 쓰는 방법의 참고 문서다. 도메인을 **프로그램으로 생성**하는 쪽 개발자를 위한 문서이며, 모든 구문을 Lisp 원본의 표기와 나란히 보여 준다.

- 처음이라면 [C# 시작 안내서의 "JSON으로 정의하기"](getting-started.md#json으로-정의하기)를 먼저 본다.
- 형식의 결정 배경: [설계 문서](superpowers/specs/2026-12-04-json-front-end-design.md), [ADR-008](adr/ADR-008-json-domain-language.md)
- 완성된 예: [`delivery.domain.json`](../samples/GettingStarted/delivery.domain.json), [`morning-mail.problem.json`](../samples/GettingStarted/morning-mail.problem.json). 더 많은 예는 JSON 예제 모음(`tests/fixtures/json/`)에 있다.

JSON 문서는 같은 내용의 `.lisp`와 **똑같은 계획**을 만든다. 다르면 버그다. 내용을 `.lisp`로 확인하려면 `shop3 to-lisp`를 쓴다([CLI](#cli)).

## 문서 구조

도메인 문서와 문제 문서는 **별도 파일**이다. 최상위에 `problem` 키가 있으면 문제, 없으면 도메인이다.
정의되지 않은 키는 오류다(오타를 잡기 위해). `$schema`만 허용한다.

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "domain": "doors",
  "functions": ["door-open"],
  "operators": [
    { "task": ["!enter", {"var": "r"}],
      "pre": [{"call": "door-open", "args": [{"var": "r"}]}],
      "add": [["in", {"var": "r"}]] }
  ],
  "methods": [
    { "task": ["visit", {"var": "r"}],
      "branches": [ { "pre": [], "subtasks": [["!enter", {"var": "r"}]] } ] }
  ]
}
```

| 키 | 필수 | 뜻 |
|---|---|---|
| `domain` | 필수 | 도메인 이름 |
| `options` | | 도메인 옵션. 키는 `":unique-method-names"`처럼 `:`로 시작, 값은 값 규칙을 따른다 |
| `functions` | | `call`로 부르는 C# 함수 이름 목록(Lisp 내장 함수는 선언하지 않는다) |
| `operators`, `methods`, `axioms` | | 생략하면 빈 목록 |

`$schema` 값은 아무 문자열이나 된다. 편집기 자동 완성을 쓰려면 [스키마 파일](#스키마)의 경로를 넣는다.

## 값

도메인 문서의 값 자리(조건·효과·작업의 인자):

| JSON | 뜻 | Lisp |
|---|---|---|
| `{"var": "robot"}` | 변수. 이름에 `?`를 붙이지 않는다 | `?robot` |
| `{"var": "_"}`, `{"var": "_x"}` | 익명 변수. `_`로 시작하는 변수는 SHOP3에서 익명이라, 나올 때마다 **서로 다른** 변수다(같은 이름이어도 값을 공유하지 않는다) | `?_`, `?_x` |
| `{"const": "hall"}` | 상수(기호). 대문자로 바뀐다 | `hall` |
| `{"const": ":k"}` | 키워드 | `:k` |
| `3` | 정수 | `3` |
| `1.5`, `1e3` | single-float | `1.5`, `1000.0` |
| `{"str": "Hi"}` | 문자열(대소문자 유지) | `"Hi"` |
| `[{"const": "a"}, {"var": "x"}]` | 리스트 | `(a ?x)` |
| `[]` | NIL | `nil` |

**표시 없는 문자열은 오류다.** `"hall"`이 변수인지 상수인지 모호해서 생기는 실수를 막기 위해서다. `true`/`false`/`null`도 오류다(`{"const": "t"}`, `{"const": "nil"}`을 쓴다).

- 숫자: 소수점·지수(`.`, `e`, `E`) 없이 쓴 숫자는 정수다(`long` 범위를 넘으면 오류). 그 밖의 숫자는 single-float다. double이 필요하면 `{"lisp": "1.5d0"}`을 쓴다.
- 이름 규칙: 술어·작업·함수·상수·변수 이름에는 공백, `( ) " ; ' ` , | # \`를 쓸 수 없다. `:`는 키워드가 허용되는 자리(`{"const": ":k"}`, 옵션 키, 문제의 상수, 도메인·술어 이름)에서 **맨 앞에만** 쓸 수 있다. `zone:r1`, `{"var": "r:id"}`처럼 중간에 든 `:`는 거부한다(Lisp 텍스트에서는 패키지 접두사로 읽혀 `to-lisp` 결과와 계획이 달라진다). 이름 자리(술어, 작업 이름, 함수 이름)에는 표시 없는 문자열을 쓴다.
- Lisp 숫자로 읽히는 이름(`123`, `1.5`, `1/2`)과 점(`.`)만으로 된 이름은 거부한다.

**문제 문서**(`facts`, `tasks`)에서는 표시 없는 문자열이 상수다. 문제에는 변수가 없어서 헷갈릴 일이 없고, 사실이 수천 개일 수 있어서다. `{"const": "hall"}`도 같은 뜻으로 받는다. 변수와 함수 호출은 오류다.

```json
["at", "r1", "hall"]
```

## 사실과 작업

| 종류 | JSON | Lisp |
|---|---|---|
| 사실 | `["at", {"var": "robot"}, {"const": "hall"}]` | `(at ?robot hall)` |
| 작업 | `["go-to", {"var": "r"}, {"var": "to"}]` | `(go-to ?r ?to)` |
| 오퍼레이터 작업 | `["!move", {"var": "r"}, {"var": "a"}, {"var": "b"}]` | `(!move ?r ?a ?b)` |

첫 원소는 술어 또는 작업 이름이다. 이름이 `!`로 시작하면 오퍼레이터다.
작업의 인자 자리에는 값 외에 함수 호출 객체를 쓸 수 있다(계산된 인자). 변환 결과는 `(call fn ...)`이다.

```json
["!wait", {"call": "+", "args": [{"var": "t"}, 1]}]
```

## 조건

**조건 목록**은 배열이다. 원소를 모두 만족해야 한다(and). 빈 배열이나 키 생략은 항상 참이다. `pre`, axiom `body`, `forall`/`exists`의 `bounds`·`cond`에 쓴다.

**조건 하나**는 사실 배열이거나, 키가 **정확히 하나**인 객체다.

| JSON | Lisp |
|---|---|
| `["at", {"var": "r"}, {"var": "x"}]` | `(at ?r ?x)` |
| `{"and": [조건...]}` | `(and ...)` |
| `{"or": [조건...]}` | `(or ...)` |
| `{"not": 조건}` | `(not c)` |
| `{"imply": [조건, 조건]}` (정확히 2개) | `(imply a b)` |
| `{"forall": {"vars": [{"var": "y"}], "bounds": [조건...], "cond": [조건...]}}` | `(forall (?y) bounds cond)` |
| `{"exists": {...}}` (`forall`과 같은 형식) | `(exists ...)` |
| `{"setOf": {"term": 값, "cond": 조건, "result": {"var": "all"}}}` | `(setof term cond ?all)` |
| `{"bagOf": {...}}` (`setOf`와 같은 형식) | `(bagof ...)` |
| `{"assign": {"var": {"var": "v"}, "value": 식}}` | `(assign ?v expr)` |
| `{"assignEach": {...}}` (`assign`과 같은 형식) | `(assign* ?v expr)` |
| `{"call": "fn", "args": [식...]}` | `(call fn ...)` |
| `{"eval": 식}` | `(eval expr)` |
| `{"enforce": {"cond": 조건, "error": [식...]}}` | `(enforce goal ...)` |
| `{"lisp": "(...)"}` | 원문 그대로 |

- 조건 하나 자리의 배열은 항상 사실이고, 조건 목록 자리의 배열은 항상 목록이다. 조건 하나 자리에 여러 조건이 필요하면 `{"and": [...]}`를 쓴다(`setOf`/`bagOf`의 `cond`, `not`의 값, `enforce`의 `cond`가 그런 자리다).
- 필수 키: `call`에는 `args`(비어 있어도 된다), `enforce`에는 `error`, `forall`/`exists`에는 `vars`, `bounds`, `cond`가 있어야 한다.
- `call`은 결과가 NIL이 아니면 참이다.

예: 변수에 값을 계산해 넣고 비교한다.

```json
[
  {"assign": {"var": {"var": "total"}, "value": {"call": "+", "args": [{"var": "a"}, {"var": "b"}]}}},
  {"eval": {"call": "<", "args": [{"var": "total"}, 10]}},
  {"not": ["blocked", {"var": "total"}]}
]
```

### 조회 수식 (`pre`, `body` 전체에만)

`pre`와 axiom `body`는 배열 대신 아래 객체 하나를 쓸 수 있다. 다른 자리에 쓰면 형식 오류다.

| JSON | Lisp |
|---|---|
| `{"first": [조건...]}` | `(:first ...)` |
| `{"sortBy": {"key": 식, "order": "desc", "cond": [조건...]}}` | `(:sort-by key #'> ...)` |
| `{"sortBy": {"key": 식, "cond": [...]}}` (`order` 생략 = `"asc"`) | `(:sort-by key ...)` |
| `{"sortBy": {"key": 식, "comparator": "함수", "cond": [...]}}` | `(:sort-by key #'fn ...)` |
| `{"random": [조건...]}` | `(:random ...)` |
| `{"external": [조건...]}` | `(:external ...)` |

`order`와 `comparator`는 함께 쓸 수 없다. 조회 수식은 다른 조건과 섞을 수 없으므로, 섞고 싶으면 `first`의 목록 안에 조건을 넣는다.

```json
{ "first": [["robot", {"var": "r"}], {"not": ["busy", {"var": "r"}]}] }
```

## 효과 (`delete`, `add`)

효과 목록은 배열이며 원소는 다음 중 하나다.

| JSON | Lisp |
|---|---|
| `["at", {"var": "r"}, {"var": "x"}]` | `(at ?r ?x)` |
| `{"protect": 조건}` | `(:protection c)` |
| `{"forall": {"vars": [...], "bounds": [조건...], "effects": [사실...]}}` | `(forall (vars) bounds (effects))` |
| `{"lisp": "..."}` | 원문 그대로 |

목록 전체를 변수 하나로 줄 수도 있다. 실행할 때 그 변수의 값 전체가 효과 목록이 된다.

```json
{ "task": ["!clear", {"var": "g"}], "delete": {"var": "g"} }
```

## 식 (비용, `assign` 값, `eval`, 함수 인자, `sortBy` 키)

| JSON | 뜻 |
|---|---|
| 값(변수, 상수, 숫자...) | 변수는 대입된 값, 그 밖은 그대로 |
| `{"call": "+", "args": [1, {"var": "x"}]}` | 함수 호출 `(+ 1 ?x)` |
| `{"lisp": "(if ...)"}` | 원문을 평가 |

operator의 `cost`에 식을 쓴다. 생략하면 `1.0`(single-float)이다.

같은 `{"call": ...}` 객체도 놓인 자리에 따라 변환이 다르다.

| 자리 | Lisp |
|---|---|
| 조건 | `(call fn args)` |
| 식 | `(fn args)` |
| 작업 인자 | `(call fn args)` |

### 인자 전달 규칙

`call`의 인자와 평가 슬롯(비용, `assign` 값, `assignEach` 값, `sortBy` 키, `eval`)의 최상위 값은 **데이터로 전달**한다.

- 상수·변수·리스트는 따옴표를 붙여 변환한다(`'?r`). `.lisp`의 `(call door-open ?r)`에서 나는 `unbound variable` 함정이 JSON에는 없다.
- 숫자·문자열·키워드는 그대로 전달한다.
- 중첩된 `call`과 `lisp` 인자는 평가한 결과를 전달한다.
- `enforce`의 `error` 인자는 평가하지 않은 채 전달한다(Lisp 원본과 같다).
- 이 규칙은 Lisp 내장 함수를 부를 때도 같다. 변수에 Lisp 코드를 담아 평가하는 용법은 지원하지 않는다. 필요하면 `{"lisp": "..."}`를 쓴다.

```json
{"eval": {"call": "not", "args": [{"call": "eq", "args": [{"var": "x"}, {"var": "y"}]}]}}
```

위는 `(eval (not (eq '?x '?y)))`로 변환된다.

### 함수

`call`(과 `sortBy`의 `comparator`)로 부르는 함수는 Lisp 내장(`+`, `max`, `eq`, `<`, `list`, `not` ...)이거나 도메인 `functions`에 선언한 C# 함수여야 한다. 둘 다 아니면 오류다. 선언한 함수는 **계획을 찾을 때** 쓰이므로 `Shop3Library.Functions`에 등록해 둔다.

```csharp
lib.Functions.Register("door-open", (Func<string, bool>)(room => room != "KITCHEN"));
var domain = ShopJson.ReadDomain(json, lib.Functions);   // 선언한 함수가 등록됐는지 읽을 때 확인
```

## 작업망 (method의 `subtasks`, 문제의 `tasks`)

작업 목록은 배열이며 순서대로 수행한다. 원소는 작업 배열이거나 아래 객체다.

| JSON | Lisp |
|---|---|
| `{"ordered": [작업...]}` | `(:ordered ...)` |
| `{"unordered": [작업...]}` | `(:unordered ...)` |
| `{"immediate": 작업}` | `(:immediate ...)` |

목록에 `ordered`/`unordered` 객체 하나만 있으면 그것이 작업망 전체다.

```json
"subtasks": [
  ["go-to", {"var": "r"}, {"const": "lab"}],
  {"unordered": [["deliver", {"var": "a"}, {"var": "x"}], ["deliver", {"var": "b"}, {"var": "x"}]]},
  {"immediate": ["!log", {"var": "r"}]}
]
```

method의 `subtasks`에는 배열 대신 `{"lisp": "..."}`를 쓸 수 있다(작업망 전체를 대신한다). 하위 작업 목록을 실행 중에 계산하는 backquote 작업망에 쓴다.

## operator, method, axiom

| 항목 | JSON 키 | 필수 | 생략하면 |
|---|---|---|---|
| operator | `task`(이름이 `!`로 시작), `pre`, `delete`, `add`, `cost` | `task` | `pre`/`delete`/`add`는 빈 목록, `cost`는 `1.0` |
| method | `id`, `task`, `branches` | `task`, `branches`(1개 이상) | `id` 없음 |
| method 분기 | `name`, `pre`, `subtasks` | | `name` 없음, `pre`/`subtasks`는 빈 목록 |
| axiom | `head`, `branches` | `head`, `branches`(1개 이상) | |
| axiom 분기 | `name`, `body` | | `body`는 빈 목록(항상 참) |

- method는 분기를 **적힌 순서대로** 시도하고, 전제조건이 맞는 첫 분기만 쓴다.
- method `task[0]`와 axiom `head[0]`는 `!`, `?`, `:`로 시작할 수 없다. operator의 `task[0]`는 반드시 `!`로 시작한다.
- operator 이름끼리, method `id`끼리 중복될 수 없다.

Lisp와 비교하면 다음과 같다.

```json
{ "id": "go-direct", "task": ["go-to", {"var": "r"}, {"var": "to"}],
  "branches": [
    { "name": "here", "pre": [["at", {"var": "r"}, {"var": "to"}]], "subtasks": [] }
  ] }
```

```lisp
(:method go-direct (go-to ?r ?to) here ((at ?r ?to)) ())
```

(method의 `id`는 head 앞에, 분기 이름은 분기의 전제조건 앞에 놓인다. 변환 결과는 `shop3 to-lisp`로 확인한다.)

## 문제 문서

```json
{ "problem": "morning-mail", "domain": "delivery",
  "facts": [["robot", "r1"], ["at", "r1", "hall"]],
  "tasks": [["deliver-all"]] }
```

- `problem`은 필수다. `domain`을 생략하면 라이브러리에 마지막으로 추가된 도메인을 쓴다.
- `facts`, `tasks`를 생략하면 빈 목록이다.
- `domain`이 있고 `tasks`가 없으면 `(defproblem (p :domain d) ...)` 형태로 변환한다.
- `tasks`에는 `ordered`/`unordered`/`immediate`를 쓸 수 있다.

## 탈출구: `{"lisp": "..."}`

JSON 구조로 표현하지 않는 구문은 Lisp 원문을 문자열로 넣는다. 조건, 효과, 식, method의 `subtasks` 전체에서 쓸 수 있다. 도메인 항목(operator, method, axiom) 자리에서는 쓸 수 없다.

쓰는 경우: backquote 작업망, double-float 리터럴(`"1.5d0"`), `#'함수` 식, Lisp 특수형식(`if`, `when`, `unless`, `progn`)이 들어간 식. `let`, `lambda`, `setf` 같은 형식은 C# 버전이 지원하지 않아 3단계에서 거부된다.
같은 구문을 자꾸 탈출구로 쓰게 되면 JSON 구조를 추가해야 한다는 신호다. 알려 준다.

## 검증

세 단계다. 앞 단계에서 오류가 나면 다음 단계로 가지 않는다. 오류와 경고에는 모두 JSON 경로가 붙는다(`methods[1].branches[0].pre[1]`).

1. **JSON Schema** (형식): 구조, 이름 규칙, 정수 범위. 표시 없는 문자열, 모르는 키, 키가 둘인 연산 객체, 잘못된 자리의 조회 수식 등을 거른다.
2. **교차 검사** (여러 위치를 비교하거나 실행 환경이 필요한 규칙)
3. **기존 해석기** (`DomainParser`, 도메인 문서만): 1·2단계를 통과하면 거의 걸리지 않는 안전망이다. 주로 `{"lisp"}` 안의 지원하지 않는 Lisp(`let` 등)나 모르는 함수를 잡는다. 오류 경로는 항목 단위다(`methods[0]`).

### 예: 형식 오류 (1단계)

`["at", "r", {"var": "from"}]`에서 `"r"`에 변수 표시를 빠뜨렸다.

```
operators[0].pre[0][1]: Value is "string" but should be "object, array, number"; expected a domain value: {"var": name}, {"const": name}, {"str": text}, a number, or an array of values (a bare string, true, false or null is not a value)
```

### 예: 교차 검사 오류 (2단계)

```
methods[0].branches[0].subtasks[0]: task '!move' has 1 argument, but its definitions take 2
methods[0].branches[0].subtasks[1]: task '!mvoe' is not defined by any operator or method
operators[0].pre[0].call: function 'door-open' is neither a Lisp built-in nor declared in "functions"
```

**오류**(하나라도 있으면 거부)

- operator 이름끼리 또는 method `id`끼리 중복
- `call`/`comparator`의 함수가 내장도 아니고 `functions`에 선언되지도 않음
- `functions`에 선언한 이름이 `ReadDomain`에 넘긴 레지스트리에 없음(레지스트리를 넘기지 않으면 이 검사는 건너뛴다)
- method `subtasks`의 작업이 이 도메인에 정의되어 있지 않음, 또는 인자 개수가 맞지 않음
- 문제의 `tasks`도 같은 검사를 한다(도메인을 넘긴 경우). 문제의 `domain`이 넘긴 도메인 이름과 다르면(대소문자 무시) 경로 `domain`에서 오류다

Lisp 원본은 정의되지 않은 작업이나 인자 개수 불일치를 검사하지 않고 그냥 계획을 못 찾는다. JSON은 이것을 오류로 거부하므로 **`.lisp`보다 엄격하다**(의도한 차이다).

**경고**(문서는 받아들이고 경고 목록에 담는다)

- **한 번만 나오는 변수**: operator 하나, method 분기 하나, axiom 분기 하나 안에서 한 번만 쓰인 변수. 변수 이름 오타나 상수를 변수로 잘못 표시한 경우가 많다. `_`로 시작하는 변수는 익명 변수라(나올 때마다 다른 변수) 제외한다. `{"lisp"}` 원문 안의 `?이름`도 등장 횟수에 센다(원문에만 나오는 변수는 경고하지 않는다). method와 axiom의 head 변수는 분기가 쓰지 않아도 경고하지 않는다.
- **head의 상수**: operator, method, axiom head의 인자 중 변수가 하나도 들어 있지 않은 것.

```
operators[0].pre[0][2]: variable 'from' occurs only once in operator '!move'
methods[0].task[1]: argument 1 in the head of method 'go' is a constant (it contains no variable)
```

### 오류 예외

`ReadDomain`/`ReadProblem`/`ToLisp`이 던지는 예외는 모두 `Shop3Exception`을 상속한다.

- 1·2단계(그리고 JSON 문법 오류): `JsonFormatException`. `Errors`에 실패한 단계의 **모든** 오류가 `JsonDiagnostic(Path, Message)`로 들어 있다. JSON 문법 오류는 경로 대신 메시지에 줄과 열이 들어 있다.
- 3단계(`ReadDomain`만): `DomainParseException` 또는 `UnsupportedLispException`. 메시지 앞에 항목 경로가 붙는다(`operators[2]: ...`). 첫 오류 하나만 담긴다.

`ReadDomain`의 3단계는 넘긴 레지스트리로 함수 호출을 확인한다. 그래서 `functions`를 선언한 도메인은 **선언한 함수가 모두 등록된 레지스트리**를 넘겨야 읽힌다(넘기지 않으면 모르는 함수로 3단계 오류).

`Validate`는 예외를 던지지 않고 이 모두(1·2·3단계)를 `Errors`의 진단으로 돌려준다. 3단계 오류의 경로는 항목 경로다(`operators[2]`). 레지스트리를 넘기지 않으면 선언한 함수 자리에 임시 함수를 넣고 해석하므로, `functions`를 선언한 도메인도 레지스트리 없이 검증된다. 따라서 `Validate`의 판정(오류 유무)은 같은 레지스트리를 넘긴 `ReadDomain`과 같다.

## C# API

`Shop3.Json.ShopJson`:

| 메서드 | 용도 |
|---|---|
| `ReadDomain(json, functions?, warnings?)` | 검증하고 `Domain`을 만든다. 오류는 예외([오류 예외](#오류-예외)), 경고는 `warnings`에 추가 |
| `ReadProblem(json, domain?, warnings?)` | 검증하고 `Problem`을 만든다. `domain`을 주면 문서의 `domain` 이름과 작업 이름·인자 개수도 검사 |
| `Validate(json, functions?, domain?)` | 예외 없이 `JsonValidationResult(Errors, Warnings)`를 돌려준다. 도메인·문제 모두 받는다. 유효한 도메인 문서면 해석한 `Domain`도 담긴다(검사용) |
| `ToLisp(json, warnings?)` | `(defdomain ...)` / `(defproblem ...)` 텍스트(1·2단계만 검사) |
| `WritePlans(result, problem?, indented?)` | 계획 결과(`PlanResult`)를 JSON 문서로 만든다([계획 결과](#계획-결과)) |
| `DomainSchema`, `ProblemSchema`, `PlanSchema` | 스키마 텍스트 |

`functions`에는 보통 `library.Functions`를 넘긴다. 읽을 때 선언한 함수가 등록됐는지 확인하는 용도이며, 실제 호출은 계획을 찾을 때 `Shop3Library.Functions`에서 한다.

## CLI

```bash
dotnet run --project src/Shop3.Cli -- plan samples/GettingStarted/delivery.domain.json samples/GettingStarted/morning-mail.problem.json
dotnet run --project src/Shop3.Cli -- to-lisp samples/GettingStarted/delivery.domain.json
dotnet run --project src/Shop3.Cli -- validate samples/GettingStarted/delivery.domain.json samples/GettingStarted/morning-mail.problem.json
```

- `plan`: `.json`와 `.lisp`를 섞어 넘길 수 있다. 마지막으로 정의된 문제를 푼다. 경고는 stderr로 나온다.
  CLI에는 C# 함수를 등록할 방법이 없으므로, `functions`를 선언한 도메인은 CLI에서 등록 확인 오류가 난다. 그런 도메인은 라이브러리로 테스트한다.
  JSON 파일의 3단계 오류는 `plan: 파일: operators[0]: 메시지` 형태로 나온다.
- `plan --json`: 찾은 계획을 모두 [계획 결과](#계획-결과) JSON으로 출력한다(`--tree`를 주면 트리 포함). 계획이 없으면 `plans`가 빈 문서를 출력하고 종료 코드 1이다.
- `to-lisp FILE.json...`: 문서마다 `.lisp` 텍스트 한 줄을 출력한다. Lisp 원본과 비교하려면 이 결과를 `../scripts/lisp/plan.sh`에 넣는다. 경고는 stderr에 `to-lisp: warning: 파일: 경로: 메시지`로 나온다.
- `validate FILE.json...`: `파일: error: 경로: 메시지`, `파일: warning: 경로: 메시지`, 오류가 없으면 `파일: ok`를 출력한다. 오류가 하나라도 있으면 종료 코드 1이다. 문제 문서는 같은 호출에 넘긴 도메인 문서로 작업 이름·인자 개수를 검사한다(도메인 파일을 문제 파일보다 앞에 둔다). 문제가 이름으로 가리킨 도메인이 호출에 없으면 `파일: warning: domain: domain 'X' was not given; task checks skipped`를 출력한다(오류가 있는 도메인이면 `... has errors; ...`).
  C# 함수 등록 여부는 확인하지 않는다(선언한 함수는 임시 함수로 해석한다).

Lisp 원본과 비교하는 스크립트는 `scripts/json/oracle-check.sh`다.

## 계획 결과

`ShopJson.WritePlans(result, problem)`과 `shop3 plan --json`이 만드는 출력이다(ADR-009). 형식은 `ShopJson.PlanSchema`(`shop3-plan.schema.json`)다.

```json
{
  "problem": "morning-mail",
  "domain": "delivery",
  "plans": [
    {
      "cost": 11.0,
      "steps": [
        { "action": ["!move", "r1", "hall", "office"], "cost": 1.0 },
        { "action": ["!pick-up", "r1", "letter", "office"], "cost": 1.0 }
      ],
      "tree": [
        { "task": ["deliver-all"], "method": "next", "children": [
          { "task": ["deliver", "letter", "lab"], "method": null, "children": [
            { "task": ["go-to", "r1", "office"], "method": "one-step", "children": [
              { "step": 0, "action": ["!move", "r1", "hall", "office"], "cost": 1.0 } ] },
            { "step": 1, "action": ["!pick-up", "r1", "letter", "office"], "cost": 1.0 } ] } ] }
      ]
    }
  ],
  "timedOut": false,
  "stats": { "expansions": 22, "inferences": 64, "elapsedMs": 12 }
}
```

(일부만 보였다. 실제 출력은 들여쓰기가 더 깊다.)

| 키 | 뜻 |
|---|---|
| `problem`, `domain` | 문제와 그 문제가 가리키는 도메인 이름(소문자). `WritePlans`에 문제를 넘기지 않으면 없다 |
| `plans` | 찾은 계획 전부(찾은 순서). 계획이 없으면 빈 배열 |
| `plans[].cost`, `steps[].cost` | 비용. 그냥 JSON 숫자다. 정수가 아닌 비용은 소수점이나 지수를 가진다(double·분수는 double로 근사). NaN·무한대 비용이면 `WritePlans`가 `InvalidOperationException`을 던진다 |
| `steps[].action` | 적용한 operator. 첫 원소가 operator 이름이고 `!`가 그대로 붙어 있다(도메인의 operator 이름과 같다) |
| `tree` | `PlanTree` 옵션(CLI `--tree`)을 켰을 때만. 복합 작업 노드 `{task, method, children}`과 원시 작업 노드 `{step, action, cost}`. `step`은 `steps` 배열의 위치(0부터). 이름 없는 분기는 `method`가 `null`이다. 이름은 소문자로 쓰되, 소문자로 쓰면 다른 이름이 되는 경우는 `|Mixed|`처럼 Lisp 표기로 쓴다. 분기를 구분하려면 도메인에서 분기에 `name`을 붙인다 |
| `finalState` | `CollectState`(또는 `PlanTree`) 옵션을 켰을 때만. 계획을 마친 뒤의 사실 목록 |
| `timedOut` | 시간 제한으로 탐색이 멈췄는지 |
| `stats` | `expansions`, `inferences`, `elapsedMs`(정수 밀리초) |

값은 [문제 문서](#문제-문서) 표기로 쓴다. 그래서 출력의 행동이나 사실을 문제 문서의 `facts`·`tasks`에 그대로 넣으면 같은 값으로 읽힌다. 예외는 `{"var"}`(문제 문서는 변수를 받지 않는다)와 `{"lisp"}`다. `{"lisp"}`의 텍스트는 `.lisp` 표기라 SHOP3 Lisp 리더로 읽으면 같은 값이 된다.

| Lisp 값 | 출력 |
|---|---|
| 기호 `HALL`, 키워드 `:K` | `"hall"`, `":k"` (소문자) |
| 변수 `?X` (계획에 남은 미결정 변수) | `{"var": "x"}` |
| 문자열 | `{"str": "..."}` |
| 정수 / single-float | `3` / `1.0`, `1E+20` (single-float에는 소수점이나 지수가 항상 있다) |
| `NIL`, 리스트 | `[]`, 배열 |
| double, 분수, `long` 범위 밖 정수, 점 리스트, 소문자로 쓰면 다른 기호로 읽히는 이름 | `{"lisp": "1.5d0"}`, `{"lisp": "|Mixed|"}`, `{"lisp": ":|abc|"}`처럼 Lisp 표기 |
| SHOP3가 만든 uninterned 기호, NaN·무한대 float | `{"lisp": "#:G12"}`처럼 사람이 읽는 표기. 다시 읽어 같은 값을 만들 수는 없다 |

## 스키마

형식 규칙은 JSON Schema(draft 2020-12)에 정의되어 있다. 입력 두 개와 출력 하나다.

- `src/Shop3/Json/Schemas/shop3-domain.schema.json`
- `src/Shop3/Json/Schemas/shop3-problem.schema.json`
- `src/Shop3/Json/Schemas/shop3-plan.schema.json` (계획 결과)

라이브러리는 같은 파일을 어셈블리에 포함해 읽을 때 검증한다. 문서를 만드는 쪽도 `ShopJson.DomainSchema` / `ShopJson.ProblemSchema`로 같은 스키마를 꺼내 쓰거나, 위 파일을 복사해서 자체 검증이나 편집기 자동 완성에 쓸 수 있다. 스키마는 1단계(형식)만 검증한다. 2단계 규칙(작업 정의, 함수 선언, 경고)은 라이브러리나 `shop3 validate`로만 확인된다.
