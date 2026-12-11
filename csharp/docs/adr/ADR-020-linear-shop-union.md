# ADR-020: prover의 답 합치기(`shop-union`)는 결과를 그대로 두고 선형 시간에 계산한다 — APPROVED

- 날짜: 2026-12-09
- 관련: [ADR-001](ADR-001-lisp-shop3-as-oracle.md)(결과는 Lisp 원본과 같아야 한다), [ADR-019](ADR-019-hybrid-search-guidance.md)(이 문제를 드러낸 완화 분석)

## Context

theorem prover는 답(satisfier)을 모을 때 Lisp 원본처럼 `acc = (shop-union new-answers acc :test #'equal)`을 되풀이한다(unify.lisp:130). `shop-union`은 `s1` 뒤에 `s1`에 없는 `s2`의 원소를 붙인다. 이를 그대로 옮기면 답 하나를 더할 때마다 쌓인 목록 전체를 복사하고 비교해서, 비용이 답 수의 제곱으로 늘어난다.

"답이 많은 precondition은 얼마나 걸리나?"를 재 보면:

- `((n ?a) (n ?b))`, object 100개(답 10,000개): 한 번 증명에 수 초. 200개면 15~25초.
- 그동안 prover의 추론 횟수는 거의 늘지 않는다(약 100번). 시간 제한과 취소는 256번 추론마다 확인하므로 그 사이에 반응하지 않았다. `TimeLimit` 200 ms를 주어도 25초를 돌았다.

이 비용은 원래 있었다(method precondition, hybrid의 action 후보). ADR-019의 완화 분석이 기본으로 돌면서 드러났다.

사용자는 세 선택지(코어의 합치기를 선형으로 / hybrid의 완화 분석만 우회 / 가지치기 기본값 끄기) 중 코어를 고치는 쪽을 골랐다. 보통 SHOP3 계획에도 같은 이득이 있기 때문이다.

## Constraint

- prover와 operator 적용에서 `acc = shop-union(batch, acc, :test #'equal)`을 되풀이하는 곳은 `UnionAccumulator`로 모은다. 결과 목록과 그 순서는 되풀이한 `shop-union`과 **완전히 같아야 한다**.
  - 계산: 마지막 batch를 먼저, 그다음 앞 batch마다 그보다 뒤 batch에 있는 원소만 빼고 붙인다. 한 batch 안의 중복은 남긴다(`shop-union`이 `s2`의 중복을 남기듯).
  - 대신 되풀이마다 새 목록을 만드는 원래 방식으로 돌아가지 않는다.
- 한 번만 부르는 `:test #'equal` 합치기는 `ShopUnion.UnionEqual`을 쓴다. `s1`이 크면(9개 이상) 해시로 비교한다. 결과는 `ShopUnion.Union(s1, s2, Lisp.Equal)`과 같다.
- 해시 비교는 `LispEqualComparer`로만 한다. 이 comparer의 `Equals`는 `Lisp.Equal`이고, hash는 그와 일관된다(같으면 hash가 같다). state의 atom 집합(`MixedState`)도 같은 comparer를 쓴다.
  - `Lisp.Equal`의 의미를 바꾸면 `LispEqualComparer.GetHashCode`도 함께 고친다.
- `:test`가 `#'equal`이 아닌 합치기(예: 변수 목록의 `eq`)는 원래 `ShopUnion.Union`을 그대로 쓴다.
- Lisp 원본 비교 테스트(ADR-001)는 이 변경 뒤에도 모두 그대로 통과해야 한다.

## Code references

- `src/Shop3/Proving/ShopUnion.cs:19` — `UnionEqual`
- `src/Shop3/Proving/ShopUnion.cs:55` — `UnionAccumulator`
- `src/Shop3/Syntax/LispEqualComparer.cs` — `Lisp.Equal`과 일관된 hash (`MixedState`에서 옮김)
- `src/Shop3/Proving/TheoremProver.cs:221,258,329,431,452` — 답을 모으는 루프(INCORPORATE-UNIFIERS, ASSIGN*, OR, DO-CONJUNCT-FROM-ATOMS, DO-CONJUNCT-FROM-AXIOMS)
- `src/Shop3/Proving/TheoremProver.cs:424` — 한 번 합치기(atoms의 답 + axioms의 답)
- `src/Shop3/Planning/OperatorApplication.cs:139` — effect 목록 모으기(PROCESS-ADD-LIST / PROCESS-DELETE-LIST)
- `tests/Shop3.Tests/Proving/TheoremProverTests.cs` — `UnionAccumulator_SameAsRepeatedUnion`(무작위 50회), `ShopUnionEqual_SameAsScan`, `ShopUnionEqual_IntIsLong_DoubleIsNotLong`
- `tests/Shop3.Hybrid.Tests/Classical/ClassicalIntegrationTests.cs` — `Classical_TimeLimit_HeavyGrounding_Responsive`(`:action pair`, object 100개, 바인딩 10,000개를 grounding하며 `TimeLimit` 200 ms를 2초 안에 지킨다)
- Lisp 원본: `shop3/unification/unify.lisp:130` — `shop-union`; `shop3/theorem-prover/theorem-prover.lisp:500` 등 — 되풀이하는 호출

## Consequences

- 답이 많은 증명이 빨라졌다. object 100개의 `((n ?a) (n ?b))`를 쓰는 hybrid 완화 분석이 1.9초에서 0.11초로, 200개가 15초에서 0.2초로 줄었다. 보통 method precondition도 같은 이득을 본다.
- 계획 결과는 바뀌지 않는다. Lisp 원본 비교 477개, 코어 898개, hybrid 121개 테스트가 그대로 통과한다.
- 원소마다 hash를 계산하므로 답이 몇 개뿐인 경우는 조금 느려질 수 있다. 한 번 합치기는 `s1`이 8개 이하면 원래처럼 훑는다.
- 코드가 Lisp 원본의 모양(되풀이하는 `shop-union`)과 달라졌다. 각 루프의 주석에 대응하는 Lisp 줄을 남겼다.
