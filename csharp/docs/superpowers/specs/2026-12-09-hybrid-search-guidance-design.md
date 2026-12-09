# HybridShop3 탐색 안내: 완화 도달성 가지치기와 RelaxedPlan 순서 — 설계

- 날짜: 2026-12-09
- 상태: 승인됨 (2026-12-09, 사용자가 선택지 A를 골랐다)
- ADR: [ADR-019](../../adr/ADR-019-hybrid-search-guidance.md)
- 근거: APL 5장 슬라이드 11쪽("heuristics from Ch. 3 need modification"), 3장의 delete relaxation·h_FF

## 목적

goal task의 action 탐색은 깊이 우선이고, action 후보를 정의 순서(또는 `GoalCount`)로 시도한다. 그래서 두 가지가 느리다.

- **도달할 수 없는 목표:** "계획 없음"을 증명하려면 `MaxStepsPerGoal` 단계 안의 경로를 모두 봐야 한다. 전등 5개짜리 `Unreachable`도 수 초 안에 끝나지 않는다.
- **도달할 수 있는 목표:** 목표와 상관없는 action부터 시도해서, 처음 계획에 쓸데없는 단계가 끼거나 많이 되돌아간다.

고전 계획의 GBFS를 따로 두지 않고(선택지 B), 지금 구조(깊이 우선, trail, backtrack)는 그대로 두면서 GBFS가 쓰는 정보만 가져온다(선택지 A, 사용자 결정).

## 무엇을 더하나

### 1. 완화 분석 (delete relaxation)

"delete를 모두 무시하면, 지금 state에서 어떤 fact까지 만들 수 있나?"를 계산한다. 만들 수 있는 fact는 늘기만 하므로 금방 고정점에 닿는다.

- 시작: 지금 state의 atom 전부.
- 한 층: domain의 **모든** operator(`!!` internal operator와 `Operators`에 없는 operator 포함. goal method가 이들을 쓸 수 있다)에 대해, 완화한 precondition의 satisfier마다 add 목록(`forall` 효과 포함)을 더한다.
- 끝: 완화한 `g`가 참이 되면 "도달 가능", 새 fact가 없으면 "도달 불가", 상한(층 수·atom 수)에 닿으면 "모름".

**완화(relax)한 식**은 원래 식보다 언제나 같거나 더 잘 참이 되게 만든다(과대 근사).

| 원래 식 | 완화한 식 |
|---|---|
| atom, `and`, `or`, `exists`, `:external`, `enforce`의 안쪽 | 그대로(안쪽도 완화) |
| `call`, `eval`, `assign`, `assign*` | 그대로(state와 무관) |
| `not`, `imply`, `forall`, `%cut%` | 참(빈 `and`) |
| `:first`, `:sort-by`, `:random` 접두 | 안쪽 식만(답이 더 많다) |
| `setof`, `bagof` | 완화 불가 → "모름" |

다음 경우에는 결과를 **증명으로 쓰지 않는다**(가지치기 안 함, 순서용 추정치로만 쓴다).

- axiom의 본문에 `not`, `imply`, `forall`, `setof`, `bagof`, `%cut%`, `:first`, `:random`, `:sort-by`가 있다. prover는 완화하지 않은 axiom을 쓰므로, fact가 늘면 거짓이 될 수 있다.
- add 효과가 ground가 아니다(precondition이 정하지 않은 head 변수. 어떤 값이든 될 수 있다).
- `setof`/`bagof`가 있거나 상한에 닿았다.

### 2. 가지치기 (`HybridOptions.PruneUnreachableGoals`, 기본 `true`)

goal task를 정제할 때(규칙 1에서 `g`가 아직 거짓일 때) 완화 분석이 "도달 불가"를 **증명**하면 후보를 하나도 내지 않는다. 그 pursuit의 어떤 하위 탐색도 `g`를 참으로 만들 수 없으므로 찾을 계획이 바뀌지 않는다. 바뀌는 것은 걸리는 시간뿐이다.

### 3. `ActionOrdering.RelaxedPlan` (h_FF)

action 후보를 "적용한 뒤 state에서 완화 계획의 action 수"가 적은 것부터 시도한다. 같으면 지금처럼 정의 순서다. 완화 계획은 각 fact를 처음 만든 action(achiever)과 그 precondition의 atom을 기록해 두고, `g`의 atom부터 거꾸로 따라가서 모은 서로 다른 action이다(FF의 계획 추출). 도달 불가나 모름이면 가장 뒤로 보낸다. 기본값은 지금처럼 `DefinitionOrder`다(계획이 바뀌지 않게).

### 4. 캐시

완화 분석 결과는 (state, `g`)만으로 정해진다. `FindPlans` 호출마다 reducer가 (state key, `g`)로 캐시한다. 크기 상한을 넘으면 비운다.

## 하지 않는 것

- **실패 기억(memo)**: "이 state에서 남은 단계 n으로는 실패"를 기억하는 것. 안전하지 않아서 뺐다. 실패는 state만이 아니라 지금 경로의 방문 집합(고리 검사), 뒤에 남은 task, `OptimizeCost`의 bound, protection에도 달려 있어서, 같은 state라도 다른 경로에서는 계획이 있을 수 있다.
- **안쪽 GBFS 해결기**(선택지 B), state 복사.
- 기본 순서의 변경.

## 결정 (이 설계의 판단)

- 가지치기는 기본으로 켠다. 증명할 때만 자르므로 계획이 바뀌지 않는다. 끄는 옵션은 둔다. 사용자 정의 함수가 부수 효과를 내는 domain처럼 이 설계가 예상하지 못한 경우에 끌 수 있게 하기 위해서다.
- 상한: 층 64개, 새로 만든 atom 10,000개, 캐시 4,096개. 내부 상수로 둔다.
- 완화 분석은 자기 `MixedState`(완화 state)를 새로 만든다. 탐색 state는 건드리지 않으므로 ADR-010(탐색 state는 trail로만 되돌림)과 충돌하지 않는다.
- 분석은 플래너의 `TheoremProver`를 쓰므로 `TimeLimit`과 취소를 따른다.

## 테스트

- 완화 분석 단위 테스트: 도달 가능, 도달 불가, `not`·`forall` 완화, axiom 본문의 `not`이면 증명하지 않음, ground가 아닌 add면 모름, 숫자를 늘리는 operator는 상한에서 모름, h_FF 값.
- 가지치기: `Unreachable(8)` 같은 문제가 바로(1초 안에) 계획 없음으로 끝나고 `TimedOut`이 아님. 끄면 지금처럼 오래 걸림.
- 가지치기가 계획을 바꾸지 않음: 기존 hybrid 테스트 전부가 기본값(켜짐)으로 그대로 통과. `Which.All` 결과가 켜고 끈 두 경우에 같음.
- RelaxedPlan: 목표에 간접으로만 기여하는 `!repair`를 먼저 고른다. 같은 입력이면 같은 순서다.
