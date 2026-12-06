# SHOP2·SHOP3 논문: 구현 관점 요약

SHOP 계열 플래너의 동작과 설계 이유를 설명한 논문 두 편을, C# 버전을 고치거나 넓힐 때 참고하기 좋게 정리한다. 각 항목에 해당하는 Lisp 원본과 C# 버전의 코드 위치를 함께 적는다.

논문 전문은 이 저장소에 넣지 않는다. 두 논문 모두 저작권 표시가 있고, ELS 논문은 서버 게시와 재배포에 별도 허락이 필요하다고 적혀 있다. 아래 링크에서 받아 읽는다. 인용은 짧게만 하고 절 번호를 단다.

| 논문 | 받는 곳 |
|---|---|
| Nau, Au, Ilghami, Kuter, Murdock, Wu, Yaman. “SHOP2: An HTN Planning System”. *Journal of Artificial Intelligence Research* 20 (2003) 379–404 | https://www.jair.org/index.php/jair/article/view/10362 · https://arxiv.org/abs/1106.4869 |
| Goldman, Kuter. “Hierarchical Task Network Planning in Common Lisp: the case of SHOP3”. *European Lisp Symposium (ELS ’19)*, 2019 | https://rpgoldman.goldman-tribe.org/papers/2019-els-SHOP3.pdf · https://doi.org/10.5281/zenodo.2633324 |

경로는 `csharp/` 기준이다. `../shop3/`는 Lisp 원본이다.

## 어느 논문을 언제 읽나

| 알고 싶은 것 | 읽을 곳 |
|---|---|
| 도메인 언어(작업, 오퍼레이터, 메서드, 공리, 외부 호출)의 뜻 | SHOP2 §3.1 |
| 탐색 알고리즘과 `:immediate`가 왜 있는지 | SHOP2 §3.2, ELS §4 Algorithm 1~3 |
| `:sort-by`, branch-and-bound, protection | SHOP2 §3.3 |
| 도메인 작성 요령, 최적화 전략 세 가지 | SHOP2 §4 |
| 상태 객체(변경·되돌리기)와 모듈 구조 | ELS §4, §5 |
| PDDL 지원 방식(도메인 클래스, requirement mixin) | ELS §5, §5.1, SHOP2 §3.3.3 |
| 명시적 스택 탐색(ESS), plan repair | ELS §5.2 |
| 리스트 대신 구조체, 디버깅 기능 | ELS §6, §7 |

## SHOP2 논문 (JAIR 2003)

2002년 국제 계획 대회(IPC)에서 상을 받은 SHOP2의 기능을 설명한다. 온도와 수치를 다루는 도메인 작성법이 절반을 차지한다.

### §1 실행 순서대로 계획한다

SHOP2는 계획 단계를 “나중에 실행될 순서와 같은 순서로” 만들기 때문에 “매 단계의 현재 상태를 안다”(“it knows the current state at each step of the planning process”). 그래서 세계에 대한 불확실성이 줄고, 공리, 수치 계산, 외부 호출 같은 표현력을 쉽게 넣을 수 있었다고 설명한다.

- 구현에 주는 뜻: 전제조건은 늘 하나로 정해진 상태에 대한 질의다. 상태 객체 하나를 고치고 되돌리는 구조가 여기서 나온다([ADR-010](../adr/ADR-010-state-journal-backtracking.md)).

### §3.1 도메인의 구성 요소

- **작업(§3.1.1)**: 기본 작업은 같은 이름의 오퍼레이터로, 복합 작업은 머리가 단일화되는 메서드로 처리한다.
- **오퍼레이터(§3.1.2)**: 머리, 전제조건, 지울 목록, 더할 목록, 비용식(기본 1). 계획 비용은 동작 비용의 합이다. 같은 이름의 오퍼레이터는 둘일 수 없다.
  - Lisp `../shop3/planning-engine/task-reductions.lisp:68` `apply-operator` · C# `src/Shop3/Planning/OperatorApplication.cs:31`
- **메서드(§3.1.3)**: `(:method head p1 t1 p2 t2 …)`는 if-then-else처럼 읽는다. p1이 성립하면 t1, 아니면 p2를 본다. 하위 작업 목록이 `:ordered`나 `:unordered`로 시작하지 않으면 `:ordered`로 본다(각주 2). 중첩된 `:ordered`/`:unordered`로는 모든 부분 순서를 표현할 수 없지만 실제로 문제가 되지 않았다고 쓴다(각주 3).
  - 대안이 생기는 곳 네 가지를 꼽는다: 같은 머리의 메서드가 여럿, 전제조건의 바인딩이 여럿, 하위 작업의 순서가 여럿, 하위 작업을 이루는 방법이 여럿. 이것이 탐색 공간의 가지다.
  - Lisp `task-reductions.lisp:262` `apply-method` · C# `src/Shop3/Planning/TaskReduction.cs:321`
- **공리(§3.1.4)**: `(:- head tail)`은 Horn 절을 일반화한 것이다. tail에는 전제조건에 쓸 수 있는 것은 무엇이든 온다. `not`은 Prolog처럼 “증명하지 못하면 참”이다.
  - Lisp `../shop3/theorem-prover/theorem-prover.lisp:911` `do-conjunct-from-axioms`, `:505` `not` · C# `src/Shop3/Proving/TheoremProver.cs:450`
- **외부 함수 호출(§3.1.5)**: 수치 비교나 최단 경로 같은 계산을 메서드로 쓰는 대신 외부 코드로 부른다. 더 빠르고 기존 라이브러리를 쓸 수 있다.
  - C# 버전은 등록 함수로 대신한다(`src/Shop3/Evaluation/FunctionRegistry.cs`). 상태 변경 기록에 남지 않으므로 부작용이 없어야 한다.

### §3.2 SHOP2 알고리즘 (Figure 5)

- 선행 작업이 없는 작업 하나를 고르고, 기본 작업이면 오퍼레이터를 적용해 상태를 고친다(“modify s by deleting del(a) and adding add(a)”). 복합 작업이면 메서드로 분해한다.
- **메서드를 적용한 뒤에는 그 하위 작업 중 하나를 다른 작업보다 먼저 분해한다.** 메서드 전제조건은 그 메서드의 첫 동작 바로 앞 상태에서 참이어야 하기 때문이다. 논문 예: `(dispatch t1 l1)`과 `(reserve t1)`이 `(available t1)`을 확인한 상태와 같은 상태에서 일어나야 다른 작업이 t1을 가로채지 않는다.
  - 이것이 `:immediate` 표시의 이유다. Lisp `task-reductions.lisp:407-448` `force-immediate`, `../shop3/planning-engine/search.lisp:114-120` · C# `TaskReduction.cs:87`, `src/Shop3/Planning/Planner.cs:253`
- 비결정적 선택은 깊이 우선 백트래킹으로 구현한다(§3.3.1).
  - Lisp `search.lisp:89` `seek-plans` · C# `Planner.cs:240` `SeekPlans`

### §3.3 추가 기능

- **바인딩 정렬 `:sort-by`(§3.3.1)**: 메서드 전제조건의 모든 바인딩을 기준에 따라 정렬해 유망한 것부터 시도한다. 예: `(:sort-by ?cost #'< (and …))`.
  - Lisp `theorem-prover.lisp:150-158` `find-satisfiers`
- **branch-and-bound(§3.3.2)**: 최소 비용 계획을 찾고, 시간 제한에 걸리면 지금까지의 최선을 돌려준다.
  - Lisp `search.lisp:214` · C# `Planner.cs:297`, 시간 제한 차이는 [ADR-003](../adr/ADR-003-search-option-differences.md)
- **PDDL 오퍼레이터 변환(§3.3.3)**: 손으로 옮긴 도메인의 실수로 SHOP이 AIPS-2000에서 실격된 일이 있어, PDDL 오퍼레이터를 SHOP2 도메인으로 바꾸는 변환기를 만들었다. 변환 결과는 “올바른 출발점”일 뿐이고, 도메인 지식(메서드)은 손으로 넣어야 한다.
  - C# 버전에 PDDL 입력을 넣는 작업: https://github.com/peanudge/shop3-csharp/issues/4
- **protection과 섞기 방지(§3.3.5)**: 보호 조건(protected conditions)이 있지만 대회에서는 쓰지 않았다. 대신 `available-truck` 같은 표시 사실이나, 하위 작업 앞에 `:immediate`를 붙여 앞 작업 직후에 이어서 하도록 하는 방법을 썼다.
  - C# `src/Shop3/Planning/ProtectionList.cs`

### §4 도메인 작성 요령

- 먼저 추상 작업과 메서드로 문제 풀이 전략을 적고(Figure 7), 그것을 메서드·오퍼레이터·공리로 옮긴다. Figure 7의 메서드는 “이미 목적지에 있으면 아무것도 안 함, 아니면 …” 꼴로 시작한다. 목표 작업이 없는 SHOP에서 목표를 다루는 기본 관용구다.
- **최적화 전략 세 가지(§4.3)**: ① 메서드가 바로 최적 계획 쪽으로 가게 짠다. ② 빨리 계획을 내게 짜고 `:sort-by`로 유망한 후보부터 시도한다(탐욕적). ③ 오퍼레이터에 비용을 주고 branch-and-bound로 찾는다.
- **시간 도메인(§4.2)**: SHOP2는 지속 동작을 직접 지원하지 않는다. 현재 상태를 알기 때문에 사실마다 읽은 시각과 쓴 시각을 상태에 기록하는 전처리(Multi-Timeline Preprocessing)로 동시 동작을 흉내 냈다.

### §6.2 Ordered Task Decomposition

실행 순서대로 앞에서부터 계획하는 HTN의 특수한 경우다. SHOP(1999)은 메서드의 하위 작업과 초기 작업이 모두 완전 순서여야 했고, SHOP2가 부분 순서를 더했다. §6.1은 HTN이 classical planning보다 표현력이 엄밀히 크다는 형식 결과(Erol, Hendler, Nau)를 소개한다.

## SHOP3 논문 (ELS 2019)

SIFT가 SHOP2를 SHOP3로 다시 설계하며 Common Lisp 기능을 어떻게 썼는지, 무엇을 배웠는지를 쓴다. 구현 구조를 이해하는 데 가장 직접적인 자료다.

### §4 SHOP2의 핵심 자료구조와 알고리즘

- SHOP2는 재귀 깊이 우선 탐색이고, 핵심 자료구조는 네 가지다. ① 남은 작업 스택, ② **변경과 되돌리기를 지원하는 상태 객체**(“a state object that supports mutation and rollback”), ③ 계획 리스트, ④ 변수 바인딩 집합.
- Algorithm 1~3은 SHOP2 매뉴얼의 의사코드를 정리하고, 원래 생략됐던 바인딩 관리를 넣은 것이다. C# 탐색 코드를 읽기 전에 보기 좋다.
- 백트래킹은 호출 스택이 아니라 상태 객체에서 한다. 상태는 원래 상태와 **라벨이 붙은 변경들**로 이루어지고, 되돌아갈 때 라벨을 보고 변경을 걷어 낸다.
  - Lisp `../shop3/common/tagged-state.lisp:111` `retract-state-changes` · C# `src/Shop3/State/MixedState.cs:184` `RetractTo` · [ADR-010](../adr/ADR-010-state-journal-backtracking.md)
- `query()`는 Prolog식 전체 답 검색(역방향 추론)이고 `bagof`와 비슷하다. 결과는 바인딩 집합의 리스트다.
  - Lisp `theorem-prover.lisp:139` · C# `TheoremProver.cs:105`
- 핵심 연산 다섯 가지: 트리 탐색, 오퍼레이터 적용, 작업 분해, 상태 데이터베이스 조회, 단일화.
- 깊이 우선이라, 탐색은 어렵지 않아도 계획이 긴 문제에서 스택이 넘친다고 적는다. C# 버전이 탐색 전용 스레드에 큰 스택을 주는 이유와 같다([ADR-007](../adr/ADR-007-library-thread-safety.md)).

### §4.1 SHOP2의 문제와 쓰임

SIFT는 약 15년 동안 SHOP을 썼다. 쓰인 곳: 항공 작전과 UAV 계획, 사이버 보안, cyber-physical 시스템, 합성생물학 실험 계획, 소프트웨어 취약점 분석. 외부 Lisp 코드를 부를 수 있어 경로 계획이나 GIS 조회 같은 전문 계산기를 쉽게 붙일 수 있었다.

### §5 SHOP3 구조

- 한 파일짜리 연구용 코드를 패키지, ASDF 시스템, 주제별 파일로 나눴다.
- 따로 쓸 수 있는 하위 시스템을 분리했다.
  - `shop3/unifier`: SymbolicExpr 단일화
  - `shop3/common`: **시간에 따라 바뀌는 논리 데이터베이스**. 상태 자료구조를 여러 형태로 두는데, 형태마다 **갱신 비용과 조회 비용의 절충이 다르다**. 갱신과 되돌리기 연산을 제공한다.
  - `shop3/theorem-prover`: 그 위의 Prolog식 증명기. 변하는 상태(state trajectory)에 대해 추론한다. 시간 논리는 지원하지 않는다.
  - planning operations 계층: 기본 작업 삽입과 작업 분해. ESS를 위해 분리했다.
- SHOP2 고유 문법 때문에 다른 플래너와 비교하기 어렵고 IPC 모델을 쓸 수 없어 PDDL을 지원했다. 도메인·문제 입력과 증명기를 도메인 종류에 따라 갈리는 제네릭 함수로 바꾼 것이 핵심이다.
  - C# 대응: 상태 `src/Shop3/State/`, 단일화 `src/Shop3/Unification/`, 증명기 `src/Shop3/Proving/`, 계획 `src/Shop3/Planning/`. 상태 표현은 `:mixed` 하나만 둔다([ADR-003](../adr/ADR-003-search-option-differences.md)).

### §5.1 객체 모델: 도메인

- 도메인을 서브클래싱해 문법, 증명, 탐색을 바꾼다. 맨 아래가 증명기 도메인이고, 연결자 처리는 `real-seek-satisfiers-for`와 `logical-keywordp` 메서드로 도메인과 키워드에 따라 나뉜다(`def-logical-keyword` 매크로).
- 표준 `DOMAIN`은 증명기 도메인에 상태 전이용 동작 정의를 더한 것이다. 하위 클래스로 시간 도메인, 반복 도메인이 있다.
- PDDL의 `:requirements`마다 `-MIXIN` 클래스를 두고 조합한다. ADL 클래스는 논리 연산자, 양화사, 조건부 효과를 묶는다.
  - Lisp `../shop3/pddl/pddl.lisp:156-254`. C#에서 PDDL을 넣을 때 이 구조를 어떻게 옮길지는 ADR로 정한다(issue #4).

### §5.2 명시적 스택 탐색 (ESS)

- SHOP2는 Lisp 호출 스택으로 탐색해서 탐색을 세밀하게 제어하기 어려웠다. 그래서 탐색 엔진을 CLOS 객체로 만들고, CIRCA 플래너의 기법으로 **유한 상태 기계**를 구성했다(Figure 5).
- 깊이 우선과 함께 backjumping을 제공하며, plan repair 연구에 쓰고 있다.
- 핵심 자료구조는 탐색 상태 객체와 백트랙 스택이다. 스택에는 선택점 표시와 “결정의 효과를 기록하는 객체”가 쌓이고, **객체 종류마다 되돌리기(undo) 메서드가 있어야 한다**.
  - Lisp `../shop3/explicit-stack-search/explicit-search.lisp`, `backtrack-stack.lisp:149`, 상태 기계 그림 `stack-machine.dot`. C# 버전은 포팅하지 않았다.

### §6 구현에서 바꾼 것

- 문법 정리, Prolog 표준 기능(전체 답 메타 술어 등), 디버깅 기능(명시적 예외, 단일 사용 변수 검사, 익명 변수)을 넣었다.
- **리스트를 만능 자료구조로 쓰지 않게 했다.** SHOP2의 증명기는 “바인딩 리스트(답 하나)”와 “바인딩 리스트의 리스트(답 여럿)”를 구분하지 않아 디버깅이 어려웠다. 안쪽 루프(증명기의 변수 바인딩 등)를 구조체로 바꾸자 크게 빨라지고 조용한 실패가 줄었다.
  - C#의 `Bindings`, `Substitution` 타입이 이 구분을 타입으로 한다(`src/Shop3/Unification/Bindings.cs`, `src/Shop3/Planning/Substitution.cs`).

### §7 결론과 교훈

- SymbolicExpr은 프로토타입과 기호 계산에 편하지만, 규모와 모듈성을 위해 빨리 걷어 내야 한다.
- `&allow-other-keys`와 이어지는 `initialize-instance`는 유지보수를 어렵게 한다. 기반 클래스 C를 C′로 확장하지 말고 공통 부분을 C0으로 빼서 둘 다 그 자식으로 만들라.
- 가장 중요한 원칙: 코드가 깨질 것을 가정하고, **다른 사람이 어떻게 디버깅할지**를 먼저 물어라.

## 함께 볼 문서

- [shop-applications.md](shop-applications.md): SHOP 계열의 사용 사례와 HTN을 고른 이유
- [ADR-010](../adr/ADR-010-state-journal-backtracking.md): 상태를 하나 두고 변경 기록으로 되돌리는 규칙
- `../docs/research/htn-book-vs-shop3.md`: 교과서 『Automated Planning and Acting』의 HTN과 SHOP3 비교
- `../shop3/docs/shop3-manual.texinfo`: SHOP3 매뉴얼. 참고 문헌 절에 SHOP(IJCAI-99)과 SHOP2 관련 논문이 있다
