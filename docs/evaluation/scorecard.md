# SHOP3 C# 이식 평가표

설계 문서 §10의 평가 기준 세 가지를 마일스톤마다 갱신한다.

- 상태 값: `미구현` / `구현됨`(C# 단위 테스트 통과) / `원본 비교 통과`(oracle fixture 통과)
- 마지막 갱신: M5 (2026-12-03) — 커밋 `9305c3a`, 단위 테스트 302개 통과, 원본 비교 fixture 2/4
- 성능 (M5, `docs/evaluation/benchmark.md`): 위치 16,384개·32단계 계획에서 원본 1.17초, C# 0.14초, 같은 계획 (되돌아가기 있는 `--hard` 기준)

## 1. 원본 기능 충실도

### 기반 (§6.2, §6.4)

| 기능 | 원본 위치 | 상태 | 테스트 |
|---|---|---|---|
| 기호 인터닝, 변수·키워드·기본 작업 구분 | Lisp reader | 구현됨 | `SymbolTests` |
| `eql`/`equal`/`equalp` 의미 | CL | 구현됨 | `ConsTests` |
| 숫자 체계 (단정밀도 실수, 유리수, BigInteger, 승격) | SBCL | 구현됨 | `NumbersTests` |
| 비용 출력 `~,2f` | `io/output.lisp` | 구현됨 | `NumbersTests.FormatCost*` |
| S-식 읽기 (대문자화, 패키지 접두사, quote/backquote/`#'`, 점 쌍, 주석) | Lisp reader | 구현됨 | `SExprReaderTests` |
| `#.` 거부, 위치(파일·줄) 기록 | — (§6.4 결정) | 구현됨 | `SExprReaderTests` |
| SBCL `princ` 형식 출력 | SBCL | 구현됨 | `SExprPrinterTests` |
| Lisp 식 평가기 부분집합 + C# 함수 등록, 로드 시 검증 | §6.4 | 구현됨 | `EvaluatorTests` |

### 5.1 도메인·문제 문법

| 기능 | 원본 위치 | 상태 | 테스트 |
|---|---|---|---|
| `defdomain` 헤더·옵션 (`:unique-method-names` 포함) | `io/input.lisp:680-740` | 구현됨 | `DomainParserTests` |
| `:operator` 4가지 형식, 기본 비용 1.0 | `input.lisp:506-537` | 구현됨 | `DomainParserTests.OperatorForms` |
| `:op` 키워드 형식 | `input.lisp:539-574` | 구현됨 | `DomainParserTests` |
| `:method` 분기·이름·작업망(`:ordered`/`:unordered`/`:immediate`) | `input.lisp:381-473, 633-645` | 구현됨 | `DomainParserTests`, `TaskNetTests` |
| 작업망 안 quote/backquote/`call` 평가 | `input.lisp:400-414` | 구현됨 (해석·검증만, 실행은 Task 12) | `TaskNetTests.EvaluationKinds` |
| 효과: `forall`, `:protection`, 변수 리스트, `fail` | `task-reductions.lisp:214-254` | 미구현 | |
| 공리 `:-` | `input.lisp:89-115, 945-969` | 구현됨 | `DomainParserTests` |
| `:include` | `input.lisp:831-898` | 구현됨 | `LibraryLoadingTests.Include_SplicesItems` |
| `defproblem` 신·구 형식, `make-problem`, problem set | `input.lisp:128-200, 654-668` | 구현됨 | `ProblemParserTests`, `LibraryLoadingTests` |

### 5.2 조건식

| 기능 | 원본 위치 | 상태 | 테스트 |
|---|---|---|---|
| 원자 질의, `and`, `or`, `not`, `imply` | `theorem-prover.lisp:367-641, 833` | 구현됨 (SBCL 결과로 고정) | `TheoremProverTests` |
| 공리 평가 (분기 cut, 여러 정의 합집합) | `theorem-prover.lisp:958-1020` | 구현됨 (중첩 cut의 원본 동작까지 재현) | `TheoremProverTests.Axiom_*` |
| `forall`, `exists` | `:693, :728` | 구현됨 | `TheoremProverFormsTests` |
| `setof`, `bagof` | `:765` | 구현됨 | `TheoremProverFormsTests` |
| `assign`, `assign*`, `call`, `eval`, `enforce` | `:538-614` | 구현됨 | `TheoremProverFormsTests` |
| `:first`, `:sort-by`, `:random` | `:176-182` | 구현됨 (`:random`은 고정 시드, Task 15에서 옵션화) | `TheoremProverFormsTests` |
| `:external` (일반 증명으로 대체) | `:791` | 구현됨 | `TheoremProverFormsTests` |

### 5.3 탐색 옵션

| 기능 | 원본 위치 | 상태 | 테스트 |
|---|---|---|---|
| `:which :first` / `:all` | `search.lisp` | `:first` 원본 비교 통과, `:all`은 Task 15 | `basic.first`, `delivery.first` |
| `:shallowest` / `:all-shallowest` | `search.lisp:371,384` | 미구현 | |
| `:id-first` / `:id-all` | `shop3.lisp:318-360` | 미구현 | |
| `:random` | `decls.lisp:490-597` | 미구현 | |
| `:optimize-cost` (t / 숫자) | `search.lisp:214,462,475`, `shop3.lisp:268` | 미구현 | |
| `:plan-num-limit`, `:depth-cutoff`, `:time-limit`, 취소 | `search.lisp:63-110` | 미구현 | |
| `:tasks`, `:collect-state`, `:explanation`, `:verbose` | `shop3.lisp:93-311` | 미구현 | |

### 5.4 엔진 의미론 (순서 재현)

| 기능 | 원본 위치 | 상태 | 테스트 |
|---|---|---|---|
| `shop-union` 순서 | `unify.lisp:130` 및 호출부 | 구현됨 (증명기 호출부; 플래너 호출부는 Task 12) | `TheoremProverTests` |
| `:mixed` 상태 순서·되돌리기 | `state-utils.lisp:244`, `tagged-state.lisp:139` | 구현됨 (equalp 중복 제거 포함) | `MixedStateTests` |
| 메서드 분기 선택·만족자별 축약·중복 제거 | `task-reductions.lisp:262-372` | 원본 비교 통과 | `PlannerTests`, oracle fixtures |
| `force-immediate-reduction`, `:unordered` 분리 | `search.lisp:407-448` | 구현됨 (리뷰어 차등 실행으로 원본과 일치 확인, fixture는 Task 20) | `PlannerTests` |
| 오퍼레이터 적용 순서, protection | `task-reductions.lisp:68-207`, `protections.lisp` | 오퍼레이터 적용 구현됨 (`forall` 효과 포함), protection은 Task 16 | `PlannerTests` |
| `!!inop` 제거, 계획 비용 합 | `task-reductions.lisp:481` | 원본 비교 통과 | `PlannerTests`, oracle fixtures |

### 5.5 계획 트리

| 기능 | 원본 위치 | 상태 | 테스트 |
|---|---|---|---|
| 계획 트리 (숲, 기본·복합 노드) | `planning-tree/` | 미구현 | |

### 알려진 차이 (원본과 결과가 다를 수 있는 곳)

| 차이 | 영향 | 처리 |
|---|---|---|
| 식 안의 값 없는 변수(`?x`)를 원본은 오류로, C#은 변수 자체로 평가 | 원본에서 계획이 나오는 도메인은 결과 같음. 잘못된 도메인만 C#에서 계속 진행 | 최종 리뷰에서 결정 |
| 패키지를 붙여 쓴 `shop3:shop-forall`은 원본에서 forall 구문, C#은 일반 사실 | 사용자 도메인에서 거의 쓰지 않음. 붙이지 않은 `shop-forall`은 원본과 같음 | 최종 리뷰에서 ADR 여부 결정 |
| 문자 비교 `equalp`가 대소문자 구분 (`#\a` ≠ `#\A`) | 문자 리터럴을 쓰는 도메인만 해당 | 최종 리뷰에서 수정 |
| 도메인에 직접 쓴 `(!!inop)`을 원본은 계획에 남기고 C#은 제거 | 직접 쓰는 도메인만 해당 | 최종 리뷰에서 수정 또는 ADR |
| 파일의 모르는 최상위 구문을 경고만 하고 무시 (오타 난 `defproblem` 포함) | 오타 시 앞 문제를 풀 수 있음 | 최종 리뷰에서 `def*` 오타 거부 검토 |

## 2. 결과 동일성

원본 비교 fixture: **2 / 4** (`delivery.all`, `delivery.optimize`는 Task 15 탐색 옵션 대기)

추가 확인 (fixture 외): 원본 예제 13개 문제의 첫 계획이 원본과 글자 단위로 같음 — ordering p1–p3, unbound p1, optimize-example 6개, depots pfile01–03 (211/409/625단계). C# CLI와 `plan.sh` 출력 비교(`scripts/compare-cli.sh`)는 delivery, basic-example에서 MATCH.

| 실패 fixture | 원인 | ADR |
|---|---|---|
| — | — | — |

## 3. C# 표현력 (§10.3)

| 기준 | 상태 |
|---|---|
| 텍스트 문법 모든 구성 요소에 대응하는 빌더 함수 | 미구현 (Task 18) |
| C# 도메인이 같은 `.lisp` 도메인과 똑같은 계획을 냄 | 미구현 (Task 18) |
| 전제조건·비용에 C# 람다 | 미구현 (Task 18) |
| 변수 이름 오타가 컴파일 오류 | 미구현 (Task 18) |
| 실험실 로봇 도메인을 C#으로 읽기 쉽게 작성 | 미구현 (Task 19) |
