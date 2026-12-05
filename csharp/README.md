# SHOP3 C# 이식판

Common Lisp SHOP3 HTN 플래너를 C# (.NET 10)으로 다시 구현한 프로젝트다. 사내 .NET 시스템에 넣어 실험실 로봇의 계획을 만든다. 상위 폴더의 원본 Lisp SHOP3(`../shop3/`)를 정답 기준(oracle)으로 삼아 계획이 같은지 확인한다([ADR-001](docs/adr/ADR-001-lisp-shop3-as-oracle.md)).

## 시작하기

이 폴더에서 실행한다. .NET 10 SDK가 필요하다.

```bash
cd csharp
dotnet run --project samples/GettingStarted                  # 배달 예제를 네 가지 방식으로 푼다
dotnet test --filter "Category!=OracleLarge"                 # 큰 원본 비교를 뺀 테스트
dotnet run --project src/Shop3.Cli -- plan samples/GettingStarted/delivery.domain.json samples/GettingStarted/morning-mail.problem.json
```

안내서: [docs/getting-started.md](docs/getting-started.md). JSON 도메인 언어: [docs/json-format.md](docs/json-format.md).

## 폴더

| 경로 | 내용 |
|---|---|
| `src/Shop3` | 라이브러리: 엔진, `.lisp` 텍스트 입력, C# 빌더(`Shop3.Building`), JSON 입력(`Shop3.Json`) |
| `src/Shop3.Cli` | CLI `shop3`: `plan`(`--json`이면 결과도 JSON), `to-lisp`, `validate` |
| `samples/GettingStarted` | 시작 예제 |
| `tests/` | 일반 테스트, 원본 비교 테스트(`tests/fixtures`), 실험실 로봇 시나리오 |
| `scripts/` | 원본 비교(`compare-cli.sh`, `json/oracle-check.sh`), fixture 생성(`oracle/`), 벤치마크(`bench/`) |
| `docs/adr` | 설계 결정(ADR). C# 코드를 바꾸기 전에 `APPROVED`인 ADR을 따른다 |
| `docs/evaluation` | 원본 일치 평가표, 벤치마크 |
| `docs/superpowers` | 설계 문서와 구현 계획(기록용) |

이 폴더의 코드와 문서에 적힌 경로는 `csharp/` 기준이다. `../`로 시작하는 경로는 저장소 루트를 가리킨다. 예외로 `docs/superpowers`의 설계 문서와 계획은 이 폴더로 옮기기 전에 쓴 기록이라 저장소 루트 기준 경로를 그대로 둔다.

## 원본 Lisp SHOP3와 비교하기

원본 실행 도구는 저장소 루트에 있다: `../scripts/lisp/`(설치는 `../scripts/lisp/setup.sh`), 안내는 [../docs/getting-started/README.md](../docs/getting-started/README.md)와 [../docs/lisp-reference-setup.md](../docs/lisp-reference-setup.md). 이 폴더의 비교 스크립트는 그 도구를 찾아 쓴다.

```bash
scripts/compare-cli.sh ../docs/getting-started/delivery.lisp   # 원본과 C# CLI의 계획 비교: MATCH / MISMATCH
scripts/json/oracle-check.sh                                    # JSON 코퍼스 전체를 원본과 비교
```
