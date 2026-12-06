# ADR-011: 문서의 용어는 "S-식" 대신 SymbolicExpr — APPROVED

- 날짜: 2026-12-06

## Context

SHOP3의 모든 입력과 출력(도메인, 문제, 상태의 사실, 전제조건, 작업망, 계획)은 Symbolic Expression으로 표현된다. `.lisp` 텍스트, C# 빌더, JSON 세 가지 입력도 결국 모두 Symbolic Expression이 되어 `DomainParser`로 들어간다. 그만큼 문서에 자주 나오는 개념인데, 지금까지 문서는 이것을 "S-식"이라고 불렀다.

"S-식"은 약자의 뜻(Symbolic)이 드러나지 않고 한국어 자료마다 "S-식", "S-표현식", "S식"으로 표기가 갈린다. 사용자는 원래 이름에 가깝고 표기가 하나로 정해지는 `SymbolicExpr`를 쓰기로 정했다.

## Constraint

- 한국어로 쓴 문서, 코드 주석, 테스트 출력에서 이 개념을 `SymbolicExpr`라고 쓴다. "S-식", "S-표현식", "S식", "기호 식"이라고 쓰지 않는다.
- 문서에서 처음 나올 때는 `SymbolicExpr(Symbolic Expression)`처럼 풀어 쓴 이름을 한 번 덧붙인다.
- 영어로 쓴 코드 주석의 "S-expression"은 그대로 둔다. 영어 문장에서는 그것이 표준 용어다.
- 이 ADR은 글의 용어만 정한다. 코드 식별자(`SExprReader`, `SExprPrinter`, 테스트 클래스와 파일 이름 `Ch01_SExprTests`, `01-sexpr.md` 등)는 바꾸지 않는다. 식별자를 바꾸려면 별도의 ADR로 정한다.
- `docs/superpowers/`의 설계 문서와 계획은 기록용이므로 고치지 않는다(`README.md` "폴더" 절의 예외와 같다).

## Code references

- `docs/tutorial/01-sexpr.md` — 이 용어를 처음 풀어 설명하는 곳
- `src/Shop3/Syntax/` — SymbolicExpr를 표현하는 타입(`Symbol`, `Cons`)과 읽기·출력(`SExprReader`, `SExprPrinter`)
- `src/Shop3/Building/Dsl.cs`, `src/Shop3/Json/JsonToSexpr.cs` — 빌더와 JSON 입력도 SymbolicExpr를 만들어 같은 파서로 넘기는 곳
- Lisp 원본: Common Lisp 리더가 읽은 결과가 SymbolicExpr다(`shop3/io/input.lisp:680` `defdomain`)

## Consequences

- 문서마다 같은 개념을 같은 이름으로 부르게 되고, 검색 한 번(`SymbolicExpr`)으로 관련 설명을 모두 찾을 수 있다.
- 코드 식별자는 `SExpr`, 글은 `SymbolicExpr`라서 둘이 다르다. 독자는 둘이 같은 개념임을 알아야 한다. 이 차이는 `docs/tutorial/01-sexpr.md`가 설명한다.
- 바깥 자료(논문, Common Lisp 규격)는 "S-expression"이라고 부르므로, 바깥 자료를 인용할 때는 원문 표기를 그대로 쓴다.
