# JSON Front End Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Read SHOP3 domains and problems written in the JSON domain language (ADR-008), validate them in three stages, and plan them exactly like the equivalent `.lisp`.

**Architecture:** `src/Shop3/Json/` turns a JSON document into the same S-expression `defdomain`/`defproblem` would produce, then hands it to the existing `DomainParser` / `ProblemParser` (the `DomainBuilder` pattern). Validation runs first: JSON Schema (embedded resources, JsonSchema.Net), then a C# cross-check over the JSON tree. `ToLisp` prints the same S-expression with `SExprPrinter`.

**Tech Stack:** .NET 10, System.Text.Json (`JsonNode`), JsonSchema.Net (latest stable supporting net10.0 / draft 2020-12), xunit 2.9.3.

**Spec:** `docs/superpowers/specs/2026-12-04-json-front-end-design.md` (APPROVED by the user 2026-12-04). ADR: `docs/adr/ADR-008-json-domain-language.md`.

## Global Constraints

- Same content ⇒ same plans and costs as the `.lisp` (ADR-001, ADR-008). Never change `DomainParser`, `ProblemParser`, `TaskNet`, the planner, or the prover for JSON.
- The only new dependency of `src/Shop3` is `JsonSchema.Net`. Test projects add nothing new.
- Format rules live in the two schema files only; C# re-implements none of them. The C# cross-check covers only spec §5.2.
- Errors carry JSON paths in the form `methods[1].branches[0].pre[1]` (root = empty string `""`; property names joined by `.`; indexes in `[n]`).
- All conversion follows spec §4 exactly: `{"var":"x"}` → `?X`, `{"const":"hall"}` → `HALL`, `":k"` → keyword, integer → `long`, decimal → `float` (single), `{"str"}` → C# string, `[]` → NIL; operator always 6-element with default cost `1.0f`; call args auto-quoted (const/var/list ⇒ `(quote x)`; numbers/strings/keywords as-is; call/lisp args evaluated).
- Leave `shop3/` and `jenkins/` unmodified. Do not push. Commit messages end with:
  ```
  Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
  Claude-Session: https://claude.ai/code/session_01RzAqyernWDExLdte42QNdz
  ```
- Test commands: `dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Json"`; full suite `dotnet test --filter "Category!=OracleLarge"` must stay green.

## Review Focus

- A bare string or `{"var":"?x"}` in a domain value position must be rejected at the exact path (the user's headline safety rule) — Task 1 tests.
- A query object (`first`, `sortBy`…) nested inside `and`/`not`/`forall` must be a schema error, not a silent pass to the parser — Task 1 test `Schema_RejectsQueryOutsidePre`.
- Decimal `1.5` must become single-float so `(eql cost 1.5)`-style comparisons and printed costs match `.lisp` — Task 2 test `Term_Decimal_IsSingleFloat` and Task 5 cost equality.
- Malformed JSON text (trailing comma, truncated file) must give `JsonFormatException` with line/column, never a raw `JsonException` — Task 1 test.
- `Validate` must never throw on a bad document (generators call it in a loop) — Task 4 test `Validate_NeverThrows`.

---

### Task 1: Schemas, diagnostics, schema-stage validation

**Files:**
- Modify: `src/Shop3/Shop3.csproj` (PackageReference JsonSchema.Net; `<EmbeddedResource Include="Json/Schemas/*.schema.json" LogicalName="Shop3.Json.Schemas.%(Filename)%(Extension)" />`)
- Create: `src/Shop3/Json/Schemas/shop3-domain.schema.json`, `src/Shop3/Json/Schemas/shop3-problem.schema.json`
- Create: `src/Shop3/Json/JsonDiagnostic.cs` (`JsonDiagnostic`, `JsonFormatException`, `JsonValidationResult`)
- Create: `src/Shop3/Json/ShopJson.cs` (public static partial class; this task adds `DomainSchema`, `ProblemSchema`, `Validate`)
- Create: `src/Shop3/Json/SchemaValidator.cs` (internal)
- Test: `tests/Shop3.Tests/Json/SchemaTests.cs`

**Interfaces:**
- Produces (exact, spec §5.4/§6):
  ```csharp
  namespace Shop3.Json;
  public sealed record JsonDiagnostic(string Path, string Message);
  public sealed class JsonFormatException : Shop3Exception { public IReadOnlyList<JsonDiagnostic> Errors { get; } }  // Message = one line per error "path: message"
  public sealed record JsonValidationResult(IReadOnlyList<JsonDiagnostic> Errors, IReadOnlyList<JsonDiagnostic> Warnings) { public bool IsValid => Errors.Count == 0; }
  public static partial class ShopJson {
      public static string DomainSchema { get; }
      public static string ProblemSchema { get; }
      public static JsonValidationResult Validate(string json, FunctionRegistry? functions = null, Domain? domain = null);
  }
  internal static class SchemaValidator { public static IReadOnlyList<JsonDiagnostic> Check(JsonNode doc, bool isProblem); }
  internal static class JsonDoc { public static JsonNode Parse(string json); /* throws JsonFormatException with "line L, column C" for syntax errors */ public static bool IsProblem(JsonNode doc); /* has "problem" key */ }
  ```
- Schema paths from JsonSchema.Net's instance location (JSON Pointer `/methods/1/pre/0`) are converted to `methods[1].pre[0]`.
- Use `$defs` for every grammar node of spec §4: `term` (domain), `problemTerm`, `atom`, `task`, `taskArg`, `cond`, `condList`, `queryOrCondList` (pre/body only), `effect`, `effectList` (array or `{"var"}`), `expr`, `call`, `net`, `varObj`, `name` (ToSymbol char rule as `pattern`: no whitespace, `( ) " ; ' \` , | # \\`), etc. Every object `additionalProperties:false`; operation objects `minProperties/maxProperties: 1` or `oneOf` of single-key shapes. Root domain allows `$schema`.

- [ ] **Step 1: Write failing tests** in `SchemaTests.cs`. Each rejection asserts `Validate(json).Errors` contains a diagnostic whose `Path` equals the given path:
  - `Schema_AcceptsDeliveryDomain` / `Schema_AcceptsDeliveryProblem` (inline JSON of the delivery example, spec §4.7/4.8 shapes) → `IsValid`.
  - `Schema_RejectsBareStringInDomainTerm`: `"operators":[{"task":["!move","r"]}]` → path `operators[0].task[1]`.
  - `Schema_RejectsQuestionMarkVar`: `{"var":"?r"}` at `operators[0].task[1]`.
  - `Schema_RejectsTrueFalseNull` (theory, 3 rows) in a domain term.
  - `Schema_RejectsUnknownKey`: `"operators":[{"task":["!a"],"precondition":[]}]` → path `operators[0]`.
  - `Schema_AllowsDollarSchema`.
  - `Schema_RejectsQueryOutsidePre`: `{"not":{"first":[...]}}` inside `pre` → error under `methods[0].branches[0].pre[0]`.
  - `Schema_RejectsImplyWithThree`, `Schema_RejectsEmptyBranches`, `Schema_RejectsOrderWithComparator`.
  - `Schema_OperatorNameNeedsBang` (`operators[0].task[0]`), `Schema_MethodNameRejectsBang` (`methods[0].task[0]`), `Schema_OptionKeyNeedsColon`.
  - `Schema_RejectsIntegerOutOfLongRange` (`9223372036854775808`).
  - `Schema_Problem_AcceptsBareStringsAndConst`, `Schema_Problem_RejectsVar` (`facts[0][1]`).
  - `Schema_SyntaxError_ReportsLineAndColumn`: `Validate("{\"domain\": \"d\",}")` → one error whose message contains `line 1`.
  - `Schemas_AreExposed`: `ShopJson.DomainSchema` parses as JSON and contains `"$schema": "https://json-schema.org/draft/2020-12/schema"`.
- [ ] **Step 2:** `dotnet test tests/Shop3.Tests --filter "FullyQualifiedName~Json"` → fails to compile (no `Shop3.Json`).
- [ ] **Step 3:** Add the package, schemas, and types above. `Validate` in this task = parse + schema stage only (cross-check added in Task 4).
- [ ] **Step 4:** Same command → all pass; `dotnet build` has no warnings from new files.
- [ ] **Step 5:** Commit `feat(json): JSON schemas and schema-stage validation`.

### Task 2: JSON → S-expression converter and ToLisp

**Files:**
- Create: `src/Shop3/Json/JsonToSexpr.cs` (internal), `src/Shop3/Json/ShopJson.ToLisp.cs` (or inside `ShopJson.cs`)
- Test: `tests/Shop3.Tests/Json/ConversionTests.cs`

**Interfaces:**
- Consumes: `JsonDoc.Parse`, `SchemaValidator.Check`, `Dsl.ToSymbol` (internal, same assembly).
- Produces:
  ```csharp
  internal static class JsonToSexpr {
      public static object Domain(JsonNode doc);   // (DEFDOMAIN (name opts...) (items...)) — operators, then methods, then axioms
      public static object Problem(JsonNode doc);  // (DEFPROBLEM name [domain] (facts...) (tasks...)) — domain omitted when absent
      // per-construct entry points used by tests (internal):
      public static object Term(JsonNode n);  public static object Cond(JsonNode n);  public static object CondList(JsonNode n);
      public static object Effects(JsonNode n); public static object Expr(JsonNode n); public static object Net(JsonNode n);
  }
  public static string ShopJson.ToLisp(string json);  // validate (schema; cross-check after Task 4), then SExprPrinter text of the form
  ```
- Conversion is total on schema-valid input; it may assume the schema passed.
- `condList`/`pre`/`body`: array → plain list of converted conds; query object → `(:first ...)`, `(:sort-by key [#'>|#'fn] (conds))`, `(:random ...)`, `(:external ...)` — mirror `Dsl.First/SortBy/PickRandom/External` exactly (read `src/Shop3/Building/Dsl.cs:264-280`). `forall`/`exists` → `(forall (?x..) (bounds) (cond))` as `Dsl.Forall`. `call` in cond → `(call fn args)`; in expr → `(fn args)`; in task arg → `(call fn args)`. `lisp` → `SExprReader.ReadOne(text)`. Method subtasks: single `ordered`/`unordered` element = whole net (as `Dsl.Net`); `{"lisp"}` replaces the net. Branch `name` → label symbol before pre. Options object → keyword/value pairs in key order.

- [ ] **Step 1: Write failing tests.** Helper `void Same(string expectedLisp, object actual) => Assert.True(Lisp.Equal(SExprReader.ReadOne(expectedLisp), actual), …)` (structural). One `[Fact]` per row of spec §4 tables, e.g.:
  - `Term_Var` `{"var":"robot"}` → `?robot`; `Term_Anon` → `?_`; `Term_Const` → `hall`; `Term_Keyword` `{"const":":k"}` → `:k`; `Term_Int` `3`; `Term_Decimal_IsSingleFloat` `1.5` → actual is `float` 1.5f; `Term_Str` → `"Hi"` (case kept); `Term_List` / `Term_EmptyList` → `nil`.
  - `Cond_Atom`, `Cond_And/Or/Not/Imply`, `Cond_Forall`, `Cond_Exists`, `Cond_SetOf`, `Cond_BagOf`, `Cond_Assign` → `(assign ?v (+ ?a 1))`, `Cond_AssignEach` → `(assign* ...)`, `Cond_Call_QuotesDataArgs`: `{"call":"door-open","args":[{"var":"r"},3,{"str":"s"},{"const":":k"}]}` → `(call door-open '?r 3 "s" :k)`, `Cond_Eval_Nested` (spec §4.5 example → `(eval (not (eq '?x '?y)))`), `Cond_Enforce`, `Cond_Lisp`.
  - `Pre_First`, `Pre_SortBy_Asc` → `(:sort-by ?d ((p ?d)))`, `Pre_SortBy_Desc` → `(:sort-by ?d #'> ((p ?d)))`, `Pre_SortBy_Comparator`, `Pre_Random`, `Pre_External`.
  - `Effects_ProtectForallList`, `Effects_WholeListVar` `{"var":"g"}` → `?g`.
  - `Expr_Call` → `(+ ?a 1)`, `TaskArg_Call` → `(!f (call g '?x))`.
  - `Net_Ordered_Single_IsWholeNet`, `Net_Unordered`, `Net_Immediate`, `Subtasks_Lisp` `` "`(,@?tasks)" ``.
  - `Domain_Delivery_MatchesLisp`: delivery JSON (same as Task 1) → structurally equal to the `defdomain` read from `docs/getting-started/delivery.lisp` **except** operators gaining cost `1.0` — so compare with an expected text written in the test.
  - `Operator_DefaultCost_Is6Element`, `Problem_DomainOmitted`.
  - `ToLisp_RoundTripsThroughReader`: `SExprReader.ReadOne(ShopJson.ToLisp(json))` equals `JsonToSexpr.Domain`.
- [ ] **Step 2:** run Json tests → fail.
- [ ] **Step 3:** implement.
- [ ] **Step 4:** Json tests pass.
- [ ] **Step 5:** Commit `feat(json): convert JSON documents to SHOP3 S-expressions; ToLisp`.

### Task 3: ReadDomain / ReadProblem

**Files:**
- Modify: `src/Shop3/Json/ShopJson.cs`
- Test: `tests/Shop3.Tests/Json/ReadTests.cs`

**Interfaces:**
- Consumes: `JsonToSexpr.Domain/Problem`, `DomainParser.Parse(form, evaluator)`, `ProblemParser.Parse(form)`, `Evaluator`, `FunctionRegistry`.
- Produces (spec §6):
  ```csharp
  public static Domain ShopJson.ReadDomain(string json, FunctionRegistry? functions = null, IList<JsonDiagnostic>? warnings = null);
  public static Problem ShopJson.ReadProblem(string json, Domain? domain = null, IList<JsonDiagnostic>? warnings = null);
  ```
- ReadDomain: validate → convert → `DomainParser.Parse(form, new Evaluator(functions ?? new FunctionRegistry()))`. On `DomainParseException`/`UnsupportedLispException` rethrow the same exception type with the item path prefixed (`operators[2]: …`), the way `DomainBuilder.WithItemContext` does (read `src/Shop3/Building/DomainBuilder.cs`); map the failing S-expression item back to its JSON item index. ReadDomain on a problem document (or vice versa) → `JsonFormatException` at path `""`.
- ReadProblem: domain name = doc `domain`, else `""` (library's last domain).

- [ ] **Step 1: failing tests:**
  - `ReadDomain_Delivery_PlansLikeLisp`: lib A `LoadFile(docs/getting-started/delivery.lisp)`; lib B `AddDomain(ReadDomain(json))` + `ReadProblem(problemJson)`; `FindPlans` with `Which.All` on both → identical plan lists (print each plan with `PlanFormatter`/`SExprPrinter`) and costs.
  - `ReadDomain_SchemaError_ThrowsWithPath` (`JsonFormatException.Errors[0].Path == "operators[0].task[1]"`).
  - `ReadDomain_ParserError_HasItemPath`: an axiom body `{"lisp":"(let ((x 1)) x)"}` in `eval` → `UnsupportedLispException` whose message starts with `axioms[0]` .
  - `ReadDomain_CallsRegisteredFunction`: domain declares `"functions":["door-open"]`, `pre` uses call; registry has `door-open` → plan avoids the closed room.
  - `ReadProblem_DomainOmitted_UsesLastDomain`.
  - `ReadDomain_GivenProblemDocument_Throws`.
- [ ] **Step 2–4:** red, implement, green.
- [ ] **Step 5:** Commit `feat(json): ReadDomain and ReadProblem`.

### Task 4: Cross-check (spec §5.2)

**Files:**
- Create: `src/Shop3/Json/CrossCheck.cs` (internal)
- Modify: `src/Shop3/Json/ShopJson.cs` (call it from `Validate`, `ReadDomain`, `ReadProblem`, `ToLisp`)
- Test: `tests/Shop3.Tests/Json/CrossCheckTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  internal static class CrossCheck {
      public static void Domain(JsonNode doc, FunctionRegistry? functions, List<JsonDiagnostic> errors, List<JsonDiagnostic> warnings);
      public static void Problem(JsonNode doc, Domain? domain, List<JsonDiagnostic> errors, List<JsonDiagnostic> warnings);
  }
  ```
- Built-in test: `Evaluator.IsReservedName(name.ToUpperInvariant())`. Registry check uses `functions.TryGet(Symbol.Intern(upper), out _)`, skipped when `functions` is null. ReadDomain passes its registry; `Validate`/`ToLisp` pass none (Validate passes its own argument).
- Task-name/arity checks for a problem against a `Domain`: names from `domain.Operators` keys and `domain.MethodTasks`; arities from operator heads and method heads (read `src/Shop3/Model/Domain.cs`).
- Warnings: singleton variables per operator / method branch (+ head) / axiom branch (+ head), excluding `_` and `_`-prefixed; head constants. Exact rule of "occurrence": every `{"var"}` node, wherever it appears in that scope (including inside `lisp` text is NOT counted — opaque).

- [ ] **Step 1: failing tests**, each asserting path and that the message names the offending item:
  - `DuplicateOperator` → `operators[1].task[0]`; `DuplicateMethodId` → `methods[1].id`.
  - `UndeclaredFunction` → path of the `call` (e.g. `operators[0].pre[0].call`); `BuiltinCall_IsFine` (`+`, `eq`).
  - `DeclaredButUnregistered` (ReadDomain with registry) → `functions[0]`; skipped in `Validate(json)`.
  - `UndefinedSubtask` → `methods[0].branches[0].subtasks[0]`; `ArityMismatch` → same style; `LispSubtasks_Skipped`.
  - `Problem_UndefinedTask_WithDomain` → `tasks[0]`; without domain → no error.
  - Warnings: `SingletonVariable` → `operators[0].pre[0][1]`; `UnderscoreVariable_NoWarning`; `HeadConstant` → `methods[0].task[1]`.
  - `Delivery_NoWarnings`.
  - `Validate_NeverThrows` (theory: syntax error, schema error, cross-check error, problem doc with domain) → returns result, `IsValid == false` where expected.
  - `ReadDomain_Throws_AllErrors` (two errors → `Errors.Count == 2`), `ReadDomain_WarningsCollected`.
- [ ] **Step 2–4:** red, implement, green; full `dotnet test --filter "Category!=OracleLarge"` green.
- [ ] **Step 5:** Commit `feat(json): cross-check errors and warnings`.

### Task 5: Existing Lisp domains in JSON — equivalence corpus

This is the user-requested example: existing `.lisp` fixture domains rewritten in the JSON language and planned.

**Files:**
- Create: `tests/fixtures/json/<name>.domain.json` and `tests/fixtures/json/<name>.<problem>.problem.json` for: `getting-started/delivery` (morning-mail), `scenarios/lab-robot` (calls `can-reach`; all 7 problems), `connectives/connectives`, `examples/protection-test` (≥3 problems), `examples/axiom-else-bug` (problems used by its `.options`), `examples/test-assign-star` (≥3 problems), `tests/sort-by`, `toy/ordering` (unordered/immediate if present), `examples/effects`.
- Create: `tests/Shop3.OracleTests/JsonEquivalenceTests.cs`
- Create: `tests/fixtures/json/README.md` (one paragraph: what these are, how to add one)

**Interfaces:**
- Consumes: `ShopJson.ReadDomain/ReadProblem/ToLisp`, `FixtureFunctions.RegisterFor(fixtureName, registry)`.
- Test discovery: `[Theory]` over every `*.problem.json`; the problem file name `<name>.<problem>.problem.json` gives the fixture name; the `.lisp` path is found by searching `tests/fixtures/**/<name>.lisp` (excluding `json/`).

- [ ] **Step 1: failing tests** `JsonMatchesLisp(problemFile)`: for `Which.First` and `Which.All`, plans and costs from (lisp lib, `GetProblem(problemName)`) equal those from (json lib). `JsonHasNoWarnings(domainFile)`. `ToLispPlansTheSame(problemFile)`: `LoadText(ToLisp(domain)+ToLisp(problem))` → same plans. Write the JSON files by hand from each `.lisp` (only constructs JSON expresses; quote `'?x` args become plain `{"var"}` call args).
- [ ] **Step 2–4:** red, write the JSON + test, green.
- [ ] **Step 5: Oracle check** (SBCL installed via `scripts/lisp/setup.sh`): for each fixture, `dotnet run --project src/Shop3.Cli -- to-lisp` is not available until Task 6, so this step moves to Task 6 Step 5.
- [ ] **Step 6:** Commit `test(json): existing Lisp domains rewritten in JSON plan identically`.

### Task 6: CLI

**Files:**
- Modify: `src/Shop3.Cli/Program.cs` (usage text, `plan` accepts `.json`, new `to-lisp`, `validate`)
- Test: `tests/Shop3.Tests/CliTests.cs`

**Interfaces:**
- `shop3 plan FILE...`: `.json` files are read with `ShopJson` (domain doc → `AddDomain(ReadDomain(text, lib.Functions, warnings))`; problem doc → `AddProblem(ReadProblem(text, null, warnings))`, then it is the last problem); warnings to stderr as `plan: warning: <path>: <message>`.
- `shop3 to-lisp FILE.json...` → each `ToLisp` to stdout, newline-separated; exit 1 + `to-lisp: <message>` on error.
- `shop3 validate FILE.json...` → per file lines `FILE: error: <path>: <message>` / `FILE: warning: …`, and `FILE: ok` when no errors; exit 0 iff no errors in any file.

- [ ] **Step 1: failing tests:** `Plan_Json_SameOutputAsLisp` (delivery JSON vs delivery.lisp stdout identical), `Plan_MixedLispDomainJsonProblem`, `ToLisp_PrintsDefdomain`, `Validate_ReportsPathAndExit1`, `Validate_OkExit0`.
- [ ] **Step 2–4:** red, implement, green.
- [ ] **Step 5: Oracle check:** for each `tests/fixtures/json` fixture without C# functions, write `to-lisp` output for domain + one problem into the scratch dir and run `scripts/compare-cli.sh` on it → `MATCH` for every file. (lab-robot needs `can-reach` defun: prepend the defun from `lab-robot.lisp`.) Record the output in the task report.
- [ ] **Step 6:** Commit `feat(cli): plan JSON documents; to-lisp and validate commands`.

### Task 7: Sample and documentation

**Files:**
- Create: `samples/GettingStarted/delivery.domain.json`, `samples/GettingStarted/morning-mail.problem.json` (copies of the Task 5 delivery JSON; csproj copies them to output)
- Modify: `samples/GettingStarted/Program.cs` (run 4: JSON; prints plan and asserts it equals run 1's), `samples/GettingStarted/GettingStarted.csproj`
- Modify: `docs/getting-started/csharp.md` (section "JSON으로 정의하기": load, validate, warnings, to-lisp)
- Create: `docs/json-format.md` (user reference of spec §4/§5: Lisp↔JSON table per construct, examples, validation stages, CLI)
- Modify: `docs/adr/ADR-008-json-domain-language.md` Code references → real paths; spec status line → `승인됨 (2026-12-04), 구현 완료`.

- [ ] **Step 1:** `dotnet run --project samples/GettingStarted` → run 4 prints the same plan as run 1 and exits 0.
- [ ] **Step 2:** every JSON snippet in `docs/json-format.md` and `csharp.md` that is a complete document passes `shop3 validate` (save them to the scratch dir and run).
- [ ] **Step 3:** full `dotnet test --filter "Category!=OracleLarge"` green.
- [ ] **Step 4:** Commit `docs(json): JSON format reference, getting-started section and sample`.
