# SHOP3 C# 버전 평가표

설계 문서 §10의 평가 기준 세 가지를 마일스톤마다 갱신한다.

- 상태 값: `미구현` / `구현됨`(C# 단위 테스트 통과) / `Lisp 원본 비교 통과`(저장된 정답 결과와 일치)
- 마지막 갱신: 최종 리뷰 수정 (2026-12-04) — 단위 테스트 502개, Lisp 원본 비교(저장된 정답 결과) 333/333, 시나리오 15개 통과
- 성능 (M8 재측정, `docs/evaluation/benchmark.md`): 위치 16,384개·32단계 계획에서 Lisp 원본 1.19초, C# 0.14초, 같은 계획 (되돌아가기 있는 `--hard` 기준)
- 성능 (큰 탐색, Lisp 원본 예제, 2026-12-04 재측정): Release에서 C#은 Lisp 원본의 0.7–1.4배 시간 (blocks p300은 C#이 빠름). 예전 "약 3배 느림"은 Debug 빌드 값이었다 — 아래 §2 표, `docs/evaluation/benchmark.md`

## 1. Lisp 원본 기능 충실도

### 기반 (§6.2, §6.4)

| 기능 | Lisp 원본 위치 | 상태 | 테스트 |
|---|---|---|---|
| 기호 인터닝, 변수·키워드·기본 작업 구분 | Lisp reader | 구현됨 | `SymbolTests` |
| `eql`/`equal`/`equalp` 의미 | CL | 구현됨 | `ConsTests` |
| 숫자 체계 (단정밀도 실수, 유리수, BigInteger, 승격) | SBCL | 구현됨 | `NumbersTests` |
| 비용 출력 `~,2f` | `io/output.lisp` | 구현됨 | `NumbersTests.FormatCost*` |
| SymbolicExpr 읽기 (대문자화, 패키지 접두사, quote/backquote/`#'`, 점 쌍, 주석) | Lisp reader | 구현됨 | `SExprReaderTests` |
| `#.` 거부, 위치(파일·줄) 기록 | — (§6.4 결정) | 구현됨 | `SExprReaderTests` |
| SBCL `princ` 형식 출력 | SBCL | 구현됨 | `SExprPrinterTests` |
| Lisp 식 평가기 부분집합 + C# 함수 등록, 로드 시 검증 | §6.4 | 구현됨 | `EvaluatorTests` |

### 5.1 도메인·문제 문법

| 기능 | Lisp 원본 위치 | 상태 | 테스트 |
|---|---|---|---|
| `defdomain` 헤더·옵션 (`:unique-method-names` 포함) | `io/input.lisp:680-740` | 구현됨 | `DomainParserTests` |
| `:operator` 4가지 형식, 기본 비용 1.0 | `input.lisp:506-537` | 구현됨 | `DomainParserTests.OperatorForms` |
| `:op` 키워드 형식 | `input.lisp:539-574` | 구현됨 | `DomainParserTests` |
| `:method` 분기·이름·작업망(`:ordered`/`:unordered`/`:immediate`) | `input.lisp:381-473, 633-645` | 구현됨 | `DomainParserTests`, `TaskNetTests` |
| 작업망 안 quote/backquote/`call` 평가 | `input.lisp:400-414` | 구현됨 | `TaskNetTests.EvaluationKinds` |
| 효과: `forall`, `:protection`, 변수 리스트, `fail`, `nil` 원소 | `task-reductions.lisp:214-254` | Lisp 원본 비교 통과 | `OperatorApplicationTests`, `examples/effects`, `examples/nil-effects` |
| 공리 `:-` | `input.lisp:89-115, 945-969` | 구현됨 | `DomainParserTests` |
| `:include` | `input.lisp:831-898` | 구현됨 | `LibraryLoadingTests.Include_SplicesItems` |
| `defproblem` 신·구 형식, `make-problem`, problem set | `input.lisp:128-200, 654-668` | 구현됨 | `ProblemParserTests`, `LibraryLoadingTests` |

### 5.2 조건식

| 기능 | Lisp 원본 위치 | 상태 | 테스트 |
|---|---|---|---|
| 원자 질의, `and`, `or`, `not`, `imply` | `theorem-prover.lisp:367-641, 833` | Lisp 원본 비교 통과 | `TheoremProverTests`, `connectives` |
| 공리 평가 (분기 cut, 여러 정의 합집합) | `theorem-prover.lisp:958-1020` | 구현됨 (중첩 cut의 Lisp 원본 동작까지 재현) | `TheoremProverTests.Axiom_*` |
| `forall`, `exists` (`:first` 범위 포함) | `:693, :728` | Lisp 원본 비교 통과 | `TheoremProverFormsTests`, `connectives` |
| `setof`, `bagof` | `:765` | Lisp 원본 비교 통과 | `TheoremProverFormsTests`, `connectives` |
| `assign`, `assign*`, `call`, `eval`, `enforce` | `:538-614` | Lisp 원본 비교 통과 (`assign*`, `enforce` 성공 경우) / 구현됨 | `TheoremProverFormsTests`, `examples/test-assign-star`, `connectives` |
| `:first`, `:sort-by`, `:random` | `:176-182` | Lisp 원본 비교 통과 (`:sort-by`) / 구현됨 (`:random`은 `RandomSeed`) | `TheoremProverFormsTests`, `toy/sort` |
| `:external` (일반 증명으로 대체) | `:791` | Lisp 원본 비교 통과 (외부 질의 훅 없는 Lisp 원본과 같음) | `TheoremProverFormsTests`, `connectives` |

### 5.3 탐색 옵션

| 기능 | Lisp 원본 위치 | 상태 | 테스트 |
|---|---|---|---|
| `:which :first` / `:all` | `search.lisp` | Lisp 원본 비교 통과 | 저장된 정답 결과 다수 |
| `:shallowest` / `:all-shallowest` | `search.lisp:371,384` | Lisp 원본 비교 통과 | `toy/optimize` |
| `:id-first` / `:id-all` | `shop3.lisp:318-360` | Lisp 원본 비교 통과 (반복 사이 상태 유지까지 재현 — ADR-005) | `delivery.idfirst`, `toy/optimize`, `toy/ordering` |
| `:random` | `decls.lisp:490-597` | 구현됨 (Lisp 원본 난수와는 비교 불가, 같은 시드 같은 결과 — ADR-003) | `SearchModesTests` |
| `:optimize-cost` (t / 숫자) | `search.lisp:214,462,475`, `shop3.lisp:268` | Lisp 원본 비교 통과 (`:all`과 함께 쓸 때 마지막 계획만 남는 Lisp 원본 동작 포함) | `toy/optimize` 12개 호출 전부 |
| `:plan-num-limit`, `:depth-cutoff`, `:time-limit`, 취소 | `search.lisp:63-110` | 구현됨 (시간 제한·취소는 증명 도중에도 확인) | `SearchModesTests` |
| `:tasks`, `:collect-state`, `:explanation`, `:verbose` | `shop3.lisp:93-311` | `:explanation` Lisp 원본 비교 통과, `:collect-state`·`:tasks` 구현됨, `:verbose` 출력 미구현 | `PlanTreeTests`, `SearchModesTests` |

### 5.4 엔진 의미론 (순서 재현)

| 기능 | Lisp 원본 위치 | 상태 | 테스트 |
|---|---|---|---|
| `shop-union` 순서 | `unify.lisp:130` 및 호출부 | Lisp 원본 비교 통과 | `TheoremProverTests`, 저장된 정답 결과 |
| `:mixed` 상태 순서·되돌리기 | `state-utils.lisp:244`, `tagged-state.lisp:139` | Lisp 원본 비교 통과 (equalp 중복 제거, `nil` 원소 포함) | `MixedStateTests`, 저장된 정답 결과 |
| 메서드 분기 선택·만족자별 축약·중복 제거 | `task-reductions.lisp:262-372` | Lisp 원본 비교 통과 | `PlannerTests`, 저장된 정답 결과 |
| `force-immediate-reduction`, `:unordered` 분리 | `search.lisp:407-448` | Lisp 원본 비교 통과 | `toy/ordering`, `umt`, `examples/user-inop` |
| 오퍼레이터 적용 순서, protection | `task-reductions.lisp:68-207`, `protections.lisp` | Lisp 원본 비교 통과 | `examples/protection-test`, `OperatorApplicationTests` |
| `!!inop` 제거, 계획 비용 합 | `task-reductions.lisp:481` | Lisp 원본 비교 통과 | `PlannerTests`, 저장된 정답 결과 |

### 5.5 계획 트리

| 기능 | Lisp 원본 위치 | 상태 | 테스트 |
|---|---|---|---|
| 계획 트리 (숲, 기본·복합 노드) | `planning-tree/` | Lisp 원본 비교 통과 (자동 생성 이름은 번호만 정규화) | `PlanTreeTests`, `examples/test-plan-tree`, `toy/tree-quirks` |

### 알려진 차이 (Lisp 원본과 결과가 다를 수 있는 곳)

| 차이 | 영향 | 처리 |
|---|---|---|
| ~~식 안의 값 없는 변수(`?x`)를 C#은 변수 자체로 평가~~ | — | **해결** (최종 수정): Lisp 원본처럼 `unbound variable` 오류 (`EvaluatorTests.UnboundVariable_Throws`, `PlannerTests.UnboundVariableInLispExpression_Throws`) |
| 패키지를 붙여 쓴 `shop3:shop-forall`은 Lisp 원본에서 forall 구문, C#은 일반 사실 | 사용자 도메인에서 거의 쓰지 않음. 붙이지 않은 `shop-forall`은 Lisp 원본과 같음 | **해결**: 의도적 차이로 기록 — [ADR-002](../adr/ADR-002-lisp-text-front-end-differences.md) 1번 (PROPOSED) |
| ~~문자 비교 `equalp`가 대소문자 구분~~ | — | **해결** (최종 수정): `char-equal`처럼 대소문자 무시 (`ConsTests.EqualP_CharsCaseInsensitive`) |
| 파일의 모르는 최상위 구문을 경고만 하고 무시 (오타 난 `defproblem` 포함) | — | **해결** (최종 수정): 알 수 없는 `DEF*`/`MAKE-*`는 Lisp 원본처럼 오류(위치 포함). CL·SHOP3 정의(`defun` 등)와 `find-plans` 등은 경고 후 무시 — [ADR-002](../adr/ADR-002-lisp-text-front-end-differences.md) 6번 |

의도적 차이와 일부러 재현한 Lisp 원본 특이 동작은 ADR로 기록했다(모두 PROPOSED, 사용자 승인 대기): 텍스트 입력 [ADR-002](../adr/ADR-002-lisp-text-front-end-differences.md), 탐색 옵션(wall-clock 시간 제한, `:random` 시드, `:state-type`, `:verbose`) [ADR-003](../adr/ADR-003-search-option-differences.md), CLI 트리 한 줄 [ADR-004](../adr/ADR-004-cli-tree-one-line.md), `:id-first` 재현 [ADR-005](../adr/ADR-005-id-first-reproduced.md), 공유 바인딩 셀(MUT → 계획 없음)·중첩 cut·`:all`+`:optimize-cost` 재현 [ADR-006](../adr/ADR-006-reproduced-lisp-quirks.md), 동시 호출 계약 [ADR-007](../adr/ADR-007-library-thread-safety.md).

## 2. 결과 동일성

Lisp 원본 비교(저장된 정답 결과): **333 / 333** (toy 예제, 시작 가이드 배달 예제, Lisp 원본 examples 7개, umt 테스트 도메인, M8에서 추가: Lisp 원본 예제 logistic·depots·blocks·UMT2, Lisp 원본 테스트 파일 `tests/` 묶음, 최종 수정에서 추가: 조건식 연결사 `connectives` 3개)

logistic 15번 문제(10번째 계획 설정)는 Lisp 원본 저장소 `shop3/buildapp/test.sh`의 136단계 정답과 같다.

### 옮기지 않은 Lisp 원본 테스트

| 묶음 | 이유 |
|---|---|
| ESS(explicit-stack search) 변형, `search-tests`의 스택 경우 | C# 버전이 옮긴 범위는 기본 재귀 탐색 |
| PDDL 관련 테스트 | C# 버전 범위 밖 |
| `:which :random` | Lisp 원본 난수와 비교 불가 (같은 시드 같은 결과만 확인) |
| `singleton-tests` 등 계획을 만들지 않는 입출력 테스트 | 계획 비교 대상 아님 |
| `plan-tree-tests`의 인라인 도메인 경우 | logistic-15 트리 경우와 `examples/test-plan-tree`로 대체 |

Lisp 원본이 오류를 내는 경우(sort p4의 바인딩 없는 `PREFERRED`, 인자 개수 불일치, `:plan-tree`의 빈 계획)는 C# 단위 테스트에서 같은 오류를 내는지 확인한다.

### 큰 탐색의 실행 시간 (계획은 같음)

| 문제 | Lisp 원본 (SBCL, `plan.sh`) | C# Release CLI | C# Debug (테스트 실행 중) |
|---|---|---|---|
| blocks p300 | 6.9초 | 4.8초 | 약 18초 |
| depots pfile18 | 4.2초 | 5.0초 | 약 13초 |
| logistic 60 (`log-ran-60-1`) | 1.3초 | 1.8초 | 약 3초 |

측정: 문제 하나만 남긴 `.lisp`를 `plan.sh`와 Release CLI로 5회씩 실행한 wall time(기동·로드 포함, Apple M2 Pro). 방법과 고정 비용은 `docs/evaluation/benchmark.md` "큰 탐색".
Release에서는 C#이 Lisp 원본의 0.7–1.4배 시간이다. 이전 판의 "Lisp 원본이 약 3배 빠름"은 테스트 프로젝트가 쓰는 Debug 빌드로 잰 값이라 틀렸다(Debug는 Release보다 약 3.5–4배 느림). 목표(30단계, 1분 이내)에는 영향 없음.
Lisp 원본 비교 테스트 전체는 Release로 약 1분 15초 걸린다. 개발 중에는 저장된 정답 결과 중 큰 것을 빼고 돌린다(`dotnet test --filter "Category!=OracleLarge"`, `../docs/getting-started/README.md`).

추가 확인 (저장된 정답 결과 외): Lisp 원본 예제 13개 문제의 첫 계획이 Lisp 원본과 글자 단위로 같음 — ordering p1–p3, unbound p1, optimize-example 6개, depots pfile01–03 (211/409/625단계). C# CLI와 `plan.sh` 출력 비교(`scripts/compare-cli.sh`)는 delivery, basic-example에서 MATCH.

| 실패한 비교 | 원인 | ADR |
|---|---|---|
| — | — | — |

## 3. C# 표현력 (§10.3)

| 기준 | 상태 | 근거 |
|---|---|---|
| 텍스트 문법 모든 구성 요소에 대응하는 빌더 함수 | 충족 (일부 예외, 아래 표) | `src/Shop3/Building/Dsl.cs` |
| C# 도메인이 같은 `.lisp` 도메인과 똑같은 계획을 냄 | Lisp 원본 비교 통과 | `BuilderTests`의 저장된 정답 결과 26개 경우, `lab-robot` 쌍둥이 7개 경우 |
| 전제조건·비용에 C# 람다 | 충족 | `Test(...)`, `Fn(...)`; 이름은 대문자 문자열로 전달 |
| 변수 이름 오타가 컴파일 오류 | 충족 | 변수가 C# 지역 변수 (아래 예) |
| 실험실 로봇 도메인을 C#으로 읽기 쉽게 작성 | 충족 | `tests/Shop3.Scenarios/Domains/LabRobotDomain.cs`, 시나리오 15개 |

```csharp
var robot = Var("robot");
.Operator(Task("!pick", robot, plate),
    pre: And(Fact("hand-empty", robto), ...))   // CS0103: 'robto' 이름이 없음 → 컴파일 오류
```
텍스트 문법에서는 `?robto`가 조용히 새 변수가 되어 아무 로봇이나 맞는다.

### 텍스트 문법 ↔ 빌더 대응표

| 텍스트 | 빌더 |
|---|---|
| `(defdomain name (...))`, 옵션 | `new DomainBuilder("name") ... .Build()`, `.Option(":unique-method-names", "t")` |
| `(:operator head pre del add [cost])`, `:op` | `.Operator(Task("!op", ...), pre:, delete:, add:, cost:)` |
| `?var`, `?_` | `Var("name")`, `AnonVar()` |
| 기호·숫자·문자열·리스트 | C# `string`→기호, `int`/`long`→정수, `1f`→`1.0`(단정밀도), `1.0`→`1.0d0`, `Str("..")`, `List(..)`, `Nil` |
| `(:method head label pre net ...)`, `(:method id head ...)` | `.Method(Task(..), Branch("label", pre, subtasks...))`, `.Method("id", head, ...)` |
| `:ordered` / `:unordered` / `:immediate` | `Ordered(..)`, `Unordered(..)`, `Immediate(task)` |
| 작업망 `call` / quote | `Computed(..)` / 인자는 원래 데이터, `Quote(..)` |
| 효과 원자, `forall`, `:protection`, 변수 효과 목록 | `add: [Fact(..)]`, `ForallEffect(..)`, `Protect(..)`, `add: g` |
| 공리 `(:- head label body ...)` | `.Axiom(Fact(..), AxiomBranch("label", body))` |
| `defproblem`, `make-problem` | `new ProblemBuilder("name", "domain").Facts(..).Tasks(..).Build()` |
| `and`/`or`/`not`/`imply` | `And`, `Or`, `Not`, `Imply`, `Always` |
| `forall`/`exists`, `setof`/`bagof` | `Forall`, `Exists`, `SetOf`, `BagOf` |
| `assign`/`assign*`, `call`, `eval`, `enforce` | `Assign`, `AssignStar`, `Call` / `Test(lambda, ..)`, `Eval`, `Enforce` |
| `:first`, `:sort-by`, `:random`, `:external` | `First`, `SortBy(key, cond, descending)` / `SortBy(key, Function((long a, long b) => a < b), cond)`, `PickRandom`, `External` |
| 식 (비용, assign) | `Add/Sub/Mul/Div`, `Invoke("fn", ..)`, `Fn(lambda, ..)`, `Function("name")` |
| Lisp 함수 (`defun`) | `.Function("name", delegate)`, `lib.Functions.Register(..)` |

빌더 함수가 없는 것 (실험실 도메인 작성에는 불필요): 작업망 backquote/unquote(`Computed`나 `LispExpr`로 대체), 효과의 `fail` 토큰(`new Effect(..)`), `:include`(C# 메서드로 조합), `def-problem-set`(C# 리스트), 그 밖의 식은 `LispCond`/`LispExpr`(빌드 시 검증).

### 도메인 작성 시 주의 (예제에서 얻은 교훈)

- 요청들을 아무 순서로나 처리하게 두면, 불가능한 요청이 하나만 있어도 "계획 없음"까지 순서 조합 전체를 탐색한다(요청 9건에서 1분 초과, Lisp 원본도 같음). 예제는 `First(...)`로 지금 가능한 요청을 하나씩 고르고, 남은 요청이 있으면 완료로 보지 않는 조건을 둔다. 안전한 조건 4가지는 `LabRobotDomain.cs` 주석에 있다.
- 플래너는 실패 이유를 설명하지 못한다. 예제의 `FindBlockedRequests`처럼 C#에서 막힌 이유를 따로 확인한다.
- 기호는 대문자 문자열로 람다에 들어온다(`"R1"`). C# `2.5`는 Lisp `2.5d0`이므로 `.lisp`의 `2.5`와 맞추려면 `2.5f`.

### 텍스트 입력 변환 외의 차이 (의도)

| 차이 | 이유 |
|---|---|
| CLI `--tree`는 한 줄 출력 (Lisp 원본은 pprint 여러 줄) | 내용은 같음. pprint 배치 재현은 비용 대비 가치 낮음 ([ADR-004](../adr/ADR-004-cli-tree-one-line.md)) |
| Explicit-stack search(`--ess`)의 의존성 기록은 옮기지 않음 | C# 버전이 옮긴 범위는 기본 재귀 탐색. 기본 탐색에서는 Lisp 원본도 기록하지 않음 |
