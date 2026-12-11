# Classical Goal Search Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** HybridShop3 solves goal tasks `(:goal g)` with an inner classical solver. The solver grounds with static predicates as types, then searches with GBFS and a counter-based h_FF. It is the default, and falls back to the existing depth-first path when grounding is impossible.

**Architecture:**
- New internal namespace `Shop3.Hybrid.Classical`, in these stages: static analysis → lifted DNF compile → grounding (relaxed-reachability fixpoint) → bitset solver state → h_FF → GBFS generator.
- `GoalTaskReducer` calls it after goal methods. It yields one `GOAL-PLAN` candidate per plan found, and continues the search on backtrack.
- Core `src/Shop3` is untouched (ADR-018).

**Tech Stack:** C# / .NET 10, xUnit (`tests/Shop3.Hybrid.Tests`), domains in tests written as SHOP3 Lisp text via `Shop3Library.LoadText`.

**Spec:** `docs/superpowers/specs/2026-12-10-hybrid-classical-goal-search-design.md` (paths in this plan are relative to `csharp/`; work in the worktree `/Users/sonjiho/Workspace/shop3-hybrid-landmarks`, branch `feat/hybrid-landmarks`, draft PR #15).

**TDD:** Every code task follows red → green → commit. Write the test, run it and see it fail for the stated reason, then implement, run it and see it pass, then commit. Do not write production code without a failing test.

## Global Constraints

- Do not modify `src/Shop3` (ADR-018). If a core change seems necessary, stop and report.
- Everything new in `Shop3.Hybrid.Classical` is `internal`. Tests reach it through the existing `InternalsVisibleTo("Shop3.Hybrid.Tests")`.
- Limits, as internal constants:
  - `MaxGroundActions = 200_000`
  - `MaxDynamicAtoms = 100_000`
  - `MaxGoalConjunctions = 1_000`
  - exceeding any of them → fall back to depth-first.
- Effects are applied delete first, then add, as `OperatorApplication` does.
- GBFS ignores operator cost (unit cost), also when `OptimizeCost` is on (user decision). It yields one plan per distinct goal state.
- Search depth = `MaxStepsPerGoal` − the steps the pursuit has already used. The closed set records the minimum depth per state and reopens a state when a shorter path reaches it.
- Ambiguous application: in a state where ≥2 applicable ground actions share a head but differ in effects, none of them is a successor in that state. All of them still count for h_FF.
- Goal methods (rule 2) come before the solver. Rule 1 (`GOAL-HOLDS`) is unchanged.
- The search state (`MixedState`) is only read. The solver copies into its own representation (ADR-010).
- One reducer and its caches per `FindPlans` call; no static mutable state (ADR-007).
- `TimeLimit` and cancellation: call `checkLimits()` once per GBFS expansion and once per operator during grounding.
- Results are deterministic: candidate order is operator definition order, then satisfier order; open-list ties go by insertion order.
- Documents follow ADR-013 (SHOP3 terms) and ADR-014 (each concept is introduced first by the plain question it answers).

## Review Focus

1. **Existential goal variables:** `(:goal (at pkg ?where))` followed by a task that uses `?where` must receive the binding under `Classical`. Test: Task 8 `Classical_GoalVariableBindingFlowsToNextTask`.
2. **Goal already true:** a 0-step plan, labeled `GOAL-HOLDS`, and no grounding. Test: Task 8 `Classical_GoalAlreadyHolds_NoSolverRun`.
3. **Unreachable goal:** "no plan", quickly, with `TimedOut == false`. Test: Task 8 `Classical_UnreachableGoal_NoPlanFast`.
4. **Truck-style operator** (`?from` only in the precondition and the delete list): the plans must still apply in the Planner. Tests: Task 7 `AmbiguousHead_NotASuccessor`, Task 8 `Classical_TruckDomain_PlanApplies`.
5. **Backtracking into a goal task after the outer task fails:** the second goal state's plan must be found. Test: Task 8 `Classical_OuterFailure_SecondPlanFromGenerator`.

---

### Task 1: ADR-022 — classical goal search replaces ADR-019

**Files:**
- Create: `docs/adr/ADR-022-hybrid-classical-goal-search.md` (copy `docs/adr/TEMPLATE.md`)
- Modify: `docs/adr/ADR-019-hybrid-search-guidance.md` (status line only → `SUPERSEDED by ADR-022`)
- Modify: `docs/adr/README.md` (ADR-019 row status; new ADR-022 row, `APPROVED`)

- [ ] **Step 1: Write ADR-022.**
  - **Context:** why (spec §1), the alternatives considered (spec §5), and the user decisions (spec §8).
  - **Constraint**, in imperative form:
    - Every rule from the Global Constraints above.
    - Carry over the still-valid ADR-019 rules for the depth-first path verbatim: relaxed pruning only on proof, `RelaxedPlan` ordering, the (state, `g`) cache, no failure memo, and the over-approximation rules for new prover operators.
    - The fallback conditions from spec §4.2.
    - "No method inside a solver plan" (spec §4.6).
    - "`Classical` is the default; plans and `Which.All` lists differ from `DepthFirst`; for optimal plans use `DepthFirst`".
  - **Code references:** the files that Tasks 2–8 create.
- [ ] **Step 2: Update ADR-019's status line and the README rows.**
- [ ] **Step 3: Commit.**

```bash
git add docs/adr && git commit -m "docs(adr): ADR-022 classical goal search for goal tasks; supersede ADR-019"
```

### Task 2: Static analysis

**Files:**
- Create: `src/Shop3.Hybrid/Classical/StaticAnalysis.cs`
- Test: `tests/Shop3.Hybrid.Tests/Classical/StaticAnalysisTests.cs`

**Interfaces:**
- Produces:
  - `internal sealed class StaticAnalysis`
  - `static StaticAnalysis Of(Domain domain)`
  - `bool IsStatic(Symbol predicate)`: true when the predicate is not in any operator's delete or add list (including `forall` effect bodies) and is not the head of a dynamic axiom.
  - `bool IsStaticAxiom(Symbol predicate)`: true when the predicate is an axiom head and every branch body uses only static predicates or static axioms and is monotone. Reuse `RelaxedAnalysis.IsMonotone`; make it `internal static` if it is private.

- [ ] **Step 1: Write the failing tests.** Domain for all of them:

```lisp
(defdomain d
  ((:operator (!move ?x ?from ?to) ((at ?x ?from) (connected ?from ?to)) ((at ?x ?from)) ((at ?x ?to)))
   (:operator (!paint-all) () () ((forall (?r) ((room ?r)) ((painted ?r)))))
   (:- (place ?p) ((room ?p)))
   (:- (occupied ?p) ((at ?x ?p)))
   (:- (quiet ?p) ((room ?p) (not (noisy ?p))))))
```

  Tests:
  - `OperatorEffectPredicates_AreDynamic`: `at` and `painted` are not static.
  - `PredicatesOnlyInPreconditionsOrState_AreStatic`: `connected` and `room` are static.
  - `AxiomOverStaticPredicates_IsStaticAxiom`: `place` is a static axiom (the type hierarchy case).
  - `AxiomOverDynamicPredicate_IsNotStatic`: `occupied` is not static.
  - `NonMonotoneAxiom_IsNotStaticAxiom`: `quiet` is not a static axiom.
- [ ] **Step 2: Run, expect a compile failure (`StaticAnalysis` not found).**
  `dotnet test tests/Shop3.Hybrid.Tests --filter StaticAnalysisTests`
- [ ] **Step 3: Implement `StaticAnalysis`.** Compute the axiom fixpoint: an axiom is static only if every axiom predicate it uses is static.
- [ ] **Step 4: Run the tests, expect PASS.**
- [ ] **Step 5: Commit.** `feat(hybrid): static predicate analysis for classical goal search`

### Task 3: Compile formulas to lifted DNF with a groundability check

**Files:**
- Create: `src/Shop3.Hybrid/Classical/FormulaCompiler.cs`, `src/Shop3.Hybrid/Classical/FallbackReason.cs`, `src/Shop3.Hybrid/Classical/ClassicalLimits.cs`
- Test: `tests/Shop3.Hybrid.Tests/Classical/FormulaCompilerTests.cs`

**Interfaces:**
- Consumes: `StaticAnalysis` (Task 2).
- Produces:
  - `internal static class ClassicalLimits { const int MaxGroundActions = 200_000, MaxDynamicAtoms = 100_000, MaxGoalConjunctions = 1_000; }`
  - `internal enum FallbackReason { None, OperatorNotGroundable, GoalNotGroundable, TooLarge }`
  - `internal sealed record StaticForall(object Vars, object Bounds, LiftedConjunction Body)`
  - `internal sealed record LiftedConjunction(IReadOnlyList<object> Positive, IReadOnlyList<object> Negative, IReadOnlyList<StaticForall> Foralls)`
    - `Positive` and `Negative` hold atoms that may contain variables.
    - Positive atoms of static axioms stay in `Positive`. The prover proves them during grounding.
  - `internal static class FormulaCompiler`
    - `static bool TryToDnf(object formula, StaticAnalysis statics, out IReadOnlyList<LiftedConjunction> dnf)`
    - Accepted: atom, `and`, `or`, `exists` (its variables are dropped into the conjunction), `not` of an atom, and `forall` whose bounds use only static predicates and static axioms and whose body compiles to exactly one conjunction.
    - Rejected, returning false:
      - `not` of a non-atom
      - `eval`, `call`, `assign`, `assign*`, `:external`, `setof`, `bagof`, `:sort-by`, `:first`, `:random`, `enforce`, `imply`, `%cut%`
      - an atom of a dynamic axiom
      - more than `MaxGoalConjunctions` (1,000) conjunctions
    - An empty or NIL formula gives one empty conjunction.

- [ ] **Step 1: Write the failing tests.** Use `SExprReader.ReadOne` formulas and the Task 2 domain.
  - `AndOfAtoms_OneConjunction`: `(and (at a p1) (not (at b p1)))` → 1 conjunction, 1 positive, 1 negative.
  - `OrDistributes`: `(and (or (at a p1) (at a p2)) (room r1))` → 2 conjunctions, each with 2 positives.
  - `Exists_FlattensIntoConjunction`: `(exists (?p) ((at a ?p)))` → 1 conjunction, positive `(at a ?p)`.
  - `ForallWithStaticBounds_Accepted`: `(forall (?r) ((room ?r)) ((painted ?r)))` → 1 conjunction with 1 `StaticForall`.
  - `ForallWithDynamicBounds_Rejected`: `(forall (?x) ((at ?x p1)) ((painted p1)))` → false.
  - `RejectedConstructs` (Theory): `(eval 1)`, `(call + 1 2)`, `(setof ?x (at ?x p1) ?l)`, `(imply (at a p1) (at b p1))`, `(not (and (at a p1) (at b p1)))`, `(occupied p1)` → false.
  - `NilFormula_OneEmptyConjunction`.
  - `TooManyConjunctions_Rejected`: an `and` of 11 binary `or`s (2^11 = 2,048 > 1,000) → false.
- [ ] **Step 2: Run, expect a compile failure.**
- [ ] **Step 3: Implement `FormulaCompiler.TryToDnf`.** Do a recursive cross-product on `and` and concatenation on `or`. Check the size cap during distribution.
- [ ] **Step 4: Run, expect PASS.**
- [ ] **Step 5: Commit.** `feat(hybrid): compile preconditions and goals to lifted DNF`

### Task 4: Grounding

**Files:**
- Create: `src/Shop3.Hybrid/Classical/AtomTable.cs`, `GroundAction.cs`, `Grounding.cs`, `Grounder.cs`
- Test: `tests/Shop3.Hybrid.Tests/Classical/GrounderTests.cs`

**Interfaces:**
- Consumes: Tasks 2–3.
- Produces:
  - `internal sealed class AtomTable`
    - `int Count`
    - `int GetOrAdd(object groundAtom)`
    - `bool TryGet(object groundAtom, out int id)`
    - `object Atom(int id)`
    - Keyed with `LispEqualComparer.Instance`.
  - `internal sealed record GroundAction(object Head, int OperatorOrder, int[] Pre, int[] Neg, int[] Del, int[] Add)`
    - `Head` is ground.
    - `OperatorOrder` is the domain definition order.
    - The id arrays hold dynamic atoms only.
  - `internal sealed record Grounding(AtomTable Atoms, IReadOnlyList<GroundAction> Actions, MixedState Closure)`
    - `Closure` is the relaxed fixpoint state. It contains static facts and every reachable dynamic atom.
  - `internal static class Grounder`
    - `static Grounding? TryGround(Domain domain, StaticAnalysis statics, TheoremProver prover, MixedState state, IReadOnlySet<Symbol>? allowed, Action checkLimits, out FallbackReason reason)`
    - `allowed == null` means all operators whose names do not start with `!!`.

Algorithm (not determined by the signature):
1. Compile each allowed operator's precondition with `FormulaCompiler`. Any failure → `OperatorNotGroundable`. Effects must be atoms or `forall` effects with static bounds. Skip `:protection` entries. A non-ground effect after binding, or any other effect form → `OperatorNotGroundable`.
2. **Closure:** `new MixedState(state.Atoms())`. Repeat until nothing new is added:
   - For each operator conjunction, find the satisfiers of its `Positive` atoms with `prover.FindSatisfiers(And(Positive…), closure, Bindings.Empty, justOne: false)`.
   - Add the substituted add effects.
   - This is the delete relaxation; negative literals are ignored.
   - Call `checkLimits()` per operator.
   - If dynamic atoms exceed `MaxDynamicAtoms` → `TooLarge`.
3. **Actions:** for each (operator, conjunction, satisfier) in the closure:
   - Substitute into the head; skip the satisfier if the head is not ground.
   - Expand each `StaticForall`: find the satisfiers of its bounds in the closure, and append the body literals.
   - Every negative literal must be ground, else `OperatorNotGroundable`.
   - Static literals are checked once against the closure and then dropped: a positive one that fails or a negative one that holds drops the action.
   - Dynamic literals become ids.
   - Deduplicate identical (Head, Pre, Neg, Del, Add).
   - More than `MaxGroundActions` actions → `TooLarge`.

- [ ] **Step 1: Write the failing tests.**

```lisp
(defdomain delivery
  ((:operator (!move ?r ?from ?to) ((robot ?r) (at ?r ?from) (connected ?from ?to)) ((at ?r ?from)) ((at ?r ?to)))
   (:operator (!pick ?r ?p ?l) ((robot ?r) (at ?r ?l) (at ?p ?l) (package ?p) (not (holding ?r ?p))) ((at ?p ?l)) ((holding ?r ?p)))))
;; state: (robot r1) (package p1) (at r1 a) (at p1 b) (connected a b) (connected b c)
```

  - `GroundsOnlyReachableTypedActions`:
    - Actions (as `Prin1` heads) are exactly `(!MOVE R1 A B)`, `(!MOVE R1 B C)`, `(!PICK R1 P1 B)`.
    - Static atoms (`robot`, `connected`, `package`) get no ids.
  - `NegativePrecondition_BecomesNegIds`: `!PICK`'s `Neg` has the id of `(holding r1 p1)`.
  - `DeleteBeforeAdd_SameAsOperatorApplication`:
    - For every ground action applicable in the initial state, apply it to a `MixedState` copy with `OperatorApplication.Apply(prover, copy, head, op, null, ProtectionList.Empty)`.
    - Then compare with (state − Del) ∪ Add over dynamic atoms.
    - The atom sets must be equal.
  - `RandomSmallDomains_MatchOperatorApplication`:
    - 50 seeded random states over the delivery domain (2 robots, 2 packages, 4 places, random `connected`).
    - Same comparison for every applicable, unambiguous ground action.
    - Fixed seed `20261210`.
  - `EvalInPrecondition_Fallback`: an operator with `(eval (> 1 0))` → null, `OperatorNotGroundable`.
  - `NotAllowedOperator_Ignored`: an `eval` operator not in `allowed` → grounding succeeds.
  - `StaticForallEffect_Expanded`: `!paint-all` from Task 2 with `(room r1) (room r2)` → `Add` holds ids of `(painted r1)` and `(painted r2)`.
  - `TooManyAtoms_TooLarge`:
    - Operator `(!tag ?i ?c) ((item ?i) (color ?c)) () ((tagged ?i ?c))`.
    - State: 1,000 static `(item iN)` facts and 101 static `(color cN)` facts, which make 101,000 dynamic atoms (> 100,000).
    - Expect null and `TooLarge`.
- [ ] **Step 2: Run, expect a compile failure.**
- [ ] **Step 3: Implement** `AtomTable`, `GroundAction`, `Grounding`, `ClassicalLimits`, and `Grounder.TryGround` following the algorithm above.
- [ ] **Step 4: Run, expect PASS.**
- [ ] **Step 5: Commit.** `feat(hybrid): ground allowed operators via relaxed reachability with static predicates as types`

### Task 5: Solver state and goal test

**Files:**
- Create: `src/Shop3.Hybrid/Classical/SolverState.cs`, `src/Shop3.Hybrid/Classical/GoalTest.cs`
- Test: `tests/Shop3.Hybrid.Tests/Classical/SolverStateTests.cs`, `GoalTestTests.cs`

**Interfaces:**
- Consumes: `Grounding`, `GroundAction`, `FormulaCompiler`, `StaticAnalysis`.
- Produces:
  - `internal sealed class SolverState : IEquatable<SolverState>`, an immutable bitset over `AtomTable` ids with value equality and hash.
    - `static SolverState? From(MixedState state, Grounding g, StaticAnalysis statics)`. Takes the dynamic atoms of `state`. Returns **null** if any dynamic atom is not in `g.Atoms`; the caller re-grounds.
    - `bool Has(int id)`
    - `bool IsApplicable(GroundAction a)`
    - `SolverState Apply(GroundAction a)` (delete, then add)
  - `internal sealed class GoalTest`
    - `static GoalTest? TryCreate(object goal, Grounding g, StaticAnalysis statics, TheoremProver prover, out FallbackReason reason)`
    - `bool IsSatisfied(SolverState s)`
    - `IReadOnlyList<(int[] Pos, int[] Neg)> Conjunctions`
    - Variables in `g` are existential. Ground each lifted conjunction over its positive atoms' satisfiers in `g.Closure`, and check static literals as in Task 4.
    - A positive dynamic atom without an id makes that conjunction impossible, so it is dropped. A negative one without an id is trivially true.
    - If the formula is not compilable → `GoalNotGroundable`. Over `MaxGoalConjunctions` → `TooLarge`.
    - Zero conjunctions means the goal is unreachable: `IsSatisfied` is always false. This is not a fallback.

- [ ] **Step 1: Write the failing tests** (delivery domain from Task 4).
  - `From_StateOutsideClosure_ReturnsNull`: add `(at r1 z)`, which the closure does not have → null.
  - `Apply_DeleteThenAdd`: an action with an atom in both `Del` and `Add` ends with the atom present.
  - `EqualStates_EqualHash`.
  - `GoalTest_ExistentialVariable`: `(at r1 ?where)` is satisfied in the initial state, and `(at p1 c)` is not.
  - `GoalTest_Disjunction`: `(or (at r1 c) (holding r1 p1))` gives 2 conjunctions.
  - `GoalTest_UnknownPositiveAtom_Unreachable`: `(at r1 nowhere)` gives 0 conjunctions and is never satisfied.
  - `GoalTest_Setof_Fallback`: `GoalNotGroundable`.
- [ ] **Step 2: Run, expect a compile failure.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run, expect PASS.**
- [ ] **Step 5: Commit.** `feat(hybrid): bitset solver state and grounded goal test`

### Task 6: Counter-based h_FF

**Files:**
- Create: `src/Shop3.Hybrid/Classical/RelaxedPlanHeuristic.cs`
- Test: `tests/Shop3.Hybrid.Tests/Classical/RelaxedPlanHeuristicTests.cs`

**Interfaces:**
- Consumes: `Grounding`, `SolverState`, `GoalTest`.
- Produces: `internal sealed class RelaxedPlanHeuristic(Grounding grounding)` with `int? Evaluate(SolverState s, GoalTest goal)`.
  - Returns null when the goal is relaxed-unreachable (h = ∞).
  - Otherwise returns the number of distinct actions in the relaxed plan extracted backward from the best conjunction. The best conjunction is the first one whose atoms all become true in the fewest layers; ties go by index.
  - Negative preconditions are ignored, as an over-approximation.
  - Per-action counters: unsatisfied precondition count. An atom's first achiever is recorded. Exploration is breadth-first by layer.

- [ ] **Step 1: Write the failing tests.** Same expectations as the lifted `RelaxedAnalysisTests`, so the two heuristics agree on the light domain:

```lisp
(defdomain light
  ((:operator (!turn-on ?l) ((lamp ?l) (off ?l)) ((off ?l)) ((on ?l)))
   (:operator (!turn-off ?l) ((lamp ?l) (on ?l)) ((on ?l)) ((off ?l)))
   (:operator (!repair ?l) ((lamp ?l) (broken ?l)) ((broken ?l)) ((off ?l)))))
```

  - `GoalHolds_Zero`: `(on lamp1)` from `(on lamp1)` → 0.
  - `OneAction`: from `(off lamp1)` → 1.
  - `Indirect_CountsRepair`: from `(broken lamp2)` → 2.
  - `Conjunction_DistinctActions`: `(and (on lamp1) (on lamp2))` from `(off lamp1) (broken lamp2)` → 3.
  - `Unreachable_Null`: a goal whose conjunction list is empty → null.
  - `AgreesWithLiftedAnalysis`: for those four cases, `Evaluate` equals `new RelaxedAnalysis(domain).Estimate(...).PlanLength`.
  - Add `(lamp lamp1) (lamp lamp2)` to every state.
- [ ] **Step 2: Run, expect a compile failure.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run, expect PASS.**
- [ ] **Step 5: Commit.** `feat(hybrid): counter-based h_FF over ground actions`

### Task 7: GBFS plan generator

**Files:**
- Create: `src/Shop3.Hybrid/Classical/GbfsSearch.cs`
- Test: `tests/Shop3.Hybrid.Tests/Classical/GbfsSearchTests.cs`

**Interfaces:**
- Consumes: Tasks 4–6.
- Produces: `internal sealed class GbfsSearch(Grounding grounding, GoalTest goal, RelaxedPlanHeuristic heuristic)` with:
  - `IEnumerable<IReadOnlyList<GroundAction>> Plans(SolverState start, int maxDepth, Action checkLimits)`. It is lazy: each `MoveNext` resumes the same open list.
  - `int Expansions { get; }` for benchmarks.

Behavior:
- **Open list:** priority (h, insertion sequence).
- **Start:** if the start state is a goal, yield the empty plan first.
- **On pop:**
  - A goal state not yielded before → yield its path and do not expand it.
  - Otherwise expand it if its depth is below `maxDepth`: call `checkLimits()`, then add successors in action list order.
- **Successors:**
  - Skip ambiguous heads (Global Constraints).
  - Skip h == null.
  - Push a successor if its state is new, or if its new depth is less than the recorded minimum depth. In that case update the depth and the parent link.
- **End:** stop when the open list is empty.

- [ ] **Step 1: Write the failing tests** (light and delivery domains with type atoms).
  - `FindsPlan_RepairThenTurnOn`: `(on lamp2)` from `(broken lamp2)` → `(!REPAIR LAMP2) (!TURN-ON LAMP2)`.
  - `GoalAtStart_EmptyPlanFirst`.
  - `Generator_YieldsDistinctGoalStates`:
    - Goal `(or (at r1 b) (at r1 c))` from `(at r1 a)`, with `connected a b`, `b c`, `a c`.
    - Over 2 yielded plans, the end states differ.
    - The plans are yielded lazily: assert that `Expansions` after the first `MoveNext` < `Expansions` after the second.
  - `DepthLimit_RespectedAndProvesNone`:
    - Chain a→b→c→d, goal `(at r1 d)`, `maxDepth: 2` → no plans.
    - `maxDepth: 3` → one plan of 3 actions.
  - `ShorterPathReopens`:
    - A graph where GBFS first reaches state X at depth 3, and X is also reachable at depth 1 through a higher-h first step.
    - The goal is 1 step after X, and `maxDepth: 2`.
    - A plan must be found. It exists only through the depth-1 path to X.
  - `AmbiguousHead_NotASuccessor`:
    - Operator `(!drive ?t ?to) ((truck ?t) (at ?t ?from) (road ?from ?to)) ((at ?t ?from)) ((at ?t ?to))`.
    - State with `(at t1 a) (at t1 b)`; `road a c` and `road b c`.
    - `(!DRIVE T1 C)` is not a successor of that state.
    - In a state with only `(at t1 a)` it is a successor.
  - `CheckLimits_CalledPerExpansion`: a counting `Action` is called once per expansion; a throwing one propagates.
- [ ] **Step 2: Run, expect a compile failure.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run, expect PASS.**
- [ ] **Step 5: Commit.** `feat(hybrid): lazy GBFS plan generator with depth bound and reopening`

### Task 8: Wire into GoalTaskReducer (option added, default still DepthFirst)

**Files:**
- Modify: `src/Shop3.Hybrid/HybridOptions.cs` (add the enum and the property)
- Create: `src/Shop3.Hybrid/Classical/ClassicalGoalSearch.cs` (per-`FindPlans` grounding cache and solver entry point)
- Modify: `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs` (`ReduceGoal`, `Prepare`)
- Test: `tests/Shop3.Hybrid.Tests/Classical/ClassicalIntegrationTests.cs`

**Interfaces:**
- Produces:
  - `public enum GoalSearch { Classical, DepthFirst }`. XML docs on each member: what it does, the fallback, and "ignores OptimizeCost".
  - `HybridOptions.GoalSearch { get; init; } = GoalSearch.DepthFirst` in this task. Task 9 flips it.
  - `internal sealed class ClassicalGoalSearch(Domain domain, IReadOnlySet<Symbol>? allowed)`
    - `IEnumerable<IReadOnlyList<GroundAction>>? TryPlans(TheoremProver prover, MixedState state, object goal, int maxDepth, Action checkLimits, out FallbackReason reason)`
    - Returns null on fallback.
    - Reuses the cached `Grounding` while `SolverState.From` is not null; otherwise it re-grounds.
  - `GoalTaskReducer.Fallbacks`: `internal IReadOnlyList<FallbackReason>`, appended once per goal task that fell back.
  - Plan-tree label `GOAL-PLAN` for solver candidates.

Reducer changes (spec §4.6):
- In `Classical` mode, after rule 2, replace rules 3–4 with `TryPlans`.
  - null → run the existing depth-first action code (unchanged), and record the reason.
  - Otherwise, for each plan, yield the candidate `(:ordered (:task a1) … (:task an) (:goal g))` through `Pursue` with `steps + n`.
- A re-posted goal from a `GOAL-PLAN` candidate whose `g` is false gives no candidates; it does not call the solver again. Add a `Debug.Assert` for it.
- `maxDepth = options.MaxStepsPerGoal − steps`.
- `PruneUnreachableGoals` applies only on the depth-first path.

- [ ] **Step 1: Write the failing tests.** Build the reducer directly so `Fallbacks` is visible:

```csharp
static (PlanResult R, GoalTaskReducer Reducer) Run(string text, HybridOptions hybrid, PlanOptions? options = null)
{
    var lib = new Shop3Library(); lib.LoadText(text);
    var reducer = new GoalTaskReducer(hybrid);
    var r = lib.FindPlans(lib.LastProblem!, (options ?? new PlanOptions()) with { TaskReducer = reducer });
    return (r, reducer);
}
static readonly HybridOptions Classical = new() { GoalSearch = GoalSearch.Classical };
```

  Tests:
  - `Classical_LightDomain_PlanLabeledGoalPlan`:
    - Light domain from Task 6, goal `(and (on lamp1) (on lamp2))` from `(off lamp1) (broken lamp2)`, `PlanTree = true`.
    - 3 steps; the tree contains `GOAL-PLAN`; `Fallbacks` is empty.
  - `Classical_GoalAlreadyHolds_NoSolverRun`: 0 steps; the tree contains `GOAL-HOLDS`, not `GOAL-PLAN`.
  - `Classical_GoalVariableBindingFlowsToNextTask`:
    - Task list `((:goal (at r1 ?where)) (!report ?where))`, with operator `(!report ?w) () () ((reported ?w))`.
    - In the final state, `reported` holds for the place where `r1` is.
  - `Classical_UnreachableGoal_NoPlanFast`: `(on missing)` → no plans, `TimedOut == false`, elapsed < 1 s.
  - `Classical_OuterFailure_SecondPlanFromGenerator`:
    - Task list `((:goal (or (at r1 b) (at r1 c))) (!check-c))`, where `!check-c` requires `(at r1 c)`.
    - A plan ending at c is found.
  - `Classical_TruckDomain_PlanApplies`:
    - Truck domain from Task 7 with one truck at a, roads a→b→c; goal `(at t1 c)`.
    - 2 steps, and the final state has `(at t1 c)` and no `(at t1 a)`.
  - `Classical_EvalOperator_FallsBackToDepthFirst`:
    - Light domain plus `(:operator (!noop) ((eval t)) () ())`.
    - The same steps as with `GoalSearch.DepthFirst`.
    - `Fallbacks` is `[OperatorNotGroundable]`, and the tree contains `GOAL-ACTION`.
  - `Classical_GoalMethodTriedFirst`: reuse `GoalActionTests.MethodPartial_ActionsFillTheRest` with `Classical`. The first step is `(!TURN-ON-CAREFULLY LAMP1)`.
  - `Classical_RegroundsWhenStateLeavesClosure`:
    - Method `top` with two branches.
    - Branch 1: `(!make-x) (:goal (on lamp1)) (!fail)`. `!make-x` adds `(x)`; `!fail` has precondition `(never)`.
    - Branch 2: `(!make-y) (:goal (on lamp1))`. `!make-y` adds `(y)`, which no allowed operator's closure from branch 1's state contains.
    - The plan comes from branch 2 and has `(!MAKE-Y) (!TURN-ON LAMP1)`.
    - Do not assert on cache internals; assert the plan.
  - `Classical_TimeLimit_Honored`: a 12-lamp all-broken goal with `TimeLimit = 1 ms` → `TimedOut == true`.
  - No new test for `DepthFirst`: the 162 existing hybrid tests are the check that it is unchanged (Step 4).
- [ ] **Step 2: Run, expect a compile failure (`GoalSearch` not found).**
- [ ] **Step 3: Implement** `GoalSearch`, `ClassicalGoalSearch`, and the reducer changes.
- [ ] **Step 4: Run `dotnet test`** (whole solution, from `csharp/`). Expect PASS, including the 162 existing hybrid tests.
- [ ] **Step 5: Commit.** `feat(hybrid): classical goal search in the goal reducer (opt-in)`

### Task 9: Make Classical the default; pin depth-first tests; docs

**Files:**
- Modify: `src/Shop3.Hybrid/HybridOptions.cs` (default → `GoalSearch.Classical`)
- Modify: failing tests in `tests/Shop3.Hybrid.Tests/*.cs`
- Modify: `docs/hybrid.md`, `samples/GettingStarted/Examples/HybridLightExample.cs` (comments/expected outputs), `tests/Shop3.Hybrid.Tests/DocsExamplesTests.cs`

- [ ] **Step 1: Write the failing test** `LibraryTests.DefaultGoalSearch_IsClassical`: `Assert.Equal(GoalSearch.Classical, new HybridOptions().GoalSearch)`. Run it and confirm it fails.
- [ ] **Step 2: Flip the default.** Run `dotnet test tests/Shop3.Hybrid.Tests` and list the failing tests.
- [ ] **Step 3: Classify each failure.**
  - A failure that checks depth-first specifics (exact steps from definition order, `GOAL-ACTION` labels, `Which.All` lists, step counts, pruning timing): set `GoalSearch = GoalSearch.DepthFirst` in that test's options. Use the class-level `Defaults` field when the whole class is about depth-first. Add a one-line comment saying why.
  - A failure that checks semantics: make it a `[Theory]` over both `GoalSearch` values, and assert only the semantics (plan exists, final state satisfies `g`).
  - Report any test that fits neither category instead of editing it.
- [ ] **Step 4: Update `docs/hybrid.md`.**
  - Add a new section "고전 탐색(기본)". Introduce GBFS, grounding, and static predicates by their plain questions (ADR-014).
  - Cover: when it falls back, `OptimizeCost` and `Which.All` behavior, and the no-method-inside-plan limit.
  - Re-run every example in the doc with the new default and fix the outputs. Keep `DocsExamplesTests` in sync.
- [ ] **Step 5: Update the `HybridLightExample.cs` comments** to the outputs under the new default. Run the sample to get them: `dotnet run --project samples/GettingStarted`.
- [ ] **Step 6: Run `dotnet test`. Expect all to pass.**
- [ ] **Step 7: Commit.** `feat(hybrid)!: classical goal search is the default`

### Task 10: GettingStarted example that proves it, plus benchmark record

**Files:**
- Create: `samples/GettingStarted/Examples/HybridClassicalExample.cs`
- Modify: `samples/GettingStarted/Program.cs` (run the new example)
- Modify: `docs/evaluation/benchmark.md` (new section)
- Test: `tests/Shop3.Hybrid.Tests/DocsExamplesTests.cs` (or a new `ClassicalExampleTests.cs` if the sample project is not referenced. Check `tests/Shop3.Hybrid.Tests/Shop3.Hybrid.Tests.csproj`; if it is not referenced, build the same domain from the example's public `BuildDomain()` by adding a project reference.)

**Interfaces:**
- Consumes: `HybridShop3Library`, `HybridOptions.GoalSearch`.
- Produces: `public static class HybridClassicalExample` with:
  - `Domain BuildDomain()`
  - `Problem Deliver(int packages, int rooms)`
  - `void Run(int packages, int rooms)`: prints the plan, the time, and the step count for both modes.

Example content (header comment in the style of the other examples: "묻는 질문 / 써 볼 기능 / 세계 / 확인해 볼 것"):
- **Question:** "목표만 주면, 고전 계획처럼 type으로 action을 줄이고 GBFS로 빠르게 찾나?"
- **World:**
  - Static type facts: `(robot r1)`, `(room ?x)`, `(hallway ?x)`, `(package ?p)`, `(connected ?a ?b)`.
  - A static type-hierarchy axiom: `(:- (place ?x) ((room ?x)))` and `(:- (place ?x) ((hallway ?x)))`.
  - Operators `!move` (uses `(place ?to)`), `!pick`, `!drop`. Build them with the C# DSL, one labeled argument per line (CLAUDE.md).
  - The goal task: every package in its target room, `(:goal (and (at p1 room3) …))`.
- **Prints:**
  - `GoalSearch.Classical` (default) vs `GoalSearch.DepthFirst` with `ActionOrdering.RelaxedPlan`
  - for (packages, rooms) = (2, 4), (4, 8), (6, 12)
  - per mode: steps, ms, and "no plan / timed out" when that happens
  - `TimeLimit = 30 s` per run

- [ ] **Step 1: Write the failing test** `HybridClassicalExampleTests.SmallInstance_BothModesSolve_FinalStateMeetsGoal`.
  - `Deliver(2, 4)` under both modes has ≥ 1 plan.
  - With `CollectState = true`, the final state contains every `(at pN roomK)` goal atom.
  - The Classical plan tree contains `GOAL-PLAN`.
- [ ] **Step 2: Run, expect a compile failure.**
- [ ] **Step 3: Write the example** and wire it into `Program.cs`.
- [ ] **Step 4: Run the test, expect PASS.** Then run `dotnet run -c Release --project samples/GettingStarted` and capture the table.
- [ ] **Step 5: Add the table to `docs/evaluation/benchmark.md`** under "HybridShop3 goal task: Classical vs DepthFirst". Include the machine line in the existing format and GBFS `Expansions` if exposed. If Classical is not faster on some size, write that down as measured. Do not tune or hide it.
- [ ] **Step 6: Run `dotnet test`. Expect all to pass.**
- [ ] **Step 7: Commit.** `docs(samples): classical goal search example and benchmark`

### Task 11: Finish the PR

- [ ] **Step 1: Push.** `git push`
- [ ] **Step 2: Update the PR #15 body.** Tick the checklist, and add the benchmark table and the list of tests pinned to `DepthFirst` with the reason. Leave the landmark item unchecked ("next spec").
