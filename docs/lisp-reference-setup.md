# Lisp 원본 환경 구성

C# 재구현이 정답으로 삼는 **Lisp 원본**(upstream Common Lisp SHOP3)을 이 저장소에서 빌드·실행하는 방법과,
그 과정에서 확인한 사항을 기록한다. (최초 구성: 2026-12-03, macOS / Apple Silicon)

## 빠른 시작

```bash
scripts/lisp/setup.sh                                    # 1회: 도구 설치 + submodule + VAL 빌드
scripts/lisp/run.sh shop3/examples/toy/basic-example.lisp  # 도메인/문제 파일 실행
scripts/lisp/test.sh                                     # Lisp 원본의 테스트 스위트 (10분 이상)
scripts/lisp/test.sh test-shop-unifier.lisp              # 스위트 하나만
```

| 스크립트 | 하는 일 |
|---|---|
| `scripts/lisp/setup.sh` | Homebrew로 `sbcl`, `bison`, `flex`, `bash` 설치 → `jenkins/ext/*` submodule 초기화 → VAL 계획 검증기 빌드. 재실행해도 안전 |
| `scripts/lisp/plan.sh` | CLI. 파일들을 로드하고 마지막 문제의 첫 계획을 Lisp 원본의 CLI(`shop`/`ess-shop`)와 같은 형식으로 출력. 사용법: [Getting Started](getting-started/README.md) |
| `scripts/lisp/run.sh` | SBCL에 `shop3` 시스템을 로드하고 `shop-user` 패키지에서 주어진 `.lisp` 파일을 차례로 `load`. 컴파일러 노트(`;` 줄)는 걸러냄 |
| `scripts/lisp/test.sh` | `jenkins/run-tests.sh sbcl`을 bash 5로 실행. 로그는 `jenkins/tmp/results/sbcl.text` |

## 구성 요소

- **SBCL** (Steel Bank Common Lisp) 2.6.11 — Lisp 컴파일러/런타임. `brew install sbcl`.
- **ASDF** — Lisp 빌드 시스템(SBCL에 내장). `shop3/shop3.asd`가 시스템 정의.
  `CL_SOURCE_REGISTRY`로 `shop3/`와 `jenkins/ext/` 아래 의존 라이브러리를 찾게 한다(Quicklisp 불필요).
- **의존 라이브러리** — `jenkins/ext/` 아래 git submodule 17개 (alexandria, iterate, fiveam, pddl-tools, lparallel 등).
- **VAL** — PDDL 계획 검증기(C++). 테스트 스위트가 `validate` 실행 파일을 PATH에서 요구한다.
- **컴파일 산출물(fasl)** — `jenkins/tmp/fasls/`에 생긴다(gitignore 대상).

## 환경 함정 (스크립트가 처리함)

스크립트를 고치거나 다른 머신에서 문제가 생기면 여기부터 확인한다.

1. **VAL 빌드: `bison`이 Xcode를 요구** — 시스템 `bison`은 Xcode 전체 설치용 shim이라 CommandLineTools만 있으면 실패한다.
   → Homebrew `bison`/`flex`를 PATH 앞에 둔다.
2. **VAL 빌드: `'string' file not found`** — 이 맥의 CommandLineTools clang++가 libc++ 헤더를 기본 경로에서 못 찾는다.
   → `-nostdinc++ -isystem $SDK/usr/include/c++/v1 -isysroot $SDK`로 명시. `setup.sh`가 헤더가 컴파일되는 SDK를 자동 선택한다.
3. **`run-tests.sh`: `declare: -A: invalid option`** — 연관 배열(`declare -A`)은 bash 4+ 기능인데 macOS `/bin/bash`는 3.2.
   → Homebrew bash로 실행.
4. **메인 테스트 스위트는 매우 느림** — `test-shop3.lisp`는 10분 이상. 에이전트 도구의 기본 타임아웃을 넘으므로 백그라운드로 돌린다.

## 검증 결과 (2026-12-03)

| 항목 | 결과 |
|---|---|
| SHOP3 컴파일 (`build-shop3.lisp`) | 성공 ("SHOP3 build successful.") |
| `test-shop-unifier.lisp` | 36/36 통과 |
| `test-shop3-satellite.lisp` | 80/80 통과 |
| `test-shop3.lisp` (메인) | 2037/2037 통과 (10분 이상 소요) |
| `examples/toy/basic-example.lisp` | 계획 `((!DROP BANJO) (!PICKUP KIWI))` 생성 |
| `examples/toy/optimize-example.lisp` | `:which`/`:optimize-cost` 조합별로 비용 최적 계획 생성 |

### 예제 출력 형태 (C# 결과 비교 시 참고)

```
Problem #<PROBLEM PROBLEM1> with :WHICH = :FIRST, :VERBOSE = :PLANS
Totals: Plans Mincost Maxcost Expansions Inferences  CPU time  Real time
           1     2.0     2.0          4          2     0.039      0.039
Plans:
(((!DROP BANJO) (!PICKUP KIWI)))
```

- `Plans`: 찾은 계획 수, `Mincost`/`Maxcost`: 계획 비용(오퍼레이터 비용 기본값 1.0)
- `Expansions`: 작업 분해 횟수, `Inferences`: 정리 증명기 추론 횟수 — 탐색 경로가 Lisp 원본과 같은지 확인하는 지표로 쓸 수 있다.
- 기호는 Lisp 관례대로 대문자로 출력된다.
