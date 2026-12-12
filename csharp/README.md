# SHOP3 C# 버전

Common Lisp SHOP3 HTN 플래너를 C# (.NET 10)으로 다시 구현한 프로젝트다. 사내 .NET 시스템에 넣어 실험실 로봇의 계획을 만든다. 상위 폴더의 Lisp 원본(`../shop3/`)이 내는 계획을 정답으로 삼아, C# 버전의 계획이 같은지 확인한다([ADR-001](docs/adr/ADR-001-lisp-shop3-as-oracle.md)).

## 용어

- **Lisp 원본**: 저장소의 upstream Common Lisp SHOP3(`../shop3/`). 이것이 내는 계획이 정답이다.
- **저장된 정답 결과**: Lisp 원본의 실행 결과를 `tests/fixtures/`에 저장해 둔 것. C# 테스트가 이것과 비교한다. 코드와 경로에 `oracle`, `fixture`라는 이름이 남아 있는 것은 이 때문이다.
- **입력 변환**: `.lisp` 텍스트, JSON, C# 빌더로 쓴 도메인·문제를 엔진이 쓰는 형태로 바꾸는 단계.
- **JSON 예제 모음**: 기존 `.lisp` 도메인을 JSON으로 다시 쓴 테스트 파일들(`tests/fixtures/json/`).

## 시작하기

이 폴더에서 실행한다. .NET 10 SDK가 필요하다.

```bash
cd csharp
dotnet run --project samples/GettingStarted                  # C# 코드로 정의한 배달 예제를 푼다
dotnet test --filter "Category!=OracleLarge"                 # 큰 Lisp 원본 비교를 뺀 테스트
dotnet run --project src/Shop3.Cli -- plan samples/GettingStarted/delivery.domain.json samples/GettingStarted/morning-mail.problem.json
```

안내서: [docs/getting-started.md](docs/getting-started.md). JSON 도메인 언어: [docs/json-format.md](docs/json-format.md).

계획을 찾지 않고 상태를 직접 묻고 바꾸려면(계획 검사, 시뮬레이션, 행동 추천) `Shop3Library.CreateState`가 돌려주는 `ShopState`를 쓴다. `Holds`, `Satisfiers`, `TryApply`(실패 원인 포함), `Tag`/`RetractTo`, `FluentAtoms`, `ApplicableActions`를 제공한다. 예: [tests/Shop3.Scenarios/ShopStateScenarios.cs](tests/Shop3.Scenarios/ShopStateScenarios.cs). 결정: [ADR-042](docs/adr/ADR-042-public-state-api.md).

## 폴더

| 경로 | 내용 |
|---|---|
| `src/Shop3` | 라이브러리: 엔진, `.lisp` 텍스트 입력, C# 빌더(`Shop3.Building`), JSON 입력(`Shop3.Json`). `.lisp`는 원본 PDDL `:action`·`:types`도 받는다(빌더 `.Action(...)`) |
| `src/Shop3.Hybrid` | HybridShop3: goal task `(:goal g)`를 더한다. goal task는 `HybridShop3Library`만 풀고, goal method 다음에 `:action`으로 선언한 action만으로 길을 찾는다. 안내: [docs/hybrid.md](docs/hybrid.md) |
| `src/Shop3.Cli` | CLI `shop3`: `plan`(`--json`이면 결과도 JSON), `to-lisp`, `validate` |
| `samples/GettingStarted` | 시작 예제: domain과 problem을 C# 빌더로 정의하고 푼다 |
| `tests/` | 일반 테스트, Lisp 원본 비교 테스트(`tests/fixtures`), 실험실 로봇 시나리오 |
| `scripts/` | Lisp 원본 비교(`compare-cli.sh`, `json/oracle-check.sh`), 저장된 정답 결과 생성(`oracle/`), 벤치마크(`bench/`) |
| `docs/adr` | 설계 결정(ADR). C# 코드를 바꾸기 전에 `APPROVED`인 ADR을 따른다 |
| `docs/evaluation` | Lisp 원본 일치 평가표, 벤치마크 |
| `docs/tutorial` | C# 빌더로 SHOP3를 써 본 뒤(0장), 엔진을 가장 아래 구성요소(SymExpr)부터 한 장씩 읽는 튜토리얼. 장마다 학습 테스트(`tests/Shop3.Tests/Tutorial/`)가 짝이다 |
| `docs/references` | 구현에 참고할 논문 요약과 코드 대응표(SHOP2 JAIR 2003, SHOP3 ELS 2019), SHOP 계열 사용 사례 |
| `docs/superpowers` | 설계 문서와 구현 계획(기록용) |

이 폴더의 코드와 문서에 적힌 경로는 `csharp/` 기준이다. `../`로 시작하는 경로는 저장소 루트를 가리킨다. 예외로 `docs/superpowers`의 설계 문서와 계획은 이 폴더로 옮기기 전에 쓴 기록이라 저장소 루트 기준 경로와 옛 용어(이식판, oracle, fixture, front end, 코퍼스 등)를 그대로 둔다.

## Lisp 원본과 비교하기

Lisp 원본 실행 도구는 저장소 루트에 있다: `../scripts/lisp/`(설치는 `../scripts/lisp/setup.sh`), 안내는 [../docs/getting-started/README.md](../docs/getting-started/README.md)와 [../docs/lisp-reference-setup.md](../docs/lisp-reference-setup.md). 이 폴더의 비교 스크립트는 그 도구를 찾아 쓴다.

```bash
scripts/compare-cli.sh ../docs/getting-started/delivery.lisp   # Lisp 원본과 C# CLI의 계획 비교: MATCH / MISMATCH
scripts/json/oracle-check.sh                                    # JSON 예제 모음 전체를 Lisp 원본과 비교
```
