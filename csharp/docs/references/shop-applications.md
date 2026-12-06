# SHOP 계열의 사용 사례: 왜 classical planning 대신 HTN을 골랐나

SHOP, SHOP2, SHOP3와 그 방식을 빌린 시스템이 어디에 쓰였는지 정리한다. classical planning(PDDL 같은 동작 기반 계획) 대신 HTN을 고른 이유도 함께 적는다. 조사 날짜는 2026-12-06이다.

## 요약

- SHOP 계열은 대부분 정부 연구소, 방산 업체, 대학의 연구개발 시스템에 쓰였다.
- **SHOP 코드 자체가 들어간 상용 제품은 확인하지 못했다.** 상용으로 성공한 HTN 사례는 SHOP 코드가 아니다. Bridge Baron은 SHOP 이전의 도메인 전용 구현이고, Killzone 2는 SHOP 문법과 방식을 본떠 따로 만든 플래너다.
- HTN을 고른 이유로 가장 자주 나오는 것은 두 가지다.
  - 표준 운영 절차(SOP)를 그대로 메서드로 옮길 수 있다.
  - 실행 순서대로 계획하므로 현재 상태를 안다. 그래서 수치 계산이나 외부 코드 호출을 쉽게 붙인다.

## 시대별 사례

### SHOP 이전: Bridge Baron (1997, 상용)

- **무엇**: 컴퓨터 브리지 게임 Bridge Baron의 선언자(declarer) 플레이 루틴에 HTN 계획을 넣었다.
- **결과**: 1997년 컴퓨터 브리지 세계대회에서 우승했고, 같은 해 상용판 Bridge Baron 8이 나왔다. 개발자는 Great Game Products의 Smith, Throop와 메릴랜드대의 Nau다.
- **SHOP과의 관계**: SHOP의 "실행 순서대로 분해한다(ordered task decomposition)" 방식이 여기서 처음 쓰였다. SHOP2 논문 §6.2는 이것을 가장 잘 알려진 예로 든다. 이 방식을 범용 플래너로 만든 것이 SHOP(1999)이다.
- **HTN을 고른 이유**: 한 판을 몇 분 안에 둬야 했다. 그 시간 안에 게임 트리 탐색으로는 충분히 깊이 볼 수 없어서, 전문가가 쓰는 전술(finesse 같은 수법)을 메서드로 적었다.

### SHOP / SHOP2 (1999–2005)

출처는 Nau 등의 2004년 사용자 조사 보고서다. 보고서 작성 시점의 다운로드는 2,163회 이상이고, ftp 다운로드를 더하면 2,500회를 넘는다고 저자들은 추정한다. 아래 표는 사용자가 알려 준 내용이며, 성과를 검증한 것은 아니다.

| 구분 | 조직 / 시스템 | 용도 | 버전 | 성격 |
|---|---|---|---|---|
| 정부 | 미 해군연구소(NRL) **HICAP** | 민간인 대피 작전 계획. 사람이 편집기에서 계획을 짜고 플래너가 세부를 채운다. 생성은 SHOP, 사례 기반 검색은 NaCoDAE가 맡고, 둘이 서로를 불러 작업을 분해한다 | SHOP → SHOP2 | 연구 도구 |
| 정부 | NRL **AHEAD** | 테러 위협 가설 평가. 동작을 넣을 때마다 증거 DB를 조회해 찬반 논거를 만든다 | SHOP2 | 연구 |
| 정부 | 유럽연합 COMETS, 프랑스 LAAS 연구소 | 산불 감시 UAV마다 넣는 계획기. 비용과 시간을 추정하는 소프트웨어와 연동한다 | SHOP2 | 연구 (시뮬레이션, 비행선 Karma) |
| 정부 | NIST | 소프트웨어 시스템 통합 자동화. GM의 ebXML 차량 구매 인터페이스로 실험했다 | SHOP2 | 연구 |
| 산업 | **SIFT** PVACS / Playbook (DARPA SBIR) | UAV 운용 전문가가 아닌 사람이 고수준 명령으로 여러 UAV에 정찰 임무를 맡긴다 | 개조한 SHOP2 | 시뮬레이션 운용. 실제 비행에 쓰는 지상 통제 장비와 같은 인터페이스를 쓴다 |
| 산업 | Lockheed Martin 첨단기술연구소 + 육군연구소 | 적 위협 평가. "attack blue-convoy"를 기동과 사격의 순서로 분해한다 | SHOP | 기밀이라 세부 비공개 |
| 산업 | Sony Electronics | 모바일 지리정보 기기의 심부름 동선 계획 | SHOP | 기밀이라 세부 비공개 |
| 산업 | Infocraft (스리랑카) | 활성탄 제조용 원료 선택. 흡착도는 실수로, 입도는 정규분포로 다룬다 | SHOP2 | 개발 중 |
| 대학 | 메릴랜드대 | OWL-S 웹 서비스 조합. 서비스 기술을 메서드와 오퍼레이터로 바로 변환한다 | SHOP2 | 연구 |
| 대학 | Lehigh대 SHOP/CCBR | MS Project와 연동한 프로젝트 계획 | SHOP 확장 | 연구 |
| 대학 | Rochester대 | 목표 인식 학습용 계획 자료 생성. 선택 지점마다 무작위로 고르도록 개조했다 | SHOP2 | 연구 |
| 대학 | Sherbrooke대 DSHOP | 백트래킹 지점을 클러스터에 나눠 돌리는 분산 탐색 | SHOP | 연구 |
| 대학 | Drexel대, Trinity College Dublin, 메릴랜드대 항공우주공학과 등 | 교육, 웹 서비스 조합, 작업 계획과 궤적 계획의 결합 | SHOP, SHOP2 | 연구·교육 |

### SHOP3 (2010년대~): SIFT

ELS 2019 논문 §4.1에 따르면 SIFT는 약 15년 동안 SHOP을 썼다.

| 분야 | 사례 (해당 논문의 참고 문헌) |
|---|---|
| 공군 작전·UAV | Playbook 우선순위 임무 할당(2011), 우발 상황에 대비한 UAV 협업 인터페이스(2017), 가정 기반 분산 HTN(2018) |
| 사이버 보안 | STRATUS (2012) |
| cyber-physical 시스템 | 하이브리드 계획·제어 구조 (2016) |
| 합성생물학 | XPLAN 실험 계획 (2018) |
| 소프트웨어 취약점 분석 | HACKAR (2015) |

자금은 주로 DARPA와 공군연구소에서 나왔다. 모두 정부 과제에서 만든 연구개발 시스템이고, 시장에 판매한 제품은 아니다. 외부 Lisp 코드를 부르는 기능으로 내비게이션 라이브러리를 호출해 경로, 거리, GIS 고도를 계산했다.

### 게임 업계: SHOP 방식만 빌린 독자 구현

- **Killzone 2** (Guerrilla Games, 2009)
  - 멀티플레이어 봇에 HTN 플래너를 썼다. 출발점은 Verweij의 2007년 석사 논문이고, 이 논문은 SHOP 기반 Unreal Tournament 봇을 관련 연구로 검토했다.
  - 2009년 발표 자료(Champandard, Verweij, Straatman)에 나온 메서드 정의는 SHOP과 같은 구조다. 분기마다 전제조건과 작업 목록이 있고, Lisp식 문법을 쓴다.
  - "HTN을 쓴 첫 액션 게임"으로 불리며, 2009년 게임 AI 상을 받았다.
- **Horizon Zero Dawn / Forbidden West** (Decima 엔진)
  - NPC의 고수준 판단을 HTN 플래너가 맡는다. 2024년에 Verweij가 "HTN Planning in Decima"를 발표했다.
  - SHOP 계보일 가능성은 있다. 하지만 문법이나 구조가 SHOP을 따른다는 공개 자료는 찾지 못했다.

## HTN을 고른 이유

출처에 직접 적힌 이유만 모았다.

| 이유 | 출처와 사례 |
|---|---|
| **표준 운영 절차를 그대로 옮긴다.** 메서드는 그 분야에서 보통 쓰는 절차이고, 사용자가 문제를 생각하는 방식과 맞는다 | Nau 2005 §1, §5. HICAP, Playbook(사람에게 일을 맡기듯 고수준 작업을 준다) |
| **classical 모델로는 표현이 안 되거나 너무 어렵다** (아래 ①–③) | ELS §2–3 |
| ① 달성 목표만 다룬다. 트랙을 한 바퀴 돌아 시작점으로 오는 작업은 목표 상태로 표현하기 어렵다 | ELS §3 |
| ② 계획 길이나 단순 합산 비용만 최적화해서 여러 에이전트를 다루기 어렵다 | ELS §3 |
| ③ 동작을 넣으려면 인과 이론(전제조건과 효과)이 필요하다. HTN은 인과 모델이 없는 절차 단계도 넣을 수 있다(예: 뇌졸중 환자에게 아스피린 투여) | ELS §3 |
| **도메인 작성 비용이 낮다.** IPC 운송 도메인(UM-Translog-2)을 HTN으로는 쉽게 썼지만, PDDL로 옮기는 데는 몇 달이 걸렸다 | SHOP2 논문 §5 |
| **현재 상태를 안다.** 실행 순서대로 계획하므로 수치 계산, 공리, 외부 코드 호출을 쉽게 붙이고, 플래너의 동작을 이해하기도 쉽다 | Nau 2005 §3, §5. Infocraft(수치 추론이 "필수"), SIFT(GIS·경로 라이브러리), LAAS(비용 추정 소프트웨어) |
| **결과 구조가 곧 설명이다.** 여러 단계로 나뉜 분해가 일관된 논증 구조가 된다 | Nau 2005 §4.1, AHEAD |
| **실용적인 이유.** 유일한 오픈소스 HTN 플래너였고, 효율적이고 검증되어 있었으며, 2002년 IPC 성적이 좋았다 | ELS §4.1, SIFT |
| **시간 제약.** 정해진 시간 안에 그럴듯하게 행동해야 한다. 전문가의 수법을 따라가는 편이 처음부터 탐색하는 것보다 빠르다 | Bridge Baron, 게임 |

## 읽을 때 주의할 점

- **출처의 편향**: 사례 목록 대부분은 SHOP 개발자(메릴랜드대, SIFT)가 정리했다. 2004년 보고서는 사용자의 제보를 모은 것이다.
- **배포 수준**: 실제 현장에 배치됐다고 확인된 사례는 없다. Lockheed와 Sony는 기밀이라 결과를 알 수 없다. Playbook도 보고서 시점에는 시뮬레이션 운용이었다.
- **게임 사례의 근거**: Killzone 2와 Horizon은 웹 검색 결과의 요약과 발표 자료 제목으로만 확인했다. 논문과 발표 원문은 읽지 않았다.

## 이 프로젝트와의 관계

상용 성공 사례들은 SHOP 코드를 가져다 쓰지 않았다. 방식만 빌려 도메인 전용으로 다시 구현했다. 반대로 SIFT는 범용 엔진을 고쳐 가며 큰 시스템에 넣었다.

이 프로젝트는 그 둘 사이에 있다. C# 버전으로 범용 엔진을 쓰되, 사내 .NET 시스템에 .NET API로 내장한다. 그래서 범용 엔진의 동작을 Lisp 원본과의 정답 비교([ADR-001](../adr/ADR-001-lisp-shop3-as-oracle.md))로 보증하는 것이 중요하다.

## 출처

직접 읽은 원문:

- D. Nau, T.-C. Au, O. Ilghami, U. Kuter, H. Muñoz-Avila, J. W. Murdock, D. Wu, F. Yaman. "Applications of SHOP and SHOP2". CS-TR-4604, 2004. *IEEE Intelligent Systems* 20(2), 2005. https://www.cs.umd.edu/~nau/papers/nau2004applications.pdf · https://dl.acm.org/doi/10.1109/MIS.2005.20
- SHOP2 (JAIR 2003), SHOP3 (ELS 2019): 서지와 요약은 [shop-papers.md](shop-papers.md)에 있다.

웹 검색 요약으로만 확인한 것 (원문은 읽지 않음):

- Bridge Baron
  - S. J. J. Smith, D. Nau, T. Throop. "Success in Spades: Using AI Planning Techniques to Win the World Championship of Computer Bridge". AAAI/IAAI-98. https://www.cs.umd.edu/~nau/papers/smith1998success.pdf
  - 같은 저자. "Computer Bridge: A Big Win for AI Planning". *AI Magazine* 19(2), 1998. https://aitopics.org/doc/journals:E9881155
- Killzone 2
  - T. Verweij. "A Hierarchically-Layered Multiplayer Bot System for a First-Person Shooter". 석사 논문, VU Amsterdam, 2007. https://www.guerrilla-games.com/read/a-hierarchically-layered-multiplayer-bot-system-for-a-first-person-shooter
  - A. Champandard, T. Verweij, R. Straatman. "Killzone 2 Multiplayer Bots". Game AI Conference, Paris, 2009. https://www.slideshare.net/guerrillagames/killzone-2-multiplayer-bots
- Horizon / Decima
  - "HTN Planning in Decima". Guerrilla, 2024. https://guerrilla-games.com/read/htn-planning-in-decima
  - "The AI of Horizon Zero Dawn". https://www.guerrilla-games.com/read/the-ai-of-horizon-zero-dawn
- HTN 개관: I. Georgievski, M. Aiello. "An Overview of Hierarchical Task Network Planning". 2014. https://arxiv.org/abs/1403.7426
