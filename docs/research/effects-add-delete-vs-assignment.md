# effect 표현: add/delete 목록 vs 할당

- 작성일: 2026-12-07
- 질문: 『Automated Planning and Acting』(APL)은 effect를 할당(`loc(r1) ← d`)으로 쓰는데, SHOP3는 왜 add와 delete 두 목록으로 나눌까? 학계 주류가 상태 변수 쪽으로 옮겨 간 이유가 성능일까?
- 1차 출처로 읽은 것: Helmert 2009의 1.1–1.3절(원문 PDF), SHOP3 `shop3/planning-engine/task-reductions.lisp`의 `apply-operator`. 나머지는 초록, 강의 자료, 대회 문서에서 확인했다.

## 한눈에 보는 결론

- **두 방식은 상태를 무엇으로 보느냐가 다르다.** APL은 상태를 "변수마다 값이 하나씩 있는 표"로 본다. SHOP3는 "참인 사실들의 집합"으로 본다. 집합에는 "값 바꾸기"가 없고 넣기와 빼기만 있다. 그래서 effect가 add와 delete로 나뉜다.
- **두 표현은 서로 기계적으로 바꿀 수 있다.** 그래서 할 수 있는 일에는 차이가 없고, 편의와 정합성, 알고리즘 효율이 다르다.
- **주류 이동은 성능 때문이 맞다. 다만 특정 탐색 기법에서만 빨라진다.** SAT, BDD, 패턴 데이터베이스, 인과 그래프 휴리스틱 같은 기법이 이득을 본다. 초기 상태에서 앞으로만 나아가는 탐색은 이득이 거의 없다. SHOP3가 바로 그 부류다.
- **입력 언어는 바뀌지 않았다.** 사람은 지금도 PDDL(add/delete)로 쓰고, 플래너가 내부에서 상태 변수로 번역한다.
- **C# 플래너에 주는 의미**: 내부는 사실 집합 + add/delete로 둔다. 상태 변수에서 실제로 얻을 이득은 정합성이니, 그건 API 층에서 챙긴다.

## 1. 두 표현 비교

로봇 r1을 dock에서 aisle로 옮기는 같은 동작을 두 방식으로 적으면 이렇다.

| | APL (상태 변수) | SHOP3 (사실 집합) |
|---|---|---|
| 상태 | `loc(r1) = dock` | `{ (at r1 dock), … }` |
| effect | `loc(r1) ← aisle` | delete `(at r1 dock)`, add `(at r1 aisle)` |
| 다음 상태 | 그 칸의 값만 바뀜 | s′ = (s − delete) ∪ add |

비유하자면 APL은 **칸이 정해진 서류 양식**이다. 칸의 값을 지우고 새로 쓰면 끝난다. SHOP3는 **포스트잇이 붙은 게시판**이다. "r1은 dock에 있다" 쪽지를 떼고 "r1은 aisle에 있다" 쪽지를 붙여야 한다. 게시판은 두 쪽지가 한 칸을 놓고 다투는 관계인지 모른다. 그래서 떼는 쪽지도 직접 적어 줘야 한다.

**함정.** SHOP3에게 `(at r1 dock)`과 `(at r1 aisle)`은 서로 무관한 사실이다. delete를 빼먹으면 로봇이 두 곳에 동시에 있게 되고, SHOP3는 이를 막지 않는다.

**구현 세부.** `apply-operator`는 delete를 먼저 처리하고(`task-reductions.lisp` 170행), add를 나중에 처리한다(173–182행). 그래서 같은 사실이 두 목록에 다 있으면 결과에는 그 사실이 **남는다**.

## 2. 할당은 delete + add로 풀어 쓸 수 있다

할당 `x ← v`는 "precondition에서 옛 값을 찾아 delete하고, 새 값을 add한다"와 같다. `docs/dsl-examples/08-numbers.lisp`의 배터리가 그 예다.

```lisp
(:operator (!move ?r ?from ?to)
  ((at ?r ?from) (battery ?r ?n) (assign ?n2 (call - ?n 1)) ...)   ; 옛 값 ?n을 찾아서
  ((at ?r ?from) (battery ?r ?n))                                   ; 지우고
  ((at ?r ?to)   (battery ?r ?n2)))                                 ; 새 값을 더함
```

차이는 하나다. **옛 값을 precondition에서 직접 묶어 와야 지울 수 있다.** 할당은 옛 값을 몰라도 된다.

## 3. SHOP3가 사실 집합을 쓰는 이유

1. **계보.** SHOP는 STRIPS(1971)와 PDDL을 잇는다. 그 전통은 처음부터 "상태 = 참인 사실 집합, 동작 = delete 목록 + add 목록"이었다.
2. **조건이 데이터베이스 질의다.** precondition과 axiom은 Prolog식 질의라서 어느 자리든 변수로 물을 수 있다. `(at r1 ?where)`("r1은 어디?")도, `(at ?who aisle)`("aisle에 누가?")도 똑같이 묻는다. 상태 변수 `loc(r)`로 뒤의 질문을 하면 역방향 조회가 된다.
3. **값이 하나가 아닌 관계가 많다.** `(connected a b)`, 그리고 `(holding r1 box1)`과 `(holding r1 box2)`가 동시에 참인 경우처럼 다대다 관계는 집합에 그대로 들어간다. 상태 변수로 쓰려면 `connected(a,b) = true` 같은 참/거짓 변수가 잔뜩 필요하다.
4. **되돌리기가 단순하다.** ADR-010대로 상태 하나를 직접 고치고, 바뀐 사실을 기록했다가 백트래킹할 때 거꾸로 푼다. add의 반대는 delete이고 delete의 반대는 add라서 기록 항목은 두 종류면 된다. 할당을 되돌리려면 "이전 값"까지 기록해야 한다.

## 4. 주류가 상태 변수로 옮겨 간 이유

### 바뀐 것은 내부 표현이다

Helmert(2009)는 PDDL을 "사실상 표준"인 입력 언어로 둔다. 그리고 PDDL을 유한 도메인 표현(FDR, SAS+의 일반화)으로 자동 번역하는 알고리즘을 제시한다. 번역의 핵심은 **불변식 합성**이다. "`at-p1-*` 중 언제나 정확히 하나만 참"이라는 성질을 찾아 사실 여러 개를 변수 하나로 묶는다. 이 번역이 Fast Downward 계열의 표준 전처리가 됐다.

### 왜 더 나은가: 말이 안 되는 상태를 표현에서 없앤다

Helmert의 택배 예제를 보자.

- 사실 집합에서 `at-p1-a`와 `at-p1-b`의 관계는 `at-p1-a`와 `in-p2-t`의 관계와 다를 게 없다.
- 그래서 플래너에게는 사실 35개의 모든 조합, **2³⁵ ≈ 340억** 개 상태가 가능해 보인다. 실제로 도달 가능한 상태는 **11,616개**다.
- 상태 변수로 바꾸면 "p1의 위치"라는 **변수 하나**(값 11개)가 사실 11개를 대신한다. "두 곳에 동시에 있을 수 없다"는 제약이 표현 자체에 들어간다.

### 이득을 보는 기법 (Helmert 2009, 1.3절)

| 기법 | 이득 |
|---|---|
| SAT 기반 | 한 변수에 모순된 값을 주는 조합을 처음부터 배제한다(mutex). MaxPlan의 londex 제약은 FDR이 있어야 효과가 있다. |
| BDD 기호 탐색 | 변수 수가 줄고, 관련된 사실끼리 묶여 변수 순서가 좋아진다. |
| 패턴 데이터베이스 같은 추상화 휴리스틱 | 표현이 간결해서 더 큰 부분 문제를 메모리에 담을 수 있다. |
| CSP / 정수계획(IP) | 인코딩이 간결해지고, 변수 하나의 값 변화를 네트워크 흐름으로 모델링할 수 있다. |
| 인과 그래프 휴리스틱(Fast Downward) | 인과 구조가 단순해진다. 이진 표현에서는 이 휴리스틱이 더 못한 additive 휴리스틱의 변형으로 퇴화한다. |

언어와 이론 쪽에서도 같은 흐름이 보인다.
- **이론**: Bäckström & Nebel(1995)이 SAS+ 계획의 복잡도 지도를 완성했다.
- **언어**: PDDL 3.1(IPC 2008)의 가장 큰 확장은 다중값 상태 변수(object fluents)였다. Functional STRIPS를 본떴고, SAS+는 그 특수한 경우다.

### 이득이 없는 곳

Helmert는 이렇게 적는다. FF처럼 **초기 상태에서 앞으로만 나아가는 탐색은 도달 불가능한 상태를 아예 만나지 않으므로, 상태 변수 표현의 뚜렷한 이점이 없다.**

SHOP3도 이 부류다. 초기 상태에서 출발해 순서대로 분해하는 전방 탐색이고, 탐색 방향은 PDB나 인과 그래프 같은 휴리스틱이 아니라 사람이 쓴 method가 정한다. **SHOP3가 add/delete를 유지하는 것은 낡아서가 아니라, 위 이득이 필요 없는 구조이기 때문이다.**

### APL 책의 이유는 따로 있다

APL이 상태 변수를 쓰는 이유는 탐색 속도보다 다음 쪽에 가깝다.
- 모순된 상태가 생길 수 없다. 예: 로봇이 두 곳에 동시에 있는 상태.
- 실제로 행동하는 로봇 소프트웨어가 세계를 이 방식으로 표현한다. 이 책은 계획과 행동을 함께 다룬다.

## 5. C# 플래너 설계 인사이트

| 결정 | 권장 | 이유 |
|---|---|---|
| 내부 상태 표현 | 사실 집합 + add/delete | Lisp 원본과의 plan 일치(ADR-001), 변경 기록 되돌리기(ADR-010)와 맞는다. 전방 HTN 탐색에서 상태 변수가 주는 성능 이득은 거의 없다. |
| delete 순서 | delete 먼저, add 나중 | Lisp와 같아야 같은 사실이 양쪽에 있을 때 결과가 같다. |
| 도메인 작성 API | 할당을 편의 문법으로 제공(선택) | 예를 들어 `Set("loc", r1, aisle)`를 "옛 `(loc r1 ?)` delete + 새 사실 add"로 풀면 delete 누락을 구조적으로 막는다. 대신 "이 술어는 값이 하나뿐"이라는 선언이 필요하다. |
| 정합성 검사 | 함수형 술어 선언 + 검사(선택) | 값이 하나뿐인 술어에 사실이 두 개 생기면 오류로 잡는다. 상태 변수의 실질적 이득을 내부 표현을 바꾸지 않고 얻는다. |
| 상태 변수 내부 표현 | 지금은 보류 | 휴리스틱 탐색(A\* 등)으로 가장 싼 plan을 빨리 찾는 기능을 붙일 때 다시 검토한다. 그때는 Helmert식 불변식 합성으로 자동 번역할 수 있다. |

할당 편의 문법과 함수형 술어 선언을 채택하기로 하면 ADR로 기록한다.

## 출처

- Helmert, M. (2009). *Concise finite-domain representations for PDDL planning tasks*. Artificial Intelligence 173. https://ai.dmi.unibas.ch/papers/helmert-aij2009.pdf (1.1–1.3절을 원문으로 확인)
- Helmert, M. (2006). *The Fast Downward Planning System*. JAIR 26, 191–246. https://jair.org/index.php/jair/article/view/10457
- Bäckström, C. & Nebel, B. (1995). *Complexity Results for SAS+ Planning*. Computational Intelligence 11(4), 625–655. https://www.ida.liu.se/~chrba09/Papers/ci95-v11.pdf
- IPC-2008, PDDL 3.1 확장(object fluents). https://ipc08.icaps-conference.org/deterministic/PddlExtension.html
- Nau, *Automated Planning and Acting* 2장 강의 슬라이드. https://www.cs.umd.edu/~nau/apa/slides/chap2a.pdf
- Edinburgh 강의 노트, Alternative Representations. https://www.inf.ed.ac.uk/teaching/courses/plan/slides/Alternative-Representations-Notes.pdf
- SHOP3 `shop3/planning-engine/task-reductions.lisp` (`apply-operator`, `delete-protections`)
- 관련 문서: `docs/research/htn-book-vs-shop3.md`, `csharp/docs/adr/ADR-010-state-journal-backtracking.md`
