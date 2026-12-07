# ADR-011: 문서의 용어는 "S-식" 대신 SymExpr — APPROVED

- 날짜: 2026-12-06

## Context

SHOP3의 모든 입력과 출력(도메인, 문제, 상태의 사실, 전제조건, 작업망, 계획)은 Symbolic Expression으로 표현된다. `.lisp` 텍스트, C# 빌더, JSON 세 가지 입력도 결국 모두 Symbolic Expression이 되어 `DomainParser`로 들어간다. 그만큼 문서에 자주 나오는 개념인데, 지금까지 문서는 이것을 "S-식"이라고 불렀다. SymExpr가 프로젝트에서 맡는 역할(공용 데이터 형식, 구조와 의미의 구분)은 ADR-012가 정한다.

"S-식"은 약자의 뜻(Symbolic)이 드러나지 않고, 한국어 자료마다 "S-식", "S-표현식", "S식"으로 표기가 갈린다. 흔한 줄임말 "sexpr"는 파일 이름(`01-sexpr.md`)에서 "sex"로 읽혀 오해를 살 수 있다. 그래서 사용자는 Symbolic을 줄인 것이 분명한 SymExpr로 정했다.

## Constraint

- 한국어로 쓴 문서, 코드 주석, 테스트 출력에서 이 개념을 SymExpr라고 쓴다. "S-식", "S-표현식", "S식", "기호 식", "SymbolicExpr"라고 쓰지 않는다.
- 문서에서 처음 나올 때는 `SymExpr(Symbolic Expression)`처럼 풀어 쓴 이름을 한 번 덧붙인다.
- 새로 만드는 파일 이름, 테스트 클래스 이름, 문서 앵커에는 `sexpr`/`SExpr`를 쓰지 않는다. 대신 `symexpr`/`SymExpr`를 쓴다. 예: `docs/tutorial/01-symexpr.md`, `Ch01_SymExprTests`.
- `src/`에 이미 있는 코드 식별자(`SExprReader`, `SExprPrinter`, `JsonToSexpr`, `SExprReaderTests` 등)는 바꾸지 않는다. 공개 API 이름이 바뀌기 때문이다. 바꾸려면 별도의 ADR로 정한다.
- 영어로 쓴 코드 주석의 "S-expression"은 그대로 둔다. 영어 문장에서는 그것이 표준 용어다.
- `docs/superpowers/`의 설계 문서와 계획은 기록용이므로 고치지 않는다(`README.md` "폴더" 절의 예외와 같다).

## Code references

- `docs/tutorial/01-symexpr.md` — 이 용어를 처음 풀어 설명하는 곳. 코드의 `SExpr`와 같은 개념임을 밝힌다
- `tests/Shop3.Tests/Tutorial/Ch01_SymExprTests.cs` — 새 파일·클래스 이름 규칙의 예
- `src/Shop3/Syntax/` — SymExpr를 표현하는 타입(`Symbol`, `Cons`)과 읽기·출력(`SExprReader`, `SExprPrinter`). 이름은 그대로 둔다
- `src/Shop3/Building/Dsl.cs`, `src/Shop3/Json/JsonToSexpr.cs` — 빌더와 JSON 입력도 SymExpr를 만들어 같은 파서로 넘기는 곳
- Lisp 원본: Common Lisp 리더가 읽은 결과가 SymExpr다(`shop3/io/input.lisp:680` `defdomain`)

## Consequences

- 문서마다 같은 개념을 같은 이름으로 부르게 되고, 검색 한 번(`SymExpr`)으로 관련 설명을 모두 찾을 수 있다.
- 기존 코드 식별자는 `SExpr`, 글과 새 파일은 `SymExpr`라서 둘이 다르다. 독자는 둘이 같은 개념임을 알아야 한다. 이 차이는 `docs/tutorial/01-symexpr.md`가 설명한다.
- 바깥 자료(논문, Common Lisp 규격)는 "S-expression"이라고 부르므로, 바깥 자료를 인용할 때는 원문 표기를 그대로 쓴다.
