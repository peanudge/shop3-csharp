# ADR-028: MaxStepsPerGoal 기본값 100 — APPROVED

- 날짜: 2026-12-11
- 대체: [ADR-023](ADR-023-action-schema-goal-tasks.md)의 `MaxStepsPerGoal` 기본값(20) 항목 (부분). `MaxStepsPerGoal`의 뜻은 ADR-023 그대로다.
- 관련: [ADR-027](ADR-027-lifted-classical-search.md)(lifted 고전 탐색), 후속 ADR-029(계획 길이 상한과 결과 구분)

## Context

`HybridOptions.MaxStepsPerGoal`은 고전 탐색 계획의 길이 상한이자 goal task 추적(pursuit)의 정제 상한이다(ADR-023). lifted GBFS(ADR-027)에서는 goal이 상한보다 긴 계획을 필요로 해도 깊이 제한 탐색이 빨리 실패하지 않는다. 깊이 상한 안의 공간을 다 훑으려다 시간 제한까지 간다. 측정(`docs/hybrid.md` 5장 "3초 운영 범위", `docs/evaluation/benchmark.md`의 ADR-027 절): 랙 실험실에서 goal tube가 16개 이상이면 30초 시간 초과이고, 배달은 "계획 없음"까지 2.5~26초 걸린다.

상한에 걸리지 않으면 상한을 올려도 비용이 없다. 랙 8개·goal tube 8개에서 상한 20과 42가 모두 120 ms다.

대안으로 상한을 줄이는 것(예: 10)을 검토해 버렸다. 풀리는 goal이 줄고, 실패가 빨라진다는 보장도 없다. 100은 측정한 3초 운영 범위의 계획(최대 68단계, 배달은 소포를 하나씩 쪼갠 goal)을 모두 덮는다.

상한과 탐색 깊이의 분리, "상한에 닿음"과 "계획 없음"의 구분은 이 ADR의 범위 밖이다. 후속 ADR-029로 다룬다.

## Constraint

- `HybridOptions.MaxStepsPerGoal`의 기본값은 100이다.
- 옛 기본값 20의 상한에 기대는 테스트(특정 계획 길이를 단정하거나 빠른 "계획 없음"을 기대하는 테스트)는 `MaxStepsPerGoal = 20`을 명시한다. 기본값에 기대지 않는다.
- `MaxStepsPerGoal`을 탐색 시간의 한도로 쓰지 않는다. 시간은 `PlanOptions.TimeLimit`으로 제한한다.
- 상한은 계속 필요한 안전장치다. 기본값을 올렸다고 `TimeLimit`을 생략하지 않는다.

## Code references

- `src/Shop3.Hybrid/HybridOptions.cs:24` — `MaxStepsPerGoal`의 기본값 100과 XML 문서.
- `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs:96,115` — pursuit 정제 상한 확인, 고전 탐색에 남은 깊이(`MaxStepsPerGoal - steps`)를 넘김.
- `tests/Shop3.Hybrid.Tests/LibraryTests.cs:70` — `Options_Defaults`가 기본값 100을 확인한다.
- `tests/Shop3.Hybrid.Tests/HybridErrandsExampleTests.cs:21` — 기본값에 따라 계획 길이가 달라지는 테스트가 상한 20을 명시한 예.

## Consequences

- 기본값으로 3초 운영 범위의 계획 길이(최대 68단계)를 풀 수 있다. 조건은 여전히 "상한이 계획 길이 이상"이다.
- 상한에 걸리지 않는 goal은 비용이 같다.
- 완화로는 닿지만 실제로는 닿지 않는 goal 등 풀 수 없는 goal은 실패하기 전에 더 깊이 탐색할 수 있다. `TimeLimit`은 여전히 필수다.
- 깊이 상한이 달라지면 GBFS가 고르는 계획도 달라질 수 있다(`HybridErrandsExampleTests`의 AllAtOnce는 상한 20에서 16단계, 100에서 22단계). 계획 길이를 단정하는 테스트는 상한을 명시한다.
- 상한과 탐색 깊이의 분리, 결과 구분은 후속 ADR-029가, 공개 탐색 API·진행 상황·상태 수 한도·취소는 ADR-030이 다룬다.
