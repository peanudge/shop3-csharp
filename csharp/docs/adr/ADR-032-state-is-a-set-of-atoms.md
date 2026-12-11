# ADR-032: 세계 상태는 참인 사실(ground atom)의 집합이고, effect는 지울 목록과 더할 목록이다 — APPROVED

- 날짜: 2026-12-12
- 관련: [ADR-010](ADR-010-state-journal-backtracking.md)(상태 하나를 고쳐 쓰고 변경 기록으로 되돌림), [ADR-012](ADR-012-engine-works-on-symexpr.md)(C# 타입은 바깥 층에만), [ADR-025](ADR-025-htn-engine-performance-settled.md)(HTN 엔진 성능 확정), [ADR-030](ADR-030-cost-based-join-order.md)(비용 기반 join 순서)

## Context

이 결정이 답하는 질문은 "세계의 상태를 무엇으로 들고, 동작이 그것을 어떻게 바꾸는가?"이다.

답은 두 가지가 있다.

| | 상태 변수 (APL 책, SAS+) | 사실 집합 (STRIPS, PDDL, SHOP3) |
|---|---|---|
| 상태 | 변수마다 값이 하나씩 있는 표: `loc(r1) = dock` | 참인 사실들의 집합: `{ (at r1 dock), … }` |
| effect | 할당: `loc(r1) ← aisle` | delete `(at r1 dock)`, add `(at r1 aisle)` |
| 다음 상태 | 그 변수의 값만 바뀜 | s′ = (s − delete) ∪ add |

비유하면 상태 변수는 칸이 정해진 서류 양식이고, 사실 집합은 포스트잇이 붙은 게시판이다.

두 표현은 서로 기계적으로 바꿀 수 있다. 할당 `x ← v`는 "precondition에서 옛 값을 묶어 delete하고, 새 값을 add한다"와 같다. 그래서 둘 사이에 할 수 있는 일의 차이는 없다. 차이는 편의, 정합성, 알고리즘 효율에서 난다.

**상태 변수가 주류가 된 이유는 특정 알고리즘의 성능이다.** Helmert(2009, *Concise finite-domain representations for PDDL planning tasks*, 1.3절)는 상태 변수 표현에서 이득을 보는 기법을 꼽는다. SAT, BDD 탐색, 패턴 데이터베이스, CSP/IP 인코딩, 인과 그래프 휴리스틱이다. 같은 절은 이렇게도 말한다. 초기 상태에서 앞으로만 나아가는 탐색은 도달할 수 없는 상태를 만나지 않으므로 "뚜렷한 이점이 없다." 입력 언어는 지금도 PDDL(add/delete)이다. 플래너가 내부에서 상태 변수로 번역한다.

**측정에서도 표현보다 자료구조가 속도를 정했다.** 실험실 도메인을 사실 집합으로 다시 구현한 별도 프로젝트는 처음에 상태 변수 구현보다 상태당 5~27배 느렸다. 그런데 원인을 고치자 너비 우선 탐색이 상태 변수 구현의 0.29배 시간으로 오히려 빨라졌다. 원인은 사실 집합이라는 표현이 아니라 두 가지였다. 인자 색인이 없어 술어 전체를 훑은 것, 그리고 목표 검사를 prover로 한 것이다. 상태 변수가 확실히 유리한 곳은 방문한 상태를 모두 저장하는 탐색에서의 메모리(상태당 약 2 KB 대 32 KB)였다.

**이 엔진이 사실 집합을 쓰는 핵심 이유는 두 가지다.**

1. **표현력을 넓힌다.** precondition은 상태라는 사실 데이터베이스에 던지는 질의다.
   - 어느 자리든 변수로 물을 수 있다: `(at r1 ?where)`도, `(at ?who aisle)`도 같은 방식으로 묻는다.
   - axiom(추론 규칙), `call`과 `assign`, 숫자와 리스트 값, 외부 함수를 쓸 수 있다.
   - 값이 하나가 아닌 관계를 그대로 담는다: `(holding r1 box1)`과 `(holding r1 box2)`가 함께 참일 수 있다.
   - 범위가 정해지지 않은 값도 담는다: `(battery r1 5)`.
   - 미리 grounding하거나 "변수와 값의 범위"를 선언하지 않고, 변수가 있는 그대로(lifted) 바로 계획한다.

   상태 변수(SAS+)는 "유한한 값 중 하나"라는 틀이라 이런 것들을 담기 어색하다. 그 틀을 만들려면 불변식을 합성하고 grounding하는 전처리가 필요하다.
2. **HTN으로 처리할 수 있게 한다.** HTN에서는 사람이 쓴 method가 탐색의 길을 정한다. 그래서 펼치는 상태 수가 적고, 상태당 비용보다 도메인 지식을 자유롭게 적을 수 있는 쪽이 더 중요하다.
   - method와 axiom의 precondition은 같은 prover로 같은 사실 집합에 묻는다.
   - 깊이 우선 탐색은 상태를 저장하지 않고 하나를 고쳐 쓰며 변경 기록으로 되돌린다(ADR-010). 그래서 상태 변수의 큰 장점인 "작은 상태"가 이 엔진에서는 쓸모가 없다.
   - 지울 목록과 더할 목록은 그대로 되돌리기 기록이 된다. add의 반대는 delete이고, delete의 반대는 add다.

Lisp 원본도 같은 선택을 했다. 동시에 상태의 **의미**(사실 집합)는 고정해 두고 그 아래 **자료구조**는 바꿔 끼울 수 있게 했다. `list`, `hash`, `mixed`(기본), `doubly-hashed`(술어별 해시 안에 둘째 인자 해시), `bit`(type별 객체 번호의 비트 배열) 다섯 가지다. 성능은 표현을 바꾸지 않고 저장 방식으로 조절한다는 뜻이다.

## Constraint

- 엔진의 세계 상태는 ground atom의 집합으로 표현한다. 엔진 안에 "변수마다 값 하나"인 상태 변수 표현(SAS+, 값 벡터)을 두지 않는다. 대신 "값이 하나뿐"이라는 성질이 필요하면 operator의 delete 목록과 add 목록으로 지킨다.
- operator와 action의 effect는 delete 목록과 add 목록으로 쓴다. 다음 상태는 s′ = (s − delete) ∪ add다. delete를 먼저, add를 나중에 적용한다. 그래서 같은 atom이 양쪽에 있으면 결과에 남는다(Lisp 원본 `apply-operator`와 같다).
- 할당 같은 편의 표기를 제공하려면 빌더 층에서 "옛 값을 precondition으로 묶어 delete하고 새 값을 add하는" 형태로 풀어서 엔진에 넘긴다(ADR-012). 엔진에 할당 effect를 더하지 않는다.
- 상태를 읽고 바꾸는 성능을 고칠 때는 atom 집합의 의미를 바꾸지 않는다. 대신 저장 자료구조나 색인(예: 인자별 색인), 또는 join 순서(ADR-030)를 바꾼다. HTN 엔진에서 이런 변경은 ADR-025에 따라 새 ADR로만 한다. 답의 순서가 바뀌는 변경은 ADR-001의 정답 비교로 확인한다.
- 다른 탐색(예: 방문한 상태를 모두 저장하는 고전 탐색)이 작은 상태 표현을 원하면, 그 탐색 안에서만 쓰는 내부 키나 사본으로 만든다(예: `Shop3.Hybrid/Classical/SearchState.cs`의 정렬된 동적 atom id). 도메인 작성자가 보는 상태와 effect의 의미는 사실 집합 그대로 둔다.

## Code references

- `src/Shop3/State/MixedState.cs` — 사실 집합 상태(Lisp 원본의 기본 `mixed` 표현), 변경 기록과 되돌리기(ADR-010)
- `src/Shop3/Planning/OperatorApplication.cs:69-86` — delete 목록을 먼저, add 목록을 나중에 적용한다(Lisp `apply-operator` :160-182)
- `src/Shop3/Proving/TheoremProver.cs` — precondition, method, axiom을 같은 사실 집합에 묻는 prover
- `src/Shop3.Hybrid/Classical/SearchState.cs` — 고전 탐색 안에서만 쓰는 작은 상태 키의 예
- Lisp 원본: `shop3/planning-engine/task-reductions.lisp:68-` (`apply-operator`, delete 뒤 add)
- Lisp 원본: `shop3/common/state-decls.lisp:216-239` — 상태 자료구조 다섯 가지(`list-state` … `bit-state`)
- 근거 정리: `../docs/research/effects-add-delete-vs-assignment.md` — add/delete와 할당, 상태 변수가 주류가 된 이유(Helmert 2009)

## Consequences

- precondition, axiom, method가 하나의 prover와 하나의 질의 언어를 공유한다. 도메인 지식을 적는 폭이 넓고, Lisp 원본과의 정답 비교(ADR-001)를 그대로 유지한다.
- grounding이나 불변식 합성 같은 전처리 없이, 객체가 많은 도메인에서도 바로 계획을 시작한다.
- "변수 하나에 값 하나"를 표현이 보장하지 않는다. delete를 빠뜨리면 로봇이 두 곳에 동시에 있는 상태가 생기고, 엔진은 이를 막지 않는다. 막는 일은 도메인 작성(delete 목록), 빌더의 편의 표기, 시험이 맡는다.
- 방문한 상태를 모두 저장하는 탐색에서는 상태 변수보다 메모리를 많이 쓴다. 필요하면 그 탐색 안의 내부 키로 줄인다(위 Constraint).
- SAT, 패턴 데이터베이스, 인과 그래프 휴리스틱처럼 상태 변수 구조에 기대는 기법을 쓰려면, 그 기법 안에서 사실 집합을 상태 변수로 번역해야 한다(Helmert식 불변식 합성). 엔진의 표현은 바꾸지 않는다.
