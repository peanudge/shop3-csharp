# SHOP3 DSL 예시 사다리

SHOP3 DSL(`defdomain`, `defproblem`)을 한 장에 기능 하나씩 더해 가며 익히는 예시 모음이다.
모든 장이 같은 세계를 쓴다. 창고 로봇 `r1`이 방(`dock`, `aisle`, `shelf-a`, `shelf-b`, `packing`) 사이를 오가며 상자를 옮긴다.
장이 바뀌어도 세계는 그대로이고 개념만 하나 늘어난다.

파일 하나에 domain과 problem이 함께 있다. 저장소 루트에서 실행한다(처음 한 번은 `scripts/lisp/setup.sh`).

```bash
scripts/lisp/plan.sh docs/dsl-examples/01-operators.lisp
```

`plan.sh`는 파일에서 **마지막으로 정의한 problem**을 풀고 첫 계획을 출력한다.
같은 파일들이 C# 재구현의 기대값으로도 쓰인다([ADR-001](../../csharp/docs/adr/ADR-001-lisp-shop3-as-oracle.md)).

## 장 목록

| 장 | 파일 | 답하는 질문 | 실행 |
|---|---|---|---|
| 1 | [01-operators.lisp](01-operators.lisp) | 세상을 바꾸는 가장 작은 동작은 어떻게 적나? | `plan.sh` |
| 2 | [02-variables-preconditions.lisp](02-variables-preconditions.lisp) | 같은 동작을 여러 곳에 쓰려면? 못 하는 상황은 어떻게 막나? | `plan.sh` |
| 3 | [03-methods.lisp](03-methods.lisp) | 큰 일을 작은 일로 어떻게 쪼개나? 방법이 여러 개면? | `plan.sh` |
| 4 | [04-recursion.lisp](04-recursion.lisp) | 개수를 모르는 일을 '다 될 때까지' 반복하려면? | `plan.sh` |
| 5 | [05-axioms.lisp](05-axioms.lisp) | state에 적지 않은 사실을 규칙으로 끌어내려면? | `plan.sh` |
| 6 | [06-ordering.lisp](06-ordering.lisp) | 할 일들의 순서를 정하지 않으면? 끼어들어야 하는 일은? | `plan.sh`, 세 problem 모두는 `run.sh 06-ordering.lisp 06-ordering.run.lisp` |
| 7 | [07-costs.lisp](07-costs.lisp) | 계획마다 값이 다르면? 가장 싼 계획을 찾으려면? | `plan.sh`, 모든·최적 계획은 `run.sh 07-costs.lisp 07-costs.run.lisp` |
| 8 | [08-numbers.lisp](08-numbers.lisp) | 배터리처럼 줄어드는 값은? '모두 ~한가'는 어떻게 묻나? | `plan.sh` |

## 꼭 알아 둘 것: 갈래와 method는 다르게 되감긴다

- 한 `:method` 안의 **갈래**는 if / else if다. precondition이 처음 맞는 갈래 하나만 쓰고, 그 길이 막혀도 다음 갈래로 돌아가지 않는다(3장).
- **따로 정의한 `:method`**들은 대안이다. 위에서부터 시도하고, 막히면 되돌아와 다음 것을 시도한다(7장).
- precondition의 변수가 여러 값으로 묶일 수 있으면, 그 값들도 되감기 때 차례로 시도된다.

7장의 `go-to`를 갈래 셋인 method 하나로 쓰면 `:which :all`이 계획 하나만 돌려준다. method 셋으로 나누면 둘을 돌려준다.

## 출력 읽는 법

```
======================================================================
  1: (!MOVE R1 DOCK AISLE): 1.00
  2: (!MOVE R1 AISLE SHELF-A): 1.00
======================================================================
```

- 한 줄이 계획의 한 단계다: `번호: (operator 인자...): 비용`. 비용을 적지 않은 operator는 1이다.
- 기호는 Lisp 관례로 대문자가 된다. 파일의 `dock`과 출력의 `DOCK`은 같은 기호다.
- 계획이 없으면 구분선 없이 한 줄이 나오고 exit 1로 끝난다.

```
plan: no plan for CH02-BLOCKED
```

2장 파일의 `ch02-blocked`만 남기고 실행하면 이 출력을 직접 볼 수 있다.
