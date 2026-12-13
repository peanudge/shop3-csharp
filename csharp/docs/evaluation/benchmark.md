# 랩 규모 벤치마크 (Lisp 원본 vs C# 버전)

실험실 로봇이 랩웨어를 집어 옮기는 도메인으로, 목표 규모(16×8×2×8×8 = 16,384 포지션, 거의 모두 랩웨어로 채워짐, 계획 약 30 스텝, 응답 1분 이내)를 측정했다.  최적화 없이 현재 구현 그대로 측정했다.

## 환경

- 기기: Mac14,10 (Apple M2 Pro, 12코어), RAM 32 GB, macOS (Darwin 25.4)
- SBCL 2.6.11, .NET SDK 10.0.102 (Release 빌드)
- 측정: CLI 전체 wall time (Lisp는 SBCL 기동 + SHOP3 fasl 로드 포함, C#은 .NET 기동/JIT 포함), 3회 중 최솟값

## 결과 (쉬운 경우)

| 포지션 | 팩트 수 | 계획 스텝 | Lisp (s) | C# (s) | 일치 |
|---|---|---|---|---|---|
| 1,024 | 1,038 | 32 | 0.33 | 0.06 | MATCH |
| 4,096 | 4,110 | 32 | 0.39 | 0.08 | MATCH |
| **16,384** | **16,398** | **32** | **1.16** | **0.14** | **MATCH** |

**한계:** 쉬운 경우는 첫 후보가 항상 성공하므로 상태 크기와 질의 비용만 측정하며, 검색 폭(백트래킹)은 측정하지 않는다. 아래 `--hard` 표가 이를 보완한다.

- 16,384 포지션: 빈 포지션 32개, 이동 요청 8건 = 계획 32 스텝 (요청당 move-arm, pick, move-arm, place). 출발 위치는 요청마다 다른 col/level/slot에 분산.
- 양쪽 모두 60초 한도에 한참 못 미친다. 포지션 16배 증가에 Lisp 약 3.5배, C# 약 2.3배 (고정 기동 비용이 큼).
- 고정 비용(`../docs/getting-started/delivery.lisp`): Lisp 약 0.32 s (SBCL + SHOP3 로드), C# 약 0.06 s. 따라서 16,384에서 순수 계획/파싱은 대략 Lisp 0.8 s, C# 0.1 s.
- 참고: 첫 측정(Lisp 0.54/1.35 s, C# 0.27/0.35 s)과 위 값은 **도메인과 문제가 다르다.** 재측정 전에 `gen-lab.py`가 바뀌었다(커밋 `9305c3a`): `move-labware`가 목적지로 갈 때 `go-to` 대신 도달 가능 여부를 확인하는 `go-to-dest` 메서드를 거치고, 이동 요청의 출발 위치가 요청마다 다른 오프셋(`(k * 37 + step // 3) % step`)으로 흩어진다. 그래서 두 측정의 차이를 캐시나 기기 부하만으로 설명할 수 없다. 같은 도메인에서도 실행마다 수십 % 흔들릴 수 있다.

## 결과 (`--hard`: 백트래킹)

r1이 먼저 나열되지만 이동 요청의 절반(짝수 번째 제외 홀수 번째)은 목적지에 도달하지 못한다(`cannot-reach`). 이 검사는 `!pick` 이후 `go-to-dest`에서만 이루어지므로 pick과 arm 이동이 전개된 뒤 백트래킹하여 r2가 처리한다. 최종 계획 32 스텝 중 r2가 16 스텝. 일치는 백트래킹 순서가 Lisp과 같다는 확인이기도 하다.

| 포지션 | 팩트 수 | 계획 스텝 | Lisp (s) | C# (s) | 일치 |
|---|---|---|---|---|---|
| 1,024 | 1,042 | 32 | 0.33 | 0.06 | MATCH |
| 4,096 | 4,114 | 32 | 0.39 | 0.08 | MATCH |
| 16,384 | 16,402 | 32 | 1.17 | 0.14 | MATCH |

백트래킹은 요청당 소수의 가지만 낭비하므로 비용 증가는 측정 오차 수준이다. 더 넓은 검색 공간은 별도 측정이 필요하다.

## 큰 탐색 (Lisp 원본 예제, 되돌아가기 많음)

랩 규모 측정은 탐색이 얕다. 계획이 길고 되돌아가기가 많은 Lisp 원본 예제 세 개로 따로 쟀다 (2026-12-04 재측정).

| 문제 | 계획 스텝 | Lisp (s) | C# Release (s) | C# / Lisp | C# Debug, 테스트 실행 중 (s) | 일치 |
|---|---|---|---|---|---|---|
| blocks p300 (`bw_ran_300_1`) | 1,931 | 6.9 | 4.8 | 0.70 | 약 18 | MATCH |
| depots pfile18 | 1,681 | 4.2 | 5.0 | 1.2 | 약 13 | MATCH |
| logistic 60 (`log-ran-60-1`) | 504 | 1.3 | 1.8 | 1.4 | 약 3 | MATCH |
| (고정 비용) `delivery.lisp` | 6 | 0.6 | 0.3 | — | — | MATCH |

- 측정 방법: 각 문제만 남긴 `.lisp` 파일(저장된 정답 결과 `tests/fixtures/{blocks,depots,logistic}/`에서 대상 문제 뒤의 문제를 잘라 냄, `plan.sh`·CLI 모두 마지막 문제를 푼다)을 Lisp는 `../scripts/lisp/plan.sh`, C#은 Release CLI(`dotnet src/Shop3.Cli/bin/Release/net10.0/Shop3.Cli.dll plan`)로 5회씩 실행한 wall time의 대푯값(5회 편차 ±0.1 s 이내). 기동·로드 포함. 계획은 `=====` 사이 블록을 글자 단위로 비교했다. 이날의 고정 비용(0.6/0.3 s)은 위 랩 규모 표를 잰 날(0.32/0.06 s)보다 커서, 시간은 같은 표 안에서만 비교한다.
- 결론: **Release에서 C#은 Lisp 원본의 0.7–1.4배 시간**이다. blocks에서는 빠르고, depots·logistic에서는 조금 느리다. 고정 비용(기동·로드)은 C#이 작다.
- 예전 평가표의 "C#이 약 3배 느림"(17초/13초/3초)은 테스트 프로젝트가 쓰는 **Debug 빌드** 값이었다. Debug는 Release보다 약 3.5–4배 느리다.
- 프로파일(최종 리뷰, `dotnet-trace`, p300 Release): 시간 대부분이 `Substitution.Apply`/`Compose`. 계획 단계마다 단일화자(unifier)가 깊이만큼 길어지는 Lisp 원본 구조(COMPOSE-SUBSTITUTIONS)를 그대로 옮긴 것이라 Lisp 원본도 복잡도가 같다. 수천 스텝 계획에서만 드러나며 실험실 목표(30단계)와는 무관하다.

## 도메인 요약

- 연산자: `!pick ?robot ?lw ?pos`, `!place ?robot ?lw ?pos`, `!move-arm ?robot ?from ?to`
- 상태: `(robot r1)(robot r2)`, `(arm-at ?robot ?pos)`, `(gripper-free ?robot)`, `(at ?lw ?pos)`, `(empty ?pos)`, `(move-request ?lw ?dest)`
- 메서드: `move-labware`는 전제조건 질의로 로봇(`(robot ?r)(gripper-free ?r)`)과 출발 위치(`(at ?lw ?src)`)를 찾고, `go-to` / `!pick` / `go-to` / `!place`로 분해. `do-moves`는 `move-request` 팩트를 재귀적으로 처리.

## 재현

```
scripts/bench/run.sh                      # 1024 4096 16384, 각 3회
scripts/bench/run.sh --hard               # 백트래킹 변형
scripts/bench/run.sh --sizes 16384 --runs 5
python3 scripts/bench/gen-lab.py --positions 16384 --empty 32 --moves 8 --out jenkins/tmp/bench/lab.lisp
```

생성 파일과 출력은 git 무시 디렉터리 `jenkins/tmp/bench/`에 저장된다 (`lab[-hard]-lisp-<N>.plan` / `lab[-hard]-cs-<N>.plan`을 비교).

## 한계

- 단일 도메인 측정, `:which :first`만 측정.
- 시간은 3회 중 최솟값이며 실행 간 편차가 있다.

## 상태에서 가능한 행동 나열: MixedState 인자별 색인 (ADR-038, 이슈 #35)

"계획 경로의 각 상태에서 적용 가능한 행동을 prover로 모두 나열하는 데 얼마나 걸리나?"를 잰 것이다. 엔진을 임베드해 계획 검사와 행동 추천에 쓸 때의 작업이다. HTN 탐색이 아니다.

- 2026-12-12, 위와 같은 기기, Release. 웜업 1회 뒤 3회 중 중앙값.
- 방법: 고전 탐색으로 계획을 하나 찾는다. 그 계획을 단계마다 적용하면서, 각 상태(시작과 끝 포함)에서 domain의 operator마다 precondition의 satisfier를 `TheoremProver.FindSatisfiers(justOne: false)`로 모두 구하고 head를 묶는다. 시간은 나열만 센다. 측정 코드는 저장소 밖의 임시 콘솔 앱(테스트 픽스처 `PickLab`, `RackLab`, `BlockerLab`을 함께 컴파일)으로 돌렸다.
- 원본은 master `7b8f3e2`의 `MixedState`다. 같은 측정 코드로 파일만 바꿔 쟀다.

| 문제 | 상태 / 행동 | 원본 | 색인 | 배수 |
|---|--:|--:|--:|--:|
| PickLab 20×30/400 load 1 | 4 / 1,917 | 1,365 ms | 45 ms | ×30 |
| PickLab 20×30/400 load 2 | 7 / 3,416 | 2,508 ms | 63 ms | ×40 |
| BlockerLab 자리 바꾸기, 바쁜 팔 4 | 7 / 133 | 2.1 ms | 0.9 ms | ×2.3 |
| RackLab 4랙 / 4 tube | 13 / 910 | 5,748 ms | 5,870 ms | 같음 |

- 프로파일(`dotnet-trace collect --profile cpu-sampling`, PickLab load 2, 원본): `TheoremProver.Dispatch` 포함 90.7%, `Unifier.UnifyRaw` 포함 59.3%(자체 32.2%), `MixedState.Candidates` 자체 0.26%. 비용은 `Candidates`가 predicate 전체를 내준 뒤 후보마다 하는 unify다. 색인을 넣은 뒤에는 prover 함수가 자체 시간 상위 8개에서 사라졌다.
- RackLab은 precondition의 앞쪽 literal에 묶인 인자가 없어 색인을 쓰지 못한다. 비용은 literal 순서에서 온다. RackLab 8랙 이상은 색인이 있어도 60초 안에 끝나지 않았다.
- 엔진을 복사해 쓰는 SLAB shop3-lwr에서 잰 값(#35): 계획 하나의 모든 상태 나열이 전체 중앙값 232 → 16–20 ms, ScaleLab 2,202–2,249 → 77–89 ms, Bioflow passage 547 → 36–40 ms. 계획 검사와 HTN refinement는 차이가 없었다.

## 단계마다 남기는 상태 사본: 동적 atom만 복사 (ADR-041, 이슈 #38)

"계획 하나를 걸으며 단계마다 상태 사본을 남기는 데 얼마나 드나?"를 잰 것이다(2026-12-12, 위와 같은 기기, Release, 웜업 1회 뒤 7회 중 중앙값). 위 행동 나열 측정과 같은 임시 콘솔 앱에서, 계획의 각 상태(시작과 끝 포함)마다 `Atoms()`와 `FluentAtoms(fluents)`를 한 번씩 불렀다.

| 문제 | 상태 | atom / 동적 atom | `Atoms()` 상태당 | `FluentAtoms()` 상태당 |
|---|--:|--:|--:|--:|
| PickLab 20×30/400 load 1 | 4 | 19,442 / 1,000 | 0.257 ms | 0.018 ms |
| PickLab 20×30/400 load 2 | 7 | 19,442 / 1,000 | 0.118 ms | 0.007 ms |
| RackLab 4랙 / 4 tube | 13 | 1,323 / 391 | 0.017 ms | 0.007 ms |
| RackLab 8랙 / 4 tube | 13 | 2,687 / 779 | 0.034 ms | 0.012 ms |
| BlockerLab 자리 바꾸기, 바쁜 팔 4 | 7 | 93 / 58 | 0.001 ms | 0.001 ms |

- 줄어드는 정도는 정적 atom의 비율을 따른다. PickLab은 도달 관계(`reachable`)가 정적 atom의 대부분이다.

## HybridShop3 goal task: action으로 푸는 고전 탐색

"목표만 주면, 고전 계획처럼 type으로 action을 줄이고 GBFS로 빠르게 찾나?"를 잰 것이다. 예제는 `samples/GettingStarted/Examples/HybridClassicalExample.cs`이고, `dotnet run -c Release --project samples/GettingStarted`로 다시 잴 수 있다 (2026-12-11, ADR-026 빌더 type으로 예제를 다시 쓴 뒤).

- 기기: Mac14,10 (Apple M2 Pro, 12코어), RAM 32 GB, macOS (Darwin 25.4), .NET SDK 10.0.404 (Release 빌드)
- 세계: 로봇 하나가 소포 N개를 방에서 방으로 옮긴다(한 번에 하나). 방 R개, 복도 R/2개가 한 줄로 이어진다. goal task 하나 `(:goal (and (at p1 roomR) …))`. goal method는 없다. `!move`, `!pick`, `!drop`은 `.Action(...)`으로 선언한 action이고, head 변수에 type이 붙어 있다(ADR-026). type 계층은 `TypeHierarchy`(place 아래 room·hallway, robot, package)를 `.Types(...)`로 등록한다. 정적 사실은 `ProblemBuilder.Objects(...)`가 넣는 type 사실과 `(connected ?a ?b)`, 정적 axiom은 계층에서 나온 `(place ?x)`다.
- 옵션: `MaxStepsPerGoal = 100`, 실행마다 `TimeLimit = 5 s`, `:which :first`. 깊이 우선 경로는 없어졌으므로(ADR-023) 비교 열이 없다.
- 시간: 프로세스 안 `FindPlans` 한 번의 wall time(Stopwatch). 기동은 빼고 JIT는 넣었다. `dotnet run` 3회, 아래는 가운데 값. 3회 값: (2, 4) 17/17/17 ms, (4, 8) 8/8/8 ms, (6, 12) 30/30/30 ms.

| (소포, 방) | 단계 | 시간 (ms) |
|---|---|---|
| (2, 4) | 14 | 17 |
| (4, 8) | 40 | 8 |
| (6, 12) | 84 | 30 |

- ADR-023 적용 직후(예제가 type 사실을 `pre:`에 직접 적고 계층을 `.Axiom`으로 적던 때)의 값은 14/36/88단계, 18/6/26 ms였다. 그 단계 수는 810d7a9 측정(아래 기록)과 같았다.
- 빌더 type으로 다시 쓴 뒤 (4, 8)은 36 → 40단계, (6, 12)는 88 → 84단계가 되었다. ground action 수는 같다((2, 4)에서 `!move` 10, `!pick` 8, `!drop` 8, `HybridClassicalExampleTests`가 고정한다). 원인은 precondition 안 type atom의 순서다. 같은 type atom을 예전처럼 맨 뒤에 적은 domain은 지금 problem(초기 사실의 순서가 바뀐 것)으로도 예전과 같은 88단계를 낸다(아래 "type이 grounding에 주는 효과"). atom 순서가 바뀌면 ground action이 만들어지는 순서가 바뀌고, GBFS가 h_FF 값이 같은 state 중 먼저 펼치는 것이 달라진다.
- 시간 차이((4, 8) 6 → 8 ms, (6, 12) 26 → 30 ms)는 계획 길이와 펼친 state가 달라진 것과 섞여 있어 type 문법의 비용으로 읽지 않는다. 엔진은 바뀌지 않았다.
- (2, 4)의 17 ms는 대부분 첫 실행의 JIT 시간일 것으로 본다((4, 8)이 8 ms인 것과 비교한 추정이며, JIT 시간을 따로 재지는 않았다).
- **계획은 가장 짧지 않다.** GBFS는 목표에 가까워 보이는 state부터 펼칠 뿐 길이를 최소화하지 않는다. (6, 12)의 84단계에는 소포를 중간 방(p1은 room3과 room9, p4는 room3)에 내려놓았다가 다시 드는 우회가 들어 있다. 계획 길이가 `MaxStepsPerGoal`(100)을 넘으면 고전 탐색은 그 계획을 내지 못한다.
- GBFS가 펼친 state 수(`GbfsSearch.Expansions`)는 `internal`이라 공개 API로 읽을 수 없어 기록하지 않았다. `PlanResult.Expansions`는 바깥 HTN 탐색의 수라서 이것과 다르다.

### type이 grounding에 주는 효과 (ADR-026)

"빌더에서 변수에 type을 붙이는 방식이 고전 탐색의 grounding과 GBFS에 도움이 되나?"를 잰 것이다 (2026-12-11, 위와 같은 기기, Release).

- 비교한 domain: 위 예제의 courier domain을 세 가지로 썼다. problem은 `HybridClassicalExample.Deliver`로 같다.
  - **A. type atom 맨 앞:** 지금 예제. head 변수에 type을 붙여 빌더가 type atom을 precondition 맨 앞에 넣는다.
  - **B. type atom 맨 뒤:** 같은 type atom을 `pre:`의 맨 뒤에 직접 적고, 계층은 `.Axiom`으로 적었다. A와 atom 집합은 같고 순서만 다르다.
  - **C. type atom 없음:** `(at …)`, `(connected …)`, `(hand-empty …)`처럼 type이 아닌 atom만 적었다.
- 잰 값: `Grounder.Ground` 한 번의 시간(7회 중 가운데 값), ground action 수, 로봇이 자기 자신을 집거나 내려놓는 action(`(!PICK R1 R1 …)`, `(!DROP R1 R1 …)`) 수, `FindPlans` 전체 시간(3회 중 가운데 값, `TimeLimit` 20 s, `MaxStepsPerGoal` 400)과 단계 수.
- 측정 코드는 임시 테스트로 돌리고 지웠다. 다시 재려면 `Shop3.Hybrid.Tests` 안에서 위 세 domain을 만들어 `Grounder.Compile`/`Grounder.Ground`와 `HybridShop3Library.FindPlans`를 부르면 된다(`GrounderTests.GroundOk`와 같은 방식).

| (소포, 방) | domain | ground action | 자기 자신을 집기/내려놓기 | grounding (ms) | 계획 (ms) | 단계 |
|---|---|---|---|---|---|---|
| (2, 4) | A | 26 | 0 | 1.4 | 2.1 | 14 |
| | B | 26 | 0 | 1.8 | 2.7 | 14 |
| | C | 66 | 12 | 1.8 | 2.3 | 6 (틀린 계획) |
| (6, 12) | A | 178 | 0 | 14.8 | 45.9 | 84 |
| | B | 178 | 0 | 46.4 | 36.9 | 88 |
| | C | 490 | 36 | 14.5 | 27.1 | 34 (틀린 계획) |
| (10, 20) | A | 458 | 0 | 18.6 | 87.7 | 215 |
| | B | 458 | 0 | 30.9 | 66.6 | 236 |
| | C | 1,298 | 60 | 55.7 | 115.9 | 76 (틀린 계획) |
| (16, 32) | A | 1,118 | 0 | 44.8 | 시간 초과 (20 s) | — |
| | B | 1,118 | 0 | 158.8 | 시간 초과 (20 s) | — |
| | C | 3,230 | 96 | 381.2 | 시간 초과 (20 s) | — |

- **type이 있으면 ground action이 약 2.8배 적고, 의미가 맞는 action만 남는다.** C에서는 소포가 `!move`의 robot 자리에 들어간다. (2, 4)에서 C가 찾은 6단계 계획은 `(!MOVE P1 ROOM1 HALL1) (!MOVE P1 HALL1 HALL2) (!MOVE P1 HALL2 ROOM4) (!MOVE P2 …) …`처럼 소포가 스스로 걸어가는 계획이다. 그래서 C의 짧은 계획과 짧은 시간은 A, B와 비교할 수 없다.
- **type atom을 맨 앞에 두면 grounding이 빨랐다.** A와 B는 ground action이 같지만, grounding 시간은 A가 1.3~3.5배 짧았다((2, 4)는 1.8 → 1.4 ms, (16, 32)는 158.8 → 44.8 ms). 한 변수짜리 type 사실(`(robot ?r)`, `(package ?p)`)이 먼저 후보를 좁혀 뒤의 조인이 덜 일하기 때문으로 본다(원인은 따로 확인하지 않았다).
- **GBFS 탐색 시간에는 type 덕이 거의 없다.** A의 계획 시간이 B보다 조금 길었는데, 순서가 바뀌어 다른(더 긴 것도 짧은 것도 있는) 계획을 찾았기 때문이다. (16, 32)에서는 세 domain 모두 20 s 안에 계획을 찾지 못했다. 이 크기에서 grounding은 수십~수백 ms라, 막히는 곳은 grounding이 아니라 GBFS와 h_FF 탐색이다.
- B가 예전 예제와 같은 88단계를 낸 것으로, 예제 단계 수가 바뀐 원인이 초기 사실의 순서가 아니라 precondition 안 atom의 순서임을 확인했다.

### lifted 고전 탐색 (ADR-027)

"grounding을 없앤 lifted 고전 탐색(ADR-027)이 받아들이는 기준을 넘나?"를 잰 것이다 (2026-12-11, 위와 같은 기기, Release). **결과: 기준 셋을 모두 넘었다. ADR-027을 APPROVED로 바꿨다.** 기준 1은 처음에 "지금 해결기의 2배 이내"였고 그 기준으로는 넘지 못했다(2.4배). 사용자가 "받아들일 만한 성능이면 배수로 판단하지 않는다"로 정해(2026-12-11), 기준 1을 "배달 (6,12) 전체 `FindPlans` 50 ms 미만(Release, 웜업 뒤 중앙값)"으로 바꿨다.

- 경우: 배달 예제 `HybridClassicalExample.Deliver(6, 12)`, 합성 랙 실험실 `RackLab.BuildProblem(랙, tube, 목표 tube)`. 모두 `MaxStepsPerGoal = 400`, `TimeLimit` 90 s.
- 시간: 프로세스 안 `FindPlans` 한 번의 wall time(Stopwatch). 같은 프로세스에서 배달은 15회, 랙 8·4랙은 5회, 16랙은 3회, 참고값은 1회 돌렸고 아래는 가운데 값이다. 배달 15회 중 하나는 39.5 ms로 튀었고 나머지는 23.2~24.7 ms였다.
- 내부 값은 `GoalTaskReducer.Solver.Stats`에서 읽었다(측정 당시에는 internal이었다. ADR-044부터 `ClassicalGoalSearch.Stats`는 공개다). projection과 도달 검사는 `Plans` 호출마다 한 번, 노드당 시간은 successor(작업용 state 준비 + `LiftedSuccessors.Expand`)와 h_FF를 펼친 노드 수로 나눈 값이다.
- 기준선은 Task 1에서 같은 기기로 잰 지금 해결기(pre-grounding) 값이다.
- 측정 코드는 임시 테스트(`TmpAcceptance.cs`)로 돌리고 지웠다.

| 경우 | 기준선 | 새 시간 | 계획 길이 (기준선 → 새) | projection | 도달 검사 (결과) | 펼친 노드 | 노드당 successor | 노드당 h |
|---|---|---|---|---|---|---|---|---|
| 배달 (6, 12) | 10 ms | **24.3 ms** | 84 → 70 | 0.49 ms | 2.7 ms (가능) | 248 | 70 µs | 5.6 µs |
| 랙 8 / 96 / 2 | 40.7 s 뒤 `ClassicalLimits` 예외 | 92 ms | — → 8 | 1.9 ms | 12 ms (가능) | 14 | 4.9 ms | 0.56 ms |
| 랙 4 / 48 / 6 | 5,976 ms | 34 ms | 18 → 16 | 0.56 ms | 1.6 ms (가능) | 18 | 1.6 ms | 0.05 ms |
| 랙 16 / 192 / 4 | 90 s 시간 초과 | 167 ms | — → 12 | 1.2 ms | 15 ms (가능) | 26 | 5.5 ms | 0.05 ms |

참고값("여러 물체를 옮기는" 경우, 안내 품질 지표. 기준이 아니다):

| 경우 | 결과 | 펼친 노드 | 노드당 successor | 노드당 h |
|---|---|---|---|---|
| 랙 8 / 96 / 10 | 204 ms, 24단계 | 30 | 4.9 ms | 1.6 ms |
| 배달 (16, 32) | 90 s 시간 초과, 계획 없음 | 736,806 | 116 µs | 2.1 µs |

**기준 판정**

| 기준 | 값 | 판정 |
|---|---|---|
| 1. 배달 (6, 12) 전체 `FindPlans` 50 ms 미만 (2026-12-11 결정) | 24.3 ms | 넘음 |
| (처음 기준) 1. 배달 (6, 12) ≤ 2 × 기준선 (20 ms) | 24.3 ms (기준선 10 ms의 2.4배) | 넘지 못함 (기록) |
| 2. 랙 8랙이 1초 안에 유효한 계획 | 92 ms, 8단계 | 넘음 |
| 3. 전체 테스트 통과 | `Shop3.Hybrid.Tests` 261, `Shop3.Tests` 1,027 (OracleLarge 제외) 모두 통과 | 넘음 |

- **계획 길이:** 기준선보다 긴 경우는 없다. 배달 (6, 12)는 84 → 70단계, 랙 4/48/6은 18 → 16단계로 짧아졌다. 랙 8랙과 16랙은 기준선이 계획을 내지 못했다.
- **이슈 #21 코멘트의 기준과 비교:** 준비 시간(projection + 도달 검사)은 모든 경우 16 ms 이하로 "1초 미만"보다 작다. 노드당 비용(successor + h)은 배달 0.08 ms, 랙 1.6~5.5 ms로 "수 ms" 안이다.
- **배달이 느린 곳:** 노드 수(248)는 작지만 노드당 successor가 70 µs다. 그 안에서 큰 몫은 플래너의 theorem prover가 precondition의 satisfier를 찾는 시간(노드당 약 37 µs)과, 후보마다 `OperatorApplication.Apply`로 다음 state를 만드는 시간(노드당 약 19 µs)이다. 지금 해결기는 grounding한 ground action을 id로 훑었으므로 노드당 비용이 훨씬 작았다. 준비 시간(약 3 ms)과 h(1.4 ms)는 작은 몫이다.
- **배달 (16, 32):** 지금 해결기도 20 s 안에 풀지 못했다(위 "type이 grounding에 주는 효과"). 새 해결기는 90 s 동안 노드 73만 개를 펼치고도 계획을 찾지 못했다. h_FF의 안내가 이 크기에서 약하다.

**작업용 state를 만드는 비용 조정 (spec 8장, 구현자 재량)**

처음 기준 1(2배 이내)을 넘으려고 노드당 successor 비용을 줄였다(커밋 `perf(hybrid): reuse one working state across search nodes`).

- 바꾼 것: GBFS는 노드마다 정적 atom 전체와 노드의 동적 atom으로 새 `MixedState`를 만들었다. 이제 `LiftedSuccessors.Load`가 정적 atom을 담은 state 하나를 재사용하고, 노드의 동적 atom만 id 순서로 바꿔 넣는다. 술어마다 atom 목록의 순서가 새로 만든 state와 같으므로 satisfier와 후보 순서도 같다. 새 테스트 두 개가 이를 확인한다(`Load`와 `Materialize`의 펼침 결과·순서·다음 state가 같다, `Expand`의 head 순서가 prover가 각 conjunction에 주는 순서와 같다).
- 결과(배달 (6, 12), 데운 뒤 가운데 값): 전체 약 26 ms → 22~24 ms, 노드당 successor 80 µs → 63~70 µs. 작업용 state를 만드는 시간(약 2.6 ms)이 거의 없어졌다. 랙 실험실은 측정 간 흔들림보다 큰 변화가 없었다(비용이 prover의 satisfier 찾기에 있다).
- 시도했다가 되돌린 것: conjunction을 동적 앞부분과 정적 뒷부분으로 나눠 뒷부분의 답을 재사용했다. 배달은 빨라지지 않았고 랙 실험실은 느려졌다(랙 8랙 노드당 successor 약 4 ms → 8 ms). 비용이 정적 atom이 아니라 동적 atom의 조인에 있었다.
- 남은 비용은 플래너의 theorem prover와 `OperatorApplication.Apply`다. `Apply`로 다음 state를 만드는 것은 ADR-027 Constraint다. prover 대신 고전 탐색 전용 조인을 쓰려면 prover와 같은 satisfier 순서를 내는 새 증명 코드가 필요하다. 이는 작업용 state 비용 조정(구현자 재량)을 넘는 설계 변경이라 여기서 멈췄다. `MaxReachabilityAtoms` 기본값은 바꾸지 않았다(배달의 도달 검사는 2.7 ms다).

**변수 목표 (최종 리뷰 I1, 2026-12-11)**

"t1을 rack N의 아무 slot에"를 `(and (tube-in t1 ?s) (slot-of ?s rackN))`로 쓰면, 고치기 전에는 ground 목표보다 수십 배 느렸다.

- 원인 1: projection이 목표의 literal을 하나씩 따로 봤다. t1은 rack7에 있으므로 `(tube-in t1 r7s1)`이 참이라, 목표가 이미 참인 것처럼 하위 목표를 하나도 만들지 않았다. 그래서 목표 대안이 0개이고 h가 모든 노드에서 "모름"이었다. 탐색이 안내 없이 돌았다.
- 원인 2: 도달 검사의 지름길(다음 층이 목표에 닿는지 미리 보기)이 ground 목표에만 쓰였다. 그래서 목표 층의 전체 조인(들고 있는 tube 전부 × 빈 slot 전부, 약 18,000 atom)을 다 했다.
- 고친 것(커밋 `fix(hybrid): seed goal projection jointly; lookahead for statically bound goals`):
  - projection은 변수가 있는 목표 연언을 join 순서로 함께 증명한다. 정적 `(slot-of ?s rack8)`이 `?s`를 rack8의 96 slot으로 묶고, 그 96개의 `(tube-in t1 r8sK)`가 하위 목표이자 목표 대안이 된다.
  - 도달 검사의 지름길은 정적 literal을 시작 state에서 묶은 뒤 동적 literal이 ground가 되는 목표에도 쓴다(묶음마다 같은 정확한 확인). 지름길은 "가능"만 앞당기므로 "불가능" 판정은 그대로다.
- 측정: 위와 같은 기기, Release, 같은 프로세스에서 한 번 데운 뒤 3회의 가운데 값. `MaxStepsPerGoal = 400`. 측정 코드는 임시 테스트로 돌리고 지웠다.

| 경우 | 전 | 후 | projection (전 → 후) | 도달 검사 (전 → 후) | 펼친 노드 (전 → 후) | 계획 길이 |
|---|---|---|---|---|---|---|
| ground `(tube-in t1 r8s96)`, 8랙 / 96 tube | 95 ms | 94 ms | 1.5 → 1.5 ms | 17 → 17 ms | 12 → 12 | 6 |
| 변수, 4랙 / 48 tube, rack4 | 697 ms | **42 ms** | 0.2 → 5.9 ms | 262 → 11 ms | 158 → 8 | 6 |
| 변수, 8랙 / 96 tube, rack8 | 2,431 ms | **45 ms** | 5.8 → 5.3 ms | 1,056 → 10 ms | 207 → 12 | 6 |
| 변수, 16랙 / 192 tube, rack16 | 6,118 ms | **108 ms** | 0.7 → 6.9 ms | 2,372 → 22 ms | 207 → 20 | 6 |

- ground 목표는 그대로다(그 경로는 바꾸지 않았다).
- 남은 비용: 정적 literal이 묶지 않는 변수(예: `(tube-in ?t ?s)`의 `?t`)가 있는 목표는 여전히 projection이 pattern 하위 목표를 쓰고, 도달 검사의 지름길도 쓰지 못한다. 이런 목표는 재지 않았다. ground 목표나 goal method로 나누는 것을 권한다(`docs/hybrid.md` 5장).
- 도달 검사의 예산은 atom 수만 센다. 조인 시간은 세지 않는다. 그래서 예산 안에서도 큰 조인이 수 초 걸릴 수 있다(위 "전"의 도달 검사). 그 동안에도 `TimeLimit`은 층마다 action마다 확인한다.

이슈 #21 코멘트의 2·3번(계획 길이 상한 분리, 결과 구분, 공개 API, 진행 상황, 상태 수 한도, 취소)은 이 측정의 범위 밖이다. 후속 ADR-029(계획 길이 상한과 결과 구분)과 ADR-030(공개 탐색 API, 진행 상황, 상태 수 한도, 취소)로 다룬다.

**규모 탐침: 3초 운영 범위 (2026-12-11, 커밋 53980a7)**

사용자 결정: 고전 탐색을 더 키우지 않고, 3초 안에 끝나는 범위를 정의한다. 그 결론은 `docs/hybrid.md` 5장 "3초 운영 범위"에 있고, 아래는 그 근거 측정이다.

- 환경: Apple M2 Pro, .NET 10.0.404, Release. `Shop3Library.FindPlans`를 새 `GoalTaskReducer`로 돌렸고 `TimeLimit` 30 s. 첫 실행은 웜업이고, 8 s 이하면 3회 더 돌려 중앙값을 적었다. 시간 초과와 8 s 넘는 경우는 1회. 모든 경우에서 마지막 state가 원래 goal 전체를 만족하는지 theorem prover로 확인했다.
- 랙 실험실: `RackLab.BuildProblem(R, tube, k)`, tube = 96·(R−1)/2. 최적 계획 길이는 4 + 2k이고 찾은 계획은 모두 최적이었다.

A. 크기 훑기, goal 하나 (`MaxStepsPerGoal` = 4k+10). 단위 ms, 괄호는 계획 길이 / 펼친 노드. "시간 초과"는 기본 상한 20에서 같은 경우가 30 s 시간 초과였다는 뜻이다.

| 랙 R \ goal tube k | 1 | 2 | 4 | 8 | 16 | 32 |
|---|---|---|---|---|---|---|
| 2 | 5.2 | 8.3 | 13.7 | 26.2 | 52.3 (시간 초과) | 106.4 (시간 초과) |
| 4 | 14.1 | 18.4 | 27.4 | 46.0 | 87.7 (시간 초과) | 168.0 (시간 초과) |
| 8 | 53.4 | 59.7 | 79.8 | 119.6 | 204.0 (시간 초과) | 383.3 (시간 초과) |
| 16 | 214.7 | 270.3 | 330.3 | 441.5 | 670.5 (시간 초과) | 1,137.5 (시간 초과) |
| 32 | 776.1 | 1,018.1 | 1,494.2 | 2,132.0 | 2,910.0 (시간 초과) | 4,470.0 (시간 초과) |

- 계획 길이는 4+2k(6, 8, 12, 20, 36, 68), 펼친 노드는 계획 길이 + 약 O(R)이다(R=32: k=1에서 17, k=8에서 50, k=32에서 98).
- 노드당 시간(successor + h): R=2 0.6~1.5 ms, R=8 3~5 ms, R=16 10~13 ms, R=32 36~44 ms. 준비(projection + 도달 검사)는 R=32에서도 165 ms 이하다.
- 기본 상한 20에서 계획이 20단계 이하(k ≤ 8)면 결과가 같다. k ≥ 16이면 모든 랙 크기에서 30 s 시간 초과다.

B. goal을 순서 있는 goal task로 쪼갰을 때 (기본 상한 20). 조각마다 tube c개. 단위 ms, 모두 최종 goal 만족. "단일"은 상한을 계획 길이에 맞춘 한 덩어리다.

| R | k | 단일 | c=1 | c=2 | c=4 |
|---|---|---|---|---|---|
| 2 | 8 | 26.2 | 88.0 | 46.9 | 41.4 |
| 2 | 32 | 106.4 | 123.8 | 108.9 | 99.1 |
| 8 | 8 | 119.6 | 159.4 | 134.9 | 127.1 |
| 8 | 32 | 383.3 | 518.6 | 438.3 | 407.8 |
| 16 | 8 | 441.5 | 539.6 | 476.4 | 452.1 |
| 16 | 32 | 1,137.5 | 1,610.5 | 1,345.9 | 1,245.5 |
| 32 | 8 | 2,132.0 | 1,950.0 | 1,770.4 | 1,689.5 |
| 32 | 32 | 4,470.0 | 5,443.0 | 4,652.6 | 4,282.5 |

- 계획 길이는 단일과 같다(모두 최적). 단일 대비 시간은 −15%~+40%다. 작은 goal에서는 조각마다 드는 준비 비용이 커서 느리다(R=2, k=4, c=1: 62 ms 대 14 ms). R=32, k=32의 준비 시간은 단일 165 ms, c=4 446 ms, c=2 783 ms, c=1 1,468 ms다.
- 노드당 비용은 쪼개도 그대로라서, 큰 랙 실험실의 한계(노드당 비용)는 쪼개도 줄지 않는다.

C. 배달 `HybridClassicalExample.Deliver(소포, 방)` (단위 ms, 계획 길이, 펼친 노드):

| 경우 | 쪼갬 | 상한 | 결과 |
|---|---|---|---|
| (6,12) | 단일 | 400 | 17.4 ms, 70단계, 248 |
| (6,12) | c=1 | 20 | 24.0 ms, 68단계, 207 |
| (6,12) | c=2 | 20 | 계획 없음, 2,621 ms |
| (6,12) | c=2 | 100 | 726 ms, 68단계, 11,913 |
| (8,16) | 단일 | 400 | 91.7 ms, 110단계, 1,170 |
| (8,16) | c=1 | 20 | 62.8 ms, 107단계, 494 |
| (8,16) | c=2 | 20 | 계획 없음, 6,434 ms |
| (8,16) | c=2 | 100 | 16,998 ms, 107단계, 243,148 |
| (16,32) | 단일 | 400 | 시간 초과 30 s (245,867 노드) |
| (16,32) | c=1 | 20 | 계획 없음, 25,702 ms |
| (16,32) | c=1 | 100 | 2,008 ms, 343단계, 12,061 |
| (16,32) | c=2 | 100 | 시간 초과 30 s |

- 노드당 비용은 55~120 µs로 싸지만 펼친 노드가 goal 크기에 따라 폭발한다(248 → 1,170 → 24만 이상). h_FF의 안내가 한계다.
- c=2의 폭발 원인: 뒤 조각이 앞 조각이 남긴 state에서 h_FF 평탄 구간에 놓인다. (6,12)에서 첫 조각 {p1,p2}는 단독으로 58노드, 26단계라 상한 20에는 들어가지 않고(44k 노드를 다 훑고 2.9초), 상한 30~400에서는 전체가 11,913노드로 같다. 즉 원인은 상한이 아니다.
- 상한 20은 배달에서도 함정이다. 계획이 상한보다 길면 "계획 없음"까지 2.5~26초가 걸린다.
- 쪼갠 goal 사이에 앞 결과를 지키는 장치는 없다. 이 fixture에서는 목표끼리 간섭하지 않아 모든 경우 최종 goal을 만족했다.

### join 순서 (ADR-030, 이슈 #24)

"변수를 공유하지 않는 동적 atom 둘을 먼저 증명하는 join 순서가 큰 실험실에서 얼마나 비싼가, 고치면 얼마나 주나?"를 잰 것이다(2026-12-11, 위와 같은 기기, Release). 이슈의 실험실 도메인은 이 저장소에 없다. 그래서 같은 `!Pick` 모양의 합성 도메인 `PickLab`(`tests/Shop3.Hybrid.Tests/Classical/PickLab.cs`)으로 재현했다.

- `PickLab Z×S/L`: zone Z개, zone마다 nest S개, labware L개. zone 안에서는 모든 nest가 서로 닿고, nest 1(transfer)이 이웃 zone의 nest 1에 닿는다. `load k`: 마지막 labware k개를 다음(빈) zone의 맞는 nest로 옮긴다(labware당 3단계).
- 측정 조건: `MaxStepsPerGoal = 400`, `TimeLimit` 30 s, 웜업 뒤 1회. 부하 평균이 3~4로 다른 작업이 함께 돌았다. 그래서 단일 값의 잡음이 크다(배달 (6,12)은 같은 코드에서 약 28 ms와 약 50 ms 두 값 사이를 오갔다). 랙과 배달은 변경 전(HEAD `ac9f6a0`)과 변경 후를 번갈아 돌려 비교했다.
- 측정 코드는 임시 테스트로 돌리고 지웠다. 회귀 시험은 `ClassicalIntegrationTests.PickLab_DisjointDynamicAtoms_PlansWithinTenSeconds`다. 변경 전 코드에서는 10 s 시간 초과로 실패한다.

**PickLab 20×30/400** (nest 600개, 동적 atom 1,000개, `reachable` 17,438개)

| 단계 | load 1 | load 6 | 노드당 successor | 도달 검사 | projection (load 1 → 6) |
|---|---|---|---|---|---|
| 변경 전 (ADR-027 고정 순서) | 28.0 s | 시간 초과 (load 2·4·6 모두) | 2,591 ms | 20.1 s | 153 → 832 ms |
| 1단계: 묶인 변수를 공유하는 literal 먼저 | 3.2 s | 9.5 s | 356 ms | 1.9 s | 154 → 838 ms |
| 2단계: + projection이 건너뛴 뒤 순서를 다시 고름 | 3.0 s | 9.0 s | 334 ms | 1.9 s | 90 → 468 ms |
| 최종: 비용 모델 + projection은 묶인 동적 literal 먼저 | **1.0 s** | **2.9 s** | **90~102 ms** | **0.6 s** | **44 → 206 ms** |

- 모든 경우 계획 길이는 3k단계이고, 계획을 적용한 마지막 state가 목표를 만족했다.
- `PickLab 10×20/120`: 변경 전 load 1이 1.4 s(노드당 115 ms, 도달 검사 976 ms), 최종이 0.5 s(노드당 16 ms, 도달 검사 385 ms)다.
- projection action 수는 최종과 변경 전이 같다(load 1부터 6까지 1,453 / 2,726 / 5,452 / 8,178). 비용 모델만 쓰고 projection의 동적 literal을 먼저 두지 않았을 때는 7,720 / 14,480 / 23,110 / 31,740개로 커졌고, 노드당 h가 4배가 되었다(ADR-030 Context).

**1단계 규칙의 랙 실험실 회귀와 비용 모델**

1단계 규칙은 랙 실험실을 두 배 느리게 했다. `MixedState`는 인자 색인이 없어서, `?s`가 묶인 `(slot-of ?s ?r)`도 slot 전부를 훑기 때문이다. 비용 모델로 바꾼 뒤에는 변경 전보다 빨라졌다. 아래는 같은 시간대에 번갈아 잰 중앙값(5회)이다.

| 경우 | 변경 전 | 1단계 규칙 | 최종 | 노드당 successor (전 → 1단계 → 최종) |
|---|---|---|---|---|
| 랙 16 / 192 / 4 | 160~164 ms | 310~357 ms | **51~54 ms** | 5.2 → 11.6 → 1.4~1.6 ms |
| 랙 8 / 96 / 10 | 106~108 ms | 174~195 ms | **58 ms** | 3.1 → 5.7 → 1.5 ms |
| 랙 8 / 96 / 2 | 53~65 ms | 79~87 ms | 39~42 ms | — |
| 랙 8 / 96 변수 목표 | 35 ms | 50~51 ms | 23~28 ms | — |

**ADR-027 받아들이는 기준**

| 기준 | 최종 | 판정 |
|---|---|---|
| 1. 배달 (6,12) 50 ms 미만 | 28~53 ms (변경 전 같은 시간대 28~51 ms). 탐색 안의 시간(projection 0.5~1 ms, 도달 검사 2.5~3 ms, 노드당 63~87 µs × 248)은 변경 전과 같다 | 부하 때문에 이 기기에서는 판정할 수 없다. 변경 전후 차이는 없다 |
| 2. 랙 8랙 1초 안 | 39~42 ms, 8단계 | 넘음 |
| 3. 전체 테스트 | `Shop3.Hybrid.Tests` 272, `Shop3.Scenarios` 15 통과 | 넘음 |

**시도했다가 되돌린 것: 정적 join 캐시 (이슈 코멘트 3단계)**

achiever의 정적 나머지 join을 (연언, 증명한 literal, 묶인 값)으로 캐시했다. 캐시가 있을 때와 없을 때 projection이 같다는 것은 확인했다. 그러나 PickLab에서 projection 시간이 바뀌지 않았다(load 1~6에서 45~222 ms, 캐시 전 44~206 ms). projection 시간이 목표 수에 비례하는 것은 projection 자체가 목표 수에 비례해 커지기 때문이었다. 정적 join을 반복하는 비용은 원인이 아니었다. 그래서 되돌렸다. 이슈의 도메인처럼 정적 axiom(`is-a`, `containable`)을 증명하는 데 비용이 큰 경우에는 다시 잴 만하다.

**남은 비용**

- 노드당 successor 약 90 ms는 `!pick`의 satisfier를 찾는 비용이다. labware 400개마다 빈 자리를 찾는 일은, 인자 색인이 없는 state에서는 어떤 순서로도 수만 번의 확인이 필요하다. state에 색인을 두는 것은 ADR-025의 범위다.
- 도달 검사 0.6 s도 같은 join을 층마다 한다.

### 색인 join successor (ADR-033)

"successor의 양의 literal을 prover 대신 고전 탐색 전용 인자 색인으로 join하면 얼마나 주나?"를 잰 것이다(2026-12-12, 위와 같은 기기, Release, 웜업 뒤 3회 중 중앙값). 변경 전은 master `d3d1491`을 별도 worktree에 두고 같은 측정 코드로 번갈아 돌렸다. 부하 평균은 2.6~5.5였다.

- `RackSlot 20×30`: 이슈 #24 코멘트의 `!PickFromRackSlot` 모양(조건 12개, 그중 동적 3개)을 재현한 합성 도메인. zone 20개 × nest 30개, zone마다 slot 24개짜리 rack 2개, tube 480개, plate 120개. 측정 코드와 함께 임시로 두고 지웠다.
- 측정 코드는 임시 테스트로 돌리고 지웠다. 회귀 시험은 `LiftedSuccessorsTests.Expand_IndexedJoin_*`(prover와 같은 head 집합)다.

| 경우 | 변경 전 총 시간 | 변경 후 총 시간 | 펼침당 successor (전 → 후) | 도달 검사 (후) |
|---|--:|--:|--:|--:|
| PickLab 20×30/400 load 1 | 915 ms | **703 ms** | 93 → **17 ms** | 574 ms |
| PickLab 20×30/400 load 2 | 1,262 ms | **811 ms** | 90 → **13.5 ms** | 573 ms |
| RackSlot 20×30 (1단계 계획) | 528 ms | **290 ms** | 488 → **246 ms** | 9 ms |
| 랙 8 / 96 / 4 | 26 ms | 27 ms | 1.1 → 1.1 ms | 4 ms |
| 랙 16 / 720 / 4 | 51 ms | 56 ms | 1.6 → 1.8 ms | 4 ms |
| 랙 16 / 720 / 16 | 148 ms | 146 ms | 2.6 → 2.6 ms | 5 ms |

- 계획 길이와 펼친 노드 수는 모든 경우 변경 전과 같았다.
- 랙 실험실은 바뀌지 않는다. type이 axiom이라(ADR-026) 연언이 prover로 남기 때문이다. 원래 노드당 1~3 ms라 병목도 아니다.
- **join만 비교하면** (실제 탐색 경로의 노드 12개, 임시 프로토타입): PickLab 20×30/400 78 → 2.1 ms(37배), PickLab 10×20/120 10.4 → 1.5 ms(7배), RackSlot 276 → 14 ms(20배). 펼침당 successor가 그만큼 줄지 않는 것은 남은 비용이 `OperatorApplication.Apply`이기 때문이다. ground head마다 precondition 전체를 다시 증명하고 effect를 적용한다(RackSlot은 successor 6,993개에 약 230 ms).
- **남은 비용:** PickLab은 이제 도달 검사가 총 시간의 약 80%다. 도달 검사는 prover로 join한다. → ADR-034가 줄였다(아래).
- **덧붙여 발견한 것:** `PickLab 10×20/120`에서 w120을 z10n2로 옮기는 목표는 변경 전후 모두 도달 검사만 약 20 s 걸린 뒤 "계획 없음"이었다. 도달 불가능을 증명하는 데 closure를 끝까지 키우는 비용이다. 이 ADR과 무관하다. → ADR-034 뒤 약 1.1 s(아래).

### 색인 join 도달 검사 (ADR-034)

"도달 검사의 층 join도 색인 join으로 하면 얼마나 주나?"를 잰 것이다(2026-12-12, 위와 같은 기기, Release, 웜업 뒤 3회 중 중앙값). ADR-033 적용 뒤(`11393f7`)의 코드에서 `RelaxedReachability.Check`의 `indexedJoin` 기본값만 바꿔 번갈아 두 번씩 돌렸다. 부하 평균은 3.3~4.6이었다. 측정 코드는 임시 테스트로 돌리고 지웠다. 회귀 시험은 `RelaxedReachabilityTests.*_IndexedJoin_SameVerdictAsTheProver_AtEveryBudget`(예산을 바꿔 가며 prover와 같은 판정)다.

| 경우 | 변경 전 총 시간 | 변경 후 총 시간 | 도달 검사 (전 → 후) |
|---|--:|--:|--:|
| PickLab 20×30/400 load 1 | 704~713 ms | **154~157 ms** | 573~584 → **33~35 ms** |
| PickLab 20×30/400 load 2 | 797~807 ms | **274~287 ms** | 560~567 → **36~37 ms** |
| PickLab 10×20/120, w120 → z10n2 (도달 불가능) | 19.6~19.8 s | **1.1 s** | 19.6~19.8 s → **1.1 s** |
| RackSlot 20×30 | 286~292 ms | 293~301 ms | 7~9 → 10~12 ms |
| 랙 8 / 96 / 4 | 25~26 ms | 30 ms | 2~4 → 2 ms |
| 랙 16 / 720 / 4 | 51~52 ms | 54~55 ms | 5 → 4~5 ms |
| 랙 16 / 720 / 16 | 144~146 ms | 138~144 ms | 7~10 → 3~5 ms |

- 계획 길이, 펼친 노드 수, 판정은 모든 경우 변경 전과 같았다.
- PickLab 20×30/400 load 1의 도달 검사를 나눠 재면(Debug), 변경 전에는 약 2,000 ms 중 층 join이 약 1,990 ms였다. satisfier는 3층에서 13,856개로 전후가 같고, join은 약 23 ms로 줄었다. 색인을 만드는 데는 약 5 ms가 든다.
- 랙 실험실과 RackSlot의 차이는 측정 잡음 범위다. 랙 실험실은 대부분의 연언이 axiom 때문에 prover로 남고, RackSlot은 원래 도달 검사가 짧다.
- **남은 비용:** PickLab 20×30/400 load 1은 이제 projection 약 46 ms, 도달 검사 약 35 ms, 펼침당 successor 약 16 ms × 3이다. 도달 불가능 증명의 남은 1.1 s의 내역은 아직 재지 않았다.

### h가 null일 때의 대체 잎 (ADR-035)

"목표 자리를 막은 물체를 치워야 하는 문제에서 h가 null이 되어 탐색이 평지에 갇히는가, 대체 잎이 풀어 주나?"를 잰 것이다(2026-12-12, 위와 같은 기기, Release, 웜업 뒤 3회 중 중앙값, 5초 제한). master `70ea681`을 별도 worktree에 두고 같은 측정 코드로 번갈아 두 번씩 돌렸다. 측정 코드는 임시 테스트로 돌리고 지웠다. 회귀 시험은 `BlockerLabTests`다.

- `BlockerLab`(`tests/Shop3.Hybrid.Tests/Classical/BlockerLab.cs`): arm1이 `dst`를 막은 blocker를 `spare`로 치우고 f1을 `dst`에 놓는다(4단계). 바쁜 팔은 저마다 nest 8개 위의 labware 4개를 옮긴다. 이슈 #24 코멘트의 Bioflow "next flask" 모양이다.

| 경우 | 변경 전 | 변경 후 | 확장 (전 → 후) |
|---|--:|--:|--:|
| BlockerLab, 바쁜 팔 2 | 계획 없음 | **1 ms, 4단계** | 30,000회에도 못 품 → **12** |
| BlockerLab, 바쁜 팔 4 | 계획 없음 | **4~6 ms, 4단계** | → **20** |
| PickLab 20×30/400 load 1 / 2 | 155 / 283 ms | 153~161 / 274~286 ms | 3 / 6 → 같음 |
| 랙 8 / 96 / 4 | 30~32 ms | 24~26 ms | 18 → 같음 |
| 랙 16 / 720 / 4 | 55~61 ms | 54~55 ms | 26 → 같음 |
| 랙 16 / 720 / 16 | 140~141 ms | 143~147 ms | 50 → 같음 |
| RackSlot 20×30 | 308 ms | 294~316 ms | 1 → 같음 |

- 계획 길이는 모든 경우 같았다. 차이는 측정 잡음 범위다.
- 랙 16/720/16의 h 시간은 약 9 → 12 ms다. 랙 실험실에는 h가 null인 state가 수천 개 있어서 두 번 잰다. 확장 수는 같았다.
- 시제품으로 잰 대안: 대체 잎을 늘 쓰면 BlockerLab은 같게 풀리지만, 랙 16/720/16이 확장 50 → 65회, 142 → 196 ms로 나빠졌다(ADR-035 Context).

### helpful action과 두 open list (ADR-036)

"진전하는 이동이 h를 올리는 문제(자리 바꾸기)도 평지에 갇히지 않는가, 그 대가는?"을 잰 것이다(2026-12-12, 위와 같은 기기, Release, 웜업 뒤 3회 중 중앙값, 5초 제한). master `70ea681`(별도 worktree), ADR-035만, ADR-035 + ADR-036을 같은 측정 코드로 번갈아 두 번씩 돌렸다. 측정 코드는 임시 테스트로 돌리고 지웠다. 회귀 시험은 `BlockerLabTests`와 `LiftedGbfsTests`다.

- `BlockerLab.BuildSwapProblem`: arm1이 `p1`의 a와 `p2`의 b를 `spare`를 거쳐 맞바꾼다(6단계). 바쁜 팔은 위와 같다. b를 `spare`에 두면 projection이 모르는 자리라 h가 4 → 5로 오른다.

| 경우 | master | ADR-035 | ADR-035 + 036 | 확장 (master / 035 / 036) |
|---|--:|--:|--:|--:|
| 막는 물체, 바쁜 팔 2 | 계획 없음 | 1 ms | 0~1 ms | 약 5만 / 12 / **4** |
| 막는 물체, 바쁜 팔 4 | 계획 없음 | 3~4 ms | 1 ms | 약 2.7만 / 20 / **4** |
| 자리 바꾸기, 바쁜 팔 2 | 계획 없음 | 계획 없음 | **1 ms, 6단계** | 약 5만 / 약 5만 / **12** |
| 자리 바꾸기, 바쁜 팔 4 | 계획 없음 | 계획 없음 | **2~3 ms, 6단계** | 약 2.7만 / 약 2.8만 / **12** |
| PickLab 20×30/400 load 1 / 2 | 155~220 / 267~272 ms | 152~165 / 268~271 ms | 149~174 / 276~292 ms | 3 / 6, 모두 같음 |
| 랙 8 / 96 / 4 | 30~31 ms | 24~26 ms | 24~33 ms | 18 / 18 / **13** |
| 랙 16 / 720 / 4 | 56~58 ms | 51~54 ms | 45 ms | 26 / 26 / **13** |
| 랙 16 / 720 / 16 | 136~138 ms | 138~145 ms | 140~141 ms | 50 / 50 / **37** |
| RackSlot 20×30 | 299~307 ms | 291~298 ms | 288~289 ms | 1, 모두 같음 |

- "계획 없음"은 5초 안에 찾지 못한 것이다. 계획 길이는 찾은 경우 모두 같았다.
- 첫 시제품은 추천을 가리기 위해 자식마다 state 전체를 부모와 비교했다. 그러면 자식이 많은 RackSlot에서 h 시간이 16 → 92 ms, 랙 16/720/16에서 9 → 33 ms로 늘었다. successor가 add한 atom id를 함께 내게 바꾼 뒤(`Successor.Added`)에는 17 ms와 11 ms로, 변경 전과 같다.

### achiever binding을 시작 state에서 참인 것으로 좁히기 (ADR-037)

"손에 물체를 든 채 시작하는 문제에서 projection이 찬 자리 수만큼 커지는가, 규칙이 막아 주나?"를 잰 것이다(2026-12-12, 위와 같은 기기, Release, 웜업 뒤 3회 중 중앙값). master `e4f00c7`과 같은 측정 코드로 번갈아 돌렸다. 측정 코드는 임시 테스트로 돌리고 지웠다. 회귀 시험은 `BlockerLabTests`의 `Hand_*`다.

- `BlockerLab.BuildHandProblem(free, occupied, elsewhere)`: arm1이 x를 든 채 시작하고 src의 f1을 집어야 한다(2단계). 팔이 닿는 빈 자리 `free`곳, 찬 자리 `occupied`곳, 닿지 않는 빈 자리 `elsewhere`곳이다. 닿지 않는 자리가 많아야 join이 `reachable`을 먼저 골라 찬 자리까지 묶는다(Bioflow와 같은 모양).

| 빈 / 찬 / 닿지 않는 자리 | projection action (전 → 후) | projection + 탐색 (전 → 후) |
|---|--:|--:|
| 1 / 50 / 500 | 156 → **5** | 18 → **9** ms |
| 1 / 200 / 2,000 | 606 → **5** | 75 → **44** ms |
| 5 / 400 / 4,000 | 1,214 → **13** | 130 → **79** ms |
| 0 / 30 / 300 | 94 → 94 | 같음 (참인 binding이 없어 모두 넣음) |

- PickLab, 랙 실험실, RackSlot, BlockerLab(막는 물체, 자리 바꾸기)은 확장 수와 계획이 같았다. 시간 차이는 측정 잡음 범위다.
- Bioflow 73문제(#33, master `e4f00c7` 기준): 해결 67 → 73. passage 6문제가 0.17~0.28초에 풀렸고(projection 23~28 ms), 기존 67문제의 펼침 수는 같았다. 시간은 중앙값 1.01배였다.

### 기록: 810d7a9 시점 측정 (Classical vs DepthFirst)

ADR-022 때의 측정이다. 그때는 goal task가 operator를 추측해서 쓰는 고전 탐색(Classical)과 깊이 우선 경로(DepthFirst)를 골라 쓸 수 있었다. 깊이 우선 경로는 ADR-023에서 없어졌으므로 이 표는 다시 잴 수 없다. 기록으로만 남긴다.

그때의 `samples/GettingStarted/Examples/HybridClassicalExample.cs`(`!move`, `!pick`, `!drop`이 `.Operator(...)`)를 `dotnet run -c Release --project samples/GettingStarted`로 쟀다 (2026-12-11, 커밋 810d7a9).

- 기기: Mac14,10 (Apple M2 Pro, 12코어), RAM 32 GB, macOS (Darwin 25.4), .NET SDK 10.0.404 (Release 빌드)
- 세계: 로봇 하나가 소포 N개를 방에서 방으로 옮긴다(한 번에 하나). 방 R개, 복도 R/2개가 한 줄로 이어진다. goal task 하나 `(:goal (and (at p1 roomR) …))`. goal method는 없다. 정적 type 사실 `(robot ?r)`, `(room ?x)`, `(hallway ?x)`, `(package ?p)`, `(connected ?a ?b)`와 정적 axiom `(place ?x)`.
- 옵션: `MaxStepsPerGoal = 100`, 실행마다 `TimeLimit = 30 s`, `:which :first`. DepthFirst는 `ActionOrdering.RelaxedPlan`(h_FF 순서).
- 시간: 프로세스 안 `FindPlans` 한 번의 wall time(Stopwatch). 기동은 빼고 JIT는 넣었다. 3회 실행, 3회 모두 ±2 ms 안이었다. 아래는 가운데 값.

| (소포, 방) | Classical 단계 | Classical (ms) | DepthFirst 단계 | DepthFirst (ms) |
|---|---|---|---|---|
| (2, 4) | 14 | 18 | 14 | 18 |
| (4, 8) | 36 | 5 | timed out | 30,000 |
| (6, 12) | 88 | 20 | timed out | 30,000 |

- **(2, 4)에서는 Classical이 빠르지 않다.** 두 방식 모두 약 18 ms이다. 이 값은 대부분 각 경로의 첫 실행 JIT 시간일 것으로 본다((4, 8)의 Classical이 5 ms인 것과 비교한 추정이며, JIT 시간을 따로 재지는 않았다).
- (4, 8)부터 DepthFirst는 30 s 안에 계획을 찾지 못한다. h_FF 순서로 시도해도 막힌 갈림길에서 바로 직전으로만 되돌아가므로, 깊이 100까지의 가지를 다 보게 되는 것으로 보인다(추정이며, 탐색한 깊이는 재지 않았다). Classical은 같은 문제를 20 ms 안에 푼다.
- **Classical의 계획은 가장 짧지 않다.** GBFS는 목표에 가까워 보이는 state부터 펼칠 뿐 길이를 최소화하지 않는다. (6, 12)의 88단계에는 소포를 중간 방(room3, room8)에 내려놓았다가 다시 드는 우회가 들어 있다. 계획 길이가 `MaxStepsPerGoal`(100)을 넘으면 고전 탐색은 그 계획을 내지 못한다.
- GBFS가 펼친 state 수(`GbfsSearch.Expansions`)는 `internal`이라 공개 API로 읽을 수 없어 기록하지 않았다. `PlanResult.Expansions`는 바깥 HTN 탐색의 수라서 이것과 다르다.
