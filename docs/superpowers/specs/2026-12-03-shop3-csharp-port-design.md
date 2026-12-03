# SHOP3 C# 이식 설계

- 날짜: 2026-12-03
- 상태: 승인됨 (2026-12-03). 같은 날 사용자 요청으로 C# 빌더 API를 범위에 추가하고 평가 기준(§10)을 넣음
- 관련: [ADR-001](../../adr/ADR-001-lisp-shop3-as-oracle.md), [Getting Started](../../getting-started/README.md)

## 1. 의도와 이유

사내 .NET 10 시스템에서 **실험실 로봇이 물건(labware)을 잡고 옮기는 동작 계획**을 만들기 위해 SHOP3 HTN 플래너를 C#으로 재구현한다.

- 도메인(메서드·오퍼레이터)은 **개발자가 작성해서 제공**한다. 시스템은 실행 때마다 현재 실험실 상태와 작업을 넘기고 계획을 받는다.
- 로봇 실행 중 실패하면 **시스템이 멈추고 사람이 처리**한다. 실행 중 계획 수정(plan repair)은 필요 없다.
- 사용자 지시: **SHOP3 기능을 최대한 그대로 모방**하는 데 집중한다.
- 정답 기준: 원본 Lisp SHOP3 실행 결과 (ADR-001). 같은 도메인·문제에 대해 **계획 목록(행동·인자·순서)과 비용**이 원본과 같아야 한다.

## 2. 목표 / 비목표 / 실패 조건

**목표**
- 원본의 classic 플래너(`find-plans`)와 그 도메인 언어를 C#으로 재현한다(§5 기능 범위).
- 도메인은 원본과 **같은 텍스트 문법**(`defdomain`/`defproblem`)으로 읽는다. 같은 `.lisp` 파일을 원본과 C#에 모두 넣을 수 있어야 한다.
- 원본 예제·테스트에서 가져온 fixture로 원본과 결과가 같음을 자동 검증한다.
- 사내 시스템이 쓰기 좋은 .NET 라이브러리 API를 제공한다.
- **C# 코드로 도메인(오퍼레이터·메서드·공리)과 문제를 표현력 있게 정의**할 수 있다(방식 B, §6.7). C#으로 작성한 문제·오퍼레이터·메서드로 계획을 돌려 기대한 해가 나오는지 검증하는 테스트 구조를 갖춘다.

**비목표 (이번 범위 아님, 나중에 추가 가능)**
- 계획 수정(plan repair), 명시적 스택 탐색(`find-plans-stack`), analogical replay, minimal subtree
- PDDL 도메인 변환, HDDL 출력, 계획 그래프 시각화
- 대화형 탐색(`:hand-steer`, `:leashed`), Lisp 전용 옵션(`:gc`, `:pp`)
- 임의의 Common Lisp 실행. 도메인 안의 Lisp 식은 §6.4의 부분집합만 지원한다.

**실패 조건 (기능이 돌아가도 실패로 본다)**
- 같은 입력에 원본과 다른 계획이 먼저 나온다. 사내 개발자가 원본으로 검증한 도메인이 C#에서 다르게 동작하면 이식의 의미가 없다.
- 원본과의 차이가 ADR 없이 생긴다 (ADR-001).

## 3. 제약

- 런타임: **.NET 10**, C# 최신 버전.
- 원본 코드(`shop3/`, `jenkins/`)는 수정하지 않는다.
- 원본 실행 결과와 비교할 때 `Expansions`/`Inferences` 횟수는 일치를 요구하지 않는다 (ADR-001).
- 원본은 상태 표현(state type)에 따라 먼저 찾는 계획이 달라진다. 기준은 원본 기본값인 `:mixed`다.
- **문제 규모 (사용자 제공)**: 물건이 올라갈 수 있는 위치 약 16×8×2×8×8 = **16,384개**, 소모품은 모든 위치에 꽉 차 있다고 가정 → 상태 사실 수만 개. 계획은 최대 **30단계**. 응답은 **1분 이내**면 된다.
- **성능 방침 (사용자 결정)**: 1차는 **원본 구조 그대로, 원본 속도 수준**을 목표로 한다. 최적화는 측정 후 별도 작업으로 하며, 결과 순서를 바꾸지 않는 범위에서만 한다.
  - 우려: `:mixed` 상태는 술어별 리스트라, 술어 하나에 사실 1만 개 이상이 몰리면 변수가 있는 질의마다 선형 탐색이 된다. 그래서 위 규모의 **합성 벤치마크 도메인**을 일찍(§6.6 7단계 직후) 만들어 원본과 C# 둘 다 시간을 잰다. 원본도 1분을 넘으면 그 사실을 사용자에게 알리고 최적화를 따로 설계한다.

## 4. 접근 방식

| | 방식 | 장단점 | 결정 |
|---|---|---|---|
| A | SHOP3 문법 텍스트를 C#이 읽음 | 원본과 같은 파일로 비교 가능, 원본 예제·테스트 재사용. 대신 괄호 문법, IDE 지원 없음 | — |
| B | C# 빌더 API로 도메인 정의 | IDE·타입 지원. 대신 원본 비교에 도메인을 두 번 작성해야 함 | — |
| C | 공통 내부 모델 + A 먼저, B는 같은 모델 위에 | 정답 확인 체계를 처음부터 씀. B는 같은 모델(S-식)을 만들어 내므로 A와 결과가 같음 | **사용자 선택**. B도 이번 범위(사용자 추가 요청) |

## 5. 기능 범위

원본 기능 조사 결과(파일:줄은 `shop3/` 기준). **포함**이 기본이며, 제외는 이유를 적는다.

### 5.1 도메인·문제 문법 (`io/input.lisp`)
- `defdomain`: 이름 또는 `(이름 &key ...)` 헤더. `:redefine-ok`, `:type`(도메인 종류 — 기본 종류만), `:noset`, `:silently`, `:unique-method-names` 수용.
- 항목: `:method`, `:operator`, `:op`(키워드 형식), `:-`(공리), `:include`(다른 파일의 도메인 항목 포함). `!!inop` 오퍼레이터 자동 추가. 같은 이름 오퍼레이터 중복은 오류.
- `:method`: 선택적 method-id, 이름 있는/없는 분기(전제조건·작업망 쌍 여러 개), 작업망의 `:ordered`/`:unordered` 중첩, `:immediate`, 빈 작업망, 암묵적 `:ordered`. 작업망 안의 quote/backquote/`call`은 확장 시 평가(`input.lisp:400-414`).
- `:operator`: 4가지 형식(SHOP1 3-인자, 숫자 비용, 4-인자, 비용식 포함 5-인자), 기본 비용 1.0.
- 효과: 기본 사실, `forall` 효과, `(:protection 사실)`, 리스트 전체가 변수인 경우(`?g`), `fail` 토큰 무시. 변수 남은 사실 추가는 오류.
- `defproblem`: 신·구 형식, `make-problem`, problem set(`def-problem-set`, `do-problems`).
- 변수 `?x`, 익명 변수 `?_x`, 기본 작업 `!`, 내부 작업 `!!`.

### 5.2 조건식 (theorem prover, `theorem-prover/theorem-prover.lisp`)
- 최상위: `:first`, `:sort-by`, `:random`.
- 연결자: `and`, `or`, `not`(실패로서의 부정), `imply`, `forall`, `exists`, `setof`, `bagof`, `assign`, `assign*`, `call`, `eval`, `enforce`. `:external`은 일반 증명으로 대체(외부 훅 없음).
- 공리: 소스 순서로 시도, 분기는 if-then-else이며 분기 본문 성공 후 cut, 같은 머리의 여러 공리 결과는 합침.

### 5.3 탐색 옵션 (`shop3.lisp:93`, `planning-engine/search.lisp`)
- `:which` — `:first`, `:all`, `:shallowest`, `:all-shallowest`, `:id-first`, `:id-all`, `:random`.
  `:id-first`는 원본 자체에 문제가 있음(Getting Started §5). 원본 동작을 그대로 재현하고 ADR로 기록한다.
- `:optimize-cost` (`t` = branch-and-bound, 숫자 = 상한), `:plan-num-limit`, `:time-limit`, `:depth-cutoff`, `:tasks`(작업 덮어쓰기), `:collect-state`, `:plan-tree`, `:explanation`, `:verbose`(통계·계획 출력 수준).
- `:state-type`: 기본 `:mixed` 동작만 정확히 재현. 다른 값은 받아들이되 `:mixed`와 같게 동작한다 (§9 결정).
- 반환값: 계획 목록(행동, 비용 쌍), 걸린 시간, 계획 트리, 최종 상태.

### 5.4 엔진 의미론 — 원본과 순서까지 같아야 하는 것
조사에서 나온 **순서 위험 요소**. 각각을 그대로 재현해야 첫 계획이 같다.
- `shop-union(a, b)` = a 뒤에 a에 없는 b 원소. 호출부 대부분이 새 답을 앞에 넘김 → 모든 답 질의는 나중 사실·나중 공리가 블록 단위로 앞에 옴 (`unify.lisp:130`, `theorem-prover.lisp:500,582,662,901,923`).
- `:mixed` 상태: 술어별 리스트 앞에 `pushnew` → 후보가 삽입 역순. 삭제 취소 시 앞에 다시 삽입. 완전 ground 질의는 포함 검사만 (`state-utils.lisp:244,273-281`, `tagged-state.lisp:139`).
- 추가·삭제 리스트가 `shop-union`으로 뒤집힘 (`task-reductions.lisp:227,243`).
- 메서드: 소스 순서, 메서드 안에서는 첫 적용 가능 분기, 그 분기의 만족자마다 축약 하나(만족자 순서, `equal` 중복 제거).
- `force-immediate-reduction`: 축약의 첫 하위 작업을 immediate로 표시. immediate 없는 `:unordered`는 첫 작업 후보마다 별도 축약으로 분리 (`search.lisp:407-448`).
- `seek-plans`: immediate 작업(또는 `!!inop`)이 있으면 그것만 시도, 없으면 최상위 작업들을 순서대로 모두 시도.
- 오퍼레이터: 전제조건은 답 하나만(바인딩 백트래킹 없음). 처리 순서: 비용 평가 → 삭제·추가 목록(forall 전개) → 삭제 적용 + protection 제거 → 추가 적용 → protection 검사(위반 시 실패·되돌림) → 새 protection 추가.
- 계획에서 `!!inop`과 그 비용 제거, 다른 `!!` 행동은 남김. 계획 비용 = 비용 합.
- 변수는 적용마다 새 이름으로(standardize).

### 5.5 계획 트리 (`planning-tree/`)
최상위 작업마다 루트 하나인 숲. 기본 노드 `(비용 (행동 인자...) 위치)`, 복합 노드 `(작업 메서드-분기-이름 (자식...))`. `:task`/`:immediate` 태그와 `!!inop` 자식 제거.

## 6. 설계

### 6.1 저장소 구조

```
Shop3.slnx
src/
  Shop3/                  # 라이브러리 (NuGet 패키지 단위)
    Syntax/               # S-식 읽기: 토큰, 기호, 리스트
    Model/                # 내부 모델: Domain, Method, Operator, Axiom, Problem, 식 트리
    Parsing/              # S-식 → 모델 (defdomain/defproblem 해석, :include)
    Unification/          # 단일화, 치환, standardize
    Evaluation/           # Lisp 식 부분집합 평가기 + C# 함수 등록
    State/                # 상태 (mixed 순서 재현, 되돌리기 태그)
    Proving/              # theorem prover
    Planning/             # 탐색, 작업망 처리, 오퍼레이터 적용, protection, 계획 트리
    Shop3Planner.cs       # 공개 진입점
  Shop3.Cli/              # plan.sh와 같은 출력 형식의 CLI (비교용)
tests/
  Shop3.Tests/            # 단위 테스트 (xUnit)
  Shop3.OracleTests/      # 원본 비교 테스트
  fixtures/               # 도메인/문제 .lisp + 원본 기대 출력
scripts/oracle/           # fixture 기대 출력 재생성 스크립트 (plan.sh 사용)
```

### 6.2 S-식과 기호
- 원본 Lisp 리더처럼 기호는 **대문자로 정규화**한다(`|...|` 이스케이프 제외). 출력도 대문자 — 원본 출력과 그대로 비교 가능.
- 지원 리터럴: 기호, 정수, 실수(`.1`, `15.0`), 문자열, 리스트, 점 쌍(`(?g . ?rest)`), `'x`, `` ` ``/`,`/`,@`, `#'f`, `;`·`#| |#` 주석.
- 파일 안의 `(in-package ...)`는 무시하고, 파일 끝의 `find-plans` 같은 최상위 호출은 무시하거나 경고한다(실행은 C# API로).
- 기호는 인터닝해서 참조 비교로 다룬다(성능).
- 패키지: 패키지 접두사(`shop-user::foo`, `shop3:foo`)는 떼고 같은 기호로 본다. 키워드(`:foo`)는 일반 기호 `foo`와 **다른** 기호다(원본도 다름).

### 6.3 공개 API (스케치 — 이름은 구현 중 조정 가능)

```csharp
var lib = new Shop3Library();                       // 도메인·문제 저장소 (원본의 전역 테이블 역할)
lib.Functions.Register("distance", (Func<object, object, double>)Distance); // call/eval에서 쓸 C# 함수
lib.LoadFile("robot-domain.lisp");                   // defdomain / defproblem 읽기

// 실행 시점: 현재 상태와 작업을 넘겨서 계획 받기
var problem = lib.CreateProblem("robot-domain",
    state: Facts.Parse("((at plate1 shelf) (robot-at r1 home) ...)"),
    tasks: Tasks.Parse("((move-labware plate1 reader))"));

PlanResult result = lib.FindPlans(problem, new PlanOptions {
    Which = Which.First, OptimizeCost = false, PlanTree = true, TimeLimit = TimeSpan.FromSeconds(5) });

foreach (var step in result.Plans[0].Steps)          // step.Operator, step.Arguments, step.Cost
    ...
```

- 상태와 작업은 텍스트(`Facts.Parse`) 또는 C# 객체(기호·리스트 생성자)로 넘길 수 있게 한다. 사내 시스템이 문자열을 조립하지 않아도 되도록.
- `TimeLimit`이 지나면 원본처럼 예외 없이 **그때까지 찾은 계획을 반환**하고 `result.TimedOut = true`로 표시한다. `FindPlans`는 `CancellationToken`도 받는다. 취소되면 `OperationCanceledException`을 던진다(사내 시스템이 중단을 요청한 경우이므로).
- 계획 없음은 예외가 아니라 빈 `Plans`. 도메인 오류·평가 오류(`enforce`, 알 수 없는 함수 등)는 예외.
- 라이브러리 인스턴스끼리 상태를 공유하지 않는다(원본의 전역 변수 → 인스턴스 필드). 한 인스턴스에서 동시에 여러 `FindPlans`를 돌리는 것은 지원하지 않는다고 명시한다.

### 6.4 Lisp 식 평가기
도메인 안에서 평가되는 곳: 오퍼레이터 비용, `call`, `eval`, `assign`, `assign*`, `:sort-by` 키·비교 함수, `enforce` 오류 인자, 작업망의 quote/backquote/`call`.

- **내장 함수**(원본 예제·테스트에서 쓰인 것): `+ - * / 1+ max min float`, `< <= > >= =`, `eq eql equal not null`, `member cons list car cdr first rest length append`, `if when unless and or progn quote function`, `format`(출력만), `error`.
- 그 밖의 이름은 **등록된 C# 함수**로 찾는다. 없으면 도메인 로드 시가 아닌 **평가 시** 예외(원본도 평가 시 실패).
- **숫자는 SBCL 동작을 따른다.** 비용 동점, `:sort-by` 순서, `=` 비교가 달라지면 첫 계획이 달라지기 때문이다.
  - 실수 리터럴(`1.0`, `.1`)은 SBCL 기본값처럼 **단정밀도(`float`)**, `1.0d0`은 `double`.
  - 정수는 `long`, 넘치면 `BigInteger`. 정수 나눗셈 `(/ 1 3)`은 **유리수**(분수 타입)를 만든다.
  - 섞인 연산은 Common Lisp 숫자 승격 규칙(정수 → 유리수 → float → double)을 따른다.
  - 비용은 원본처럼 소수 둘째 자리로 출력한다.
- 평가 전 변수 치환은 원본과 같음 — 기호 상수는 도메인에서 `'?x`처럼 quote해야 한다.
- **지원하지 않는 Lisp는 도메인을 읽을 때 거부한다.** 알 수 없는 특수 형식(`let`, `setf` 등), 읽기 시점 평가(`#.`), 내장도 아니고 등록되지도 않은 함수 이름이 있으면 `LoadFile`이 위치와 함께 오류를 낸다. 원본은 실행 중에 실패하지만, 운영 중 로봇 계획 도중에 깨지는 것보다 배포 전에 잡는 편이 낫다고 판단했다. 그래서 C# 함수는 `LoadFile` 전에 등록해야 한다.
- 전역 변수(`defparameter`/`defvar`로 정의해 도메인에서 참조하는 값)는 지원하지 않는다. 필요한 값은 C# 함수로 등록한다.

### 6.5 원본 비교 테스트 (ADR-001 적용)
- fixture 한 개 = `.lisp` 파일(도메인+문제) + 원본으로 만든 기대 출력 파일 + 실행 옵션.
- 기대 출력은 `scripts/oracle/`의 스크립트가 원본 SBCL로 생성해서 **커밋**한다. C# 테스트 실행에는 SBCL이 필요 없다.
- `plan.sh`는 첫 계획만 내므로, 옵션(`:which :all`, `:optimize-cost` 등)과 계획 트리 비교를 위해 기대 출력 생성용 Lisp 스크립트를 확장한다(원본 코드는 수정하지 않음).
- 비교: 계획 목록(행동·인자·순서), 비용, 계획 수. 계획 트리가 있는 fixture는 트리도 비교.
- **fixture 파일은 우리가 새로 만드는 파일이다.** 원본 예제 중 도메인을 `defun` 안에 감싼 것(`depots.lisp`, `UMT2.lisp`, `logistic.lisp`, `block2.lisp`)은 `defdomain`/`defproblem`만 남게 펼쳐서 fixture로 만든다. 펼친 파일을 원본 SBCL로 돌려 기대 출력을 만들므로 ADR-001과 맞는다. 원본 예제가 정의한 보조 Lisp 함수(예: `sort-example.lisp`의 `test-compare`)는 fixture와 함께 C# 함수로 등록한다. 따라서 평가기에 `defun`은 넣지 않는다.
- **원본 `tests/`의 단위 테스트**(`theorem-prover-tests`, `unifier-tests`, `state-tests` 등 내부 함수 검사)는 그대로 옮기지 않는다. 계획을 만드는 사례만 뽑아 fixture로 만들고, C# 내부 단위 테스트는 C# 설계에 맞게 새로 쓴다. ADR-001은 계획 결과만 원본과 같기를 요구하고 내부 구조는 자유이기 때문이다.
- fixture 출처: §5 조사의 "classic find-plans 전용" 목록 — `examples/toy/*`, `UMT2`, `logistic`(`:mixed`만), `depots`, `blocks`, protection·plan-tree·axiom 관련 예제, `tests/`의 search/sort-by/plan-num-limit/misc/arity/plan-tree/singleton/io/state/unifier/theorem-prover 테스트, 그리고 Getting Started의 `delivery.lisp`.
- `:random`처럼 결과가 매번 다른 경우는 기대 출력 비교 대신 "계획이 유효하다" 수준으로 검사.

### 6.6 구현 순서 (단계마다 원본 비교로 확인)
1. S-식 리더 + 기호 인터닝
2. 내부 모델 + `defdomain`/`defproblem` 해석 (`:include` 제외)
3. 단일화·치환·standardize
4. 상태(`:mixed` 순서 재현, 되돌리기)
5. Lisp 식 평가기
6. theorem prover (공리, 모든 연결자)
7. 탐색 엔진 `:which :first` + 오퍼레이터 적용 → `examples/toy`, `delivery.lisp`로 첫 원본 비교
   - 직후: 실험실 규모(위치 16,384개, 30단계) 합성 벤치마크로 원본·C# 시간 측정 (§3)
8. 나머지 `:which`, `:optimize-cost`, 한도 옵션
9. protection, 계획 트리, `:collect-state`
10. `:include`, `:op`, problem set, 나머지 문법
11. 전체 fixture 이식, CLI

### 6.7 C# 빌더 API (방식 B)
- 빌더는 텍스트 파서와 **같은 내부 모델(S-식)** 을 만든다. 그래서 C#으로 정의한 도메인도 같은 플래너·같은 순서 규칙을 탄다.
- 변수는 C# 변수로 다룬다(`var robot = Var("robot")`). 오타가 컴파일 오류가 되도록.
- 텍스트 문법의 모든 구성 요소(§5.1, §5.2)에 대응하는 빌더 함수가 있다.
- 전제조건·비용에 **C# 람다**를 바로 쓸 수 있다(텍스트의 `call`/`eval`에 해당). 람다는 도메인에 딸린 함수로 자동 등록된다.
- 테스트 구조: `PlanningScenario`(C# 도메인 + C# 문제 + 옵션 + 기대 해)를 만들고 플래너가 기대 해를 내는지 검사한다. 같은 시나리오의 `.lisp` 쌍둥이 파일이 있으면 원본 기대 출력과도 비교한다.

## 7. 결정된 사항 (사용자)
- 용도: 실험실 로봇 물건 이동 계획, 사내 .NET 10 시스템에 내장
- 도메인 작성자: 개발자
- 실행 실패 시: 멈추고 사람이 처리 → 계획 수정 기능 제외, 필요 시 나중에 추가
- 도메인 형식: 방식 C (공통 모델 + SHOP3 텍스트 먼저, C# 빌더는 나중)
- 방향: SHOP3 기능을 최대한 모방
- 정답 기준: 원본 Lisp 실행 결과 (ADR-001)
- 런타임: .NET 10
- 규모: 위치 약 16,384개(모두 채워짐), 계획 최대 30단계, 응답 1분 이내
- 성능: 1차는 원본 구조·원본 속도 수준, 최적화는 나중에
- C# 빌더 API로 도메인·문제 정의를 이번 범위에 포함, C# 시나리오 테스트 구조
- 개발 방식: TDD, 단계마다 결과가 나오게, 리뷰 서브에이전트의 피드백으로 개선하는 사이클

## 8. 구현자에게 맡기는 것
- 클래스·메서드 이름, 내부 자료구조 세부, 성능 최적화(결과 순서를 바꾸지 않는 한)
- 단위 테스트 구성, 경고 메시지 문구
- `:verbose` 출력의 정확한 형식 (원본과 비슷하게, 일치는 요구하지 않음)

## 9. 설계자 판단으로 정한 것 (확인 필요)
- 저장소 구조와 프로젝트 이름(§6.1), 테스트 프레임워크 xUnit
- `:state-type`은 `:mixed`만 재현, 다른 값은 같게 동작
- Lisp 평가기는 부분집합 + C# 함수 등록, 임의 Lisp는 지원 안 함
- `:time-limit`은 CPU 시간 대신 경과 시간(wall-clock)으로 잰다 (.NET에서 스레드 CPU 시간 측정이 번거롭고, 사내 시스템에는 응답 시간이 더 의미 있음). 시간 초과 시 찾은 계획 반환, 취소는 `CancellationToken` (§6.3)
- 숫자는 SBCL 동작(단정밀도 실수, 유리수, 숫자 승격) 재현 (§6.4)
- 지원하지 않는 Lisp·미등록 함수는 도메인 로드 시 거부 (§6.4) — 원본은 실행 중 실패
- 원본 예제의 `defun` 감싼 도메인은 펼쳐서 fixture로, 원본 내부 단위 테스트는 옮기지 않음 (§6.5)
- 패키지 접두사 무시, 키워드는 별개 기호 (§6.2)
- 원본 버그: 기본은 **원본 동작 그대로 재현**. 로봇 용도에 문제가 되는 버그만 ADR을 남기고 고친다 (ADR-001에 따름)
- 라이브러리 인스턴스 하나는 동시 실행을 지원하지 않음
- C# CLI(`Shop3.Cli`)를 만들어 `plan.sh`와 같은 형식으로 출력

## 10. 평가 기준 (사용자 지정)

결과물은 세 가지로 평가한다. 단계(마일스톤)마다 `docs/evaluation/scorecard.md`를 갱신한다.

1. **원본 기능 충실도** — §5의 기능 목록 중 구현·테스트된 항목 비율. 항목마다 "구현됨 / 원본 비교 통과 / 미구현"을 표로 관리한다.
2. **결과 동일성** — 원본 비교 fixture 통과 비율(목표 100%). 실패하는 fixture는 원인과 함께 기록하고, 의도된 차이는 ADR 번호를 단다.
3. **C# 표현력** — 다음을 만족하는지:
   - 텍스트 문법의 모든 구성 요소에 대응하는 빌더 함수가 있다(대응표).
   - C#으로 정의한 도메인이 같은 `.lisp` 도메인과 **똑같은 계획**을 낸다.
   - 전제조건·비용에 C# 람다를 쓸 수 있다.
   - 변수 이름 오타가 컴파일 오류가 된다.
   - 실험실 로봇 도메인을 C#으로 읽기 쉽게 쓸 수 있다(예시 도메인과 시나리오 테스트로 보여 줌).
