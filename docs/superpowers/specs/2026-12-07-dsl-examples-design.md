# SHOP3 DSL 예시 사다리 — 설계

## 의도

사용자 본인이 SHOP3 DSL(`defdomain`/`defproblem`)을 손으로 익혀서, C#으로 재구현할 HTN 플래너에 쓸 자기 제품의 domain과 problem을 직접 정의할 수 있게 되는 것.
엔진 내부를 다루는 `csharp/docs/tutorial/`과 달리, 이 자료는 "DSL을 어떻게 쓰고, 그러면 어떤 계획이 나오는가"라는 사용하는 쪽을 다룬다.

## 목표

- 아주 작은 문제에서 시작해 예시마다 DSL 기능을 하나씩 더하는 사다리.
- 예시마다 domain, problem, 실제 계획을 나란히 보여 준다.
- 각 예시는 저장소의 `.lisp` 파일로도 있어서 `plan.sh`로 직접 돌리고 고쳐 볼 수 있다.
- 같은 파일이 나중에 C# 재구현의 비교 자료(ADR-001)로 쓰인다.

## 하지 않는 것

- 엔진 내부 설명(그건 `csharp/docs/tutorial/`).
- C# 코드나 C# 쪽 API 설명.
- upstream `shop3/examples/` 벤치마크 정리.

## 실패로 보는 것

- 페이지에 실은 계획이 `plan.sh` 실제 출력과 다르다.
- 한 예시에 새 개념이 둘 이상 섞여 따라가기 어렵다.

## 접근 (고른 것: A+C)

- A. artifact 한 장에 사다리식 예시 8~9개 — 한곳에서 흐름을 따라갈 수 있다.
- B. 장마다 artifact 하나 — 깊이는 있지만 이동이 불편하고 설명이 반복된다. 버림.
- C. A에 더해 예시 `.lisp` 파일을 저장소에 둔다 — 직접 돌려 보고 C# 검증 자료로 재사용.
- 사용자가 A+C를 골랐다.

## 결정된 것

- 산출물 1: artifact 한 장(한국어). 예시마다 장 하나, 장마다 "이 기능이 답하는 질문 → domain/problem 코드 → 실제 계획 → 바꿔 볼 것" 순서.
- 산출물 2: `docs/dsl-examples/NN-<이름>.lisp` 파일들 + 실행법을 적은 `docs/dsl-examples/README.md`. 파일 하나에 `defdomain`과 `defproblem`이 함께 있고 `scripts/lisp/plan.sh 파일`로 바로 돈다.
- 페이지의 계획은 모두 `plan.sh`(필요하면 `run.sh`로 `find-plans` 옵션) 실제 출력에서 옮긴다.
- 설명은 ADR-014(개념을 그 개념이 답하는 질문으로 설명)를 따른다. 용어는 ADR-013의 SHOP3 용어.

## 사다리 (제안, 빌더가 다듬을 수 있음)

1. operator만 — state, delete/add 리스트, 계획이 곧 operator 나열.
2. 변수와 precondition — `?x`, 조건이 안 맞으면 계획 없음.
3. method와 갈래 — 이름 붙은 갈래, 위에서부터 시도, 실패 시 되감기.
4. 재귀 — 같은 task를 다시 넣어 반복(`deliver-all` 꼴), 종료 갈래.
5. axiom — `:-`로 유도된 사실.
6. 순서 — `:ordered`/`:unordered`, `:immediate`.
7. 비용 — operator 비용, `:optimize-cost`, `:which :all`.
8. 숫자와 계산 — `assign`, `eval`/`call`, `forall`, 외부 함수 없이 가능한 범위.
9. 종합 — 사용자 제품과 비슷한 문제.

## 빌더에게 남긴 것

- 각 예시의 구체적인 세계(로봇, 주방 등)는 빌더가 고르되, 한 장 안에서는 앞 장의 세계를 이어 써 개념만 바뀌게 한다.
- artifact의 시각 디자인.
