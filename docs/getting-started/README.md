# Getting Started — SHOP3 플래너 써 보기

C# 재구현 전에, Lisp 원본으로 직접 계획을 만들어 보는 안내서다.
C# 버전으로 도메인을 정의하고 계획을 만들려면 [csharp/docs/getting-started.md](../../csharp/docs/getting-started.md)를 본다.
Lisp를 몰라도 따라 할 수 있게 썼다. 순서대로 하면 30분 정도 걸린다.

- 처음 한 번만 하는 환경 구성: [1. 준비](#1-준비)
- 바로 계획 만들어 보기: [2. 첫 계획 만들기](#2-첫-계획-만들기)
- 내 도메인 작성하기: [4. 도메인 직접 작성하기](#4-도메인-직접-작성하기)

## 0. 무엇을 할 수 있나

| 하고 싶은 것 | 방법 |
|---|---|
| 도메인·문제 파일로 계획 하나 얻기 | `scripts/lisp/plan.sh` (CLI) |
| 탐색 옵션 바꿔 보기 (모든 계획, 비용 최적화 등) | 파일 안에 `find-plans` 호출을 적고 `scripts/lisp/run.sh` |
| Lisp 원본의 테스트 스위트 돌리기 | `scripts/lisp/test.sh` |
| C# 구현의 기대값 만들기 | `plan.sh` 출력을 기대값으로 사용 ([ADR-001](../../csharp/docs/adr/ADR-001-lisp-shop3-as-oracle.md)) |

## 1. 준비

macOS + Homebrew 기준. 저장소 루트에서:

```bash
git submodule update --init --recursive   # setup.sh도 하지만, clone 직후라면 먼저 해 둔다
scripts/lisp/setup.sh
```

SBCL(Lisp 실행 환경), 의존 라이브러리, VAL(계획 검증기)이 설치된다. 다시 실행해도 안전하다.
문제가 생기면 [Lisp 환경 구성 문서](../lisp-reference-setup.md)의 "환경 함정"을 본다.

## 2. 첫 계획 만들기

예제 도메인([`delivery.lisp`](delivery.lisp))은 로봇이 방 사이로 소포를 배달하는 문제다.

```bash
scripts/lisp/plan.sh docs/getting-started/delivery.lisp
```

```
======================================================================
  1: (!MOVE R1 HALL OFFICE): 1.00
  2: (!PICK-UP R1 LETTER OFFICE): 1.00
  3: (!MOVE R1 OFFICE HALL): 1.00
  4: (!MOVE R1 HALL LAB): 1.00
  5: (!DROP R1 LETTER LAB): 1.00
  6: (!MOVE R1 LAB HALL): 1.00
  7: (!MOVE R1 HALL KITCHEN): 1.00
  8: (!PICK-UP R1 PARCEL KITCHEN): 1.00
  9: (!MOVE R1 KITCHEN HALL): 1.00
 10: (!MOVE R1 HALL OFFICE): 1.00
 11: (!DROP R1 PARCEL OFFICE): 1.00
======================================================================
```

출력 읽는 법: `단계 번호: (행동 인자...): 비용`. 기호는 Lisp 관례로 대문자가 된다.
처음 실행할 때는 SHOP3를 컴파일하느라 시간이 좀 걸리고, 그다음부터는 몇 초면 끝난다.

### CLI 옵션

```bash
scripts/lisp/plan.sh --help
scripts/lisp/plan.sh --tree  docs/getting-started/delivery.lisp   # 계획 트리(작업이 어떻게 분해됐는지)도 출력
scripts/lisp/plan.sh --ess   docs/getting-started/delivery.lisp   # 명시적 스택 탐색(find-plans-stack) 사용
scripts/lisp/plan.sh domain.lisp problem.lisp                     # 도메인과 문제를 파일 두 개로 나눠도 됨
```

- 종료 코드: 계획을 찾으면 `0`, 오류이거나 계획이 없으면 `1` (`plan: no plan for MORNING-MAIL`).
- 여러 문제가 정의돼 있으면 **마지막으로 정의된 문제**를 푼다.
- Lisp 원본 저장소의 CLI(`shop3/buildapp`의 `shop`/`ess-shop`)와 같은 탐색을 하고 같은 형식으로 출력한다.
  Lisp 원본 CLI 테스트의 기대 출력(logistics 문제, 136단계)과 두 모드 모두 일치하는 것을 확인했다.
  Lisp 원본의 CLI를 직접 빌드하지 않는 이유는 [7. 참고](#7-참고) 참조.

## 3. 핵심 개념 4가지

| 개념 | 문법 | 뜻 |
|---|---|---|
| **상태(state)** | `(at r1 hall)` | 지금 세계에 대해 참인 사실들의 집합 |
| **오퍼레이터(operator)** | `(:operator (!move ...) ...)` | 더 쪼갤 수 없는 행동. 이름은 `!`로 시작. 상태를 바꾼다 |
| **메서드(method)** | `(:method (deliver ...) ...)` | 작업을 하위 작업으로 쪼개는 규칙 |
| **작업(task)** | `(deliver-all)` | 해야 할 일. 메서드로 쪼개지거나 오퍼레이터로 실행됨 |

플래너는 **작업 목록을 앞에서부터** 하나씩 꺼내서, 오퍼레이터면 실행하고(상태 변경) 메서드면 하위 작업으로 바꿔 넣는다.
작업이 모두 오퍼레이터로 바뀌면, 그 오퍼레이터들을 순서대로 나열한 것이 계획이다. 막히면 되돌아가서(backtrack) 다른 메서드 분기를 시도한다.

`?`로 시작하는 것은 변수다. 전제조건을 상태에 맞춰 보는 과정에서 값이 정해진다.

## 4. 도메인 직접 작성하기

[`delivery.lisp`](delivery.lisp)를 복사해서 고쳐 가며 익히는 것이 가장 빠르다.

### 오퍼레이터

```lisp
(:operator (!pick-up ?robot ?pkg ?room)                          ; 이름과 인자
           ((at ?robot ?room) (at ?pkg ?room) (hand-empty ?robot)) ; 전제조건: 모두 참이어야 실행 가능
           ((at ?pkg ?room) (hand-empty ?robot))                   ; 삭제할 사실
           ((holding ?robot ?pkg)))                                ; 추가할 사실
```

다섯 번째 자리에 비용을 적을 수 있다(생략하면 1). 예: `(:operator (!fly ...) (...) (...) (...) 5)`.

### 메서드

```lisp
(:method (go-to ?robot ?to)                       ; 쪼갤 작업
         already-there                            ; 분기 이름 (선택, 디버깅용)
         ((at ?robot ?to))                        ; 분기 1 전제조건
         ()                                       ;   → 할 일 없음
         one-step
         ((at ?robot ?from) (connected ?from ?to)) ; 분기 2 전제조건
         ((!move ?robot ?from ?to))               ;   → 한 번 이동
         via-hall
         ((at ?robot ?from) (connected ?from hall) (connected hall ?to))
         ((!move ?robot ?from hall) (!move ?robot hall ?to)))
```

- 분기는 **위에서부터** 시도한다. 전제조건이 맞는 첫 분기가 쓰인다(if / else if와 비슷).
- 하위 작업 목록에 자기 자신을 넣으면 반복이 된다(`deliver-all` 참고).
- 전제조건에는 `and`, `or`, `not`, `forall`, 비교(`(call < ?x 3)`) 등을 쓸 수 있다.

### 문제

```lisp
(defproblem morning-mail delivery   ; 문제 이름, 사용할 도메인
  ((robot r1) (at r1 hall) ...)     ; 초기 상태
  ((deliver-all)))                  ; 처리할 작업 목록
```

### 연습

1. `(destination letter lab)`을 `(destination letter roof)`로 바꿔 보자. 갈 수 없는 곳이라 `no plan`이 나온다.
2. `(connected office lab)`, `(connected lab office)`를 추가해 보자. 사무실에서 실험실로 바로 가는 계획이 나온다.
3. 로봇을 하나 더 추가하고, `deliver` 메서드가 어느 로봇을 고르는지 보자.

## 5. 탐색 옵션 바꿔 보기

`plan.sh`는 첫 번째 계획만 출력한다. 모든 계획을 보거나 비용을 최적화하려면 파일 끝에 `find-plans` 호출을 적고 `run.sh`로 실행한다.

```lisp
(find-plans 'morning-mail :which :all :verbose :plans)                    ; 가능한 모든 계획
(find-plans 'morning-mail :which :first :optimize-cost t :verbose :plans) ; 비용이 가장 낮은 계획
```

```bash
scripts/lisp/run.sh my-domain.lisp
```

| `:which` 값 | 의미 |
|---|---|
| `:first` (기본) | 처음 찾은 계획 |
| `:all` | 모든 계획 |
| `:shallowest` | 가장 짧은(얕은) 계획 |

`run.sh`는 `Totals` 줄에 계획 수, 비용, 확장(Expansions) 횟수, 추론(Inferences) 횟수도 출력한다.

예제에서 해 보면 **처음 찾은 계획이 가장 좋은 계획은 아니다**:

| 호출 | 결과 |
|---|---|
| `:which :first` (= `plan.sh`) | 계획 1개, 비용 11 (편지 먼저 배달) |
| `:which :all` | 계획 2개, 비용 11과 9 |
| `:which :first :optimize-cost t` | 비용 9 (소포 먼저 → 사무실에서 바로 편지를 집음) |
| `:which :shallowest` | 비용 9 |

SHOP3는 메서드에 적힌 순서대로 탐색하므로, 좋은 계획을 먼저 찾게 하려면 메서드 분기와 전제조건 순서를 잘 정해야 한다.

> 주의: `:which :id-first`(반복 심화 탐색)는 이 예제에서 계획을 찾지 못하고, `:verbose :plans`와 함께 쓰면 Lisp 원본 코드에서 타입 오류가 난다
> (`id-search`가 `:verbose`를 숫자로만 가정함). Lisp 원본의 문제로 보이며, 쓰지 않는 것을 권장한다.
예제는 `shop3/examples/toy/optimize-example.lisp`에 있다. 옵션 전체 목록은 `shop3/shop3.lisp`의 `find-plans` 설명을 본다.

## 6. C# 구현과 비교하기

[ADR-001](../../csharp/docs/adr/ADR-001-lisp-shop3-as-oracle.md)에 따라 Lisp 원본의 실행 결과가 정답이다.

1. 테스트할 도메인과 문제를 `.lisp` 파일로 작성한다.
2. `scripts/lisp/plan.sh 파일.lisp`로 기대 계획을 얻는다.
3. 그 `.lisp` 파일과 기대 출력을 C# 테스트의 저장된 정답 결과로 함께 커밋한다.
4. 계획 목록(행동, 인자, 순서)과 비용을 비교한다.

### C# 테스트 실행

`csharp/` 폴더에서 실행한다.

| 용도 | 명령 | 시간 (Apple M2 Pro) |
|---|---|---|
| 개발 중 반복 (큰 Lisp 원본 비교 제외) | `dotnet test --filter "Category!=OracleLarge"` | Lisp 원본 비교 약 35초 (Debug), 약 13초 (Release) |
| 병합 전·CI (전체) | `dotnet test -c Release` | 약 1분 15초 |

- 저장된 정답 결과 중 큰 것(Debug에서 하나에 약 2초 이상: blocks p200/p300, depots pfile5·6·15–22, logistic-45–60)는 `csharp/tests/fixtures/large.txt`에 적혀 있고 `OracleLargeFixtureTests`(`Category=OracleLarge`)에서 돈다. 필터 없이 돌리면 모두 포함된다.
- 전체 실행은 **Release**로 한다. 테스트 프로젝트가 쓰는 Debug 빌드는 큰 탐색에서 약 4배 느리다(blocks p300: Debug 18초, Release 4.5초).
- 새로 저장한 정답 결과가 Debug에서 2초 이상 걸리면 `large.txt`에 패턴을 추가한다.

## 7. 참고

- **Lisp 원본의 CLI를 쓰지 않는 이유** — Lisp 원본 저장소의 CLI(`shop3/buildapp/`)는 빌드에 buildapp과 Quicklisp(`clingon` 라이브러리)가 필요하다.
  이 환경에서는 Quicklisp 설치를 하지 않았다. `plan.sh`는 Lisp 원본 CLI와 같은 함수를 호출하는 얇은 대체물이다(구현: `scripts/lisp/plan.lisp`).
  Lisp 원본의 CLI가 필요하면 Quicklisp를 설치한 뒤 `shop3/buildapp/README.md`를 따른다.
- **로딩 로그** — `plan.sh`는 컴파일 메시지를 `jenkins/tmp/plan-load.log`에 남긴다. 파일을 읽다가 오류가 나면 여기를 본다.
- **더 많은 예제** — `shop3/examples/` (toy, blocks, logistic, depots, rovers, satellite 등).
- **공식 매뉴얼** — `shop3/docs/` (Texinfo 소스).
