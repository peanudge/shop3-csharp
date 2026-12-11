# Powerlifted: lifted 고전 계획기 논문 요약

lifted 고전 계획기 Powerlifted(Corrêa 외)와 그 주변 논문을, 우리 고전 탐색(ADR-027)을 더 빠르게 할 때 참고하기 좋게 정리한다. 각 항목에 "우리에게는"을 붙여 지금 구현과 무엇이 같고 다른지 적는다. 최적화 후보와 검토 조건은 [ADR-031](../adr/ADR-031-powerlifted-optimization-candidates.md)이 정한다.

2026-12-11에 조사했다. 논문 전문은 저자 사본(ai.dmi.unibas.ch)으로 읽었다. ECAI 2023 논문은 초록만 읽었다. Powerlifted의 C++ 소스는 읽지 않았다. 원문에서 확인하지 못한 것은 **[미확인]**으로 표시한다.

경로는 `csharp/` 기준이다.

| 논문 | 받는 곳 |
|---|---|
| Corrêa, Pommerening, Helmert, Francès. "Lifted Successor Generation using Query Optimization Techniques". *ICAPS 2020*, 80–89 | https://ojs.aaai.org/index.php/ICAPS/article/view/6648 · https://ai.dmi.unibas.ch/papers/correa-et-al-icaps2020.pdf |
| Corrêa. "Planning using Lifted Task Representations". 석사 논문, Basel, 2019 | https://ai.dmi.unibas.ch/papers/theses/correa-master-19.pdf |
| Corrêa, Francès, Pommerening, Helmert. "Delete-Relaxation Heuristics for Lifted Classical Planning". *ICAPS 2021* | https://ojs.aaai.org/index.php/ICAPS/article/view/15951 · https://ai.dmi.unibas.ch/papers/correa-et-al-icaps2021.pdf |
| Corrêa, Pommerening, Helmert, Francès. "The FF Heuristic for Lifted Classical Planning". *AAAI 2022*, 36(9) 9716–9723 | https://ojs.aaai.org/index.php/AAAI/article/view/21206 · https://ai.dmi.unibas.ch/papers/correa-et-al-aaai2022.pdf |
| Corrêa, Seipp. "Best-First Width Search for Lifted Classical Planning". *ICAPS 2022*, 11–15 | https://ojs.aaai.org/index.php/ICAPS/article/view/19780 · https://ai.dmi.unibas.ch/papers/correa-seipp-icaps2022.pdf |
| Ståhlberg. "Lifted Successor Generation by Maximum Clique Enumeration". *ECAI 2023*, FAIA 372, 2194–2201 | https://doi.org/10.3233/FAIA230516 |
| Powerlifted 저장소 README | https://github.com/abcorrea/powerlifted |

## 1. successor: precondition은 state 위의 conjunctive query

state를 데이터베이스(술어마다 relation 하나, 참인 atom이 tuple)로 보고, action schema의 precondition을 conjunctive query로 본다. query의 답이 적용 가능한 ground action이다. type과 등호는 정적 술어로 바꾸고, 부등호는 join마다 어긋나는 tuple을 지운다(ICAPS 2020).

우리에게는: 같은 정식화다. 우리는 SHOP3 theorem prover가 양의 literal을 왼쪽부터 unification하며 backtracking한다(left-deep nested-loop join, `LiftedSuccessors.Expand`). 차이는 아래의 join 순서, semi-join 축소, projection에 있다.

### 1.1 join 순서

ICAPS 2020은 left-deep join 순서 셋을 BFS로 비교했다(IPC 1,560 task).

| 순서 | IPC 해결 | 어려운 grounding 묶음(HTG) 해결 |
|---|---|---|
| 적힌 순서 | 454 | 83 |
| 인자 수 오름차순 | 443 | 78 |
| 무작위 | 약 352 | 약 57 |

- 셋 다 **정적** 순서다. query 모양만 보고 tuple 수는 보지 않는다.
- 석사 논문은 state마다 tuple 수로 순서를 정하는 동적 순서가 "적어도 같은 성능일 수 있다"고 적었다. 그러나 state마다 다시 계산해야 해서 쓰지 않았다(§5.2).

우리에게는: 우리 순서(동적 atom → 인자 둘 이상인 정적 atom → type)도 정적 순서다. 순서 하나로 해결 수가 100개 넘게 갈렸다. state마다 후보가 가장 적은 literal부터 고르는 동적 순서는 Powerlifted도 시험하지 않았다.

### 1.2 비순환 query: full reducer와 Yannakakis

- precondition의 hypergraph(변수가 꼭짓점, atom이 간선)를 GYO 축소로 검사한다. 하나의 간선으로 줄면 α-비순환이다.
- **full reducer:** GYO 제거 순서로 semi-join을 앞으로 한 번, 뒤로 한 번 한다. 그 뒤 남은 tuple은 모두 어떤 답에 쓰인다. 그다음 join은 중간 relation이 출력보다 커지지 않는다.
- **Yannakakis:** full reducer 뒤에 join과 projection을 섞어, effect에 나오는 변수로만 답을 낸다. precondition에만 나오는 변수는 존재 한정으로 본다.
- 측정: IPC schema의 87.8%, HTG의 21%가 비순환이다. HTG의 순환은 대부분 부등호에서 온다. full reducer는 인자 수 오름차순보다 IPC에서 21개(443 → 464), HTG에서 21개(78 → 99) 더 풀었다. 중간 relation이 최대 100배 작아졌고 전체 시간은 비슷했다. Yannakakis는 존재 변수가 많은 Organic Synthesis 말고는 full reducer보다 낫지 않았다.

우리에게는: 가장 싸게 가져올 수 있는 것은 semi-join이다. join 전에 변수마다 후보 객체를, 그 변수를 함께 쓰는 정적 relation과 동적 relation으로 줄인다. Yannakakis의 projection은 effect에 없는 매개변수가 있는 schema에서만 도움이 된다. ADR-023에 따라 effect의 변수는 모두 매개변수이지만, 매개변수가 precondition에만 나오는지는 따로 세어 봐야 한다.

### 1.3 순환 query

hypertree 분해는 없다. 성공한 GYO 단계까지만 semi-join(부분 reducer)을 하고 인자 수 오름차순으로 join한다. 이론 보장은 없지만 대체로 나았고, 27개 task에서 중간 relation이 100~100,000배 작았다.

### 1.4 grounding 계획기(Fast Downward)와 비교

- grounding이 쉬운 IPC: BFS에서 Fast Downward 638, Powerlifted 464. 53개 domain 중 42개에서 5개 이내로 따라갔다.
- HTG: BFS에서 Fast Downward 80, Powerlifted 99. Organic Synthesis는 19/20 대 8(Fast Downward는 grounding에서 메모리 초과).
- 결론: 노드당 비용은 grounding 계획기보다 크다. 이기는 곳은 grounding 비용이 병목인 domain이다. 그래서 lifted 계획기에는 휴리스틱이 더 중요하다고 저자들이 적었다.

우리에게는: ADR-027의 측정과 같은 모양이다. 배달 (6,12)는 10 ms에서 24 ms로 느려졌고, 랙 8개는 42초 grounding이 사라져 92 ms가 됐다.

## 2. clique 열거로 successor 구하기 (ECAI 2023)

- (변수, 객체) 쌍마다 꼭짓점을 두고, 두 치환이 인자 2개 이하인 precondition literal과 지금 state로 서로 모순되지 않으면 간선을 잇는 **치환 일관성 그래프**를 만든다.
- 매개변수 k개에서 꼭짓점 하나씩 고른 k-clique가 후보 ground action이다. literal이 모두 인자 2개 이하면 정확하고, 아니면 마지막에 적용 검사로 거른다.
- 초록: 47개 domain 중 23개에서 Powerlifted의 join보다 나았다. **[미확인]** 어느 domain에서 졌는지.
- README: 부정 precondition과 등호/부등호 precondition을 지원하지 않는다.

우리에게는: 일관성 그래프는 "쌍 단위 arc consistency"다. clique 열거까지 가지 않아도, prover를 돌리기 전에 변수마다 후보 객체를 unary·binary atom으로 줄이는 필터로 쓸 수 있다. 우리 랙 실험실의 action은 대부분 인자 2개 이하 literal이다.

## 3. 휴리스틱과 탐색

| 기법 | 내용 | 결과 | 우리에게는 |
|---|---|---|---|
| goal-count | 거짓인 goal atom 수 | 가장 싸다. ICAPS 2020의 GBFS 기준선 | 우리 h_FF보다 안내가 약하다 |
| lifted h_add (ICAPS 2021) | 완화 문제를 가중 Datalog로 쓰고 Dijkstra처럼 평가. 규칙을 이항으로 쪼갠다 | lazy GBFS + preferred operator 이중 큐: IPC 754/1001(eager 616), HTG 362/418(eager 251) | 노드마다 Datalog 전체 평가라 비싸다 |
| lifted h_FF (AAAI 2022) | Datalog 유도에 주석을 달아 완화 계획을 모은다 | h_add보다 낫다. IPC에서는 grounding한 h_FF보다 73개 적고 HTG에서는 비슷 | 우리는 goal에서 거꾸로 만든 작은 ground 집합(목표 projection) 위에서 h_FF를 계산한다. 두 방식을 비교한 논문은 없다 |
| BFWS (ICAPS 2022) | novelty(처음 보는 atom 조합)로 정렬. 만난 atom을 그때그때 해시 색인에 넣는다. novelty 큐와 h_FF 큐를 번갈아 쓴다 | HTG 862개 중 748~751, lifted lazy GBFS h_FF 687, grounding한 LAMA 603 | novelty는 state와 만난 atom 표만 있으면 되어 lifted에 잘 맞는다 |

- Powerlifted의 기본 설정은 BFWS 번갈아 쓰기 + h_FF + Yannakakis다(README).
- preferred operator는 Powerlifted 논문 전체에서 가장 꾸준히 큰 효과를 냈다. h_add를 h_FF로 바꾸는 것보다 해결 수에 더 크게 작용했다(AAAI 2022). Powerlifted는 완화 계획 안의 action의 precondition을 만드는 action을 preferred로 본다. Fast Downward보다 넓은 정의다.

우리에게는: 우리 h_FF도 완화 계획을 만든다. 그래서 preferred operator를 뽑아 lazy GBFS의 이중 큐에 쓰는 것이 가장 가까운 후보다. 다만 ADR-023의 GBFS 규칙(open은 (h, 넣은 순서), 목표 state는 펼치지 않음)과 계획 재현성을 바꾸는 일이다.

## 4. state 표현

- state는 술어마다 tuple 집합인 sparse 표현이다. 모든 ground atom에 비트 하나를 두는 표현은 ground atom 근사가 필요하고 state가 너무 커서 버렸다(석사 논문 §5.1).
- closed list에는 tuple을 perfect hash로 정수로 줄이고, relation마다 다시 해시해 압축한다.
- 정적 술어는 effect에 나오지 않는 술어다. **[미확인]** C++ 코드가 정적 relation을 state 밖에 한 번만 두는지. 인자별 색인을 두는지.

우리에게는: 동적 atom id의 정렬된 배열(`SearchState`)과 정적 atom 공유는 이미 같은 방향이다. 술어·인자별 색인은 prover의 satisfier 찾기를 줄이는 후보다.

## 5. lifted가 지는 곳

- grounding이 쉬운 domain. 매개변수가 없거나 적은 schema가 많은 domain(Airport, Trucks, Openstacks)에서는 "분명히 맞지 않는 도구"라고 적었다.
- 순환 precondition. 대부분 부등호에서 온다.
- lifted h_add·h_FF는 최악의 경우 PDDL 크기에 지수이고 노드당 비싸다. Genome Edit Distance처럼 h_add가 안내하지 못하는 domain도 있다.
- 조건부 effect가 없다. clique 생성기는 부정 precondition과 등호를 지원하지 않는다.

**[미확인]** Powerlifted에 "부분 grounding" 기능이 있는지. 논문에서는 관련 연구(Gnad 외, AAAI 2019)로만 나온다. 우리 목표 projection은 이 부분 grounding에 가깝다.
