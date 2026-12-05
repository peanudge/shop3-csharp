# ADR-004: CLI `--tree`는 계획 트리를 한 줄로 출력 — PROPOSED

- 날짜: 2026-12-04

## Context

`../scripts/lisp/plan.sh --tree`는 계획 트리를 SBCL `pprint`로 여러 줄에 걸쳐 출력한다. 줄 바꿈 위치와 들여쓰기는 SBCL pretty printer의 규칙(머리 기호별 스타일, 줄 너비)에 따른다.
C# CLI(`Shop3.Cli plan --tree`)는 같은 트리를 한 줄로 출력한다. 트리 내용은 저장된 정답 결과의 `TREE` 줄(SBCL `*print-pretty* nil`)로 Lisp 원본과 비교하므로, 차이는 배치뿐이다.

## Constraint

- CLI `--tree`는 첫 계획의 트리를 `SExprPrinter.Prin1(tree, gensymPrefix: true)`로 한 줄에 출력한다(키워드는 `:`, 이름 없는 기호는 `#:`). SBCL pprint 배치를 재현하지 않는다.
- 트리 내용의 Lisp 원본 비교는 CLI 출력이 아니라 저장된 정답 결과의 `TREE` 줄로 한다(`PlanFormatter.FormatOracle`).
- `scripts/compare-cli.sh`는 `=====` 사이 계획 블록만 비교한다. 트리 출력을 비교 대상에 넣지 않는다.

## Code references

- `src/Shop3.Cli/Program.cs:61-64` — 한 줄 출력과 그 이유
- `src/Shop3/Planning/PlanFormatter.cs` — 저장된 정답 결과의 `TREE` 줄 (비교 기준)
- `scripts/compare-cli.sh` — 계획 블록만 비교
- Lisp 원본: `../scripts/lisp/plan.lisp` (pprint 호출)

## Consequences

- 사람이 CLI 트리 출력을 읽기는 Lisp 원본보다 불편하다. 대신 pprint 배치 규칙을 옮기는 비용이 들지 않는다.
- 트리 의미 차이는 저장된 정답 결과가 잡으므로 이 결정으로 검증이 약해지지 않는다.
