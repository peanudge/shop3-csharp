# ADR-008: 도메인 정의는 별도로 설계한 JSON 언어를 주 입력 형식으로 삼는다 — APPROVED

- 날짜: 2026-12-04

## Context

사내 .NET 로봇 시스템은 SHOP3 도메인과 문제를 **프로그램으로 생성**한다. 지금 입력 수단은 두 가지다.

- `.lisp` 텍스트(SHOP3 도메인 언어의 괄호 문법): 생성 쪽이 Lisp 문법 문자열을 조립해야 한다. 팀이 Lisp에 익숙하지 않아 읽기도 어렵다.
- C# 빌더: 코드 안에서만 쓸 수 있다. 시스템 사이에 데이터로 주고받을 수 없다.

검토한 대안:

| 대안 | 평가 |
|---|---|
| 괄호를 JSON 배열로 기계적으로 옮기기 | 읽기 어렵고, 연산자와 이름이 구분되지 않는다 |
| 큰 틀만 JSON, 식은 SHOP3 문자열 | 생성 쪽이 여전히 Lisp 문법을 만들어야 한다 |
| SHOP3 의미를 그대로 담는 별도의 JSON 언어 | 채택 |

채택한 언어의 특징:

- 구조화된 식: 사실은 배열이고, 연산은 이름 붙은 키를 가진 객체다.
- camelCase 키.
- 변수와 상수를 객체로 명시한다(`{"var"}`, `{"const"}`).
- JSON Schema로 검증할 수 있다.

사용자는 이 언어로 **가독성**과 **생성 쪽 실수의 조기 발견**을 함께 얻기로 결정했다.

형식의 세부는 설계 문서 `docs/superpowers/specs/2026-12-04-json-front-end-design.md`를 따른다. 이 ADR은 방향과 지켜야 할 원칙을 정한다.

## Constraint

- 시스템이 만들거나 사람이 새로 쓰는 도메인·문제는 JSON 도메인 언어로 정의한다. `.lisp` 텍스트는 Lisp 원본과 비교 검증(ADR-001)하는 용도, 그리고 기존 SHOP3 예제를 재사용하는 용도로만 쓴다.
- JSON 언어는 Lisp 원본의 문법을 기계적으로 옮기지 않는다. 사람이 읽기 쉽고 JSON 관례에 맞게 설계한다.
  - 키는 camelCase로 쓴다.
  - 연산은 이름 붙은 키로 쓴다.
  - 의미가 모호한 값은 객체로 명시한다.
- JSON 언어의 의미는 SHOP3와 같아야 한다. JSON 문서는 같은 내용의 `.lisp`와 똑같은 계획을 만든다. 차이가 있으면 C# 쪽 버그로 본다(ADR-001).
  - 그러려면 JSON을 SHOP3 S-expression으로 변환한 뒤 기존 해석기(`DomainParser`)로 해석한다.
  - JSON만을 위해 플래너나 해석기의 의미를 바꾸지 않는다.
- 모든 JSON 문서는 `.lisp`로 변환할 수 있어야 한다(`ShopJson.ToLisp`). 이것이 Lisp 원본과의 비교 경로를 유지한다.
- 형식 규칙은 JSON Schema 한 곳에 정의한다. 라이브러리와 생성 쪽이 같은 스키마 파일을 쓴다. 같은 형식 규칙을 C# 코드에 따로 만들지 않는다.
  - 대신 스키마로 표현할 수 없는 규칙(교차 참조, 실행 환경 확인)만 C# 교차 검사에 둔다.
- 생성 쪽 실수를 잡는 검사는 Lisp 원본보다 엄격해도 된다. 정의되지 않은 작업이나 인자 개수 불일치는 거부할 수 있다. 엄격함을 더할 때는 설계 문서에 규칙을 추가하고, 그 규칙을 테스트로 고정한다.
- 같은 뜻을 두 가지 JSON 표기로 쓸 수 있게 하지 않는다. 예외는 문제 문서의 상수 표기 하나다. 맨 문자열과 `{"const"}`를 모두 받는다.
- JSON 언어로 표현하지 못하는 드문 구문은 `{"lisp": "..."}` 탈출구로 받는다. 같은 구문이 반복해서 탈출구로 쓰이면, 탈출구를 늘리지 말고 JSON 구조를 추가한다.

## Code references

- `docs/superpowers/specs/2026-12-04-json-front-end-design.md` — 형식, 검증 단계, API의 세부
- `src/Shop3/Building/DomainBuilder.cs` — S-expression을 조립해 `DomainParser`로 보내는 방식. JSON 변환기가 따라 한 예시
- `src/Shop3/Json/ShopJson.cs`, `ShopJson.Read.cs`, `ShopJson.ToLisp.cs` — 공개 API(`ReadDomain`, `ReadProblem`, `Validate`, `ToLisp`, 스키마 텍스트)
- `src/Shop3/Json/JsonToSexpr.cs` — JSON → S-expression 변환(인자 데이터 전달 규칙 포함)
- `src/Shop3/Json/CrossCheck.cs` — 스키마로 표현할 수 없는 규칙(작업 정의, 함수 선언, 경고)
- `src/Shop3/Json/SchemaValidator.cs`, `src/Shop3/Json/Schemas/*.schema.json` — 형식 규칙을 정의하고 검사하는 곳
- `src/Shop3.Cli/Program.cs` — CLI `plan`(`.json` 입력), `to-lisp`, `validate`
- `tests/fixtures/json/` — 기존 `.lisp` 도메인을 JSON으로 다시 쓴 JSON 예제 모음(동등성 검사용)
- `scripts/json/oracle-check.sh` — JSON 예제 모음을 `.lisp`로 바꿔 Lisp 원본과 비교
- `docs/json-format.md` — 사용자용 대응표(Lisp ↔ JSON)

## Consequences

- 생성 쪽은 Lisp 문법을 몰라도 도메인을 만들 수 있다. 보내기 전에 스키마로 스스로 검증할 수 있다.
- 사람이 JSON 도메인을 읽고 리뷰하기 쉬워진다. 대신 `.lisp`보다 길다.
- Lisp 원본의 문서와 예제는 Lisp 문법으로 되어 있다. 그래서 JSON과 Lisp 표기의 대응표(`docs/json-format.md`)를 함께 관리해야 한다.
- 라이브러리에 외부 의존성 `JsonSchema.Net`이 하나 생긴다. 버전은 **8.0.5로 고정**한다. 8.x의 마지막 MIT 릴리스이고, 9.x부터는 유료 라이선스(fee-based licence)로 바뀌었다. 올리기 전에 라이선스를 확인한다.
- JSON 언어는 이 프로젝트 고유의 형식이다. 형식을 바꿀 때는 스키마, 변환기, 대응표, 테스트를 함께 바꾼다. 하위 호환이 깨지는 변경은 새 ADR로 남긴다.
