# ADR-009: 계획 결과는 입력 JSON과 같은 값 표기의 JSON으로도 내보낸다 — APPROVED

- 날짜: 2026-12-05

## Context

사내 시스템은 도메인과 문제를 JSON 도메인 언어(ADR-008)로 만들어 보낸다. 그런데 계획 결과는 `plan.sh` 형식의 텍스트나 Lisp 리스트를 담은 `PlanResult`로만 나온다. 받는 쪽이 Lisp 표기를 해석해야 한다.

검토한 대안:

| 대안 | 평가 |
|---|---|
| 텍스트 출력을 받는 쪽에서 파싱 | Lisp 표기 해석이 받는 쪽마다 생긴다 |
| 행동을 Lisp 문자열 한 줄로 담은 JSON | 구조는 JSON이지만 인자는 여전히 Lisp 표기다 |
| 입력 JSON과 같은 값 표기로 행동을 배열로 담기 | 채택. 도메인 JSON과 이름이 그대로 맞고, 행동을 문제 문서에 다시 넣을 수 있다 |

세부는 `docs/superpowers/specs/2026-12-05-json-plan-output-design.md`를 따른다.

## Constraint

- 계획 결과의 JSON은 `ShopJson.WritePlans` 한 곳에서 만든다. CLI(`plan --json`)도 이 함수를 쓴다.
- 행동과 사실의 값은 입력 JSON의 문제 문서 표기로 쓴다. 출력한 값을 `JsonToSexpr.Term`으로 다시 읽으면 원래 Lisp 값과 같아야 한다.
- 그렇게 쓸 수 없는 값만 `{"lisp": "..."}`로 쓴다. 그 텍스트를 SHOP3 Lisp 리더(`SExprReader`)로 읽으면 원래 값과 같아야 한다. 예외는 읽어서 같은 값을 만들 수 없는 두 가지뿐이다: uninterned 기호(`#:G12`)와 NaN·무한대 float. 이 둘은 사람이 읽도록만 쓴다.
- operator 이름의 `!`는 지우지 않는다. 이름은 소문자로 쓴다.
- 출력 형식은 `src/Shop3/Json/Schemas/shop3-plan.schema.json`에 정의한다. 형식을 바꿀 때는 스키마, `WritePlans`, `docs/json-format.md`, 테스트를 함께 바꾼다. 하위 호환이 깨지는 변경은 새 ADR로 남긴다.
- JSON 출력에는 계획 탐색 결과만 담는다. 계획을 바꾸거나 고르는 처리를 출력 단계에 넣지 않는다.

## Code references

- `src/Shop3/Json/ShopJson.WritePlans.cs` — JSON 출력
- `src/Shop3/Json/Schemas/shop3-plan.schema.json` — 출력 스키마
- `src/Shop3/Json/JsonToSexpr.cs` — `Term`: 출력 값이 다시 읽혀야 하는 입력 규칙
- `src/Shop3.Cli/Program.cs` — `plan --json`
- `docs/json-format.md` — "계획 결과" 절

## Consequences

- 받는 쪽은 JSON만 다루면 된다. 행동 이름이 도메인 JSON의 operator 이름과 같다.
- 이름 없는 메서드 분기는 트리에서 `"method": null`로 나온다. 어느 분기였는지 알려면 도메인에서 분기에 `name`을 붙인다.
- 출력 형식도 이 프로젝트 고유의 형식이라 스키마와 함께 관리해야 한다.
