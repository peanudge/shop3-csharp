# 빌더 type 계층과 type이 붙은 변수 — 설계 (짧은 판)

- 날짜: 2026-12-11
- 결정: [ADR-026](../../adr/ADR-026-builder-types.md) (APPROVED). 규칙의 기준은 ADR이고, 이 문서는 구현 범위와 구현 중 정한 것만 적는다.

## 의도

C# 빌더에서도 `.lisp` 텍스트처럼 type 계층을 선언하고 변수에 type을 붙인다. 목적은 표현과 일관성, 실수를 일찍 잡는 것이다. 엔진과 성능은 바뀌지 않는다. type 정보는 나중에 task를 정의할 때 후보 값을 고르는 기능의 바탕으로 쓸 예정이라, 빌더에서 읽을 수 있게 남긴다.

## 목표 / 비목표

- 목표: `TypeHierarchy`/`TypeSpec`, `Var(name, type)`, 변수를 묶는 모든 자리에서 type atom을 맨 앞에 넣기, `DomainBuilder.Types`, `ProblemBuilder.Objects`(계층은 객체의 type에서 얻는다. problem은 계층을 등록하지 않는다), 읽기 API, 텍스트와의 일치 테스트, `HybridClassicalExample` 재작성.
- 비목표: 후보 추천 기능, JSON 지원, Grounder 최적화, 사실 인자의 type 검사(`:predicates`), domain과 problem의 계층이 같은지 검사.
- 실패로 볼 것: 같은 내용의 `.lisp` 텍스트와 다른 `Domain`이 나오는 것. type이 조용히 무시되는 자리가 남는 것.

## 접근 방식

- **type 등록**: type을 하나씩 나열(초안) / 변수에서 자동 등록 / 계층 객체를 통째로 등록(채택). 앞의 둘은 problem에만 나오는 하위 type을 놓친다.
- **type 전달**: `Term`/`TaskExpr` 내부 값(채택, 같음은 `Sexpr`만으로) / 이름별 전역 표 / `.Action`에 `types:` 인자. 전역 표는 action마다 다른 type을 막고, `types:` 인자는 변수와 어긋날 수 있다.
- **적용 자리**: action만 / 묶는 자리 전부(채택). action만이면 operator·method head에서 type이 무시되거나 막혀야 한다.

## 사용자가 정한 것

- type 계층은 `TypeHierarchy` 객체 하나로 만들고 통째로 등록한다.
- type이 정의되지 않은 객체는 `Objects`를 부르는 순간 오류다.
- operator·method에서 type이 맞지 않으면 오류가 아니라 적용할 수 없음(backtrack)이다. type이 없는 변수는 지금처럼 아무 값이나 받는다.
- `Term`/`TaskExpr`에 type을 담고, 같음은 `Sexpr`만으로 비교한다.
- 읽기 API를 함께 만든다.
- type 계층은 domain에서 정의하는 고정된 정보다. problem에서 계층을 등록하지 않는다(`ProblemBuilder.Types` 없음). ADR-026을 PR #20 안에서 직접 고쳐 기록한다.

## 구현 중 정한 것 (빌더의 판단)

- `(:random g)` precondition은 `(:random (and (type ?x) … g))`로 감싸 맨 앞에 넣는다. `:first`, `:sort-by`, `:external`처럼 조건 목록을 감싸는 형태는 그 목록 맨 앞에 넣는다. precondition이 비어 있으면 type atom 목록이 precondition이 된다.
- `TypeSpec`은 참조로 비교한다. 이름이 같아도 계층이 다르면 다른 type이다.
- `Objects`의 객체는 변수도 keyword도 아닌 symbol이어야 한다. 숫자와 문자열은 거부한다.
- 읽기 API: `TypeHierarchy.Types`(만든 순서), `TypeSpec.Name`, `TypeSpec.Parent`(없으면 `null`), `TypeHierarchy.SubtypesOf(t)`(하위 type 전부, 만든 순서), `ProblemBuilder.ObjectsOf(t)`(t와 하위 type의 객체, 등록 순서).
- `(:types …)` 항목: 상위 type이 있는 type을 만든 순서대로 `name - parent`로 적고, 상위 type이 없는 type은 그 뒤에 이름만 적는다.
- 공개 타입 `TypeHierarchy`, `TypeSpec`을 `PublicApiTests`의 공개 목록에 더한다.

## 빌더에게 남긴 것

- 내부 필드 이름과 구조, 오류 메시지 문구(대상과 이유를 밝힐 것), 테스트를 나누는 방식.
