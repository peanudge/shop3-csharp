# ADR-035: projection 위의 h가 null이면 시작 state에서 참이던 atom에 대체 잎을 더해 다시 잰다 — APPROVED

- 날짜: 2026-12-12
- 대체: [ADR-027](ADR-027-lifted-classical-search.md)의 "목표 projection과 h_FF" 중 "projection으로 계산한 h가 ∞이면 큰 유한값으로 open에 넣는다"는 부분. 이제는 대체 잎으로도 h가 ∞일 때만 그렇게 한다. 나머지 ADR-027의 결정은 그대로 유효하다.
- 관련: [ADR-023](ADR-023-action-schema-goal-tasks.md)(h로 노드를 버리지 않는다), 근거 이슈 [#24](https://github.com/peanudge/shop3-csharp/issues/24)(70ea681 재측정 코멘트의 "next flask")

## Context

(목표 projection은 목표에서 거꾸로 만든 작은 ground action 집합이다. h_FF는 그 위에서 "delete를 무시하면 몇 action이 남았나"를 센다. projection은 시작 state 기준으로 만들어지고, 시작 state에서 참인 atom은 하위 목표로 삼지 않는다.)

이슈 #24의 Bioflow "next flask"는 목표 자리에 다른 물체가 놓인 문제다. 그 물체를 어디에 둘지는 목표에 나오지 않으므로, projection에는 그것을 내려놓는 action이 없다. 팔이 그 물체를 집은 state에서는 팔을 비우는 projection action이 "목표 물체를 목표 자리에 놓기"뿐이다. 그런데 그 action은 목표 물체가 팔에 있어야 하고, 목표 물체를 집으려면 팔이 비어 있어야 한다. 완화해도 순환이라 h가 null이 된다. 잎은 "projection 안에 achiever가 없는 atom"에만 붙으므로 `(occupied arm false)`에는 붙지 않는다.

null인 state는 큰 유한값으로 open의 맨 뒤에 간다. 목표와 무관한 동작(다른 팔이 물건을 옮기는 것)이 만드는 h 같은 평지가 크면, 탐색은 그 평지를 다 펼치기 전에 이 state로 돌아오지 않는다. Bioflow 5문제가 60초 안에 풀리지 않은 원인이다. 합성 도메인 `BlockerLab`(바쁜 팔 2개)으로 재현했고, 확장 30,000회 안에도 계획을 찾지 못했다.

고려한 대안(2026-12-12, Release, 시제품):

- **시작 state에서 참인 atom에 잎을 늘 붙인다:** BlockerLab은 확장 12~20회로 풀렸다. 그러나 h가 유한한 state에서도 "자원을 다시 비우는 데 1"로 낮아져 안내가 약해졌다. 랙 실험실 16/16에서 확장이 50 → 65회, 142 → 196 ms가 되었다.
- **null일 때만 그 잎을 더해 다시 잰다 (채택):** BlockerLab은 같은 12~20회로 풀렸다. h가 유한한 state는 값이 같으므로 다른 도메인의 확장 수가 그대로다.
- **비우는 achiever를 projection에 넣는다(시작 state에서 참인 precondition atom도 하위 목표로 삼는다):** 물체를 든 state의 h는 대체 잎과 같은 3이 된다. delete를 무시하는 h는 자리 비우기의 진전을 보지 못하기 때문이다. 효과는 같은데 놓을 자리 수만큼 projection이 커진다. Bioflow에서는 projection이 이미 가장 큰 비용이다. 채택하지 않았다.
- **null인 state에서 projection을 다시 만든다:** projection 한 번이 Bioflow에서 약 1.2초라 채택하지 않았다.

## Constraint

- 목표 projection(`GoalProjection.Build`)은 지금의 잎과 따로 **대체 잎**(`Grounding.Fallback`)을 만든다. 대체 잎은 projection의 atom 중 시작 state에서 참이고 어떤 projection action이 add하는 atom마다 하나다. precondition 없이 그 atom을 add하는 action이다.
  - 대체 잎은 `Grounding.Actions`에 넣지 않는다. `ClassicalLimits.MaxProjectionActions`에도 세지 않는다.
- h_FF(`RelaxedPlanHeuristic.Evaluate`)는 먼저 `Actions`만으로 잰다. 어떤 목표 연언에도 닿지 않을 때만 `Actions`와 대체 잎을 함께 써서 다시 잰다. 대체 잎은 action 하나로 센다.
  - h가 유한한 state의 값을 바꾸지 않는다. 그래서 대체 잎을 늘 쓰지 않는다.
- 대체 잎으로도 닿지 않으면 h는 지금처럼 null이고, 탐색은 그 state를 큰 유한값으로 open에 넣는다(ADR-027). h로 노드를 버리지 않는다(ADR-023).

## Code references

- `src/Shop3.Hybrid/Classical/GoalProjection.cs` — `AddLeaves`(잎과 대체 잎).
- `src/Shop3.Hybrid/Classical/Grounding.cs` — `Fallback`.
- `src/Shop3.Hybrid/Classical/RelaxedPlanHeuristic.cs` — `Evaluate`(null이면 대체 잎으로 다시).
- `tests/Shop3.Hybrid.Tests/Classical/BlockerLab.cs`, `BlockerLabTests.cs` — 재현 도메인. `HoldingTheBlocker_HeuristicIsFinite`, `WithBusyArms_MovesTheBlockerWithinASmallSearch`(이 ADR 전에는 실패), `Projection_FallbackLeaves_AreTheStartAtomsItAdds`.
- `docs/evaluation/benchmark.md` — "h가 null일 때의 대체 잎 (ADR-035)" 측정.

## Consequences

- 목표 자리를 막는 물체를 치워야 하는 문제가 평지에 갇히지 않는다. BlockerLab(바쁜 팔 2개/4개)은 확장 12/20회, 4단계로 푼다. 변경 전에는 확장 30,000회 안에도 풀지 못했다.
- 다른 도메인(PickLab, 랙 실험실, RackSlot)의 확장 수와 계획은 같다. h가 null인 state가 많은 도메인(랙 실험실은 수천 개)은 h를 두 번 재므로 h 시간이 조금 는다(랙 16/16에서 약 9 → 12 ms).
- 물체를 든 state의 h는 평지와 같은 값이 될 뿐이다. 동점은 open에 넣은 순서로 풀리므로, 그 state는 일찍 들어간 덕에 먼저 펼쳐진다. 평지가 그 state보다 먼저 open에 들어가는 문제에서는 다시 약해질 수 있다. 그때는 완화된 계획의 action을 먼저 펼치는 preferred operators를 검토한다.
- Bioflow 25문제에서의 효과는 이 저장소에서 잴 수 없다. 이슈 #24에서 확인한다.
