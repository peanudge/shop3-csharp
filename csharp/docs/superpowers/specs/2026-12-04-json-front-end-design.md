# JSON 입력 형식 (도메인·문제) 설계

- 작성일: 2026-12-04
- 상태: 승인됨 (2026-12-04), 구현 완료
- 관련: [C# 이식 설계](2026-12-03-shop3-csharp-port-design.md), [ADR-001](../../adr/ADR-001-lisp-shop3-as-oracle.md), [ADR-008](../../adr/ADR-008-json-domain-language.md)

## 1. 의도

사내 .NET 로봇 시스템이 SHOP3 도메인과 문제를 **프로그램으로 생성**해서 플래너에 넘긴다. 지금 입력 수단은 `.lisp` 텍스트(SHOP3 도메인 언어의 괄호 문법)와 C# 빌더뿐이다. 생성하는 쪽이 Lisp 문법 문자열을 조립하지 않고 일반 JSON 객체를 만들어 넘길 수 있게 한다. 또 생성 쪽의 실수를 **플래너를 돌리기 전에** 잡을 수 있게 한다.

성공 기준:
- 같은 내용의 JSON과 `.lisp`는 **똑같은 계획**을 만든다.
- 생성 쪽은 JSON Schema로 문서를 미리 검증할 수 있다. 라이브러리도 같은 스키마로 검증한다.
- 잘못된 문서는 **JSON 위치**(예: `methods[1].branches[0].pre[1]`)를 담은 오류로 거부된다.
- 생성 쪽의 흔한 실수(변수 표시 누락, 정의되지 않은 작업, 인자 개수 불일치, 등록되지 않은 함수)를 계획 전에 잡는다.
- JSON 문서를 `.lisp`로 바꿔 원본 SHOP3에 넣을 수 있다(ADR-001의 오라클 비교 경로 유지).

## 2. 목표 / 비목표 / 반목표

목표
- 도메인(operator, method, axiom, 도메인 옵션)과 문제(초기 사실, 작업)를 JSON으로 표현한다.
- SHOP3의 조건·효과·작업망 구문을 모두 JSON 구조로 표현한다. 드문 구문은 `{"lisp": "..."}` 탈출구로 받는다.
- JSON Schema(도메인용, 문제용)를 라이브러리에 넣고, 읽을 때 그것으로 검증한다.
- 스키마로 표현할 수 없는 규칙은 C# 교차 검사로 검증한다.
- JSON → `.lisp` 변환(라이브러리 + CLI)을 제공한다.

비목표
- YAML, `.lisp` → JSON 변환, JSON 안의 C# 람다(→ 함수를 등록하고 `call`로 호출), problem set, 하나의 파일에 도메인과 문제를 함께 담기, `:include`, HDDL/PDDL.

반목표 (기술적으로 동작해도 실패로 본다)
- 같은 내용인데 JSON과 `.lisp`의 계획이 다르다.
- JSON 입력만을 위해 플래너나 해석기(`DomainParser`)의 의미를 바꾼다.
- 같은 뜻을 JSON에서 두 가지로 쓸 수 있다(4.1의 문제 문서 예외 하나만 허용).
- 라이브러리(`src/Shop3`)에 `JsonSchema.Net` 외의 외부 의존성을 추가한다.

## 3. 접근 방식

검토한 방식:
- **A. 식도 JSON 구조로 (채택)** — 사실은 배열, 연산은 키 하나짜리 객체. 생성 쪽이 객체로 조립하고, 스키마로 끝까지 검증하며, 오류를 JSON 경로로 알릴 수 있다. 설계 분량이 가장 크다.
- B. 틀만 JSON, 식은 SHOP3 문자열 — 빠르지만 생성 쪽이 여전히 Lisp 문법을 만들어야 하고 오류가 실행 때 드러난다.
- C. 괄호를 배열로 기계적으로 — 연산자와 술어 이름이 구분되지 않아 스키마 검증이 약하다.

사용자 결정:
- 방식 A.
- 키 이름은 JSON 관례(camelCase).
- 도메인의 값은 변수와 상수를 모두 객체로 표시한다(`{"var"}`, `{"const"}`). 표시 없는 문자열은 오류다. "변수 표시를 빠뜨리면 조용히 상수가 된다"는 위험을 형식 검증으로 없애기 위해서다.
- JSON Schema를 라이브러리에 넣어 검증에 쓴다. 라이브러리 의존성 `JsonSchema.Net`이 하나 생기는 것을 받아들인다.
- 검증은 3단계로 한다: 스키마 → C# 교차 검사 → 기존 해석기.

구현 경로: JSON → 검증(스키마, 교차 검사) → SHOP3 S-expression(`defdomain`/`defproblem`이 만드는 것과 같은 구조) → 기존 `DomainParser` / `TaskNet.Normalize`. `DomainBuilder`가 이미 이 방식(S-expression을 조립해 해석기로 보냄)이므로, 정규화·검증·계획이 `.lisp`와 같아지는 것이 구조적으로 보장된다. `.lisp` 변환은 같은 S-expression을 `SExprPrinter`로 출력한다.

### 표현력 확인

저장소의 예제 도메인(`tests/fixtures`, 38개 파일)에 나오는 구문은 모두 4장의 JSON 구조로 표현된다. 쓰인 횟수는 다음과 같다.

| 구문 | 횟수 |
|---|---|
| `:task` | 3968 |
| `call` | 579 |
| `:immediate` | 304 |
| `assign` | 145 |
| `:protection` | 141 |
| `:ordered` | 118 |
| `:first` | 71 |
| `eval` | 19 |
| `:unordered` | 10 |
| `forall` | 9 |
| `:sort-by` | 7 |
| `exists` | 3 |
| `setof`, `bagof` | 각 2 |
| `imply`, `enforce`, `assign*`, `:external` | 각 1 |

- 하위 작업 목록을 계산하는 backquote 작업망은 0회 쓰였다.
- 구조로 표현하지 않고 탈출구로 받는 것: backquote 작업망, double-float 리터럴, `#'함수` 식, Lisp 특수형식(`if` 등)이 들어간 식(`let`, `lambda` 등은 C# 평가기가 지원하지 않아 거부된다).

## 4. 형식

### 4.1 값(term)

**도메인 문서**에서 값 자리:

| JSON | 의미 | `.lisp` |
|---|---|---|
| `{"var": "robot"}` | 변수. 이름에 `?`를 붙이지 않는다(붙이면 오류). `_`로 시작하는 변수(`{"var": "_"}`, `{"var": "_x"}`)는 익명 변수: 나올 때마다 다른 변수다 | `?robot` |
| `{"const": "hall"}` | 상수(심볼). 대문자로 바뀌며 대소문자를 구분하지 않는다. `":k"`는 키워드 | `hall` |
| 정수 `3` | 정수 (`long` 범위 밖이면 오류) | `3` |
| 소수 `1.5`, `1e3` | single-float — `.lisp`의 `1.5`와 같은 값 | `1.5` |
| `{"str": "Hi"}` | 문자열 (대소문자 유지) | `"Hi"` |
| 배열 `[값...]` | 리스트 (원소도 값 규칙을 따름) | `(a ?x)` |
| `[]` | NIL | `nil` |
| 표시 없는 문자열 `"hall"` | **오류** | — |
| `true` / `false` / `null` | **오류** (`{"const": "t"}`, `{"const": "nil"}`을 쓴다) | — |

**문제 문서**(`facts`, `tasks`)에서 값 자리:
- 표시 없는 문자열은 상수로 읽는다. `["at", "r1", "hall"]`처럼 쓴다. 문제에는 변수를 쓸 수 없어서 헷갈릴 여지가 없다. 사실이 수천 개일 수 있어 분량을 줄이기 위함이다.
- `{"const": ...}`도 허용한다. 도메인과 문제의 값 직렬화 코드를 생성 쪽이 함께 쓸 수 있게 하려는 것이다. 이것이 반목표의 유일한 예외다.
- `{"var": ...}`와 함수 호출은 오류다.

이름에는 `Dsl.ToSymbol`과 같은 문자 규칙을 적용한다(공백, 괄호, 따옴표, `;`, `#`, `|`, `\`, `` ` ``, `,` 금지). `:`는 키워드가 허용되는 자리에서 맨 앞에만 쓸 수 있다. 중간의 `:`(`zone:r1`)는 Lisp 텍스트에서 패키지 접두사로 읽혀 `ToLisp` 결과가 달라지므로 거부한다. 술어 이름·작업 이름·함수 이름 등 **이름 자리**에는 표시 없는 문자열을 쓴다. 그 자리에는 이름만 올 수 있기 때문이다.

### 4.2 사실(atom)과 작업(task)

- 사실: 배열. 첫 원소는 술어 이름(표시 없는 문자열), 나머지는 값.
  `["at", {"var": "robot"}, {"const": "hall"}]`
- 작업: 배열. 첫 원소는 작업 이름이며, `"!"`로 시작하면 동작(operator)이다.
  `["!move", {"var": "r"}, {"var": "a"}, {"var": "b"}]`
- 작업 인자 자리에는 값 외에 함수 호출 객체(4.5)를 쓸 수 있다. 계산된 인자 `(call f ...)`가 된다.

### 4.3 조건

**조건 목록** — 배열. 원소가 모두 만족해야 한다(and). 빈 배열이나 키 생략은 항상 참이다.
- 쓰이는 곳: `pre`, axiom `body`, `forall`/`exists`의 `bounds`·`cond`.
- 변환 결과는 `Dsl.GoalList`와 같은 모양, 즉 텍스트의 평범한 목록 `(c1 c2 ...)`이다.

`pre`와 `body`에만 배열 대신 아래 **조회 수식 객체**를 하나 쓸 수 있다.
- 다른 자리에 쓰면 형식 오류다(`Dsl.Nested`와 같은 규칙). 스키마가 구조로 강제한다.

| 키 | 형식 | SHOP3 |
|---|---|---|
| `first` | `{"first": [조건...]}` | `(:first ...)` |
| `sortBy` | `{"sortBy": {"key": 식, "order": "asc"\|"desc", "cond": [조건...]}}`. `order` 생략 = asc | `(:sort-by key [#'>] ...)` |
| `sortBy` (비교 함수) | `{"sortBy": {"key": 식, "comparator": "함수이름", "cond": [조건...]}}`. `order`와 함께 쓸 수 없음 | `(:sort-by key #'fn ...)` |
| `random` | `{"random": [조건...]}` | `(:random ...)` |
| `external` | `{"external": [조건...]}` | `(:external ...)` |

**조건 하나** — 사실 배열이거나, 키가 하나뿐인 객체:

| 키 | 형식 | SHOP3 |
|---|---|---|
| `and` | `{"and": [조건...]}` | `(and ...)` |
| `or` | `{"or": [조건...]}` | `(or ...)` |
| `not` | `{"not": 조건}` | `(not c)` |
| `imply` | `{"imply": [조건, 조건]}` (정확히 2개) | `(imply a b)` |
| `forall` | `{"forall": {"vars": [{"var"}...], "bounds": [조건...], "cond": [조건...]}}` | `(forall (?x) bounds cond)` |
| `exists` | `forall`과 같은 형식 | `(exists ...)` |
| `setOf` | `{"setOf": {"term": 값, "cond": 조건, "result": {"var"}}}`. `cond`는 조건 하나(여럿이면 `{"and": [...]}`) | `(setof term cond ?v)` |
| `bagOf` | `setOf`와 같은 형식 | `(bagof ...)` |
| `assign` | `{"assign": {"var": {"var": "v"}, "value": 식}}` | `(assign ?v expr)` |
| `assignEach` | `assign`과 같은 형식 | `(assign* ?v expr)` |
| `call` | `{"call": "fn", "args": [식...]}`. 결과가 NIL이 아니면 참 | `(call fn ...)` |
| `eval` | `{"eval": 식}` | `(eval expr)` |
| `enforce` | `{"enforce": {"cond": 조건, "error": [식...]}}` | `(enforce goal ...)` |
| `lisp` | `{"lisp": "(...)"}` | 원문 그대로 |

배열의 의미는 놓인 자리로 정해진다.
- 조건 하나 자리의 배열은 항상 사실이다.
- 조건 목록 자리의 배열은 항상 목록이다.
- 조건 하나 자리에 여러 조건이 필요하면 `{"and": [...]}`를 쓴다.

### 4.4 효과 (operator의 `delete`, `add`)

효과 목록은 배열이며, 원소는 다음 중 하나다.
- 사실 배열
- `{"protect": 조건}` → `(:protection c)`
- `{"forall": {"vars": [...], "bounds": [조건...], "effects": [사실...]}}` → `(forall (vars) bounds (effects))`
- `{"lisp": "..."}`

효과 목록 자리에 배열 대신 변수 객체 `{"var": "g"}`를 쓰면, 실행 시 그 변수 값 전체가 목록이 된다(SHOP3 `?g`).

### 4.5 식 (비용, `assign` 값, `eval`, 함수 인자, `sortBy` 키)

- 값(4.1): 변수는 대입된 값이 되고, 그 밖의 값은 그대로다.
- 함수 호출 `{"call": "fn", "args": [식...]}` → `(fn args...)`.
  - `fn`은 Lisp 내장 함수(`+`, `max`, `eq`, `list` ...)이거나 도메인 `functions`에 선언한 C# 함수다(4.7, 5.2).
- `{"lisp": "..."}`: 원문을 평가한다. Lisp 특수형식(`if`, `when` 등; `let`은 미지원), `#'함수`, double-float 리터럴은 여기로 쓴다.

**인자 전달 규칙**
- 값 인자 중 상수·변수·리스트는 **데이터로 전달**한다. 변환할 때 `(quote x)`를 붙인다(`'?r`).
  - 그래서 `.lisp`의 `(call door-open ?r)` → `unbound variable` 함정이 JSON에는 없다.
- 숫자·문자열·키워드는 그대로 전달한다.
- 함수 호출 인자와 `lisp` 인자는 평가한 결과를 전달한다.
- 이 규칙은 모든 `call`에 적용한다(Lisp 내장 포함). 변수에 Lisp 코드를 담아 평가하는 용법은 지원하지 않는다. 필요하면 `{"lisp": "..."}`를 쓴다.
- `{"eval": 식}`의 식도 같다: 값이면 그 값, 호출이면 평가한다.
  - 예: `(eval (not (eq '?x '?y)))`는 `{"eval": {"call": "not", "args": [{"call": "eq", "args": [{"var": "x"}, {"var": "y"}]}]}}`이다.

같은 `{"call": ...}` 객체가 놓인 자리에 따라 변환이 달라진다.

| 자리 | 변환 |
|---|---|
| 조건 | `(call fn args)` |
| 식 | `(fn args)` |
| 작업 인자 | `(call fn args)` (계산된 인자) |

### 4.6 작업망 (method `subtasks`, problem `tasks`)

작업 목록은 배열이며 순서대로 수행한다. 원소는 작업 배열이거나 다음 중 하나다.
- `{"ordered": [작업...]}` → `(:ordered ...)`
- `{"unordered": [작업...]}` → `(:unordered ...)`
- `{"immediate": 작업}` → `(:immediate ...)`

목록에 `ordered`/`unordered` 객체 하나만 있으면, 그것이 전체 작업망이다(빌더 `Net`, `ProblemBuilder.Tasks`와 같음).

method의 `subtasks`에는 배열 대신 `{"lisp": "..."}`를 쓸 수 있다. 이것이 작업망 전체를 대신한다. backquote 작업망처럼 하위 작업 목록을 실행 중에 계산할 때 쓴다(예: `` "`(,@?tasks)" ``).

### 4.7 도메인 문서

```json
{
  "domain": "delivery",
  "options": { ":unique-method-names": {"const": "t"} },
  "functions": ["door-open"],
  "operators": [
    { "task": ["!move", {"var": "r"}, {"var": "a"}, {"var": "b"}],
      "pre": [...], "delete": [...], "add": [...], "cost": 식 }
  ],
  "methods": [
    { "id": "go-direct", "task": ["go-to", {"var": "r"}, {"var": "to"}],
      "branches": [ { "name": "here", "pre": [...], "subtasks": [...] } ] }
  ],
  "axioms": [
    { "head": ["near", {"var": "a"}, {"var": "b"}],
      "branches": [ { "name": "direct", "body": [...] } ] }
  ]
}
```

**필수와 생략**
- `domain`은 필수다. `functions`, `operators`, `methods`, `axioms`를 생략하면 빈 목록이다.
- `functions`: 도메인이 `call`(또는 `sortBy` `comparator`)로 부르는, Lisp 내장이 아닌 함수 이름 목록이다. 선언하지 않은 이름을 부르면 오류다(5.2).

**순서**
- S-expression은 operator → method → axiom 순으로 만든다. 같은 종류 안에서는 배열 순서를 유지한다.
- SHOP3는 method를 정의 순서대로 시도하지만, operator는 이름으로 찾고 method와 axiom은 각자 목록에서 찾으므로 종류 사이의 순서는 계획에 영향이 없다.

**operator**
- `task`는 필수다. `pre`/`delete`/`add`를 생략하면 빈 목록이다.
- `cost`를 생략하면 SHOP3 기본값 `1.0`(single-float)이다.
- 변환 결과는 항상 6원소 형식 `(:operator head pre del add cost)`이다.

**method와 axiom**
- method: `task`와 `branches`(1개 이상)가 필수다. `id`와 분기의 `name`은 선택이다. 분기의 `pre`, `subtasks`를 생략하면 빈 목록이다.
- axiom: `head`와 `branches`(1개 이상)가 필수다.

**그 밖의 규칙**
- `options`: 키는 키워드 이름(`":..."`)이고, 값은 4.1의 값이다.
- `:op` 형식은 같은 operator의 다른 표기일 뿐이라 따로 두지 않는다. 도메인 항목 자리의 `lisp` 탈출구는 지원하지 않는다.
- 정의되지 않은 키는 오류다(오타를 잡기 위해). 단, `$schema`는 허용한다.

### 4.8 문제 문서

```json
{ "problem": "morning-mail", "domain": "delivery",
  "facts": [["robot", "r1"], ["at", "r1", "hall"]],
  "tasks": [["deliver-all"]] }
```
- `problem`은 필수다.
- `domain`을 생략하면 라이브러리에 마지막으로 추가된 도메인을 쓴다(`ProblemBuilder`와 같음).
- `facts`, `tasks`를 생략하면 빈 목록이다.
- 값 규칙은 4.1의 문제 문서 규칙이다. `tasks`에는 4.6의 `ordered`/`unordered`/`immediate`를 쓸 수 있다.

## 5. 검증

세 단계로 검증한다. 앞 단계에서 오류가 나면 다음 단계로 가지 않는다. 오류와 경고는 모두 JSON 경로를 담는다.

### 5.1 1단계: JSON Schema (형식)

스키마는 두 개다: `shop3-domain.schema.json`, `shop3-problem.schema.json`.
- 버전은 JSON Schema draft 2020-12다.
- 라이브러리 어셈블리에 포함 리소스로 넣는다. 원본 파일은 `src/Shop3/Json/Schemas/`에 둔다.
- `ShopJson.DomainSchema` / `ShopJson.ProblemSchema`로 텍스트를 꺼낼 수 있다. 생성 쪽이 같은 스키마를 쓸 수 있게 하려는 것이다.

스키마가 강제하는 것:
- 4장의 구조 전체를 강제한다.
  - 모르는 키(`additionalProperties: false`)
  - 연산 객체는 키 정확히 1개
  - 표시 없는 문자열과 `true`/`false`/`null`은 도메인 값 자리에서 거부
  - 조회 수식은 `pre`/`body`에만
  - `imply`는 2개, `branches`는 1개 이상
  - `order`와 `comparator`는 함께 쓸 수 없음
- 이름 규칙은 `pattern`으로 강제한다.
  - operator `task[0]`: `^!`
  - method `task[0]`와 axiom `head[0]`: `!`, `?`, `:`로 시작하지 않음
  - 변수 이름: `?`로 시작하지 않음
  - 이름 문자 규칙(`:`는 키워드 자리의 맨 앞에만)
  - `options` 키: `^:`
- 정수 범위는 `minimum`/`maximum`으로 강제한다.

검증기는 `JsonSchema.Net`(MIT)을 쓴다. 검증 실패는 `JsonFormatException`이다(5.4). 스키마 검증기의 원래 메시지를 쓰되, 경로는 검증기가 알려 주는 인스턴스 위치를 쓴다.

### 5.2 2단계: C# 교차 검사 (여러 위치를 비교하거나 실행 환경이 필요한 규칙)

**오류** — 하나라도 있으면 거부한다.
- operator 이름끼리 중복(`operators[i].task[0]`), method `id`끼리 중복.
- `call`이나 `comparator`의 함수 이름이 Lisp 내장 함수도 아니고 `functions`에 선언되지도 않음.
- `functions`에 선언한 이름이 `ReadDomain`에 넘긴 레지스트리에 등록되지 않음. 레지스트리를 넘기지 않으면 이 검사는 건너뛴다(`ToLisp`, 레지스트리 없는 `Validate`).
- method `subtasks`(`lisp` 제외)의 작업 이름이 이 도메인의 operator나 method 어디에도 없음.
  - 원본 SHOP3는 이것을 검사하지 않고 그냥 계획을 못 찾는다. 생성된 도메인에서는 생성 쪽 버그이므로 거부한다.
  - 그래서 `.lisp`보다 엄격하다(의도한 차이, ADR-008이 허용).
- 작업의 인자 개수가 그 이름의 어떤 정의(operator head, method head)와도 맞지 않음.
- 문제 문서: `ReadProblem`에 도메인을 넘긴 경우, `tasks`의 작업 이름과 인자 개수를 같은 규칙으로 검사한다. 문서의 `domain`이 넘긴 도메인 이름과 다르면(대소문자 무시) 경로 `domain`에서 오류다.

**경고** — 문서는 받아들이고 경고 목록에 담는다.
- **한 번만 등장하는 변수**: operator 하나, method 분기 하나(method head 포함), axiom 분기 하나(head 포함) 안에서 한 번만 나오는 변수.
  - 상수를 변수로 잘못 표시했거나 변수 이름을 잘못 쓴 경우에 흔히 나타난다.
  - `_`로 시작하는 변수는 제외한다. SHOP3에서 익명 변수라 나올 때마다 다른 변수다.
  - `{"lisp"}` 원문의 `?이름` 토큰도 등장으로 센다. 원문에만 나오는 변수는 경고하지 않는다.
  - method와 axiom의 head에 나오는 변수는 분기에서 쓰이지 않아도 경고하지 않는다(기저 분기가 head 인자를 무시하는 것은 흔하다).
- **head의 상수**: operator, method, axiom의 head 인자 자리에 상수가 있음. 문법상 맞지만 생성 실수인 경우가 많다.

### 5.3 3단계: 기존 해석기

도메인 문서의 변환한 S-expression을 `DomainParser`가 해석한다. 1·2단계를 통과하면 걸릴 일이 거의 없는 최종 안전망이다(주로 `{"lisp"}` 안의 미지원 Lisp, 모르는 함수).
- `ReadDomain`: 여기서 나는 `DomainParseException`/`UnsupportedLispException`은 그대로 던진다. 메시지에는 항목 단위 JSON 경로(`operators[2]: ...`)를 덧붙인다. 빌더의 `WithItemContext`와 같은 방식이다. 넘긴 레지스트리(없으면 빈 레지스트리)로 해석하므로, 선언한 함수가 등록돼 있어야 한다.
- `Validate`: 같은 단계를 돌리되 예외 대신 항목 경로(`operators[2]`)의 진단으로 돌려준다. 레지스트리가 없으면 선언한 `functions`마다 임시 함수를 넣고 해석한다. 그래서 `Validate`와 `ReadDomain`의 판정이 같다.
- `ToLisp`와 문제 문서는 이 단계를 거치지 않는다.

### 5.4 오류 표현

```csharp
public sealed record JsonDiagnostic(string Path, string Message);

public sealed class JsonFormatException : Shop3Exception
{
    public IReadOnlyList<JsonDiagnostic> Errors { get; }   // 1·2단계의 모든 오류 (첫 오류만이 아님)
}
```
- `JsonFormatException`, `DomainParseException`, `UnsupportedLispException` 모두 `Shop3Exception`을 상속한다.
- 메시지에는 모든 오류를 한 줄씩 담는다.
- JSON 문법 오류(`System.Text.Json`의 `JsonException`)도 이 예외로 감싼다. 경로 대신 줄과 열을 담는다.

## 6. API

새 namespace `Shop3.Json`의 정적 클래스 `ShopJson`:

```csharp
public static Domain ReadDomain(string json, FunctionRegistry? functions = null, IList<JsonDiagnostic>? warnings = null);
public static Problem ReadProblem(string json, Domain? domain = null, IList<JsonDiagnostic>? warnings = null);
public static JsonValidationResult Validate(string json, FunctionRegistry? functions = null, Domain? domain = null);
public static string ToLisp(string json, IList<JsonDiagnostic>? warnings = null);
public static string DomainSchema { get; }
public static string ProblemSchema { get; }

public sealed record JsonValidationResult(IReadOnlyList<JsonDiagnostic> Errors, IReadOnlyList<JsonDiagnostic> Warnings)
{
    public bool IsValid => Errors.Count == 0;
    public Domain? Domain { get; init; }   // 유효한 도메인 문서를 해석한 결과(검사용)
}
```

- `ReadDomain`: 1~3단계를 거쳐 `Domain`을 만든다. 1·2단계 오류는 `JsonFormatException`, 3단계 오류는 `DomainParseException`/`UnsupportedLispException`(5.3)을 던지고, 경고는 `warnings`에 추가한다.
  - `functions`는 `DomainBuilder.Build`와 같은 역할이다. 보통 `library.Functions`를 넘긴다.
- `ReadProblem`: `domain`을 주면 도메인 이름과 작업 검사(5.2)도 한다.
- `Validate`: 예외 없이 결과만 돌려준다(3단계 오류 포함, 5.3). 도메인·문제 문서 모두 받는다. 생성 쪽 테스트나 CLI `validate`가 쓴다.
- `ToLisp`: 1·2단계 검증 뒤 `(defdomain ...)` 또는 `(defproblem ...)` 텍스트를 만든다.
- 문서 종류는 최상위 키로 판별한다(`problem` 키가 있으면 문제, 없으면 도메인). 판별이 필요한 곳은 `Validate`와 `ToLisp`뿐이다.
- JSON 파싱은 `System.Text.Json`(.NET 내장)을 쓴다.

예:
```csharp
var lib = new Shop3Library();
lib.Functions.Register("door-open", (Func<string, bool>)(room => room != "KITCHEN"));
var warnings = new List<JsonDiagnostic>();
var domain = ShopJson.ReadDomain(File.ReadAllText("delivery.domain.json"), lib.Functions, warnings);
lib.AddDomain(domain);
var result = lib.FindPlans(ShopJson.ReadProblem(File.ReadAllText("morning-mail.problem.json"), domain));
```

## 7. CLI

- `shop3 plan`이 `.json` 파일도 받는다.
  - 파일마다 확장자로 판별하고, `.lisp`와 섞어 넘겨도 된다. 마지막 문제를 푸는 규칙은 `.lisp`와 같다.
  - 경고는 stderr로 출력한다. JSON 파일의 3단계 오류는 `plan: 파일: operators[0]: ...`로 나온다.
  - CLI에는 C# 함수를 등록할 수단이 없다. 그래서 `functions`를 선언한 JSON 도메인은 CLI에서 등록 확인 오류가 난다. C# 함수를 쓰는 도메인은 라이브러리로 테스트한다.
- `shop3 to-lisp FILE.json...`: 각 문서를 `.lisp`로 바꿔 stdout에 출력한다. 경고는 stderr에 `to-lisp: warning: 파일: 경로: 메시지`로 출력한다.
  - 원본과 비교하려면 `to-lisp`로 만든 파일을 `scripts/lisp/plan.sh`에 넣는다. 같은 JSON을 `shop3 plan`에 넣고 `scripts/compare-cli.sh` 방식으로 두 결과를 비교한다.
- `shop3 validate FILE.json...`: 오류와 경고를 경로와 함께 출력한다. 종료 코드는 오류가 없으면 0, 있으면 1이다.
  - 문제는 같은 호출의 도메인(이름으로, 없으면 마지막 유효 도메인)으로 검사한다. 가리킨 도메인이 호출에 없으면 `파일: warning: domain: domain 'X' was not given; task checks skipped`를 출력한다.

## 8. 검증 (테스트)

- **구문별 변환 테스트**: 4장 표의 모든 행을 확인한다. JSON 조각을 변환한 결과가, 기대하는 `.lisp` 텍스트를 `SExprReader`로 읽은 것과 **구조적으로** 같아야 한다.
- **동등성 테스트**: 같은 내용의 `.lisp`와 JSON 도메인·문제로 계획과 비용이 같은지 확인한다. `Which.All`도 포함한다.
  - 대상은 배달 예제, 그리고 axiom, `forall`, `sortBy`, `call`, `assign`, `unordered`, `protect`, `immediate`를 쓰는 기존 테스트 도메인 몇 개다(구현 때 고른다).
- **오라클 테스트**: 위 JSON을 `to-lisp`로 변환해 원본 SHOP3로 돌린 계획과 C# JSON 계획이 같은지 확인한다(기존 오라클 테스트 방식).
- **스키마 테스트**: 예제 문서는 통과하고, 5.1의 각 규칙을 어긴 문서는 기대한 경로로 거부되는지 확인한다. 특히 표시 없는 문자열과 변수 이름의 `?`를 확인한다.
- **교차 검사 테스트**: 5.2의 각 오류와 경고가 기대한 경로로 나오는지 확인한다. 정상 예제 도메인에서는 경고가 없어야 한다.

## 9. 문서

- `docs/getting-started/csharp.md`에 "JSON으로 정의하기" 절을 추가한다.
  - 배달 예제 JSON(`delivery.domain.json`, `morning-mail.problem.json`)은 `samples/GettingStarted/`에 둔다.
  - 샘플 프로그램에 JSON 실행을 하나 추가하고, 출력이 `.lisp` 실행과 같은지 확인한다.
- `docs/json-format.md`: 4장과 5장을 사용자용 참고 문서로 정리한다. 생성 쪽 개발자를 위한 표와 예제를 담는다.
- [ADR-008](../../adr/ADR-008-json-domain-language.md)(APPROVED): JSON 도메인 언어를 주 입력 형식으로 삼는 전략. 구현을 마치면 아래 세부 결정이 ADR-008의 원칙과 맞는지 확인하고, 필요하면 Code references를 실제 경로로 갱신한다.
  - 구조화된 식, camelCase 키
  - 도메인 값의 변수/상수 객체 표시와 문제 문서 예외
  - 인자 데이터 전달 규칙, 탈출구
  - 3단계 검증과 `.lisp`보다 엄격한 교차 검사
  - `JsonSchema.Net` 의존성

## 10. 구현자에게 맡기는 것

- 내부 클래스 구조(변환기, 교차 검사, 스키마 로딩의 파일 분할).
- 동등성·오라클 테스트에 쓸 기존 도메인 선택(4장 구문을 고르게 덮도록).
- `JsonSchema.Net` 버전(net10.0에서 쓸 수 있고 draft 2020-12를 지원하는 최신 안정판).

## 11. 제가 정한 것 (사용자 확인용)

- 소수 → single-float(`.lisp`의 `1.5`와 같음). double이 필요하면 `{"lisp": "1.5d0"}`.
- `true`/`false`/`null`은 오류.
- 함수 인자의 상수·변수는 데이터로 전달(따옴표 자동).
- 정의되지 않은 키는 오류(`$schema` 제외).
- 도메인 문서와 문제 문서는 별도 파일.
- 문제 문서는 표시 없는 문자열과 `{"const"}`를 모두 받음.
- 비-내장 함수는 도메인 `functions`에 선언해야 함.
- 정의되지 않은 작업·인자 개수 불일치는 오류, 한 번만 쓰인 변수와 head의 상수는 경고.
- CLI `validate` 명령 추가.
