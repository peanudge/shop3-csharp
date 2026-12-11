# ActionSchema Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a declared ActionSchema (`:action`) to core SHOP3 C#, and make HybridShop3 goal tasks use only those actions, through the classical solver. Delete the depth-first goal path.

**Architecture:**
- **Core:** gains an `OperatorKind` on `OperatorDef`, a parser for upstream's PDDL `:action`/`:types` items with definition-time checks R1/R2/R3a, and a builder `.Action(...)`.
- **Hybrid:** the goal reducer keeps GOAL-HOLDS and goal methods. Its only action rule becomes GOAL-PLAN, which grounds only `Action`s. Every former fallback becomes a `Shop3Exception`. The ambiguity, fallback and depth-first code and options are deleted.

**Tech Stack:** C# / .NET 10, xUnit, SBCL (SHOP3 upstream oracle via `scripts/oracle/generate.sh` and `../scripts/lisp/plan.sh`).

**Spec:** `csharp/docs/superpowers/specs/2026-12-11-action-schema-design.md`. The previous spec, `2026-12-10-hybrid-classical-goal-search-design.md`, gives context for the solver internals.

## Global Constraints

- Run every `dotnet` command from `csharp/`.
- Do not modify `shop3/`, `jenkins/`, or the main checkout (`/Users/sonjiho/Workspace/shop3`).
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Use strict TDD: write the failing test first and record the RED/GREEN evidence in the task report.
- Plans of domains that use only `:operator` must not change. All existing `Shop3.Tests` and `Shop3.OracleTests` must pass unchanged.
- **ActionSchema rules**, checked at definition (spec §4.3):
  - R1: every free variable of the precondition and effects is a parameter. Variables bound by `exists` or `forall` are allowed.
  - R2: every parameter appears in a positive atom of the precondition's top-level conjunction (type atoms count).
  - R3a: none of these may appear: `eval`, `call`, `assign`, `assign*`, `:external`, `setof`, `bagof`, `sort-by`, `:first`, `:random`, `%cut%`, `enforce`, a variable predicate, or the effects `when`/`assign`.
  - Parse errors are `DomainParseException`; builder errors are `ArgumentException`.
- `:action` head is `(!name ?p1 … ?pn)`: every parameter, in order. `!` is prepended if missing. A typed parameter `?x - t` becomes the atom `(t ?x)`, placed before the precondition. The types `object` and untyped add no atom.
- `:types a b - c` becomes the axiom `(:- (c ?x) (a ?x))` for each subtype (upstream `pddl.lisp:431-438`). `object` is skipped.
- `:predicates` is ignored. `:action` and `:types` are accepted regardless of the domain's `:type` option.
- Hybrid: the goal task's action set is exactly the domain's `OperatorKind.Action` entries.
  - A domain with no actions: the solver rule yields nothing.
  - Throw `Shop3Exception`, naming the goal and the reason, for: an ungroundable goal, exceeding `ClassicalLimits`, or an action that the solver cannot compile (R3b dynamic axiom or non-static forall bounds; R4 other compiler rejections).
- `HybridOptions` keeps only `MaxStepsPerGoal` (default 20).
- Unchanged:
  - GOAL-HOLDS.
  - Goal methods first.
  - `GOAL-PLAN` candidates `(:ordered (:task a1)…(:task an) (:goal g))`, from the lazy generator.
  - Re-post continuation, with steps and visited states.
  - Grounding cache and re-ground.
  - GBFS: reopening, goal states not expanded, unit cost, OptimizeCost ignored.
  - Counter-based h_FF.
  - No static mutable state (ADR-007). Results are deterministic.
- Docs are in Korean and follow ADR-014: introduce each concept by a plain question. Builder-DSL code uses one labeled argument per line (project CLAUDE.md).

## Review Focus

1. **An existing `:operator` domain's plans are unchanged after the parser change.** The Oracle suite is the guard; the only new kind is `Action`.
2. **A method calls an action with a ground, well-typed argument list.** The plan matches upstream `plan.sh` on the same text with `:type pddl-domain`. Task 3 pins this.
3. **An ill-typed call** (`(!drive room1 a c)` where `room1` is not a truck) makes the action inapplicable; it does not throw. This differs from upstream's `enforce` and is documented. Task 1 tests it.
4. **A goal task in a domain whose actions cannot reach `g`, while an operator could,** gets no GOAL-PLAN candidate and therefore no plan. This is the strict rule. Task 4 pins it.
5. **A goal containing `eval`, and a grounding over `ClassicalLimits`,** both throw `Shop3Exception` from `FindPlans` with a message naming the goal. Neither returns an empty result. Task 4 pins both.

---

### Task 1: Core `:action` and `:types` in the Lisp parser

**Files:**
- Modify: `src/Shop3/Model/Definitions.cs`. Add `public enum OperatorKind { Operator, Action }` and `OperatorKind Kind { get; init; } = OperatorKind.Operator` on `OperatorDef`.
- Modify: `src/Shop3/Parsing/DomainParser.cs`. Add the `ACTION`, `TYPES` and `PREDICATES` cases.
- Create: `src/Shop3/Parsing/PddlAction.cs`. It translates PDDL expressions to SHOP3 expressions and runs the R1/R2/R3a checks.
- Test: `tests/Shop3.Tests/Parsing/ActionParsingTests.cs`

**Interfaces:**
- Produces: `OperatorKind`, `OperatorDef.Kind`, and `internal static class PddlAction` with:
  - `static OperatorDef Translate(object actionItem, out Symbol name)`, which throws `DomainParseException`.
  - `static IEnumerable<object> TypeAxioms(object typesItem)`, which yields axiom items.
  - Task 2 reuses the checks through `internal static void CheckActionRules(object head, object pre, object del, object add)`.

- [ ] **Step 1: Write the failing tests.** Each test loads text with `new Shop3Library().LoadText(...)` and inspects `domain.Operators[...]`.
  - `Action_HeadHasAllParameters_KindAction`: `(:action drive :parameters (?t - truck ?from ?to - place) :precondition (and (at ?t ?from) (connected ?from ?to)) :effect (and (not (at ?t ?from)) (at ?t ?to)))`.
    - The key is `!DRIVE` and the head is `(!DRIVE ?T ?FROM ?TO)`.
    - The precondition starts with `(TRUCK ?T) (PLACE ?FROM) (PLACE ?TO)`.
    - Delete is `((AT ?T ?FROM))`, add is `((AT ?T ?TO))`, and `Kind == Action`.
  - `Types_BecomeAxioms`: `(:types truck - vehicle room hallway - place)`. The domain has axioms for `VEHICLE` and `PLACE` with bodies `(TRUCK ?X)`, `(ROOM ?X)` and `(HALLWAY ?X)`, and no axiom for `OBJECT`.
  - `Predicates_Ignored`: `(:predicates (at ?x ?y))` loads with no effect.
  - `Operator_KindStaysOperator`: an existing `:operator` has `Kind == Operator`.
  - `R1_FreeVariableNotParameter_Throws`: a precondition `(at ?t ?from)` whose parameters are only `?t ?to` → `DomainParseException`, and the message contains `?FROM`.
  - `R1_ExistsVariable_Allowed`: `(exists (?p) (in ?p ?t))` in the precondition loads.
  - `R2_ParameterWithoutAtom_Throws`: an untyped `?w` used only in an effect → exception; the message mentions type.
  - `R3a_Eval_Throws`, `R3a_WhenEffect_Throws`.
  - `DuplicateName_Throws`: an `:action drive` and an `:operator (!drive ...)` in the same domain.
  - `IllTypedCall_NotApplicable_NoThrow`: a method calls `(!drive r1 a c)` where `(truck r1)` is false → no plan, no exception.
  - `WellTypedCall_Plans`: the same domain with `(truck t1)` → plan `((!DRIVE T1 A C) 1.0)`.
- [ ] **Step 2: Run** `dotnet test tests/Shop3.Tests --filter ActionParsingTests`. Expect a compile failure (`OperatorKind`).
- [ ] **Step 3: Implement.** Follow upstream `process-action`, `translate-precondition` and `translate-effect` for the expression mapping:
  - PDDL `(and …)` becomes a SHOP3 conjunction list.
  - Effect `forall` becomes SHOP3's `(forall vars bounds atoms)`.
  - Cost defaults to `1.0f`, the single-float, as in `ParseOperator`.
- [ ] **Step 4: Run** `dotnet test tests/Shop3.Tests` and `dotnet test tests/Shop3.OracleTests`. Expect all to pass; existing counts must be unchanged plus the new tests.
- [ ] **Step 5: Commit** `feat(core): PDDL :action and :types items, with ActionSchema checks`

### Task 2: Builder `.Action(...)`

**Files:**
- Modify: `src/Shop3/Building/DomainBuilder.cs`
- Test: `tests/Shop3.Tests/Building/ActionBuilderTests.cs`

**Interfaces:**
- Produces: `public DomainBuilder Action(TaskExpr head, Cond? pre = null, Effects? delete = null, Effects? add = null, Expr? cost = null)`.
  - It has the same shape as `Operator`. The head must be primitive, and its arguments are all variables: the parameters.
  - Types are written as atoms in `pre:`.
  - The result is an `OperatorDef` with `Kind == Action`.
  - Violations throw `ArgumentException`, through the Task 1 checks.

- [ ] **Step 1: Write the failing tests.**
  - `Action_Builds_KindAction`: the drive action with `pre: [Fact("truck", t), Fact("place", to), Fact("at", t, from), Fact("connected", from, to)]` → `Kind == Action`, and the head is unchanged.
  - `Action_FreeVariable_ThrowsArgumentException`: R1.
  - `Action_ParameterWithoutAtom_Throws`: R2.
  - `Action_Eval_Throws`: R3a.
  - `Action_CalledFromMethod_Plans`: a builder domain where a method calls the action → the expected plan.
  - Write every `.Action(...)` call with one labeled argument per line.
- [ ] **Step 2: Run and expect a compile failure.**
- [ ] **Step 3: Implement.** Reuse `PddlAction.CheckActionRules`.
- [ ] **Step 4: Run** `dotnet test tests/Shop3.Tests`. Expect PASS.
- [ ] **Step 5: Commit** `feat(core): builder Action(...) for ActionSchema`

### Task 3: Oracle fixture against upstream `:action`

**Files:**
- Create: `tests/fixtures/actions/typed-delivery.lisp`, plus `.options` and `.expected` files generated with `scripts/oracle/generate.sh`. Read that script and `tests/Shop3.OracleTests/OracleFixtureTests.cs` for the format.

- [ ] **Step 1: Write the fixture domain** `(defdomain (typed-delivery :type pddl-domain) ...)`:
  - `:types`: `truck - vehicle`, `room hallway - place`.
  - Two `:action`s, `drive` and `load`, plus a method `deliver` that calls them with ground, well-typed arguments.
  - A `defproblem` with type facts. Use `:which :first` and `:which :all` cases.
- [ ] **Step 2: Generate** the expected files from upstream. If upstream rejects something, adjust the fixture to the subset both sides accept, and record why in the report.
- [ ] **Step 3: Run** `dotnet test tests/Shop3.OracleTests`. Expect the new cases to pass. If they fail, fix Task 1's translation, not the fixture.
- [ ] **Step 4: Commit** `test(oracle): typed PDDL :action domain matches upstream`

### Task 4: Goal reducer — actions only, exceptions instead of fallback

**Files:**
- Modify: `src/Shop3.Hybrid/Classical/Grounder.cs`. Ground only `Kind == Action` operators. Throw `Shop3Exception` where it now returns `FallbackReason`.
- Modify: `src/Shop3.Hybrid/Classical/ClassicalGoalSearch.cs`, `GoalTest.cs` and `GbfsSearch.cs`. Remove the ambiguity code.
- Modify: `src/Shop3.Hybrid/Goals/GoalTaskReducer.cs`. The rules follow spec §4.4. In this task the depth-first code stays reachable only through `GoalSearch.DepthFirst`; Task 5 deletes it.
- Test: `tests/Shop3.Hybrid.Tests/Classical/ActionGoalTests.cs`. Rewrite `ClassicalIntegrationTests` to `:action` domains.

**Interfaces:**
- Consumes: `OperatorKind`, from Task 1.
- Produces: in Classical mode, the rules are GOAL-HOLDS, then goal methods, then GOAL-PLAN over actions. `Fallbacks` and `FallbackReason` stop being used on the Classical path; Task 5 deletes them.

- [ ] **Step 1: Write the failing tests** in `ActionGoalTests`, with Lisp `:action` domains:
  - `OnlyActionsUsed`: the domain has `:action move` and an `:operator (!teleport ?to)`. The goal is reachable by move → the plan uses only `!MOVE`.
  - `OperatorOnlyPath_NoPlan` (Review Focus 4): the goal is reachable only by the operator → no plans.
  - `NoActions_GoalMethodStillSolves`: the domain has no actions, and a goal method solves the goal → plan found.
  - `NoActions_NoMethod_NoPlan`.
  - `GoalWithEval_Throws` (Review Focus 5): `(:goal (eval (> 1 0)))` → `Shop3Exception`, and the message contains the goal.
  - `TooLarge_Throws`: lower `ClassicalLimits` through an internal test seam, or build an instance that exceeds 200,000 actions. Assert `Shop3Exception`.
  - `ActionWithDynamicAxiom_Throws` (R3b): the action precondition uses an axiom whose body depends on an effect predicate → `Shop3Exception` at the first goal task.
  - `TypedHierarchy_Solves`: `:types room hallway - place`, and `move` typed `?to - place` → plan found, tree contains `GOAL-PLAN`.
- [ ] **Step 2: Run and expect failures.** The operator is used, and fallbacks happen instead of throws.
- [ ] **Step 3: Implement.**
  - Delete `SkippedAmbiguous`, the `ambiguous` set and `FallbackReason.Ambiguous` handling.
  - `StaticAnalysis` still considers the effects of every operator and action.
- [ ] **Step 4: Migrate `ClassicalIntegrationTests`** to `:action` domains, keeping each test's assertion.
  - Delete tests that only exist for fallback or ambiguity: `EvalOperator_FallsBack`, `MethodAfterFallback_OneFallback`, and the two ambiguity tests.
  - Port the oracle Theory `Classical_PlansSatisfyGoals_NoFalsePlanRePost`: convert its scenarios' operators used by goal tasks to actions. Keep `FalsePlanRePosts == 0`.
- [ ] **Step 5: Run** `dotnet test`. Expect all to pass. Depth-first tests still pass, because they use `GoalSearch.DepthFirst` explicitly.
- [ ] **Step 6: Commit** `feat(hybrid)!: goal tasks plan with declared actions only; unsupported goals throw`

### Task 5: Delete the depth-first path and its options

**Files:**
- Delete:
  - `src/Shop3.Hybrid/Heuristics/*`. Move `RelaxedAnalysis.IsMonotone` into `Classical/StaticAnalysis.cs` if it is still used.
  - `src/Shop3.Hybrid/Goals/ActionCandidates.cs`
  - `Classical/FallbackReason.cs`
- Modify:
  - `HybridOptions.cs`: only `MaxStepsPerGoal` remains.
  - `GoalTaskReducer.cs`: delete rules 3–4, `GoalSearch`, `Fallbacks`, `ProvenUnreachable` and the `GOAL-ACTION` label.
  - `GoalPursuit.cs`: delete `FellBack`.
  - `Grounder.CanCompile`: delete it if unused.
- Tests:
  - Delete `OrderingTests`, `PruningTests`, the depth-first-only parts of `SearchGuidanceIntegrationTests` (keep the Classical oracle Theory, moved into `ActionGoalTests` or kept in place), the DepthFirst rows of Theories, and `GOAL-ACTION` assertions.
  - Migrate `GoalActionTests`, `IntegrationTests`, `TerminationTests`, `GoalMethodTests`, `GoalSemanticsTests`, `LibraryTests` and `DocsExamplesTests` to `:action` wherever a goal task needs actions.

- [ ] **Step 1: Write the failing test** `LibraryTests.HybridOptions_OnlyMaxStepsPerGoal`. Use reflection to assert that `HybridOptions`'s public instance properties are exactly `{ MaxStepsPerGoal }`, and that no public type named `GoalSearch` or `ActionOrdering` exists in the `Shop3.Hybrid` assembly.
- [ ] **Step 2: Run and expect a failure.**
- [ ] **Step 3: Delete the code and migrate the tests.** When a test asserted depth-first-specific behavior, delete it and list it in the report with the reason. When a test asserted semantics, migrate it to actions and keep its assertion.
- [ ] **Step 4: Run** `dotnet test` for the whole solution, and `grep -rn "DepthFirst\|ActionOrdering\|PruneUnreachable\|GOAL-ACTION\|FallbackReason" src tests samples docs/hybrid.md`. The grep should return nothing outside the superseded ADRs and specs.
- [ ] **Step 5: Commit** `refactor(hybrid)!: remove the depth-first goal path`

### Task 6: ADR-023, docs, examples, benchmark

**Files:**
- Create: `docs/adr/ADR-023-action-schema-goal-tasks.md`, from `docs/adr/TEMPLATE.md`.
- Modify:
  - `docs/adr/ADR-022-hybrid-classical-goal-search.md`: status `SUPERSEDED by ADR-023`.
  - `docs/adr/README.md`: rows.
  - `docs/hybrid.md`, `docs/evaluation/benchmark.md`, `README.md`.
  - `samples/GettingStarted/Examples/HybridClassicalExample.cs`, `samples/GettingStarted/Examples/HybridLightExample.cs`, `samples/GettingStarted/Program.cs`.
  - `tests/Shop3.Hybrid.Tests/HybridClassicalExampleTests.cs`, `DocsExamplesTests.cs`.

- [ ] **Step 1: Update the example tests first (RED).**
  - `HybridClassicalExampleTests`: the Classical-only cases (2,4) and (4,8) assert that the final state meets the goal and the tree contains `GOAL-PLAN`.
  - New `Example_OperatorsAreActions`: every operator `BuildDomain()` defines for movement has `Kind == Action`.
  - `DocsExamplesTests` match the new doc snippets.
- [ ] **Step 2: Rewrite the examples** with `.Action(...)` (one labeled argument per line). Remove the DepthFirst column and the 30 s note. Update the header's "확인해 볼 것".
- [ ] **Step 3: Write ADR-023** per spec §4.7:
  - Constraint in the imperative.
  - Code references.
  - The upstream differences: atom vs `enforce`, and `:action` accepted in any domain.
  - The solver decisions carried over from ADR-022.
  - Mark ADR-022 as superseded and update the README rows.
- [ ] **Step 4: Rewrite `docs/hybrid.md`.**
  - Delete the depth-first sections.
  - Add "action과 operator" (plain questions: "goal task는 어떤 행동으로 목표를 이루나?" and "왜 head에 모든 변수를 적어야 하나?").
  - Add the `:types`/`:action` Lisp example, the exception list, and authoring tips:
    - Add a type atom.
    - Turn `eval` conditions into facts.
    - A variable that chooses belongs in the head.
  - Make sure every example in the doc runs and matches `DocsExamplesTests`.
- [ ] **Step 5: `benchmark.md`.**
  - Label the existing Classical-vs-DepthFirst table "기록: 810d7a9 시점 측정".
  - Add a new table from `dotnet run -c Release --project samples/GettingStarted`, with the machine line.
  - Record what you measured.
- [ ] **Step 6: Run** `dotnet test` and `dotnet run --project samples/GettingStarted`. Expect all to pass and the sample to run.
- [ ] **Step 7: Commit** `docs(hybrid): ADR-023 and guide for ActionSchema goal tasks`

### Task 7: Push and update PR #15

- [ ] **Step 1:** `git push`
- [ ] **Step 2:** Update the PR #15 body with `gh pr edit 15 -R peanudge/shop3-csharp --body-file …`:
  - The new direction, with ADR-023.
  - What was removed.
  - The new benchmark table.
  - The upstream differences.
  - The landmark item stays unchecked.
