# 랩 규모 벤치마크 (Lisp 오라클 vs C# 포트)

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
- 고정 비용(`docs/getting-started/delivery.lisp`): Lisp 약 0.32 s (SBCL + SHOP3 로드), C# 약 0.06 s. 따라서 16,384에서 순수 계획/파싱은 대략 Lisp 0.8 s, C# 0.1 s.
- 참고: 첫 측정(0.54/1.35 s, C# 0.27/0.35 s)은 캐시가 차갑거나 기기가 바쁠 때였고 재측정에서 위 값이 나왔다. 실행마다 수십 % 흔들릴 수 있다.

## 결과 (`--hard`: 백트래킹)

r1이 먼저 나열되지만 이동 요청의 절반(짝수 번째 제외 홀수 번째)은 목적지에 도달하지 못한다(`cannot-reach`). 이 검사는 `!pick` 이후 `go-to-dest`에서만 이루어지므로 pick과 arm 이동이 전개된 뒤 백트래킹하여 r2가 처리한다. 최종 계획 32 스텝 중 r2가 16 스텝. 일치는 백트래킹 순서가 Lisp과 같다는 확인이기도 하다.

| 포지션 | 팩트 수 | 계획 스텝 | Lisp (s) | C# (s) | 일치 |
|---|---|---|---|---|---|
| 1,024 | 1,042 | 32 | 0.33 | 0.06 | MATCH |
| 4,096 | 4,114 | 32 | 0.39 | 0.08 | MATCH |
| 16,384 | 16,402 | 32 | 1.17 | 0.14 | MATCH |

백트래킹은 요청당 소수의 가지만 낭비하므로 비용 증가는 측정 오차 수준이다. 더 넓은 검색 공간은 별도 측정이 필요하다.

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
