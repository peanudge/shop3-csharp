using Shop3.Evaluation;
using Shop3.Json;
using Shop3.Syntax;

namespace Shop3.Tests.Json;

/// <summary>The C# cross-check (spec §5.2): errors reject the document, warnings are reported; both carry JSON paths.</summary>
public class CrossCheckTests
{
    static JsonDiagnostic ErrorAt(string json, string path, string named, Model.Domain? domain = null)
    {
        var result = ShopJson.Validate(json, domain: domain);
        Assert.False(result.IsValid, "document should be rejected");
        var error = result.Errors.FirstOrDefault(e => e.Path == path);
        Assert.True(error is not null,
            $"expected an error at '{path}', got:\n{string.Join("\n", result.Errors.Select(e => $"  '{e.Path}': {e.Message}"))}");
        Assert.Contains(named, error!.Message, StringComparison.OrdinalIgnoreCase);
        return error;
    }

    static void Valid(string json, Model.Domain? domain = null)
    {
        var result = ShopJson.Validate(json, domain: domain);
        Assert.True(result.IsValid, string.Join("\n", result.Errors));
    }

    static JsonDiagnostic WarningAt(JsonValidationResult result, string path, string named)
    {
        Assert.True(result.IsValid, string.Join("\n", result.Errors));
        var warning = result.Warnings.FirstOrDefault(w => w.Path == path);
        Assert.True(warning is not null,
            $"expected a warning at '{path}', got:\n{string.Join("\n", result.Warnings.Select(e => $"  '{e.Path}': {e.Message}"))}");
        Assert.Contains(named, warning!.Message, StringComparison.OrdinalIgnoreCase);
        return warning;
    }

    // ---- duplicates ----

    [Fact] public void DuplicateOperator() =>
        ErrorAt("""{"domain": "d", "operators": [{"task": ["!a"]}, {"task": ["!A"]}]}""", "operators[1].task[0]", "!a");

    [Fact] public void DuplicateMethodId() => ErrorAt("""
        {"domain": "d", "methods": [
          {"id": "m1", "task": ["m"], "branches": [{"pre": [], "subtasks": []}]},
          {"id": "m1", "task": ["m"], "branches": [{"pre": [], "subtasks": []}]}]}
        """, "methods[1].id", "m1");

    [Fact] public void DuplicateMethodId_CaseInsensitive() => ErrorAt("""
        {"domain": "d", "methods": [
          {"id": "m1", "task": ["m"], "branches": [{"pre": [], "subtasks": []}]},
          {"id": "M1", "task": ["m"], "branches": [{"pre": [], "subtasks": []}]}]}
        """, "methods[1].id", "m1");

    // ---- functions ----

    [Theory]
    [InlineData("""{"domain": "d", "operators": [{"task": ["!a"], "pre": [{"call": "door-open", "args": []}]}]}""", "operators[0].pre[0].call")]
    [InlineData("""{"domain": "d", "operators": [{"task": ["!a"], "cost": {"call": "door-open", "args": []}}]}""", "operators[0].cost.call")]
    [InlineData("""{"domain": "d", "operators": [{"task": ["!a"], "pre": {"sortBy": {"key": 1, "comparator": "door-open", "cond": []}}}]}""", "operators[0].pre.sortBy.comparator")]
    [InlineData("""{"domain": "d", "operators": [{"task": ["!a", {"var": "x"}]}], "methods": [{"task": ["m"], "branches": [{"subtasks": [["!a", {"call": "door-open", "args": []}]]}]}]}""", "methods[0].branches[0].subtasks[0][1].call")]
    [InlineData("""{"domain": "d", "operators": [{"task": ["!a"], "pre": [{"eval": {"call": "+", "args": [{"call": "door-open", "args": []}]}}]}]}""", "operators[0].pre[0].eval.args[0].call")]
    public void UndeclaredFunction(string json, string path) => ErrorAt(json, path, "door-open");

    [Fact] public void ForbiddenForm_IsNotBuiltin() =>
        ErrorAt("""{"domain": "d", "operators": [{"task": ["!a"], "pre": [{"call": "setf", "args": [1, 2]}]}]}""", "operators[0].pre[0].call", "setf");

    [Fact] public void BuiltinCall_IsFine() => Valid("""
        {"domain": "d", "operators": [{"task": ["!a", {"var": "x"}, {"var": "y"}],
          "pre": [{"call": "eq", "args": [{"var": "x"}, {"var": "y"}]}],
          "cost": {"call": "+", "args": [1, 2]}}]}
        """);

    // The cross-check does not look into {"lisp"} text; the parser stage (which Validate also runs) does.
    [Fact] public void LispText_CallToDeclaredFunction_Valid() => Valid("""
        {"domain": "d", "functions": ["door-open"], "operators": [{"task": ["!a"], "pre": [{"eval": {"lisp": "(door-open 1)"}}]}]}
        """);

    [Fact] public void LispText_CallToUnknownFunction_RejectedByParserStage() =>
        ErrorAt("""{"domain": "d", "operators": [{"task": ["!a"], "pre": [{"eval": {"lisp": "(door-open 1)"}}]}]}""",
            "operators[0]", "door-open");

    const string DeclaredFunctionDomain = """
        {"domain": "d", "functions": ["door-open"],
         "operators": [{"task": ["!a"], "pre": [{"call": "door-open", "args": []}]}]}
        """;

    [Fact] public void DeclaredFunction_IsFine() => Valid(DeclaredFunctionDomain);

    [Fact] public void DeclaredButUnregistered()
    {
        var e = Assert.Throws<JsonFormatException>(() => ShopJson.ReadDomain(DeclaredFunctionDomain, new FunctionRegistry()));
        var error = Assert.Single(e.Errors);
        Assert.Equal("functions[0]", error.Path);
        Assert.Contains("door-open", error.Message, StringComparison.OrdinalIgnoreCase);

        Assert.True(ShopJson.Validate(DeclaredFunctionDomain).IsValid);  // no registry: skipped
        Assert.Contains(ShopJson.Validate(DeclaredFunctionDomain, new FunctionRegistry()).Errors, d => d.Path == "functions[0]");

        var registry = new FunctionRegistry();
        registry.Register("DOOR-OPEN", (LispFunction)(_ => Symbol.T));
        ShopJson.ReadDomain(DeclaredFunctionDomain, registry);
    }

    // ---- task names and arities ----

    [Fact] public void UndefinedSubtask() => ErrorAt("""
        {"domain": "d", "methods": [{"task": ["m"], "branches": [{"subtasks": [["nope"]]}]}]}
        """, "methods[0].branches[0].subtasks[0]", "nope");

    [Fact] public void ArityMismatch() => ErrorAt("""
        {"domain": "d", "operators": [{"task": ["!a", {"var": "x"}]}],
         "methods": [{"task": ["m"], "branches": [{"subtasks": [["m"], ["!a"]]}]}]}
        """, "methods[0].branches[0].subtasks[1]", "!a");

    [Fact] public void Arity_AnyDefinitionMatches() => Valid("""
        {"domain": "d", "operators": [{"task": ["!a", {"var": "x"}]}],
         "methods": [{"task": ["m"], "branches": [{"subtasks": [["m", 1, 2], ["!A", 1]]}]},
                     {"task": ["M", {"var": "x"}, {"var": "y"}], "branches": [{"pre": [["p", {"var": "x"}, {"var": "y"}]], "subtasks": []}]}]}
        """);

    [Theory]
    [InlineData("""[{"ordered": [["!a"], ["nope"]]}]""", "methods[0].branches[0].subtasks[0].ordered[1]")]
    [InlineData("""[["!a"], {"unordered": [["nope"]]}]""", "methods[0].branches[0].subtasks[1].unordered[0]")]
    [InlineData("""[{"immediate": ["nope"]}]""", "methods[0].branches[0].subtasks[0].immediate")]
    public void UndefinedSubtask_InNetworks(string subtasks, string path) => ErrorAt($$"""
        {"domain": "d", "operators": [{"task": ["!a"]}], "methods": [{"task": ["m"], "branches": [{"subtasks": {{subtasks}}}]}]}
        """, path, "nope");

    [Fact] public void LispSubtasks_Skipped() => Valid("""
        {"domain": "d", "methods": [{"task": ["m"], "branches": [{"subtasks": {"lisp": "((nope 1 2))"}}]}]}
        """);

    [Fact] public void ToLisp_RunsCrossCheck() =>
        Assert.Throws<JsonFormatException>(() => ShopJson.ToLisp("""
            {"domain": "d", "methods": [{"task": ["m"], "branches": [{"subtasks": [["nope"]]}]}]}
            """));

    // ---- problem tasks ----

    static Model.Domain Delivery => ShopJson.ReadDomain(SchemaTests.DeliveryDomain);

    [Fact] public void Problem_UndefinedTask_WithDomain()
    {
        const string json = """{"problem": "p", "tasks": [["nope"]]}""";
        ErrorAt(json, "tasks[0]", "nope", Delivery);
        var e = Assert.Throws<JsonFormatException>(() => ShopJson.ReadProblem(json, Delivery));
        Assert.Equal("tasks[0]", Assert.Single(e.Errors).Path);
    }

    [Fact] public void Problem_ArityMismatch_WithDomain() =>
        ErrorAt("""{"problem": "p", "tasks": [{"ordered": [["deliver", "letter"]]}]}""", "tasks[0].ordered[0]", "deliver", Delivery);

    [Fact] public void Problem_DefinedTasks_WithDomain() =>
        Valid("""{"problem": "p", "tasks": [["deliver-all"], ["DELIVER", "letter", "lab"], ["!move", "r1", "hall", "lab"]]}""", Delivery);

    [Fact] public void Problem_UndefinedTask_WithoutDomain()
    {
        Valid("""{"problem": "p", "tasks": [["nope"]]}""");
        ShopJson.ReadProblem("""{"problem": "p", "tasks": [["nope"]]}""");
    }

    // ---- warnings ----

    [Fact] public void SingletonVariable() => WarningAt(
        ShopJson.Validate("""{"domain": "d", "operators": [{"task": ["!a"], "pre": [["p", {"var": "x"}]]}]}"""),
        "operators[0].pre[0][1]", "x");

    [Fact] public void Variable_CaseInsensitive_NoWarning() => Assert.Empty(ShopJson.Validate(
        """{"domain": "d", "operators": [{"task": ["!a", {"var": "x"}], "pre": [["p", {"var": "X"}]]}]}""").Warnings);

    [Fact] public void UnderscoreVariable_NoWarning() => Assert.Empty(ShopJson.Validate(
        """{"domain": "d", "operators": [{"task": ["!a"], "pre": [["p", {"var": "_"}, {"var": "_x"}]]}]}""").Warnings);

    [Fact] public void Variable_UsedInLispText_NoWarning() => Assert.Empty(ShopJson.Validate("""
        {"domain": "d5", "operators": [{"task": ["!go", {"var": "r"}], "pre": [["speed", {"var": "r"}, {"var": "s"}]],
                                         "cost": {"lisp": "(if (> ?S 3) 1 2)"}}]}
        """).Warnings);

    [Fact] public void Variable_LispTextWithLongerName_StillWarns() => WarningAt(
        ShopJson.Validate("""
            {"domain": "d", "operators": [{"task": ["!go", {"var": "r"}], "pre": [["speed", {"var": "r"}, {"var": "s"}]],
                                             "cost": {"lisp": "(if (> ?s-max 3) 1 2)"}}]}
            """),
        "operators[0].pre[0][2]", "s");

    [Fact] public void SingletonVariable_MethodBranchWithHead()
    {
        // ?a is a head variable that branch 1 ignores (a base case): no warning; ?b occurs once in branch 1 only.
        var result = ShopJson.Validate("""
            {"domain": "d", "methods": [{"task": ["m", {"var": "a"}], "branches": [
              {"pre": [["p", {"var": "a"}]]},
              {"pre": [["q", {"var": "b"}]]}]}]}
            """);
        WarningAt(result, "methods[0].branches[1].pre[0][1]", "b");
        Assert.Single(result.Warnings);
    }

    [Fact] public void HeadVariableUnusedInAnyBranch_NoWarning() => Assert.Empty(ShopJson.Validate("""
        {"domain": "d",
         "methods": [{"task": ["m", {"var": "a"}], "branches": [{"pre": [], "subtasks": []}]}],
         "axioms": [{"head": ["near", {"var": "x"}, {"var": "y"}], "branches": [{"body": [["p", {"var": "x"}]]}, {"body": []}]}]}
        """).Warnings);

    [Fact] public void OperatorHeadVariableUnused_StillWarns() => WarningAt(
        ShopJson.Validate("""{"domain": "d", "operators": [{"task": ["!a", {"var": "x"}]}]}"""),
        "operators[0].task[1]", "x");

    [Fact] public void SingletonVariable_AxiomBranchWithHead()
    {
        var result = ShopJson.Validate("""
            {"domain": "d", "axioms": [{"head": ["near", {"var": "a"}], "branches": [{"body": [["p", {"var": "a"}, {"var": "z"}]]}, {"body": []}]}]}
            """);
        WarningAt(result, "axioms[0].branches[0].body[0][2]", "z");
        Assert.Single(result.Warnings);
    }

    [Fact] public void HeadConstant()
    {
        var result = ShopJson.Validate("""
            {"domain": "d", "methods": [{"task": ["m", {"const": "hall"}], "branches": [{"pre": [], "subtasks": []}]}]}
            """);
        WarningAt(result, "methods[0].task[1]", "m");
    }

    [Fact] public void HeadListPatternWithVariables_NoWarning() => Assert.Empty(ShopJson.Validate("""
        {"domain": "d", "methods": [{"task": ["m", [{"var": "a"}, {"var": "b"}]],
          "branches": [{"pre": [["p", {"var": "a"}, {"var": "b"}]], "subtasks": []}]}]}
        """).Warnings);

    [Fact] public void HeadVariableFreeList_Warns() => WarningAt(ShopJson.Validate("""
        {"domain": "d", "methods": [{"task": ["m", [1, 2]], "branches": [{"pre": [], "subtasks": []}]}]}
        """), "methods[0].task[1]", "m");

    [Fact] public void HeadConstant_OperatorAndAxiom()
    {
        var result = ShopJson.Validate("""
            {"domain": "d", "operators": [{"task": ["!a", 3]}], "axioms": [{"head": ["p", {"const": "k"}], "branches": [{"body": []}]}]}
            """);
        WarningAt(result, "operators[0].task[1]", "!a");
        WarningAt(result, "axioms[0].head[1]", "p");
    }

    [Fact] public void Delivery_NoWarnings()
    {
        var result = ShopJson.Validate(SchemaTests.DeliveryDomain);
        Assert.True(result.IsValid, string.Join("\n", result.Errors));
        Assert.Empty(result.Warnings);
        var warnings = new List<JsonDiagnostic>();
        ShopJson.ReadDomain(SchemaTests.DeliveryDomain, warnings: warnings);
        Assert.Empty(warnings);
    }

    // ---- API behaviour ----

    public static TheoryData<string, bool> BadDocuments => new()
    {
        { """{"domain": "d", """, false },                                                                       // syntax
        { """{"domain": "d", "operators": [{"task": ["!a", "bare"]}]}""", false },                             // schema
        { """{"domain": "d", "operators": [{"task": ["!a"]}, {"task": ["!a"]}]}""", false },                   // cross-check
        { """{"problem": "p", "tasks": [["nope"]]}""", true },                                                  // problem, with domain
        { """{"domain": "d", "operators": [{"task": ["!a"], "pre": [{"lisp": "(("}]}]}""", false },            // conversion
    };

    [Theory, MemberData(nameof(BadDocuments))]
    public void Validate_NeverThrows(string json, bool withDomain)
    {
        var result = ShopJson.Validate(json, domain: withDomain ? Delivery : null);
        Assert.False(result.IsValid);
        Assert.NotEmpty(result.Errors);
    }

    [Fact] public void Validate_SchemaErrors_StopBeforeCrossCheck()
    {
        var result = ShopJson.Validate("""
            {"domain": "d", "operators": [{"task": ["!a", "bare"]}, {"task": ["!a"], "pre": [["p", {"var": "x"}]]}]}
            """);
        Assert.DoesNotContain(result.Errors, e => e.Path == "operators[1].task[0]");
        Assert.Empty(result.Warnings);
    }

    [Fact] public void ReadDomain_Throws_AllErrors()
    {
        var e = Assert.Throws<JsonFormatException>(() => ShopJson.ReadDomain("""
            {"domain": "d", "operators": [{"task": ["!a"], "pre": [{"call": "nofn", "args": []}]}, {"task": ["!a"]}]}
            """));
        Assert.Equal(2, e.Errors.Count);
    }

    [Fact] public void ReadDomain_WarningsCollected()
    {
        var warnings = new List<JsonDiagnostic>();
        ShopJson.ReadDomain("""{"domain": "d", "operators": [{"task": ["!a"], "pre": [["p", {"var": "x"}]]}]}""", warnings: warnings);
        Assert.Equal("operators[0].pre[0][1]", Assert.Single(warnings).Path);
    }

    [Fact] public void ReadProblem_WarningsListUntouchedWhenClean()
    {
        var warnings = new List<JsonDiagnostic>();
        ShopJson.ReadProblem(SchemaTests.DeliveryProblem, Delivery, warnings);
        Assert.Empty(warnings);
    }
}
