# ADR-001: Lisp 원본의 실행 결과를 정답으로 사용 — APPROVED

- 날짜: 2026-12-03

## Context

SHOP3를 C#으로 재구현해 사내 .NET 시스템에 넣는다. 팀은 Lisp에 익숙하지 않아서, Lisp 원본 코드를 읽는 것만으로는 C# 구현이 올바르게 동작하는지 판단하기 어렵다.
Lisp 원본은 이 저장소에서 빌드되고 자체 테스트 3개 스위트(2,153개 검사)를 모두 통과한다(`../docs/lisp-reference-setup.md`).
그래서 "올바른 동작"을 코드를 읽어서 해석하지 않고, Lisp 원본을 **실제로 실행한 결과**로 정한다.

## Constraint

- 계획(plan) 생성 동작의 정답은 Lisp 원본을 실행한 결과로 정한다. C# 결과가 Lisp 원본과 다르면 C# 쪽을 버그로 보고 고친다.
- Lisp 원본과 다르게 동작하도록 의도적으로 바꿀 때는 먼저 그 차이를 ADR로 남긴다. ADR이 없는 차이는 버그다.
- C#의 계획 생성 테스트는 기대값을 Lisp 원본의 실행 결과에서 가져온다. 같은 도메인·문제를 `defdomain`/`defproblem`/`find-plans`로 쓴 `.lisp` 파일을 `../scripts/lisp/run.sh`로 실행해 기대값을 얻고, 그 `.lisp` 파일을 C# 테스트 옆에 저장된 정답 결과로 함께 커밋한다.
- 비교 항목은 **계획 목록(오퍼레이터와 인자, 순서)**과 **계획 비용**이다. `Expansions`/`Inferences` 횟수는 탐색 경로를 진단하는 참고값으로만 쓰고, 일치를 요구하지 않는다.
- `shop3/`(Lisp 원본)와 `jenkins/`의 코드는 수정하지 않는다. Lisp 원본 실행에 필요한 것은 `../scripts/lisp/`에 추가한다.

## Code references

- `../scripts/lisp/run.sh` — Lisp 원본으로 `.lisp` 파일을 실행해 기대값을 얻는 진입점
- `../scripts/lisp/setup.sh`, `../scripts/lisp/test.sh` — Lisp 원본 환경 구성과 테스트
- `../docs/lisp-reference-setup.md` — 환경 구성 방법과 출력 형식
- `shop3/examples/toy/basic-example.lisp`, `shop3/examples/toy/optimize-example.lisp` — 저장된 정답 결과로 쓸 `.lisp` 파일 작성 예시

## Consequences

- C# 개발자가 Lisp 코드를 읽지 않아도 동작이 맞는지 확인할 수 있다.
- 기대값을 만들려면 SBCL 환경이 필요하다(`../scripts/lisp/setup.sh`). 다만 기대값은 저장된 정답 결과로 커밋되므로 C# 테스트를 돌릴 때는 필요 없다.
- .NET API의 모양(클래스 구조, 메서드 이름 등)은 이 ADR의 제약을 받지 않는다. 계획 결과만 Lisp 원본과 같으면 된다.
- Lisp 원본에도 버그가 있을 수 있다. Lisp 원본의 버그를 고치는 것도 "의도적인 차이"이므로 ADR을 남긴다.
