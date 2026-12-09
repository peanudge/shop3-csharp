# HybridShop3 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add APL-style goal tasks `(:goal g)` to the C# SHOP3 port as a separate, default-off `Shop3.Hybrid` project that plugs into one small core extension point.

**Architecture:** Core `Planner.SeekPlansNonprimitive` asks an optional `ITaskReducer` (carried on `PlanOptions`) whether it claims a task name; if so, the reducer's candidates (normalized task nets) are applied by the planner's existing reduction path, so depth-first search, trail backtracking (ADR-010), costs, protections and plan trees are reused unchanged. `Shop3.Hybrid` implements the reducer for `:GOAL`: goal already true → goal methods (re-post the goal) → applicable actions (re-post the goal), with a per-pursuit cycle check and step cap.

**Tech Stack:** .NET 10, C#, xUnit 2.9.3. Run every `dotnet` command from `csharp/` in the worktree `/Users/sonjiho/Workspace/shop3-hybrid` (branch `feat/hybrid-shop3`).

**Spec:** `docs/superpowers/specs/2026-12-08-hybrid-shop3-design.md` — read it before your task. Also read the APPROVED ADRs listed in `docs/adr/README.md` (ADR-001, 007, 010, 012, 013, 014, 016 matter most here).

## Global Constraints

- Hybrid is off by default: `HybridOptions.Enabled` defaults to `false`; with it off, results are identical to `Shop3Library.FindPlans`.
- Core change is limited to: `src/Shop3/Planning/TaskReducer.cs` (new), one `internal` property on `PlanOptions`, the hook + shared helper in `Planner.SeekPlansNonprimitive`, `InternalsVisibleTo("Shop3.Hybrid")` in `src/Shop3/Shop3.csproj`. No other file under `src/Shop3` changes. No public API of `Shop3` changes.
- Do not modify existing test files. Existing suites must stay green and unchanged: Shop3.Tests (881), Scenarios (15), OracleTests (477).
- Goal task notation is `(:goal g)` (task name = keyword `:GOAL`). No `achieve`, no name option.
- `and` goals are never split; the whole `g` is the unit for goal methods, action candidates and heuristics.
- Labels: `GOAL-HOLDS`, `GOAL-ACTION` (interned symbols); goal-method candidates keep their branch label.
- `HybridOptions` defaults: `Enabled=false`, `ActionOrdering=DefinitionOrder`, `MaxStepsPerGoal=20`, `Operators=null` (all operators except names starting `!!`).
- No static mutable state; one reducer per `FindPlans` call (ADR-007).
- Reducer never copies or keeps a `MixedState`; trial applications use `Tag()`/`RetractTo()` before yielding (ADR-010).
- Engine code works on SymExpr (`object`, `Symbol`, `Cons`); compare with `Lisp.Equal` etc., never `==`/`Equals` on SymExpr (ADR-012).
- Builder-DSL code (tests, docs) follows `CLAUDE.md`: every argument labeled (`head:`, `pre:`, `delete:`, `add:`, `precondition:`, `subtasks:`), one per line. Tests may also use `.lisp` text via `LoadText`.
- Docs in Korean, SHOP3 terms (ADR-013), plain-question explanations (ADR-014).
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

1. Hybrid enabled but the problem has no `(:goal …)` task → plans identical to core (pinned in Task 2).
2. An operator whose head has a variable its precondition does not bind (e.g. `(!set ?v)` with empty pre) → skipped as an action candidate, no exception (pinned in Task 4).
3. A trial application that fails (protection violation, `Apply` returns null) → candidate skipped and state unchanged (pinned in Task 4).
4. A goal formula with axioms or `forall`/`not` → handled by the theorem prover like any precondition (pinned in Task 4).
5. A `(:goal g)` inside `(:unordered …)` next to other tasks → planned (pinned in Task 6).

## File Structure

```text
src/Shop3/Planning/TaskReducer.cs            ITaskReducer, TaskReductionCandidate, TaskReductionContext (internal)
src/Shop3/Planning/PlanOptions.cs            + internal ITaskReducer? TaskReducer
src/Shop3/Planning/Planner.cs                hook + shared ApplyReduction helper
src/Shop3/Shop3.csproj                       + InternalsVisibleTo Shop3.Hybrid
src/Shop3.Hybrid/Shop3.Hybrid.csproj         refs Shop3; InternalsVisibleTo Shop3.Hybrid.Tests
src/Shop3.Hybrid/HybridShop3Library.cs       entry point
src/Shop3.Hybrid/HybridOptions.cs            options + ActionOrdering enum
src/Shop3.Hybrid/Building/HybridDsl.cs       Goal(Cond) → TaskExpr (:goal g)
src/Shop3.Hybrid/Goals/GoalTaskReducer.cs    rules 1–4 of the spec
src/Shop3.Hybrid/Goals/GoalPursuit.cs        per-pursuit visited states, step count, re-post tracking
src/Shop3.Hybrid/Goals/ActionCandidates.cs   ground applicable action instances (+ trial apply)
src/Shop3.Hybrid/Goals/StateKey.cs           canonical state key
src/Shop3.Hybrid/Heuristics/IActionOrdering.cs, DefinitionOrder.cs, GoalCount.cs
tests/Shop3.Tests/Planning/TaskReducerSeamTests.cs   (new file; core seam with a fake reducer)
tests/Shop3.Hybrid.Tests/…                    hybrid tests
docs/hybrid.md, docs/adr/ADR-017-hybrid-goal-tasks.md, docs/adr/README.md row, README.md link
Shop3.slnx                                    + 2 projects
```

---

### Task 1: Core extension point

**Files:**
- Create: `src/Shop3/Planning/TaskReducer.cs`
- Modify: `src/Shop3/Planning/PlanOptions.cs`, `src/Shop3/Planning/Planner.cs` (`SeekPlansNonprimitive`, ~line 316), `src/Shop3/Shop3.csproj`
- Test: `tests/Shop3.Tests/Planning/TaskReducerSeamTests.cs`

**Interfaces:**
- Produces (namespace `Shop3.Planning`, all `internal`):
  ```csharp
  internal interface ITaskReducer
  {
      bool Claims(Symbol taskName);
      IEnumerable<TaskReductionCandidate> Reduce(TaskReductionContext context);
  }
  internal sealed record TaskReductionCandidate(Symbol Label, object Reduction, Substitution? Unifier);
  internal sealed record TaskReductionContext(
      Domain Domain, TheoremProver Prover, MixedState State,
      object Task, object TaskBody, Substitution? InUnifier, Action CheckLimits);
  // PlanOptions:
  internal ITaskReducer? TaskReducer { get; init; }
  ```
  `Reduction` is a normalized task net (`TaskNet.Normalize` output), e.g. `(:ordered (:task !turn-on lamp1))`; an empty reduction is `TaskNet.Normalize(Symbol.Nil)`. `Task` is the planner's `task1` (e.g. `(:task :goal (on lamp1))`), `TaskBody` is `TaskReduction.GetTaskBody(task1)`.

- [ ] **Step 1: Write the failing tests** in `TaskReducerSeamTests` using a private `FakeReducer : ITaskReducer` that claims one task name and yields fixed candidates (record each `Reduce` call and whether the enumerator was disposed):
  - `NoReducer_SameAsBefore`: light domain text (`!turn-on`, method `(all-on)`), plans with and without `TaskReducer = null` are equal.
  - `ReducerDoesNotClaim_MethodsUsed`: fake claims `FOO` only; `(all-on)` still planned by methods.
  - `ClaimedTask_CandidatesApplied`: fake claims `:GOAL`, problem tasks `((:goal x))` with no method; candidate `(:ordered (:task !turn-on lamp1))` → plan `["(!TURN-ON LAMP1)"]`.
  - `ClaimedTask_BacktracksToNextCandidate`: problem `((:goal x) (!charge))`, `!charge` needs `(outlet-free)`; candidate 1 `(!plug lamp1)` deletes `(outlet-free)`, candidate 2 `(!battery lamp1)` doesn't → plan `["(!BATTERY LAMP1)", "(!CHARGE)"]`, both candidates requested.
  - `ClaimedTask_StopsAndDisposesWhenDone`: with `Which.First`, after the first successful candidate the fake's third candidate is never requested and the enumerator is disposed.
  - `ClaimedTask_StateRestoredBetweenCandidates`: the fake records `context.State.Atoms()` at each request; the atoms seen before candidate 2 equal those before candidate 1.
  - `ClaimedTask_PlanTreeRecordsLabel`: with `PlanTree = true`, the tree contains the fake's label symbol.
- [ ] **Step 2:** `dotnet test tests/Shop3.Tests --filter FullyQualifiedName~TaskReducerSeam` → FAIL (types not defined).
- [ ] **Step 3: Implement.** Add the types; add the `PlanOptions` property; in `SeekPlansNonprimitive`, before the "No method definition" check: if `options.TaskReducer is { } r && taskName is Symbol s && r.Claims(s)`, `foreach` candidate (context built from the planner's `domain`, `prover`, `state`, `task1`, `taskBody`, `inUnifier`, `CheckLimits`) apply it via a private helper `ApplyReduction(task1, reduction, label, unifier, tasks, topTasks, partialPlan, partialPlanCost, depth, protections, moreWork: true)`; return when `Done`. Extract that helper from the existing method loop (`RecordReduction` → `ReplaceTaskTopList` → `ReplaceTaskMainList` → `SeekPlans`, with the existing `moreTasksP` save/restore when `moreWork`, tail call otherwise) and use it there too, keeping the existing loop's behavior byte-for-byte. Add `<InternalsVisibleTo Include="Shop3.Hybrid" />`.
- [ ] **Step 4:** seam tests PASS; then all three suites: `dotnet test tests/Shop3.Tests`, `dotnet test tests/Shop3.Scenarios`, `dotnet test tests/Shop3.OracleTests` (OracleTests takes ~3–4 min) → 888 / 15 / 477 passed, 0 failed.
- [ ] **Step 5: Commit** `feat(core): ITaskReducer extension point for claimed task names`.

### Task 2: Shop3.Hybrid project, DSL, options, pass-through library

**Files:**
- Create: `src/Shop3.Hybrid/Shop3.Hybrid.csproj`, `HybridShop3Library.cs`, `HybridOptions.cs`, `Building/HybridDsl.cs`, `tests/Shop3.Hybrid.Tests/Shop3.Hybrid.Tests.csproj` (copy Shop3.Tests' package versions; reference Shop3 and Shop3.Hybrid), `tests/Shop3.Hybrid.Tests/LibraryTests.cs`, `tests/Shop3.Hybrid.Tests/HybridDslTests.cs`
- Modify: `Shop3.slnx` (add both projects under `/src/` and `/tests/`)

**Interfaces:**
- Produces:
  ```csharp
  namespace Shop3.Hybrid;
  public enum ActionOrdering { DefinitionOrder, GoalCount }
  public sealed record HybridOptions
  {
      public bool Enabled { get; init; }                       // false
      public ActionOrdering ActionOrdering { get; init; }      // DefinitionOrder
      public int MaxStepsPerGoal { get; init; } = 20;
      public IReadOnlyList<string>? Operators { get; init; }   // null = all except "!!"
  }
  public sealed class HybridShop3Library
  {
      public HybridShop3Library(Shop3Library library);
      public Shop3Library Library { get; }
      public PlanResult FindPlans(Problem problem, PlanOptions? options = null,
                                  HybridOptions? hybrid = null, CancellationToken cancellationToken = default);
  }
  namespace Shop3.Hybrid.Building;
  public static class HybridDsl { public static TaskExpr Goal(Cond goal); }   // (:goal <goal.Sexpr>)
  ```
  When enabled, `FindPlans` calls `Library.FindPlans(problem, (options ?? new()) with { TaskReducer = <reducer> }, ct)`. In this task the reducer is a placeholder that claims nothing; Task 3 replaces it with `GoalTaskReducer`.

- [ ] **Step 1: Failing tests:**
  - `Goal_BuildsKeywordTask`: `Goal(Fact("on", "lamp1")).Sexpr` prints `(:GOAL (ON LAMP1))`; `Goal(And(Fact("on","a"), Fact("on","b")))` prints `(:GOAL (AND (ON A) (ON B)))`.
  - `Goal_UsableAsMethodHeadAndProblemTask`: a `DomainBuilder` with `.Method(head: Goal(Fact("on", light)), precondition: Fact("off", light), subtasks: Task("!turn-on", light))` and a `ProblemBuilder` with `.Tasks(Goal(Fact("on", "lamp1")))` builds without exception.
  - `Disabled_SameAsShop3Library` (and with `hybrid: null`): goal-method domain above, plans equal `Shop3Library.FindPlans`'s.
  - `Enabled_NoGoalTasks_SameAsShop3Library` (Review Focus 1): light domain with `(all-on)` method, `Which.All`, plans equal.
- [ ] **Step 2:** `dotnet test tests/Shop3.Hybrid.Tests` → FAIL (compile).
- [ ] **Step 3:** Implement the files above. `HybridDsl.Goal` returns `new TaskExpr(Lisp.List(Symbol.Keyword("GOAL"), goal.Sexpr))`.
- [ ] **Step 4:** Hybrid tests PASS; `dotnet build` of the solution has 0 warnings and 0 errors.
- [ ] **Step 5: Commit** `feat(hybrid): Shop3.Hybrid project, Goal DSL, options, default-off library`.

### Task 3: Goal already true, goal methods with re-post

**Files:**
- Create: `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs`, `tests/Shop3.Hybrid.Tests/GoalMethodTests.cs`
- Modify: `HybridShop3Library.cs` (use `GoalTaskReducer` when enabled)

**Interfaces:**
- Consumes: Task 1 types; `TaskReduction.ApplyMethod(prover, state, taskBody, method, inUnifier)`; `TheoremProver.FindSatisfiers(goal, state, Bindings.Empty, justOne: false)`; `Substitution.From`, `Substitution.Compose`, `Substitution.Apply`; `TaskNet.Normalize`.
- Produces: `internal sealed class GoalTaskReducer(HybridOptions options, Domain domain) : ITaskReducer` with `Claims(s) => s is :GOAL keyword`; `Reduce` per spec rules 1–2. Task 4 extends `Reduce` with action candidates and pursuit tracking.

- [ ] **Step 1: Failing tests** (all with `Enabled = true`):
  - `GoalAlreadyTrue_EmptyPlan`: `((on lamp1))` + `((:goal (on lamp1)))` → one plan, zero steps.
  - `GoalVariable_EachSatisfierIsABacktrackPoint`: facts `(on lamp1) (on lamp2) (red lamp2)`, tasks `((:goal (on ?x)) (!paint-check ?x))` where `!paint-check` needs `(red ?x)` → plan `["(!PAINT-CHECK LAMP2)"]`.
  - `GoalMethod_Used`: goal method `(:goal (on ?l))` → `(!turn-on-carefully ?l)`; plan `["(!TURN-ON-CAREFULLY LAMP1)"]`.
  - `GoalMethod_RePostsGoal_CheckedAfterSubtasks`: a goal method whose subtasks make the goal true → the plan ends there (the re-posted goal yields `GOAL-HOLDS`, seen in the plan tree with `PlanTree = true`).
  - `AtomGoalMethod_NotUsedForAndGoal` (scenario 12, method half): goal method only for `(:goal (on ?l))`, no operator achieves the goal otherwise relevant, task `(:goal (and (on lamp1) (on lamp2)))` → the goal method is not applied (assert via plan tree: no branch label of that method).
- [ ] **Step 2:** FAIL.
- [ ] **Step 3:** Implement rules 1–2: apply `InUnifier` to `g`; if satisfiers exist, yield one `GOAL-HOLDS` candidate per satisfier (empty reduction, unifier = `Compose(From(b), InUnifier)`) and stop. Otherwise, for each `domain.MethodsFor(:GOAL)` call `ApplyMethod` and yield each answer with `(:goal g)` appended at the end of its reduction (as an `:ordered` net) and its unifier.
- [ ] **Step 4:** PASS, plus Task 2 tests still PASS.
- [ ] **Step 5: Commit** `feat(hybrid): goal tasks — already-true check and goal methods with re-post`.

### Task 4: Action candidates with cycle check and step cap

**Files:**
- Create: `src/Shop3.Hybrid/Goals/ActionCandidates.cs`, `Goals/GoalPursuit.cs`, `Goals/StateKey.cs`, `Heuristics/IActionOrdering.cs`, `Heuristics/DefinitionOrder.cs`; tests `tests/Shop3.Hybrid.Tests/GoalActionTests.cs`, `TerminationTests.cs`
- Modify: `GoalTaskReducer.cs`, `HybridShop3Library.cs` (validate `Operators`)

**Interfaces:**
- Produces (internal, namespace `Shop3.Hybrid.Goals` / `.Heuristics`):
  ```csharp
  internal interface IActionOrdering { int Score(TheoremProver prover, MixedState stateAfterAction, object goal); } // lower first; ties keep enumeration order
  internal sealed class DefinitionOrder : IActionOrdering   // always 0
  internal static class StateKey { public static string Of(MixedState state); } // atoms Prin1'ed, ordinal-sorted, joined by "\n"
  internal sealed record ActionCandidate(object Action, string NextStateKey, int Score, int Order);
  internal static class ActionCandidates
  {
      // Every ground applicable instance of the allowed operators, trial-applied and retracted.
      public static List<ActionCandidate> Enumerate(TheoremProver prover, Domain domain, MixedState state,
          IReadOnlySet<Symbol>? allowed, IActionOrdering ordering, object goal);
  }
  internal sealed class GoalPursuit   // visited state keys + steps for one pursuit
  ```
- Rules (spec "goal task 처리" 3, "종료 보장", "GoalPursuit"):
  - Enumeration: per operator in `domain.Operators` (skip names starting `!!`, skip names not in `allowed`): standardize `(head pre)` together, `FindSatisfiers(pre, state, Bindings.Empty, justOne: false)`, apply binding to head, skip non-ground heads, `Tag()` → `OperatorApplication.Apply(prover, state, head, op, null, ProtectionList.Empty)` → if non-null compute key and score → `RetractTo(tag)`.
  - On entering a re-posted goal task: if the current state key is already in its pursuit's visited set, yield nothing; record the key otherwise. A fresh (not re-posted) goal task starts a new pursuit.
  - Each goal-method or action candidate counts one step; at `MaxStepsPerGoal` steps yield no further method/action candidates.
  - Skip action candidates whose `NextStateKey` is in the pursuit's visited set. Yield the rest sorted by `(Score, Order)` as `(:ordered (:task <action…>) (:task :goal g))` with label `GOAL-ACTION`.
  - Re-post identification is the implementer's choice (e.g. the reducer remembers the exact re-posted task `Cons` objects it created → pursuit, and the planner passes that same object back as `context.Task`); the visible shape stays `(:goal g)`. Push/pop pursuit bookkeeping with `try/finally` in the iterator. Call `context.CheckLimits()` per candidate.
  - `HybridShop3Library.FindPlans` throws `ArgumentException` when `Operators` names an operator the domain lacks (resolve the domain as `Shop3Library.FindPlans` does: `options.Domain`, else `problem.DomainName`, else `Library.LastDomain`).

- [ ] **Step 1: Failing tests** — `GoalActionTests`:
  - `NoMethod_RepairThenTurnOn` (scenario 1): facts `(off lamp1) (broken lamp2) (on lamp3)`, operators `!turn-on`, `!repair` (adds `(off ?l)`), `!turn-off`; task `(:goal (and (on lamp1) (on lamp2) (on lamp3)))` → one plan; `CollectState = true` final state contains `(ON LAMP1) (ON LAMP2) (ON LAMP3)`; `(!REPAIR LAMP2)` precedes `(!TURN-ON LAMP2)`.
  - `MethodPartial_ActionsFillTheRest` (scenario 5): goal method for `(:goal (and (on lamp1) (on lamp2)))` turns on lamp1 only → plan contains `(!TURN-ON LAMP2)` after the method's step.
  - `LaterTaskFails_BacktracksToNextAction` (scenario 6): `!plug-in` (deletes `(outlet-free)`), `!fetch-battery`, `!use-battery`, `!charge-phone` (needs `(outlet-free)`); tasks `((:goal (on lamp1)) (!charge-phone))` → `["(!FETCH-BATTERY)", "(!USE-BATTERY LAMP1)", "(!CHARGE-PHONE)"]`.
  - `GoalInsideMethod` (scenario 9): method `(prepare-room)` → `(!open-door) (:goal (and (on lamp1) (on lamp2))) (!start-meeting)` → first step `(!OPEN-DOOR)`, last `(!START-MEETING)`.
  - `AndGoal_NotSplit_SolvedByActions` (scenario 12): atom goal method present but `(:goal (and …))` solved by actions; plan tree has no label of that method.
  - `OperatorsOption_RestrictsCandidates`: `Operators = ["!turn-on"]` with a broken lamp → no plan; `["!turn-on","!repair"]` → plan.
  - `OperatorsOption_UnknownName_Throws`: `["!nope"]` → `ArgumentException`.
  - `UnboundHeadVariable_Skipped` (Review Focus 2): extra `(:operator (!set ?v) () () ())` → no exception, plan found.
  - `TrialApplyFails_Skipped` (Review Focus 3): an operator whose effect violates an active `(:protection …)` → skipped; plan uses another operator.
  - `GoalWithAxiomAndForall` (Review Focus 4): goal `(forall (?l) (light ?l) (lit ?l))` where `lit` is an axiom over `(on ?l)` → solved.
  — `TerminationTests`:
  - `Unreachable_NoPlan_Finite` (scenario 8): `(:goal (on lamp9))` with no facts for lamp9 → no plans, returns.
  - `NoToggleLoop` (scenario 10): `!turn-on`/`!turn-off` only, goal impossible due to a fact no operator adds → no plan, returns; with `Which.All` also returns.
  - `ProgresslessGoalMethod_Terminates` (scenario 11): goal method whose subtask is `(!noop)` with empty effects, and an A→B→A pair of goal methods → returns (plan or none, but finite).
  - `StepCap_Respected`: goal needing 3 actions with `MaxStepsPerGoal = 2` → no plan; `= 3` → plan.
  - `SameGoalTwice_FreshPursuit` (scenario 13): tasks `((:goal (on lamp1)) (!turn-off lamp1) (:goal (on lamp1)))` → plan `["(!TURN-ON LAMP1)", "(!TURN-OFF LAMP1)", "(!TURN-ON LAMP1)"]`.
- [ ] **Step 2:** FAIL.
- [ ] **Step 3:** Implement per the rules above.
- [ ] **Step 4:** All hybrid tests PASS. Run each termination test with a 30 s xUnit timeout or `PlanOptions.TimeLimit` guard so a regression fails rather than hangs.
- [ ] **Step 5: Commit** `feat(hybrid): action candidates with cycle check and step cap`.

### Task 5: GoalCount ordering

**Files:**
- Create: `src/Shop3.Hybrid/Heuristics/GoalCount.cs`, `tests/Shop3.Hybrid.Tests/OrderingTests.cs`
- Modify: `GoalTaskReducer.cs` (pick ordering from `HybridOptions.ActionOrdering`)

**Interfaces:**
- Consumes: `IActionOrdering` (Task 4).
- Produces: `internal sealed class GoalCount : IActionOrdering` — score = number of top-level conjuncts of `g` (or `1` for a non-`and` goal) not satisfied in `stateAfterAction`.

- [ ] **Step 1: Failing tests:**
  - `GoalCount_PrefersProgress`: facts `(on lamp3) (off lamp1)`, operators defined in the order `!turn-off`, `!turn-on`; goal `(and (on lamp1) (on lamp3))` → with `GoalCount` the plan is `["(!TURN-ON LAMP1)"]`; with `DefinitionOrder` the first plan is longer and starts with `(!TURN-OFF LAMP3)`.
  - `GoalCount_Deterministic`: same input twice → same plan.
- [ ] **Step 2:** FAIL. **Step 3:** implement. **Step 4:** PASS.
- [ ] **Step 5: Commit** `feat(hybrid): GoalCount action ordering`.

### Task 6: Integration with search options

**Files:**
- Test: `tests/Shop3.Hybrid.Tests/IntegrationTests.cs` (code fixes only where a test exposes a defect)

- [ ] **Step 1: Tests:**
  - `TimeLimit_ReturnsTimedOut`: a large unreachable goal (many lamps, `MaxStepsPerGoal = 50`) with `TimeLimit = 200 ms` → `TimedOut == true`, returns within a few seconds.
  - `Cancellation_Throws`: pre-cancelled token → `OperationCanceledException`.
  - `Concurrent_SameResultsAsSequential`: the scenario-1 and scenario-6 problems run 64 times via `Parallel.For` on one `HybridShop3Library` → same plans as sequential (pattern: `tests/Shop3.Tests/ConcurrencyTests.cs`).
  - `OptimizeCost_Works`: two ways to reach the goal with operator costs 5 and 1 → `OptimizeCost = true` returns the cost-1 plan.
  - `WhichAll_Finite`: scenario 1 with `Which.All` → returns, ≥ 1 plan, every plan's final state satisfies the goal.
  - `GoalInUnordered` (Review Focus 5): `(:unordered (:goal (on lamp1)) (!open-door))` → planned.
  - `PlanTree_Labels`: plan tree contains `GOAL-ACTION` and `GOAL-HOLDS`.
- [ ] **Step 2:** run; fix defects in `Shop3.Hybrid` (or the Task 1 hook if the defect is there) until PASS.
- [ ] **Step 3:** run all suites: Shop3.Tests, Scenarios, OracleTests, Shop3.Hybrid.Tests → all pass; existing counts unchanged apart from Task 1's 7 seam tests.
- [ ] **Step 4: Commit** `test(hybrid): integration with time limit, cancellation, concurrency, cost, plan tree`.

### Task 7: ADR-017 and docs

**Files:**
- Create: `docs/adr/ADR-017-hybrid-goal-tasks.md` (from `docs/adr/TEMPLATE.md`), `docs/hybrid.md`
- Modify: `docs/adr/README.md` (row: `| [ADR-017](ADR-017-hybrid-goal-tasks.md) | HybridShop3: APL의 goal task를 별도 프로젝트로 더한다 | APPROVED |`), `README.md` (one link to `docs/hybrid.md`)

- [ ] **Step 1:** ADR-017 with title `# ADR-017: HybridShop3 — APL의 goal task를 별도 프로젝트로 더한다 — APPROVED`; Constraint section = the five bullets in the spec's "ADR-017" section, rewritten in imperative form (each prohibition paired with what to do instead) plus: "`and` 목표를 자동으로 나누지 않는다. 대신 사용자가 goal task를 나눠 쓰거나 `and` 전체를 head로 하는 goal method를 쓴다." and "goal task 표기는 `(:goal g)`다."; Code references to `src/Shop3/Planning/TaskReducer.cs`, `Planner.cs` hook line, `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs`, spec path, APL slide URL.
- [ ] **Step 2:** `docs/hybrid.md` (Korean, ADR-013/014 style): what question a goal task answers; APL ↔ HybridShop3 term table; the lights example with a broken lamp in builder DSL (labeled, one argument per line) and in `.lisp`; options table with defaults; "목표 간섭과 goal task 설계" section (why `and` is not split, how to split or write an `and` goal method); limits (depth-first, not shortest; no h_FF; not compared with Lisp).
- [ ] **Step 3:** verify every code snippet in `docs/hybrid.md` compiles and runs by pasting it into a test `DocsExamplesTests` in `tests/Shop3.Hybrid.Tests` that asserts the plan shown in the doc.
- [ ] **Step 4: Commit** `docs(hybrid): ADR-017 and hybrid guide`.
