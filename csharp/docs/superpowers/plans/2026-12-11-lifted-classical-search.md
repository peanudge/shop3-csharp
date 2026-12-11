# 고전 탐색을 lifted 방식으로 바꾸기 — 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** goal task의 고전 탐색에서 domain 전체 grounding을 없앤다. 그 자리에 lifted successor, 목표 projection h_FF, 예산 있는 relaxed 도달 검사를 넣고, ADR-027의 받아들이는 기준을 넘긴다.

**Architecture:** `ClassicalGoalSearch.Plans`는 호출마다 다음 순서로 일한다.
1. 목표 projection(`GoalProjection`)을 만들고, 그 위에 `RelaxedPlanHeuristic`을 둔다.
2. relaxed 도달 검사(`RelaxedReachability`)를 한다.
3. `LiftedGbfs`로 탐색한다. successor는 `LiftedSuccessors`가 지금 state에서 prover로 구하고 `OperatorApplication.Apply`로 적용한다.

ground 방식(`GbfsSearch`, `Grounder.Ground`)은 지운다.

**Tech Stack:** C# / .NET 10, xUnit. 명령은 `csharp/`에서 실행한다.

**Spec:** `docs/superpowers/specs/2026-12-11-lifted-classical-search-design.md` (결정: `docs/adr/ADR-027-lifted-classical-search.md`)

## Global Constraints

- 해결기는 하나다. ground 방식을 남기거나 크기로 고르는 옵션을 두지 않는다(ADR-027).
- 다음 state는 `OperatorApplication.Apply`로만 계산한다. 고전 탐색만의 effect 계산을 두지 않는다.
- h로 노드를 버리지 않는다. projection h가 null이면 `int.MaxValue / 2`로 넣는다.
- GBFS: open은 (h, 넣은 순서) 순서다. 노드마다 최소 깊이를 두고 다시 연다. 목표 state는 펼치지 않는다. 깊이가 `maxDepth` 이상이면 펼치지 않는다. `checkLimits()`는 펼침마다 부른다. 결과는 지연 생성이다(ADR-023).
- 후보 순서: action 정의 순서, 그다음 DNF 연언 순서, 그다음 join 순서로 구한 satisfier 순서. 한 노드에서 같은 ground head는 한 번만 본다.
- join 순서: 동적 atom, 그다음 인자가 둘 이상인 정적 atom, 그다음 인자가 하나인 정적 atom. 같은 묶음 안에서는 원래 순서를 지킨다.
- `ClassicalLimits`
  - `MaxProjectionActions` = 200,000 (넘으면 예외)
  - `MaxDynamicAtoms` = 100,000 (탐색 `AtomTable`, 넘으면 예외)
  - `MaxReachabilityAtoms` = 20,000 (넘으면 예외가 아니라 Unknown)
  - `MaxGoalConjunctions` = 1,000 (const)
  - `MaxGroundActions`는 없앤다.
- 한도 초과와 DNF로 바꿀 수 없는 `g`는 `ClassicalSolverException`을 던지고, `ClassicalGoalSearch`가 지금 메시지 형식("goal task (:goal …) cannot be planned: …")의 `ShopPlanningException`으로 바꾼다.
- 도달 검사의 예산 초과는 예외가 아니다(Unknown). `checkLimits()`가 던지는 시간 제한과 취소 예외는 그대로 전파한다.
- R1, R2, R3a, 검출 시점(ADR-023)은 바꾸지 않는다.
- 형식은 모두 `internal`이다. 정적 가변 상태를 두지 않는다. 탐색 state(`MixedState`)는 읽기만 한다.
- C# 빌더 DSL로 domain을 쓸 때는 labeled argument(`head:`, `pre:`, `delete:`, `add:` …)를 쓰고, 인자마다 한 줄에 둔다(CLAUDE.md).
- 커밋 메시지 끝에는 다음 두 줄을 붙인다.
  ```
  Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
  Claude-Session: https://claude.ai/code/session_01RzAqyeSprjSWrEwawmUmfC
  ```
- 작업 브랜치는 `docs/adr-027-lifted-classical-search`(PR #22)다.

## Review Focus

1. **도달 검사 중 시간 제한이나 취소:** `checkLimits()`가 던진 예외는 Unknown으로 삼키지 않고 전파해야 한다. Task 5의 `CheckLimitsThrows_Propagates`가 지킨다.
2. **예산 초과에 목표가 실제로 닿을 수 없는 경우:** 예외 없이 깊이 상한까지 탐색한 뒤 계획 없음이어야 한다. Task 7의 `ReachabilityUnknown_UnreachableGoal_NoPlanNoException`이 지킨다.
3. **`or` 목표에서 한 갈래만 닿을 수 없는 경우:** 도달 검사는 Reachable이어야 하고 계획이 나와야 한다. Task 5의 `OrGoal_OneBranchReachable_Reachable`이 지킨다.
4. **변수가 있는 목표(`(at r1 ?where)`):** projection이 비지 않고 계획이 나와야 한다. Task 4의 `NonGroundGoal_SeedsProjection`이 지킨다.
5. **시작 state가 이미 목표이고 예산이 아주 작은 경우:** 도달 검사 없이 빈 계획 하나가 나와야 한다. Task 7의 `GoalAtStart_SkipsReachability`가 지킨다.

---

### Task 0: 설계와 ADR 수정 커밋, 시제품 정리 준비

**Files:**
- Modify: `docs/adr/ADR-027-lifted-classical-search.md`
- Create: `docs/superpowers/specs/2026-12-11-lifted-classical-search-design.md`
- Create: `docs/superpowers/plans/2026-12-11-lifted-classical-search.md`

- [ ] **Step 1: 지금 브랜치와 변경을 확인한다**

Run: `git branch --show-current && git status --short`
Expected: `docs/adr-027-lifted-classical-search`. ADR-027이 수정되어 있고, spec, plan, `tests/Shop3.Hybrid.Tests/TmpLiftedSpike.cs`가 untracked다.

- [ ] **Step 2: 문서 셋만 커밋한다. `TmpLiftedSpike.cs`는 커밋하지 않는다**

```bash
git add docs/adr/ADR-027-lifted-classical-search.md docs/superpowers/specs/2026-12-11-lifted-classical-search-design.md docs/superpowers/plans/2026-12-11-lifted-classical-search.md
git commit -m "docs: lifted classical search design and plan; ADR-027 reachability budget (ADR-027)"
```

---

### Task 1: 랙 실험실 fixture와 기준선 측정

**Files:**
- Create: `tests/Shop3.Hybrid.Tests/Classical/RackLab.cs`
- Delete: `tests/Shop3.Hybrid.Tests/TmpLiftedSpike.cs` (fixture를 옮긴 뒤)
- Test: `tests/Shop3.Hybrid.Tests/Classical/RackLabTests.cs`

**Interfaces:**
- Produces:
  - `internal static class RackLab`
    - `static Domain BuildDomain()`
    - `static Problem BuildProblem(int racks, int tubes, int goalTubes)`
    - `static object Goal(int racks, int goalTubes)`: 목표 식의 SymExpr
  - 랙 실험실 모델은 `TmpLiftedSpike.cs`와 같다.
    - type: position ⊃ workbench, storage / rack / slot / tube
    - action: `!move-rack`, `!pick-tube`, `!place-tube`
    - storage `s1..sR`와 `w1`, `w2`가 한 줄로 이웃한다.
    - 랙 i는 `s{i}`에 있고 slot `r{i}s1..r{i}s96`을 가진다.
    - tube는 랙 R-1부터 채운다. 랙 R은 비어 있다.
    - 목표는 `t{i}`를 `r{R}s{97-i}`에 두는 것이다(i = 1..goalTubes).
  - action은 CLAUDE.md의 labeled argument 형식으로 쓴다.

- [ ] **Step 1: fixture가 맞게 만들어졌는지 확인하는 테스트를 쓴다**

```csharp
[Fact] public void RackLab_TwoRacks_Shape()
{
    var p = RackLab.BuildProblem(racks: 2, tubes: 24, goalTubes: 2);
    var state = p.State.Select(a => SExprPrinter.Prin1(a)).ToHashSet();
    Assert.Contains("(TUBE-IN T1 R1S1)", state);
    Assert.Contains("(SLOT-FREE R2S96)", state);
    Assert.Contains("(RACK-AT RACK2 S2)", state);
    Assert.Equal("(AND (TUBE-IN T1 R2S96) (TUBE-IN T2 R2S95))", SExprPrinter.Prin1(RackLab.Goal(2, 2)));
}

[Fact] public void RackLab_TwoRacks_SolvedByCurrentSolver()
{
    var lib = new Shop3Library(); lib.AddDomain(RackLab.BuildDomain());
    var r = new HybridShop3Library(lib).FindPlans(RackLab.BuildProblem(2, 24, 2));
    Assert.Equal(8, r.Plans[0].Steps.Count);
}
```

- [ ] **Step 2: 실패를 확인한다**

Run: `dotnet test tests/Shop3.Hybrid.Tests --filter "FullyQualifiedName~RackLabTests"`
Expected: 컴파일 실패(`RackLab` 없음).

- [ ] **Step 3: `TmpLiftedSpike.cs`의 생성기를 `RackLab.cs`로 옮긴다**

빌더 DSL 형식만 고친다.

- [ ] **Step 4: 통과를 확인한다**

Run: 같은 명령
Expected: 2 passed.

- [ ] **Step 5: 기준선을 잰다. 측정 파일은 커밋하지 않는다**

임시 테스트 `tests/Shop3.Hybrid.Tests/TmpBaseline.cs`를 만든다. Release에서 지금 해결기로 다음을 재고 출력한다.
- 배달 예제 (6,12): `HybridClassicalExample.BuildDomain()`, `Deliver(6, 12)`, `MaxStepsPerGoal = 400`
- 랙 실험실 (8,96,2), (4,48,6), (16,192,4): `TimeLimit` 90 s, `MaxStepsPerGoal = 400`

각 경우의 전체 시간과 계획 길이(또는 예외, 시간 초과)를 적는다.

Run: `dotnet test tests/Shop3.Hybrid.Tests -c Release --filter "FullyQualifiedName~TmpBaseline" --logger "console;verbosity=detailed"`
Expected: 배달 (6,12)는 수십 ms이고 84단계다. 랙 8랙은 `ClassicalLimits` 예외다(참고값: 이전 측정 63 ms, 44 s). 숫자를 plan 작업 공간의 ledger에 `Baseline:` 줄로 적는다. 그다음 `TmpBaseline.cs`를 지운다.

- [ ] **Step 6: 커밋한다**

```bash
git rm --cached -q tests/Shop3.Hybrid.Tests/TmpLiftedSpike.cs 2>/dev/null; rm -f tests/Shop3.Hybrid.Tests/TmpLiftedSpike.cs
git add tests/Shop3.Hybrid.Tests/Classical/RackLab.cs tests/Shop3.Hybrid.Tests/Classical/RackLabTests.cs
git commit -m "test(hybrid): synthetic rack lab fixture (ADR-027)"
```

---

### Task 2: `JoinOrder`와 `SearchState`

**Files:**
- Create: `src/Shop3.Hybrid/Classical/JoinOrder.cs`
- Create: `src/Shop3.Hybrid/Classical/SearchState.cs`
- Test: `tests/Shop3.Hybrid.Tests/Classical/JoinOrderTests.cs`, `tests/Shop3.Hybrid.Tests/Classical/SearchStateTests.cs`

**Interfaces:**
- Produces:
  - `internal static class JoinOrder { public static IReadOnlyList<object> Order(IReadOnlyList<object> positives, StaticAnalysis statics) }`
    - 동적 여부는 `statics.IsStatic(predicate)`로 가린다. 인자 수는 atom의 리스트 길이에서 1을 뺀 값이다.
  - `internal sealed class SearchState : IEquatable<SearchState>`
    - `public static SearchState From(IEnumerable<int> ids)`: 정렬하고 중복을 없앤다.
    - `public IReadOnlyList<int> Ids`: 정렬된 id
    - `public SearchState With(IReadOnlyCollection<int> deleted, IReadOnlyCollection<int> added)`: 삭제를 먼저, 추가를 다음에 적용한다.
    - 같음과 hash는 `Ids`의 내용으로 정한다.

- [ ] **Step 1: 테스트를 쓴다**

```csharp
// JoinOrderTests. domain: (defdomain d ((:action a :parameters (?x ?y) :precondition (and (t ?x) (rel ?x ?y) (dyn ?x) (u ?y) (dyn2 ?y)) :effect (and (dyn ?y) (not (dyn2 ?y))))))
[Fact] public void Order_DynamicThenRelationsThenUnaryStatics_Stable()
    => Assert.Equal("(DYN ?X) (DYN2 ?Y) (REL ?X ?Y) (T ?X) (U ?Y)", Show(JoinOrder.Order(Positives("(T ?X) (REL ?X ?Y) (DYN ?X) (U ?Y) (DYN2 ?Y)"), statics)));

// SearchStateTests
[Fact] public void From_OrderAndDuplicatesIgnored() => Assert.Equal(SearchState.From([3, 1, 2]), SearchState.From([2, 3, 1, 1]));
[Fact] public void With_DeletesThenAdds() => Assert.Equal([1, 4], SearchState.From([1, 2, 3]).With(deleted: [2, 3], added: [4]).Ids);
[Fact] public void With_AddOfDeletedAtomKeepsIt() => Assert.Contains(3, SearchState.From([1, 3]).With(deleted: [3], added: [3]).Ids);
[Fact] public void EqualStates_EqualHash() => Assert.Equal(SearchState.From([5, 9]).GetHashCode(), SearchState.From([9, 5]).GetHashCode());
```

`Positives`와 `Show`는 테스트 안의 작은 helper다. `GrounderTests.Load`로 domain을 읽고, 문자열을 `SExprReader`로 읽어 atom 목록을 만든다.

- [ ] **Step 2: 실패를 확인한다**

Run: `dotnet test tests/Shop3.Hybrid.Tests --filter "FullyQualifiedName~JoinOrderTests|FullyQualifiedName~SearchStateTests"`
Expected: 컴파일 실패.

- [ ] **Step 3: 두 형식을 구현한다**

- [ ] **Step 4: 통과를 확인한다**

Run: 같은 명령
Expected: 5 passed.

- [ ] **Step 5: 커밋한다**

```bash
git add src/Shop3.Hybrid/Classical/JoinOrder.cs src/Shop3.Hybrid/Classical/SearchState.cs tests/Shop3.Hybrid.Tests/Classical/JoinOrderTests.cs tests/Shop3.Hybrid.Tests/Classical/SearchStateTests.cs
git commit -m "feat(hybrid): join order and search state for lifted search (ADR-027)"
```

---

### Task 3: `LiftedSuccessors`

**Files:**
- Modify: `src/Shop3/Planning/OperatorApplication.cs:137` (`ProcessEffectList`을 `private`에서 `internal`로. 동작은 바꾸지 않는다)
- Create: `src/Shop3.Hybrid/Classical/LiftedSuccessors.cs`
- Test: `tests/Shop3.Hybrid.Tests/Classical/LiftedSuccessorsTests.cs`

**Interfaces:**
- Consumes: `JoinOrder.Order`, `SearchState`(Task 2), `Grounder.Compile`의 `LiftedOperator`(기존), `AtomTable`(기존)
- Produces:
  - `internal sealed class LiftedSuccessors`
    - `public LiftedSuccessors(Domain domain, IReadOnlyList<Grounder.LiftedOperator> actions, StaticAnalysis statics, TheoremProver prover, MixedState start)`
      - `start`의 정적 atom을 한 번 모은다.
      - `LiftedOperator.Order`로 `domain.Operators`(정의 순서)의 `OperatorDef`를 찾는다.
    - `public AtomTable Atoms { get; }`: 탐색의 동적 atom id
    - `public SearchState Start { get; }`
    - `public MixedState Materialize(SearchState s)`: 정적 atom과 s의 동적 atom으로 만든 새 작업용 state
    - `public IReadOnlyList<(object Head, SearchState Next)> Expand(SearchState s, MixedState working)`: `working`은 `Materialize(s)`의 결과이고, 메서드는 그것을 돌려놓는다
    - `public void CheckAtomLimit(ClassicalLimits limits)`: `Atoms.Count > limits.MaxDynamicAtoms`이면 `ClassicalSolverException`
  - 알고리즘은 spec 5.3을 따른다.
    - satisfier는 `Grounder.Satisfiers(prover, JoinOrder.Order(conj.Positive, statics), working)`로 구한다.
    - head는 `Unifier.Substitute(op.Head, b)`다.
    - 적용 전에 `OperatorApplication.ProcessEffectList`로 delete/add를 펼치고, 그 atom들이 적용 전에 있었는지 기록한다.
    - `Apply(prover, working, head, def, null, ProtectionList.Empty)`가 null이면 건너뛴다.
    - 아니면 실제로 사라진 동적 atom과 새로 생긴 동적 atom으로 `s.With(...)`를 만들고, `working.RetractTo(tag)`로 되돌린다.

- [ ] **Step 1: 테스트를 쓴다**

```csharp
// Lights(GbfsSearchTests와 같은 :action turn-on/repair). 상태: (lamp l1) (lamp l2) (off l1) (broken l2)
[Fact] public void Expand_OnlyApplicableActions_InDefinitionThenSatisfierOrder()
    => Assert.Equal(["(!TURN-ON L1)", "(!REPAIR L2)"], Heads(Expand(Lights, "((lamp l1) (lamp l2) (off l1) (broken l2))")));

[Fact] public void Expand_NextStateEqualsOperatorApplication()
{
    // 각 후보의 Next를 Materialize한 동적 atom 집합 == 같은 head로 OperatorApplication.Apply한 뒤의 동적 atom 집합
}

[Fact] public void Expand_NegativePrecondition_RespectedLikePlanner()   // :precondition (and (lamp ?l) (not (on ?l)))  상태에 (on l1) → l1 후보 없음
[Fact] public void Expand_ForallPrecondition_RespectedLikePlanner()    // (forall (?d) (door ?d) (closed ?d)) 하나라도 열리면 후보 없음
[Fact] public void Expand_ForallEffect_AppliedLikePlanner()            // effect (forall (?l) (lamp ?l) (on ?l)) → 모든 lamp on
[Fact] public void Expand_OrPrecondition_SameHeadOnce()                // (or (a ?x) (b ?x)) 두 연언 모두 참인 ?x → head 한 번
[Fact] public void Expand_RandomSmallDomains_MatchBruteForce()
{
    // GrounderTests.RandomSmallDomains_MatchOperatorApplication의 생성기를 재사용한다.
    // 기대값: 모든 객체 조합으로 head를 만들어 OperatorApplication.Apply가 성공하는 head 집합과 그 결과 state.
    // 실제값: Expand의 (head, Next) 집합. 두 집합이 같아야 한다.
}
[Fact] public void Expand_RestoresWorkingState()                        // Expand 뒤 working.Atoms()가 호출 전과 같다
[Fact] public void CheckAtomLimit_Throws()                             // MaxDynamicAtoms = 1 → ClassicalSolverException
```

`Expand(domainText, stateText)` helper는 `GrounderTests.Load`, `Grounder.Compile`, `new LiftedSuccessors(...)`로 시작 state 하나를 펼친다.

- [ ] **Step 2: 실패를 확인한다**

Run: `dotnet test tests/Shop3.Hybrid.Tests --filter "FullyQualifiedName~LiftedSuccessorsTests"`
Expected: 컴파일 실패.

- [ ] **Step 3: `ProcessEffectList`을 internal로 바꾸고 `LiftedSuccessors`를 구현한다**

- [ ] **Step 4: 통과를 확인한다. 코어 테스트도 함께 돌린다**

Run: `dotnet test tests/Shop3.Hybrid.Tests --filter "FullyQualifiedName~LiftedSuccessorsTests" && dotnet test tests/Shop3.Tests --filter "Category!=OracleLarge"`
Expected: 9 passed. `Shop3.Tests`도 모두 통과한다(1027개).

- [ ] **Step 5: 커밋한다**

```bash
git add src/Shop3/Planning/OperatorApplication.cs src/Shop3.Hybrid/Classical/LiftedSuccessors.cs tests/Shop3.Hybrid.Tests/Classical/LiftedSuccessorsTests.cs
git commit -m "feat(hybrid): lifted successors applied with OperatorApplication (ADR-027)"
```

---

### Task 4: `GoalProjection`

**Files:**
- Create: `src/Shop3.Hybrid/Classical/GoalProjection.cs`
- Modify: `src/Shop3.Hybrid/Classical/SolverState.cs` (id 목록으로 만드는 `public static SolverState FromIds(IEnumerable<int> ids, int atomCount)` 추가)
- Modify: `src/Shop3.Hybrid/Classical/ClassicalLimits.cs` (`MaxProjectionActions` = 200,000, `MaxReachabilityAtoms` = 20,000 추가. `MaxGroundActions`는 Task 7에서 지운다)
- Test: `tests/Shop3.Hybrid.Tests/Classical/GoalProjectionTests.cs`

**Interfaces:**
- Consumes: `JoinOrder.Order`(Task 2), `FormulaCompiler.TryToDnf`, `Grounding`, `GroundAction`, `AtomTable`, `RelaxedPlanHeuristic`, `GoalTest`(기존)
- Produces:
  - `internal static class GoalProjection`
    - `public static Grounding Build(IReadOnlyList<Grounder.LiftedOperator> actions, StaticAnalysis statics, TheoremProver prover, MixedState start, object goal, ClassicalLimits limits, Action checkLimits)`
  - 알고리즘은 spec 5.5를 따른다. 하위 목표를 시작하는 규칙(변수 atom, `forall`, 부정 제외)과 잎 action(`(LEAF atom)`, Order 999)도 포함한다.
  - 실패
    - `g`를 DNF로 바꿀 수 없으면 `ClassicalSolverException`. 메시지는 지금 `GoalTest.Create`의 "the goal cannot be grounded: …"와 같다.
    - projection action이 `MaxProjectionActions`를 넘으면 `ClassicalSolverException`("the goal projection has more than N actions (ClassicalLimits)")
  - `checkLimits()`는 하위 목표 하나를 처리할 때마다 부른다.

- [ ] **Step 1: 테스트를 쓴다**

```csharp
[Fact] public void RackLab_ProjectionIsSmall_AndContainsGoalPlace()
{
    var g = Build(RackLab.BuildDomain(), RackLab.BuildProblem(4, 48, 2), RackLab.Goal(4, 2));
    Assert.True(g.Actions.Count(a => !IsLeaf(a)) <= 50, $"{g.Actions.Count}");
    Assert.Contains(g.Actions, a => SExprPrinter.Prin1(a.Head) == "(!PLACE-TUBE T1 R4S96 RACK4 W1)");
}
[Fact] public void RackLab_StartHeuristicFinite()      // RelaxedPlanHeuristic(g).Evaluate(start, GoalTest.Create(goal, g, …)) is not null
[Fact] public void AtomTrueAtStartWithoutAchiever_GetsLeaf()   // 예: (ARM-FREE)에 LEAF action이 있다
[Fact] public void NonGroundGoal_SeedsProjection()     // Roads: goal (at r1 ?where), r1 at a → projection에 !DRIVE 하나 이상
[Fact] public void ForallGoal_SeedsGroundBodies()      // goal (forall (?l) (lamp ?l) (on ?l)) → (on l1), (on l2) 달성 action이 있다
[Fact] public void UncompilableGoal_Throws()           // goal (eval (< 1 2)) → ClassicalSolverException
[Fact] public void TooManyProjectionActions_Throws()   // MaxProjectionActions = 1, RackLab(2,24,2) → ClassicalSolverException
```

- [ ] **Step 2: 실패를 확인한다**

Run: `dotnet test tests/Shop3.Hybrid.Tests --filter "FullyQualifiedName~GoalProjectionTests"`
Expected: 컴파일 실패.

- [ ] **Step 3: `GoalProjection`, `SolverState.FromIds`, 새 한도 둘을 구현한다**

- [ ] **Step 4: 통과를 확인한다**

Run: 같은 명령
Expected: 7 passed.

- [ ] **Step 5: 커밋한다**

```bash
git add src/Shop3.Hybrid/Classical/GoalProjection.cs src/Shop3.Hybrid/Classical/SolverState.cs src/Shop3.Hybrid/Classical/ClassicalLimits.cs tests/Shop3.Hybrid.Tests/Classical/GoalProjectionTests.cs
git commit -m "feat(hybrid): goal projection for h_FF (ADR-027)"
```

---

### Task 5: `RelaxedReachability`

**Files:**
- Create: `src/Shop3.Hybrid/Classical/RelaxedReachability.cs`
- Test: `tests/Shop3.Hybrid.Tests/Classical/RelaxedReachabilityTests.cs`

**Interfaces:**
- Consumes: `JoinOrder.Order`(Task 2), `OperatorApplication.ProcessEffectList`(Task 3), `MaxReachabilityAtoms`(Task 4)
- Produces:
  - `internal enum Reachability { Reachable, Unreachable, Unknown }`
  - `internal static class RelaxedReachability`
    - `public static Reachability Check(IReadOnlyList<Grounder.LiftedOperator> actions, StaticAnalysis statics, TheoremProver prover, MixedState start, IReadOnlyList<LiftedConjunction> goalDnf, ClassicalLimits limits, Action checkLimits)`
  - 알고리즘은 spec 5.6을 따른다.
    - 층 단위로 진행하고, 층 끝에서 목표 연언의 양의 literal 전체를 `and`로 묶어 증명한다.
    - 새 atom이 없으면 Unreachable이다.
    - 더한 새 atom이 `MaxReachabilityAtoms`를 넘으면 그 자리에서 Unknown이다.
    - semi-naive로 만들어도 되지만 결과는 같아야 한다.
  - `checkLimits()`는 action마다 부르고, 던지면 전파한다.

- [ ] **Step 1: 테스트를 쓴다**

```csharp
[Fact] public void RepairThenTurnOn_Reachable()           // Lights, (broken l2), goal (on l2)
[Fact] public void NoActionAchieves_Unreachable()         // goal (on l3), (lamp l3)만 있고 off/broken 없음
[Fact] public void OrGoal_OneBranchReachable_Reachable()  // goal (or (on l3) (on l2))
[Fact] public void ForallEffectAtoms_Counted()            // 전부 켜는 forall-effect action만이 goal에 닿는다 → Reachable
[Fact] public void BudgetExceeded_Unknown_NoException()   // RackLab(4,48,2), MaxReachabilityAtoms = 10 → Unknown
[Fact] public void CheckLimitsThrows_Propagates()         // checkLimits = () => throw new OperationCanceledException() → Assert.Throws<OperationCanceledException>
[Fact] public void RackLab_TwoRacks_ReachableWithinDefaultBudget()  // RackLab(2,24,2), Default → Reachable
```

- [ ] **Step 2: 실패를 확인한다**

Run: `dotnet test tests/Shop3.Hybrid.Tests --filter "FullyQualifiedName~RelaxedReachabilityTests"`
Expected: 컴파일 실패.

- [ ] **Step 3: 구현한다**

- [ ] **Step 4: 통과를 확인한다**

Run: 같은 명령
Expected: 7 passed.

- [ ] **Step 5: 커밋한다**

```bash
git add src/Shop3.Hybrid/Classical/RelaxedReachability.cs tests/Shop3.Hybrid.Tests/Classical/RelaxedReachabilityTests.cs
git commit -m "feat(hybrid): budgeted relaxed reachability check (ADR-027)"
```

---

### Task 6: `LiftedGbfs`

**Files:**
- Create: `src/Shop3.Hybrid/Classical/LiftedGbfs.cs`
- Test: `tests/Shop3.Hybrid.Tests/Classical/LiftedGbfsTests.cs` (`GbfsSearchTests`의 사례를 옮긴다)

**Interfaces:**
- Consumes: `LiftedSuccessors`(Task 3), `SearchState`(Task 2)
- Produces:
  - `internal sealed class LiftedGbfs(LiftedSuccessors successors, Func<SearchState, int?> heuristic, Func<MixedState, bool> isGoal)`
    - `public IEnumerable<IReadOnlyList<object>> Plans(int maxDepth, Action checkLimits)`: `successors.Start`에서 시작하고, 계획은 ground head의 목록이다.
    - `public int Expansions { get; }`
    - `public long SuccessorTicks { get; }`, `public long HeuristicTicks { get; }`: `Stopwatch.GetTimestamp()`의 차이를 더한 값
  - heuristic이 null이면 `int.MaxValue / 2`로 넣는다. 나머지는 Global Constraints의 GBFS 규칙이다.

- [ ] **Step 1: `GbfsSearchTests`의 사례를 새 API로 옮겨 쓴다**

각 사례의 이름과 기대값은 그대로 둔다. 원래 사례는 `FindsPlan_RepairThenTurnOn`, `GoalAtStart_EmptyPlanFirst`, 깊이 상한, 목표 state마다 계획 하나, 지연 생성, 짧은 경로로 다시 열기다. heuristic은 테스트에서 `GoalProjection.Build`와 `RelaxedPlanHeuristic`으로 만든다. 다음 둘을 더한다.

```csharp
[Fact] public void NullHeuristic_NodeKeptNotPruned()    // heuristic = _ => null 이어도 RepairThenTurnOn 계획이 나온다
[Fact] public void Counters_CountExpansions()           // Expansions > 0, SuccessorTicks > 0
```

- [ ] **Step 2: 실패를 확인한다**

Run: `dotnet test tests/Shop3.Hybrid.Tests --filter "FullyQualifiedName~LiftedGbfsTests"`
Expected: 컴파일 실패.

- [ ] **Step 3: 구현한다**

- [ ] **Step 4: 통과를 확인한다**

Run: 같은 명령
Expected: 옮긴 사례와 새 사례가 모두 통과한다.

- [ ] **Step 5: 커밋한다**

```bash
git add src/Shop3.Hybrid/Classical/LiftedGbfs.cs tests/Shop3.Hybrid.Tests/Classical/LiftedGbfsTests.cs
git commit -m "feat(hybrid): GBFS over lifted successors (ADR-027)"
```

---

### Task 7: `ClassicalGoalSearch` 연결, ground 방식 삭제, 기존 테스트 정리

**Files:**
- Modify: `src/Shop3.Hybrid/Classical/ClassicalGoalSearch.cs`
- Modify: `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs:121` (계획이 head 목록이 된다: `plan.Select(h => (object)new Cons(TaskKw, h))`)
- Modify: `src/Shop3.Hybrid/Classical/ClassicalLimits.cs` (`MaxGroundActions` 삭제)
- Modify: `src/Shop3.Hybrid/Classical/Grounder.cs` (`Ground`, `Closure`, `Actions`, `CheckAtomLimit`와 그것들만 쓰던 helper 삭제. `Compile`, `Satisfiers`, `Literals`, `Effects`는 남긴다. `Effects`가 더 이상 쓰이지 않으면 지운다)
- Delete: `src/Shop3.Hybrid/Classical/GbfsSearch.cs`, `tests/Shop3.Hybrid.Tests/Classical/GbfsSearchTests.cs`
- Modify tests:
  - `Classical/GrounderTests.cs`: `Ground` 관련 사례를 지운다. `Compile` 사례(`NegativeBeforeItsBindingPositive_Throws`, `DynamicAxiomInPrecondition_Throws`, `DynamicForallEffectBounds_Throws`, `PlainOperators_NotGrounded`→`Compile`이 action만 고르는지 확인으로 바꿈, `OperatorEffect_MakesPredicateDynamic`, `NoActions_NothingGrounded`→`Compile` 빈 결과)는 남긴다. `Load`, `State` helper는 남기고, `GroundOk`, `Id`는 지운다.
  - `Classical/GoalTestTests.cs`, `Classical/SolverStateTests.cs`, `Classical/RelaxedPlanHeuristicTests.cs`: `GroundOk`로 만든 `Grounding`을 쓰는 곳은 작은 `Grounding`을 직접 만들거나 `GoalProjection.Build`를 쓰도록 바꾼다. 기대값은 그대로 둔다.
  - `Classical/ClassicalIntegrationTests.cs`: `Groundings` assert 4개를 바꾼다. `Classical_RegroundsWhenStateLeavesClosure`는 이름을 `Classical_TwoGoalTasks_OneProjectionEach`로 바꾸고, 계획 assert와 `Projections == 2`만 둔다.
  - `Classical/ActionGoalTests.cs`: `TooLarge_Throws`는 `MaxProjectionActions = 1`로 같은 예외를 확인한다.
  - `GoalActionTests.cs`: `GoalInsideMethod`, `GoalWithStaticAxiomAndForall`은 정확한 순서 대신 계획 길이와 마지막 state의 목표 만족을 확인한다.
  - `HybridClassicalExampleTests.cs`: `Example_GroundActionCounts_Unchanged`를 지운다.
  - `TypedLabGoalTests.cs`: grounding 축소 테스트를 지운다.

**Interfaces:**
- Consumes: Task 2~6의 모든 형식
- Produces (`ClassicalGoalSearch`):
  - `public IEnumerable<IReadOnlyList<object>> Plans(TheoremProver prover, MixedState state, object goal, int maxDepth, Action checkLimits)`
  - `internal ClassicalSearchStats Stats { get; }`
  - `internal sealed class ClassicalSearchStats`
    - `int Projections`, `long ProjectionTicks`, `long ReachabilityTicks`, `Reachability? LastReachability`, `int UnreachableVerdicts`, `int Expansions`, `long SuccessorTicks`, `long HeuristicTicks`
  - `Groundings`는 지운다.
- `Plans` 순서
  1. 정적 분석과 `actions`는 생성자에서 만든다(지금과 같다).
  2. 호출마다 `LiftedSuccessors`를 만든다.
  3. 시작 state가 목표이면(`prover`로 판정) `[]` 하나를 내고 끝낸다.
  4. `GoalProjection.Build`를 하고 `Stats.Projections++`.
  5. `RelaxedReachability.Check`를 한다. Unreachable이면 `UnreachableVerdicts++`하고 끝낸다.
  6. `LiftedGbfs`로 계획을 낸다. 펼침이 끝날 때마다 `Stats`에 카운터를 더한다.
  7. `ClassicalSolverException`은 `Guard`로 `ShopPlanningException`으로 바꾼다. projection과 `GoalTest.Create`의 예외는 첫 계획보다 먼저 나야 한다(지금처럼 열심히 계산한다).

- [ ] **Step 1: 새 통합 테스트를 쓴다(`ClassicalIntegrationTests`에 더한다)**

```csharp
[Fact] public void ReachabilityUnknown_UnreachableGoal_NoPlanNoException()
{
    // Lights, goal (on l3) with no achiever; reducer.Limits = Default with { MaxReachabilityAtoms = 0 }
    // → Assert.Empty(r.Plans); Assert.False(r.TimedOut); Assert.Equal(Reachability.Unknown, reducer.Solver!.Stats.LastReachability)
}
[Fact] public void GoalAtStart_SkipsReachability()
{
    // goal already true, MaxReachabilityAtoms = 0 → 계획 하나(빈 정제), Stats.LastReachability == null
}
[Fact] public void UnreachableGoal_VerdictCounted()     // 지금의 Classical_UnreachableGoal_NoPlanFast에 UnreachableVerdicts == 1 assert를 더한다
[Fact] public void RackLab_EightRacks_PlansWithinTenSeconds()
{
    // HybridShop3Library, RackLab(8, 96, 2), MaxStepsPerGoal = 400, TimeLimit 10 s
    // → 계획이 있다. 계획을 Shop3Library(일반 Planner)로 다시 실행한 마지막 state가 RackLab.Goal을 만족한다(TypedLabGoalTests의 replay helper 방식)
}
```

- [ ] **Step 2: 실패를 확인한다**

Run: `dotnet test tests/Shop3.Hybrid.Tests --filter "FullyQualifiedName~ClassicalIntegrationTests"`
Expected: 컴파일 실패(`Stats`, `Reachability` 연결 없음).

- [ ] **Step 3: `ClassicalGoalSearch`를 고치고 reducer 한 줄을 바꾼다. 그다음 ground 방식 코드를 지우고, 위 목록대로 기존 테스트를 정리한다**

- [ ] **Step 4: 전체 hybrid 테스트와 코어 테스트를 돌린다**

Run: `dotnet test tests/Shop3.Hybrid.Tests && dotnet test tests/Shop3.Tests --filter "Category!=OracleLarge"`
Expected: 모두 통과. 실패가 하나라도 있으면 끝난 것이 아니다.

- [ ] **Step 5: 커밋한다**

```bash
git add -A src/Shop3.Hybrid tests/Shop3.Hybrid.Tests
git commit -m "feat(hybrid): classical search runs lifted; remove pre-grounding (ADR-027)"
```

---

### Task 8: 받아들이는 기준 측정, 문서, ADR 승인

**Files:**
- Modify: `docs/evaluation/benchmark.md` (새 절 "lifted 고전 탐색 (ADR-027)")
- Modify: `docs/hybrid.md` (5장: grounding 설명 → lifted successor, 목표 projection, 도달 검사. 크기 상한 → 새 한도)
- Modify: `docs/adr/ADR-027-lifted-classical-search.md`, `docs/adr/ADR-023-action-schema-goal-tasks.md`, `docs/adr/README.md`

- [ ] **Step 1: 측정한다. 측정 파일은 커밋하지 않는다**

임시 `tests/Shop3.Hybrid.Tests/TmpAcceptance.cs`에서 Release로 Task 1과 같은 경우를 잰다. 경우마다 다음을 적는다.
- 전체 시간, 계획 길이
- `Stats`: projection 시간, 도달 검사 시간과 결과, 펼친 노드 수, 노드당 successor 시간과 h 시간

참고값으로 랙 (8,96,10)과 배달 (16,32)의 펼친 노드 수도 적는다.

이슈 #21 코멘트(비교 대상 프로젝트가 upstream으로 옮길 기준)에 맞춰 다음을 함께 적는다.
- **계획 길이:** 경우마다 새 계획 길이를 기준선(Task 1) 길이와 나란히 적는다. 기준선보다 긴 경우가 있으면 표시한다. 기준은 아니고 기록이다.
- **코멘트의 기준과 비교:** 준비 시간(projection과 도달 검사)을 "1초 미만"과, 노드당 비용(successor와 h)을 "수 ms"와 나란히 적는다.
- 코멘트의 2·3번(계획 길이 상한 분리, 결과 구분, 공개 API, 진행 상황, 상태 수 한도, 취소)은 이 계획의 범위 밖이다. 후속 ADR-029(계획 길이 상한과 결과 구분)과 ADR-030(공개 탐색 API, 진행 상황, 상태 수 한도, 취소)로 다룬다고 `benchmark.md` 새 절 끝에 한 줄로 적는다.

Run: `dotnet test tests/Shop3.Hybrid.Tests -c Release --filter "FullyQualifiedName~TmpAcceptance" --logger "console;verbosity=detailed"`
Expected: 결과를 Task 1의 기준선과 비교한다.

- [ ] **Step 2: 기준을 판정한다**

- 기준 1: 배달 (6,12) 전체 `FindPlans` 50 ms 미만, Release 웜업 뒤 중앙값 (2026-12-11 결정: 받아들일 만한 성능이면 배수로 판단하지 않는다). 처음에는 "새 시간 ≤ 2 × 기준선"이었다.
- 기준 2: 랙 8랙이 1초 안에 유효한 계획
- 기준 3: Task 7의 전체 테스트 통과

**하나라도 넘지 못하면 여기서 멈춘다.** ADR-027을 APPROVED로 바꾸지 않는다. 측정 결과를 `benchmark.md`에 적고 커밋한 뒤 사용자에게 보고한다.

필요하면 `MaxReachabilityAtoms` 기본값이나 작업용 state를 만드는 비용(spec 8장, 구현자 재량)을 조정해서 다시 잰다. 조정한 값과 이유는 `benchmark.md`에 적는다. 기본값을 바꾸면 Task 4의 `ClassicalLimits`와 이 계획의 Global Constraints도 함께 고친다.

- [ ] **Step 3: 문서를 고친다**

- `benchmark.md`: 기준선과 새 값, 노드 수 × 노드당 비용 분해, 도달 검사 결과를 표로 적는다.
- `hybrid.md` 5장을 고친다.
- ADR-027
  - 상태를 APPROVED로 바꾼다.
  - Constraint의 join 순서 문장을 DNF 연언 기준으로 고친다(spec 5.2).
  - 열린 질문을 "projection은 `Plans` 호출마다 한 번(측정 결과 …)"으로 정해 지운다.
  - Context에 실측 결과 한 줄을 더한다.
- ADR-023: "ADR-022에서 이어받는 고전 탐색 결정"의 해당 항목(grounding, 고전 탐색 state, GBFS의 후보 순서, h_FF, 취소와 시간)과 크기 상한 항목 앞에 "→ ADR-027이 대체"를 표시한다. ADR-023의 상태는 APPROVED로 둔다(부분 대체).
- README 목록에서 ADR-027의 상태를 APPROVED로 바꾼다.

- [ ] **Step 4: 전체 테스트를 다시 돌린다**

Run: `dotnet test tests/Shop3.Hybrid.Tests && dotnet test tests/Shop3.Tests --filter "Category!=OracleLarge"`
Expected: 모두 통과.

- [ ] **Step 5: 커밋한다**

```bash
git add docs/evaluation/benchmark.md docs/hybrid.md docs/adr/ADR-027-lifted-classical-search.md docs/adr/ADR-023-action-schema-goal-tasks.md docs/adr/README.md
git commit -m "docs: measure lifted classical search; approve ADR-027 (ADR-027)"
```
