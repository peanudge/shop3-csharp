# SHOP3 DSL 예시 사다리 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** SHOP3 DSL을 한 기능씩 더해 가며 익히는 예시 9개를 `.lisp` 파일로 만들고, 실제 계획 출력과 함께 설명하는 한국어 artifact 한 장을 게시한다.

**Architecture:** 예시는 `docs/dsl-examples/`에 장마다 파일 하나(`defdomain` + `defproblem`)로 두고, `scripts/lisp/plan.sh`로 계획을 뽑는다. `plan.sh`로 안 되는 `find-plans` 옵션(장 7)은 같은 폴더의 `*.run.lisp` 드라이버를 `scripts/lisp/run.sh`로 돌린다. artifact는 확인된 출력만 옮겨 싣는다.

**Tech Stack:** SHOP3(Common Lisp, SBCL) via `scripts/lisp/*.sh`; artifact는 단일 HTML(claude-artifacts `publish_files`).

**Spec:** `docs/superpowers/specs/2026-12-07-dsl-examples-design.md`

## Global Constraints

- 모든 명령은 저장소 루트에서 실행한다. `shop3/`, `jenkins/`는 수정하지 않는다.
- 파일 이름: `docs/dsl-examples/NN-<영문-kebab>.lisp` (NN = 01..09). 파일 첫 줄 주석에 "이 장이 답하는 질문"과 실행 명령을 적는다.
- 각 파일은 `(in-package :shop-user)`로 시작하고, 마지막에 정의한 problem이 그 장의 주 예시다(`plan.sh`는 마지막 problem을 푼다).
- 한 장에 새 DSL 기능은 하나만. 세계는 모든 장이 공유한다: **창고 로봇** — 방(`dock`, `aisle`, `shelf-a`, `shelf-b`, `packing`), 로봇 `r1`, 상자(`box1`, `box2`…). 앞 장의 operator/method 이름을 유지한다.
- 페이지와 README에 싣는 계획은 모두 해당 명령의 실제 출력에서 그대로 옮긴다.
- 설명은 ADR-014 방식(그 개념이 답하는 질문 + 예시 + 비유), 용어는 ADR-013(SHOP3 용어: operator, method, task, precondition, axiom, state).
- DSL 문법 근거: `shop3/docs/shop3-manual.texinfo`, 실례는 `shop3/examples/` (`:-` → `blocks/block2.lisp:60`, `assign` → `openstacks-adl/domain.lisp:176`, `forall` → `depots/depots.lisp:13`, `call` → `UMT2/UMT2.lisp:319`).
- 브랜치: 현재 `docs/tutorial`의 미커밋 변경(`csharp/docs/tutorial/02-unification.md`)은 건드리지도 커밋하지도 않는다. 커밋마다 해당 파일만 `git add`.

## Review Focus

- 계획이 없는 문제: `plan.sh`는 exit 1. 장 2에 precondition이 안 맞는 변형 problem을 두고, README에 "계획 없음"이 어떻게 보이는지 실제 출력으로 적는다.
- 빈 task 목록: 장 4의 재귀 종료 갈래가 빈 subtask `()`로 끝나는지 — 계획에 `!!inop`이 보이지 않는 것을 확인한다.
- 대문자화: 출력 기호는 대문자(`(!MOVE R1 DOCK AISLE)`). 페이지 설명에 한 번 짚는다.
- 갈래 순서 의존: 장 3에서 갈래 순서를 바꾸면 계획이 달라지는 것을 두 출력으로 보여 준다.
- `:unordered`에서 플래너가 고르는 순서: 장 6에서 `:which :first`가 실제로 고른 순서를 출력 그대로 싣고, "적힌 순서가 먼저 시도된다"는 주장을 출력으로만 한다.

---

### Task 1: 폴더, README, 장 1–2 (operator, 변수와 precondition)

**Files:**
- Create: `docs/dsl-examples/README.md`, `docs/dsl-examples/01-operators.lisp`, `docs/dsl-examples/02-variables-preconditions.lisp`

**Interfaces:**
- Produces: domain `warehouse-01`, `warehouse-02`; operator `(!move ?r ?from ?to)`, `(!pick-up ?r ?b ?room)`, `(!drop ?r ?b ?room)`; 사실 `(at ?x ?room)`, `(connected ?a ?b)`, `(hand-empty ?r)`, `(holding ?r ?b)`. 이후 장은 이 이름을 그대로 쓴다.

- [ ] **Step 1:** `01-operators.lisp` — 변수 없는 operator 2–3개(`(!move r1 dock aisle)` 꼴 고정 인자)와 그것을 그대로 나열한 task 목록. 실행: `scripts/lisp/plan.sh docs/dsl-examples/01-operators.lisp` → exit 0, 계획이 task 목록과 같은 순서.
- [ ] **Step 2:** `02-variables-preconditions.lisp` — 위 operator를 `?` 변수 + precondition으로 일반화. problem 두 개: `ch02-blocked`(연결 없음, 먼저 정의)와 `ch02-ok`(마지막). 실행: 파일 그대로 → exit 0. `ch02-blocked`만 남긴 임시 복사본(스크래치패드)으로 → exit 1 확인, 출력 기록.
- [ ] **Step 3:** `README.md` — 폴더 목적 한 단락, 장 목록 표(장 | 파일 | 답하는 질문 | 실행 명령), 출력 읽는 법(`n: (OP ARGS): cost`, 대문자화), 계획 없음 출력. 장 3–9 행은 각 Task에서 채운다.
- [ ] **Step 4:** Commit: `git add docs/dsl-examples && git commit -m "docs(dsl-examples): chapters 1-2 operators and preconditions"`

### Task 2: 장 3–4 (method 갈래, 재귀)

**Files:** Create `docs/dsl-examples/03-methods.lisp`, `04-recursion.lisp`; Modify `README.md` 표.

**Interfaces:** Consumes Task 1의 operator. Produces method `(go-to ?r ?to)`(갈래 `already-there`/`one-step`/`via-aisle`), `(fetch ?b ?to)`, `(fetch-all)`; 사실 `(destination ?b ?room)`.

- [ ] **Step 1:** `03-methods.lisp` — `go-to` 갈래 셋 + `fetch`. 첫 갈래가 precondition에서 떨어지고 다음 갈래가 쓰이는 problem. 실행 → exit 0. 갈래 순서를 바꾼 복사본의 출력과 비교해 두 계획을 기록(다를 때만 페이지에 둘 다 싣는다; 같으면 다르게 만드는 세계로 조정).
- [ ] **Step 2:** `04-recursion.lisp` — `fetch-all`이 `(fetch ?b ?to) (fetch-all)`로 자신을 다시 넣고, 종료 갈래는 빈 subtask. 상자 2개. 실행 → exit 0, 계획에 `!!INOP` 없음.
- [ ] **Step 3:** README 표에 장 3–4. Commit `docs(dsl-examples): chapters 3-4 methods and recursion`.

### Task 3: 장 5–6 (axiom, 순서)

**Files:** Create `05-axioms.lisp`, `06-ordering.lisp`; Modify `README.md`.

- [ ] **Step 1:** `05-axioms.lisp` — `(:- (reachable ?a ?b) ...)`처럼 유도 사실 하나를 정의하고 method precondition에서 쓴다. state에 그 사실을 직접 적지 않았는데 계획이 나오는 것으로 확인. 실행 → exit 0.
- [ ] **Step 2:** `06-ordering.lisp` — 같은 일을 `(:unordered (:task fetch box1 packing) (:task fetch box2 packing))`로, 그리고 `:immediate` task 하나를 섞은 problem. 실행 → exit 0, 실제 순서 기록.
- [ ] **Step 3:** README 표 장 5–6. Commit `docs(dsl-examples): chapters 5-6 axioms and ordering`.

### Task 4: 장 7–8 (비용, 숫자 계산)

**Files:** Create `07-costs.lisp`, `07-costs.run.lisp`, `08-numbers.lisp`; Modify `README.md`.

- [ ] **Step 1:** `07-costs.lisp` — operator에 비용(예: `!move` 거리별 비용), 길이 다른 두 경로. `07-costs.run.lisp`에 `(find-plans '<problem> :which :all :optimize-cost t :verbose :plans)`. 실행: `scripts/lisp/run.sh docs/dsl-examples/07-costs.lisp docs/dsl-examples/07-costs.run.lisp` → 첫 계획(`plan.sh`)과 최적 계획의 비용이 다름을 기록.
- [ ] **Step 2:** `08-numbers.lisp` — 배터리 `(battery r1 10)`: `!move`가 `assign`/`call`로 감소, 부족하면 `!charge` 갈래. `forall`은 "모든 상자가 packing에 있는가" 확인에 한 번. 실행 → exit 0, 계획에 `!CHARGE` 포함.
- [ ] **Step 3:** README 표 장 7–8. Commit `docs(dsl-examples): chapters 7-8 costs and numbers`.

### Task 5: 장 9 종합

**Files:** Create `09-capstone.lisp`; Modify `README.md`.

- [ ] **Step 1:** 주문 처리: 주문 3건(상자별 목적지), 배터리, 비용, axiom, 재귀를 함께 쓰는 domain. 새 기능은 넣지 않는다. 실행 → exit 0, `--tree` 출력도 기록.
- [ ] **Step 2:** README에 "내 domain을 만들 때 순서"(사실 이름 정하기 → operator → method → problem) 체크리스트. Commit `docs(dsl-examples): chapter 9 capstone`.

### Task 6: artifact 게시

**Files:** Create 스크래치패드 `dsl-ladder/index.html` (저장소 밖).

- [ ] **Step 1:** 장마다 섹션: 답하는 질문 → domain/problem 코드(파일 발췌) → 실제 계획(Task 1–5 기록 그대로) → 바꿔 볼 것 한두 개 + 파일 경로. 위에 장 링크 한 줄, 맨 아래 장 9의 계획 나무 그림.
- [ ] **Step 2:** `publish_files`로 새 artifact 게시(title "SHOP3 DSL 사다리"). 페이지의 계획 텍스트를 다시 한 번 각 명령 출력과 대조.
