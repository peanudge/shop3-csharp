# 계획 결과의 JSON 출력 — 설계

- 날짜: 2026-12-05
- 상태: 승인됨 (2026-12-05)
- ADR: [ADR-009](../../adr/ADR-009-json-plan-output.md)

## 목적

JSON으로 도메인을 만들어 보내는 사내 시스템이 계획 결과도 JSON으로 받는다. 지금은 CLI가 `plan.sh` 형식의 텍스트를, 라이브러리가 Lisp 리스트를 담은 `PlanResult`를 돌려준다. 받는 쪽이 Lisp 표기를 해석하지 않아도 되게 한다.

## 결정 (사용자 승인)

- 출력 문서는 `problem`, `domain`, `plans[]`, `timedOut`, `stats`를 가진다. 계획마다 `cost`와 `steps[]`를 가지고, 단계마다 `action`과 `cost`를 가진다.
- 행동은 배열이다. 첫 원소는 operator 이름이고 `!`를 그대로 둔다(SHOP3에서 `!`는 원시 작업 표시이고, 도메인 JSON의 operator 이름과 그대로 맞는다).
- 이름은 입력 JSON처럼 소문자로 쓴다.
- `--tree`를 주면 계획마다 `tree`, 최종 상태를 모으면 계획마다 `finalState`를 넣는다.
- API: `ShopJson.WritePlans(result, problem)`. CLI: `shop3 plan --json`. 출력 스키마 `shop3-plan.schema.json`을 라이브러리에 넣는다.

## 값 표기 (구현자 판단, 아래 규칙으로 고정)

입력 JSON의 문제 문서 표기를 따른다. 그래서 출력의 행동이나 사실을 그대로 문제 문서의 `facts`나 `tasks`에 넣으면 같은 Lisp 값으로 읽힌다. 예외: 변수(문제 문서는 변수를 받지 않는다. 도메인 값 자리에서는 같은 변수로 읽힌다)와 `{"lisp"}` 값(입력 JSON의 값 자리는 받지 않는다. 텍스트를 SHOP3 Lisp 리더로 읽으면 같은 값이 된다).

| Lisp 값 | JSON |
|---|---|
| 기호 `HALL` | `"hall"` (소문자로 써도 다시 같은 기호로 읽힐 때) |
| 키워드 `:K` | `":k"` |
| 변수 `?X` | `{"var": "x"}` (uninterned 변수는 `{"lisp": "#:?Z1"}`) |
| 문자열 `"Hi"` | `{"str": "Hi"}` |
| 정수(`long` 범위) | `3` |
| single-float | `1.0`, `1E+20` (소수점이나 지수가 항상 있어 정수와 구분) |
| `NIL`, 빈 리스트 | `[]` |
| 리스트 | 배열 |
| 그 밖의 값(double, 분수, 큰 정수, 점 리스트, 소문자로 다시 읽히지 않는 이름) | `{"lisp": "..."}`. SHOP3 리더가 같은 값으로 읽는 Lisp 표기(`1.5d0`, `1/3`, `|Mixed|`, `:|abc|`). 읽을 수 없는 uninterned 기호(`#:G12`)와 NaN·무한대 float는 사람이 읽도록만 쓴다 |

- 비용(`cost`)은 값 표기가 아니라 그냥 JSON 숫자다. 정수가 아닌 비용은 소수점이나 지수를 가진다(double·분수 비용은 double로 근사). NaN·무한대 비용은 JSON에 쓸 수 없어 `InvalidOperationException`이다.
- 분기 이름(`method`), 문제·도메인 이름은 소문자로 다시 읽힐 때 소문자, 아니면 Lisp 표기(`|Mixed|`)다.
- 계획 트리 노드:
  - 복합 작업 `{"task": [...], "method": "branch-label", "children": [...]}`. 이름 없는 분기(SHOP3가 만든 이름)는 `"method": null`이다. 실행마다 바뀌는 이름이라 내보내지 않는다.
  - 원시 작업 `{"step": 0, "action": [...], "cost": 1.0}`. `step`은 그 계획의 `steps` 배열 위치(0부터)다.
- `stats`: `expansions`, `inferences`, `elapsedMs`(정수 밀리초).
- 계획이 없으면 `plans`는 빈 배열이다. CLI는 그 문서를 출력하고 종료 코드 1을 돌려준다(텍스트 모드와 같은 종료 코드).
- `--json`일 때 CLI는 찾은 계획을 모두 출력한다(`--which all`이면 여러 개). 텍스트 모드는 지금처럼 첫 계획만 출력한다.

## 검증

- 출력이 출력 스키마를 통과한다.
- 출력의 각 행동을 입력 JSON 값 규칙(`JsonToSexpr.Term`)으로 다시 읽으면 원래 행동과 같다(JSON 코퍼스 전체).
- `{"lisp"}` 텍스트를 SHOP3 리더로 읽으면 원래 값과 같다(double, 분수, 점 리스트, 대소문자 섞인 이름, `:|abc|` 키워드 등). 이를 위해 리더가 `:|abc|`를 SBCL처럼 키워드로 읽도록 고쳤다.
- CLI `plan --json`의 계획 단계가 텍스트 출력과 같은 행동을 같은 순서로 담는다.

## 범위 밖

- JSON 계획을 다시 `PlanResult`로 읽는 API.
- 원본 Lisp에는 JSON 출력이 없다. 원본과의 비교는 지금처럼 텍스트로 한다.
