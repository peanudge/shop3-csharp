# ADR-002: Lisp 텍스트 입력(읽기·로드)의 의도적 차이 — PROPOSED

- 날짜: 2026-12-04

## Context

C# 버전은 SBCL처럼 임의의 Lisp를 실행하지 않는다. `.lisp` 도메인 파일을 SymbolicExpr으로 읽고, 정해진 형식(`defdomain`, `defproblem` 등)과 Lisp 식 부분집합만 해석한다(설계 §6.2, §6.4).
그래서 파일을 읽고 로드하는 단계에서 Lisp 원본과 다르게 동작하는 곳이 생긴다. ADR-001은 의도적인 차이마다 ADR을 요구하므로, 텍스트 입력 쪽 차이를 이 ADR 하나에 모은다.
모두 "읽는 방식"에 관한 차이이고 같은 이유(임의 Lisp를 실행하지 않음)에서 나오므로 함께 기록한다.

| # | Lisp 원본 (SBCL) | C# | 이유 |
|---|---|---|---|
| 1 | 패키지 접두사는 다른 기호를 만든다 (`shop3:shop-forall`은 forall 연결사) | 접두사를 떼고 같은 이름의 기호로 읽는다. `shop3:shop-forall`도 일반 원자 | 패키지 체계를 옮기지 않음(§6.2). 접두사 없는 `shop-forall`은 Lisp 원본에서도 일반 원자라 결과가 같다 |
| 2 | `(in-package ...)`가 현재 패키지를 바꾼다 | 무시한다 | 패키지가 없으므로 할 일이 없다 |
| 3 | 리더 매크로 `#+ #- #\ #: #p #.` 등을 처리한다 | `#'`와 주석만 지원, 나머지는 위치와 함께 읽기 오류 | `#.`(읽기 시점 평가)는 임의 코드 실행. 나머지는 제외한 PDDL/IPC 예제에서만 쓰임 |
| 4 | 지원 밖 Lisp(`let`, `setf`…)나 정의되지 않은 함수는 **실행 중** 실패 | **로드할 때** 위치와 함께 거부 (`UnsupportedLispException`) | 로봇 운영 중 계획 도중에 깨지는 것보다 배포 전에 잡는 편이 낫다(§6.4). C# 함수는 로드 전에 등록해야 한다 |
| 5 | `defparameter`/`defvar` 전역 변수를 도메인에서 참조할 수 있다 | 지원하지 않는다 (참조하면 4번에 따라 거부) | 전역 상태를 두지 않음. 값은 C# 함수로 등록 |
| 6 | 파일의 모든 최상위 형식을 실행한다 | 알려진 형식만 해석. 알 수 없는 `DEF*`/`MAKE-*` 머리(오타 난 `defproblem` 등)는 Lisp 원본처럼 오류, CL·SHOP3가 정의한 다른 형식(`defun`, `defparameter`, `make-hash-table` 등)과 그 밖의 호출(`find-plans` 등)은 경고(`Warnings`)를 남기고 무시 | `defun`은 C# 함수 등록으로 대신하고, `find-plans`는 C# API로 실행한다(§6.2) |

## Constraint

- 기호를 읽을 때 패키지 접두사를 떼고 이름만으로 인터닝한다. 키워드(`:foo`)는 일반 기호와 다른 기호로 둔다. `shop3:shop-forall`처럼 접두사로만 구별되는 Lisp 원본의 연결사를 연결사로 해석하지 않는다.
- 최상위 `(in-package ...)`는 아무 일도 하지 않고 넘어간다.
- 리더는 `'`, `` ` ``, `,`, `,@`, `#'`, `;`, `#| |#` 외의 `#` 디스패치를 만나면 파일·줄·열과 함께 `ReaderException`을 던진다. `#.`을 평가하지 않는다.
- 도메인 안의 Lisp 식은 로드할 때 검증한다. 지원 밖 특수 형식과, 내장도 아니고 `Functions`(또는 빌더 도메인의 `LocalFunctions`)에 등록되지도 않은 함수 이름은 위치와 함께 `UnsupportedLispException`으로 거부한다. 실행 중으로 미루지 않는다.
- 전역 변수 참조를 지원하지 않는다. 대신 값을 돌려주는 C# 함수를 등록하게 한다.
- 최상위 형식 처리: `defdomain`, `defproblem`, `make-problem`, `def-problem-set`, `make-problem-set`만 해석한다. 이름이 `DEF`나 `MAKE-`로 시작하는데 SBCL의 SHOP-USER 패키지에 정의되지 않은 머리는 위치와 함께 `DomainParseException`으로 거부한다. CL·SHOP3가 정의한 `DEF*`/`MAKE-*`와 그 밖의 형식은 `Warnings`에 남기고 무시한다. 허용 목록을 바꿀 때는 SBCL에서 `do-symbols` + `fboundp`로 다시 뽑는다.

## Code references

- `src/Shop3/Syntax/SExprReader.cs:233-249` — 접두사 제거와 키워드 구분
- `src/Shop3/Syntax/SExprReader.cs:141-149` — `#` 디스패치: `#'`만 허용, `#.`과 나머지 거부
- `src/Shop3/Shop3Library.cs:63-73` — `IN-PACKAGE` 무시, 알 수 없는 `DEF*`/`MAKE-*` 거부, 나머지 경고
- `src/Shop3/Shop3Library.cs:76-97` — `KnownLispDefinitions` (SBCL에서 뽑은 허용 목록)
- `src/Shop3/Evaluation/Evaluator.cs:148-200` — 로드 시 검증 (`Validate`)
- `src/Shop3/Proving/TheoremProver.cs:206`, `src/Shop3/Parsing/DomainParser.cs:470` — `SHOP-FORALL`을 연결사로 다루지 않는 이유
- 테스트: `tests/Shop3.Tests/LibraryLoadingTests.cs` (`TopLevelUnknownDefinition_Throws`, `TopLevelKnownLispDefinition_IgnoredWithWarning`, `LoadFile_UnregisteredFunction_FailsWithNameAndLine`), `tests/Shop3.Tests/Syntax/SExprReaderTests.cs`
- Lisp 원본: `shop3/io/input.lisp` (defdomain/defproblem), `shop3/theorem-prover/theorem-prover.lisp` (`shop-forall`)

## Consequences

- Lisp 원본이 실행하던 임의 Lisp 코드가 C#에서 돌지 않으므로, 도메인 파일에 `defun`이 있으면 같은 이름의 C# 함수를 등록해야 한다(테스트에서는 `tests/Shop3.OracleTests/FixtureFunctions.cs`).
- 미등록 함수·오타 난 `defproblem`이 운영 전에 드러난다. 대신 Lisp 원본에서는 실행 경로에 안 닿아 문제없던 파일이 C#에서는 로드조차 안 될 수 있다.
- 패키지로 기호를 구별하는 도메인은 C#에서 다르게 동작할 수 있다. 이 프로젝트의 도메인은 패키지를 쓰지 않는다.
