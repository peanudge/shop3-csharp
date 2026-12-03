# 랩 규모 벤치마크 (Lisp 오라클 vs C# 포트)

실험실 로봇이 랩웨어를 집어 옮기는 도메인으로, 목표 규모(16×8×2×8×8 = 16,384 포지션, 거의 모두 소모품으로 채워짐, 계획 약 30 스텝, 응답 1분 이내)를 측정했다. 원래 구조/속도 수준 그대로의 첫 버전이다.

## 환경

- 기기: Mac14,10 (Apple M2 Pro, 12코어), RAM 32 GB, macOS (Darwin 25.4)
- SBCL 2.6.11, .NET SDK 10.0.102 (Release 빌드)
- 측정: CLI 전체 wall time (Lisp는 SBCL 기동 + SHOP3 fasl 로드 포함, C#은 .NET 기동/JIT 포함), 3회 중 최솟값

## 결과

| 포지션 | 팩트 수 | 계획 스텝 | Lisp (s) | C# (s) | 일치 |
|---|---|---|---|---|---|
| 1,024 | 1,038 | 32 | 0.54 | 0.27 | MATCH |
| 4,096 | 4,110 | 32 | 0.60 | 0.29 | MATCH |
| **16,384** | **16,398** | **32** | **1.35** | **0.35** | **MATCH** |

- 16,384 포지션: 빈 포지션 32개, 이동 요청 8건 = 계획 32 스텝 (요청당 move-arm, pick, move-arm, place).
- 양쪽 모두 60초 한도의 약 2% 이내. 포지션 수에 대해 거의 선형 이하로 증가 (16배 증가에 Lisp 약 2.5배, C# 약 1.3배; 고정 기동 비용이 큼).
- 고정 비용(기동만, `docs/getting-started/delivery.lisp`): Lisp 0.32 s (SBCL + SHOP3 로드), C# 0.06 s. 따라서 16,384에서 순수 계획/파싱 시간은 대략 Lisp 1.0 s, C# 0.3 s.

## 도메인 요약

- 연산자: `!pick ?robot ?lw ?pos`, `!place ?robot ?lw ?pos`, `!move-arm ?robot ?from ?to`
- 상태: `(robot r1)(robot r2)`, `(arm-at ?robot ?pos)`, `(gripper-free ?robot)`, `(at ?lw ?pos)`, `(empty ?pos)`, `(move-request ?lw ?dest)`
- 메서드: `move-labware`는 전제조건 질의로 로봇(`(robot ?r)(gripper-free ?r)`)과 출발 위치(`(at ?lw ?src)`)를 찾고, `go-to` / `!pick` / `go-to` / `!place`로 분해. `do-moves`는 `move-request` 팩트를 재귀적으로 처리.

## 재현

```
scripts/bench/run.sh                      # 1024 4096 16384, 각 3회
scripts/bench/run.sh --sizes 16384 --runs 5
python3 scripts/bench/gen-lab.py --positions 16384 --empty 32 --moves 8 --out jenkins/tmp/bench/lab.lisp
```

생성 파일과 출력은 git 무시 디렉터리 `jenkins/tmp/bench/`에 저장된다 (`lisp-<N>.plan` / `cs-<N>.plan`을 비교).

## 한계

- 단일 도메인/단일 문제 측정. 검색 분기가 거의 없어(첫 후보가 성공) 백트래킹 비용은 측정되지 않았다.
- `:which :first`만 측정.
