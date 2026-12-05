using System.Text.Json.Nodes;
using Shop3.Json;

namespace Shop3.Tests.Json;

/// <summary>
/// Stage 1 of JSON validation (spec §5.1): the embedded JSON Schemas reject malformed documents with the JSON path
/// of the culprit (<c>operators[0].task[1]</c>), and <see cref="ShopJson.Validate"/> reports instead of throwing.
/// </summary>
public class SchemaTests
{
    // The getting-started delivery example (docs/getting-started/delivery.lisp) in the JSON domain language (§4.7).
    internal const string DeliveryDomain = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "domain": "delivery",
          "operators": [
            { "task": ["!move", {"var": "robot"}, {"var": "from"}, {"var": "to"}],
              "pre": [["at", {"var": "robot"}, {"var": "from"}], ["connected", {"var": "from"}, {"var": "to"}]],
              "delete": [["at", {"var": "robot"}, {"var": "from"}]],
              "add": [["at", {"var": "robot"}, {"var": "to"}]] },
            { "task": ["!pick-up", {"var": "robot"}, {"var": "pkg"}, {"var": "room"}],
              "pre": [["at", {"var": "robot"}, {"var": "room"}], ["at", {"var": "pkg"}, {"var": "room"}], ["hand-empty", {"var": "robot"}]],
              "delete": [["at", {"var": "pkg"}, {"var": "room"}], ["hand-empty", {"var": "robot"}]],
              "add": [["holding", {"var": "robot"}, {"var": "pkg"}]] },
            { "task": ["!drop", {"var": "robot"}, {"var": "pkg"}, {"var": "room"}],
              "pre": [["at", {"var": "robot"}, {"var": "room"}], ["holding", {"var": "robot"}, {"var": "pkg"}]],
              "delete": [["holding", {"var": "robot"}, {"var": "pkg"}]],
              "add": [["at", {"var": "pkg"}, {"var": "room"}], ["hand-empty", {"var": "robot"}]] }
          ],
          "methods": [
            { "task": ["go-to", {"var": "robot"}, {"var": "to"}],
              "branches": [
                { "name": "already-there", "pre": [["at", {"var": "robot"}, {"var": "to"}]], "subtasks": [] },
                { "name": "one-step", "pre": [["at", {"var": "robot"}, {"var": "from"}], ["connected", {"var": "from"}, {"var": "to"}]],
                  "subtasks": [["!move", {"var": "robot"}, {"var": "from"}, {"var": "to"}]] },
                { "name": "via-hall",
                  "pre": [["at", {"var": "robot"}, {"var": "from"}], ["connected", {"var": "from"}, {"const": "hall"}], ["connected", {"const": "hall"}, {"var": "to"}]],
                  "subtasks": [["!move", {"var": "robot"}, {"var": "from"}, {"const": "hall"}], ["!move", {"var": "robot"}, {"const": "hall"}, {"var": "to"}]] }
              ] },
            { "task": ["deliver", {"var": "pkg"}, {"var": "to"}],
              "branches": [
                { "pre": [["at", {"var": "pkg"}, {"var": "from"}], ["robot", {"var": "robot"}]],
                  "subtasks": [["go-to", {"var": "robot"}, {"var": "from"}], ["!pick-up", {"var": "robot"}, {"var": "pkg"}, {"var": "from"}],
                               ["go-to", {"var": "robot"}, {"var": "to"}], ["!drop", {"var": "robot"}, {"var": "pkg"}, {"var": "to"}]] }
              ] },
            { "task": ["deliver-all"],
              "branches": [
                { "name": "next", "pre": [["destination", {"var": "pkg"}, {"var": "to"}], {"not": ["at", {"var": "pkg"}, {"var": "to"}]}],
                  "subtasks": [["deliver", {"var": "pkg"}, {"var": "to"}], ["deliver-all"]] },
                { "name": "done" }
              ] }
          ]
        }
        """;

    internal const string DeliveryProblem = """
        {
          "problem": "morning-mail",
          "domain": "delivery",
          "facts": [["robot", "r1"], ["at", "r1", "hall"], ["hand-empty", "r1"],
                    ["connected", "hall", "office"], ["connected", "office", "hall"],
                    ["connected", "hall", "lab"], ["connected", "lab", "hall"],
                    ["connected", "hall", "kitchen"], ["connected", "kitchen", "hall"],
                    ["at", "letter", "office"], ["destination", "letter", "lab"],
                    ["at", "parcel", "kitchen"], ["destination", "parcel", "office"]],
          "tasks": [["deliver-all"]]
        }
        """;

    static string Op(string task, string rest = "") => $$"""{"domain": "d", "operators": [{"task": {{task}}{{rest}}}]}""";

    static string MethodPre(string pre) =>
        $$"""{"domain": "d", "methods": [{"task": ["m"], "branches": [{"pre": {{pre}}, "subtasks": []}]}]}""";

    static JsonValidationResult AssertRejectedAt(string json, string path)
    {
        var result = ShopJson.Validate(json);
        Assert.False(result.IsValid, "document should be rejected");
        Assert.True(result.Errors.Any(e => e.Path == path),
            $"expected an error at '{path}', got:\n{string.Join("\n", result.Errors.Select(e => $"  '{e.Path}': {e.Message}"))}");
        return result;
    }

    static void AssertRejectedUnder(string json, string pathPrefix)
    {
        var result = ShopJson.Validate(json);
        Assert.False(result.IsValid, "document should be rejected");
        Assert.True(result.Errors.Any(e => e.Path.StartsWith(pathPrefix, StringComparison.Ordinal)),
            $"expected an error under '{pathPrefix}', got:\n{string.Join("\n", result.Errors.Select(e => $"  '{e.Path}': {e.Message}"))}");
    }

    static void AssertValid(string json)
    {
        var result = ShopJson.Validate(json);
        Assert.True(result.IsValid, "expected valid, got:\n" + string.Join("\n", result.Errors.Select(e => $"  '{e.Path}': {e.Message}")));
    }

    // ---- examples are accepted ----

    [Fact] public void Schema_AcceptsDeliveryDomain() => AssertValid(DeliveryDomain);

    [Fact] public void Schema_AcceptsDeliveryProblem() => AssertValid(DeliveryProblem);

    [Fact] public void Schema_AcceptsEveryConstruct() => AssertValid("""
        {
          "domain": "all",
          "options": {":unique-method-names": {"const": "t"}},
          "functions": ["door-open", "my-less"],
          "operators": [
            { "task": ["!a", {"var": "x"}, {"var": "_"}],
              "pre": {"sortBy": {"key": {"var": "d"}, "order": "desc", "cond": [["dist", {"var": "x"}, {"var": "d"}]]}},
              "delete": {"var": "g"},
              "add": [["p", {"var": "x"}, 3, -2, 1.5, 1e3, {"str": "Hi"}, [], [{"const": ":k"}, [{"var": "x"}]]],
                      {"protect": ["p", {"var": "x"}]},
                      {"forall": {"vars": [{"var": "y"}], "bounds": [["q", {"var": "y"}]], "effects": [["r", {"var": "y"}]]}},
                      {"lisp": "(s ?x)"}],
              "cost": {"call": "+", "args": [1, {"call": "door-open", "args": [{"var": "x"}]}, {"lisp": "1.5d0"}]} },
            { "task": ["!b"], "pre": {"sortBy": {"key": {"var": "d"}, "comparator": "my-less", "cond": []}} }
          ],
          "methods": [
            { "id": "m-1", "task": ["m", {"var": "x"}],
              "branches": [
                { "name": "b1",
                  "pre": [{"and": [["p", {"var": "x"}]]}, {"or": [["p", {"var": "x"}], ["q", {"var": "x"}]]},
                          {"not": ["p", {"var": "x"}]}, {"imply": [["p", {"var": "x"}], ["q", {"var": "x"}]]},
                          {"forall": {"vars": [{"var": "y"}], "bounds": [["q", {"var": "y"}]], "cond": [["r", {"var": "y"}]]}},
                          {"exists": {"vars": [{"var": "y"}], "bounds": [], "cond": [["r", {"var": "y"}]]}},
                          {"setOf": {"term": {"var": "y"}, "cond": {"and": [["r", {"var": "y"}]]}, "result": {"var": "ys"}}},
                          {"bagOf": {"term": [{"var": "y"}, 1], "cond": ["r", {"var": "y"}], "result": {"var": "yb"}}},
                          {"assign": {"var": {"var": "v"}, "value": {"call": "max", "args": [1, 2]}}},
                          {"assignEach": {"var": {"var": "w"}, "value": [1, 2, 3]}},
                          {"call": "door-open", "args": [{"var": "x"}]},
                          {"eval": {"call": "not", "args": [{"call": "eq", "args": [{"var": "x"}, {"var": "v"}]}]}},
                          {"enforce": {"cond": ["p", {"var": "x"}], "error": [{"str": "no ~a"}, {"var": "x"}]}},
                          {"lisp": "(p ?x)"}],
                  "subtasks": [["!a", {"var": "x"}, {"call": "list", "args": [1]}],
                               {"ordered": [["!b"], {"unordered": [["!b"], ["!b"]]}]},
                              {"immediate": ["!b"]}] },
                { "pre": {"first": [["p", {"var": "x"}]]}, "subtasks": {"lisp": "`(,@?tasks)"} },
                { "pre": {"random": []} },
                { "pre": {"external": [["p", {"var": "x"}]]} }
              ] }
          ],
          "axioms": [
            { "head": ["near", {"var": "a"}, {"var": "b"}],
              "branches": [{ "name": "direct", "body": [["adj", {"var": "a"}, {"var": "b"}]] }, { "body": {"first": []} }] }
          ]
        }
        """);

    [Fact] public void Schema_AllowsDollarSchema() =>
        AssertValid("""{"$schema": "https://json-schema.org/draft/2020-12/schema", "domain": "d"}""");

    // ---- domain values (§4.1) ----

    [Fact] public void Schema_RejectsBareStringInDomainTerm() =>
        AssertRejectedAt(Op("""["!move", "r"]"""), "operators[0].task[1]");

    [Fact] public void Schema_RejectsQuestionMarkVar() =>
        AssertRejectedAt(Op("""["!move", {"var": "?r"}]"""), "operators[0].task[1]");

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("null")]
    public void Schema_RejectsTrueFalseNull(string literal) =>
        AssertRejectedAt(Op($$"""["!move", {"var": "r"}]""", $$""", "add": [["p", {{literal}}]]"""), "operators[0].add[0][1]");

    [Fact] public void Schema_RejectsBadCharInConst() =>
        AssertRejectedAt(Op("""["!move", {"const": "a b"}]"""), "operators[0].task[1]");

    // A ':' inside a name reads as a package prefix in Lisp text (zone:r1 is symbol R1 of package ZONE), so the JSON
    // and ToLisp readings would differ: only a leading ':' (a keyword, where allowed) is accepted.
    [Fact] public void Schema_RejectsColonInsideVar() =>
        AssertRejectedAt(Op("""["!move", {"var": "r:id"}]"""), "operators[0].task[1]");

    [Fact] public void Schema_RejectsLeadingColonInVar() =>
        AssertRejectedAt(Op("""["!move", {"var": ":r"}]"""), "operators[0].task[1]");

    [Fact] public void Schema_RejectsColonInsideConst() =>
        AssertRejectedAt(Op("""["!move", {"const": "zone:r1"}]"""), "operators[0].task[1]");

    [Fact] public void Schema_RejectsColonInsidePredicate() =>
        AssertRejectedAt(Op("""["!move"]""", """, "add": [["zone:at", 1]]"""), "operators[0].add[0][0]");

    [Theory]
    [InlineData("""{"domain": "a:b"}""", "domain")]
    [InlineData("""{"domain": "d", "functions": ["my:f"]}""", "functions[0]")]
    [InlineData("""{"domain": "d", "operators": [{"task": ["!a:b"]}]}""", "operators[0].task[0]")]
    [InlineData("""{"domain": "d", "options": {":a:b": 1}}""", "options")]
    [InlineData("""{"domain": "d", "methods": [{"id": "m:1", "task": ["m"], "branches": [{}]}]}""", "methods[0].id")]
    [InlineData("""{"domain": "d", "methods": [{"task": ["m:x"], "branches": [{"name": "b"}]}]}""", "methods[0].task[0]")]
    [InlineData("""{"domain": "d", "methods": [{"task": ["m"], "branches": [{"name": "b:1"}]}]}""", "methods[0].branches[0].name")]
    public void Schema_RejectsColonInsideNames(string json, string path) => AssertRejectedUnder(json, path);

    [Fact] public void Schema_AcceptsLeadingColonKeywords() =>
        AssertValid("""{"domain": "d", "options": {":unique-method-names": {"const": "t"}}, "operators": [{"task": ["!a", {"const": ":k"}]}]}""");

    [Fact] public void Schema_Problem_RejectsColonInsideFact() =>
        AssertRejectedAt("""{"problem": "p", "facts": [["robot", "zone:r1"]]}""", "facts[0][1]");

    [Fact] public void Schema_Problem_RejectsColonInsideConstAndTask() =>
        AssertRejectedUnder("""{"problem": "p", "facts": [["robot", {"const": "zone:r1"}]], "tasks": [["a:b"]]}""", "facts[0][1]");

    [Fact] public void Schema_Problem_AcceptsKeywordConstant() =>
        AssertValid("""{"problem": "p", "facts": [["mode", ":fast"], ["mode", {"const": ":slow"}]]}""");

    [Fact] public void Schema_RejectsTwoKeysInValueObject() =>
        AssertRejectedAt(Op("""["!move", {"var": "a", "const": "b"}]"""), "operators[0].task[1]");

    [Fact] public void Schema_RejectsIntegerOutOfLongRange() =>
        AssertRejectedAt(Op("""["!move", 9223372036854775808]"""), "operators[0].task[1]");

    [Fact] public void Schema_RejectsIntegerOutOfLongRange_Negative() =>
        AssertRejectedAt(Op("""["!move", [1, -9223372036854775809]]"""), "operators[0].task[1][1]");

    [Fact] public void Schema_AcceptsHugeDecimalWithExponent() =>
        Assert.Empty(SchemaValidator.Check(JsonDoc.Parse(Op("""["!move", 1e30, 1.5E40, 12345678901234567890.0]""")), isProblem: false));  // schema stage only: 1.5E40 overflows single-float at conversion

    [Fact] public void Schema_Problem_RejectsIntegerOutOfLongRange() =>
        AssertRejectedAt("""{"problem": "p", "facts": [["n", 99999999999999999999]]}""", "facts[0][1]");

    [Fact] public void Schema_OperatorNameRejectsTrailingNewline() => AssertRejectedAt(Op("[\"!a\\n\"]"), "operators[0].task[0]");

    [Fact] public void Schema_Problem_FactRejectsTrailingNewline() =>
        AssertRejectedAt("{\"problem\": \"p\", \"facts\": [[\"a\\n\"]]}", "facts[0][0]");

    [Fact] public void Validate_DuplicateKey_ReportsInsteadOfThrowing()
    {
        var result = AssertRejectedAt("""{"domain": "d", "domain": "e"}""", "");
        Assert.Contains(result.Errors, e => e.Message.Contains("'domain'"));
    }

    [Fact] public void Validate_NestedDuplicateKey_ReportsObjectPath()
    {
        var result = AssertRejectedAt("""{"domain": "d", "operators": [{"task": ["!a"], "pre": [], "pre": []}]}""", "operators[0]");
        Assert.Contains(result.Errors, e => e.Message.Contains("'pre'"));
    }

    [Fact] public void Schema_AcceptsLongExtremes() =>
        AssertValid(Op("""["!move", 9223372036854775807, -9223372036854775808]"""));

    // ---- objects ----

    [Fact] public void Schema_RejectsUnknownKey()
    {
        var result = AssertRejectedAt("""{"domain": "d", "operators": [{"task": ["!a"], "precondition": []}]}""", "operators[0]");
        Assert.Contains(result.Errors, e => e.Message.Contains("precondition"));
    }

    [Fact] public void Schema_RejectsUnknownRootKey() => AssertRejectedAt("""{"domain": "d", "operator": []}""", "");

    [Fact] public void Schema_RequiresDomainName() => AssertRejectedAt("""{"operators": []}""", "");

    [Fact] public void Schema_RejectsQueryOutsidePre() =>
        AssertRejectedUnder(MethodPre("""[{"not": {"first": [["p"]]}}]"""), "methods[0].branches[0].pre[0]");

    [Fact] public void Schema_RejectsQueryAsConditionInList() =>
        AssertRejectedUnder(MethodPre("""[{"first": [["p"]]}]"""), "methods[0].branches[0].pre[0]");

    [Fact] public void Schema_RejectsImplyWithThree() =>
        AssertRejectedAt(MethodPre("""[{"imply": [["a"], ["b"], ["c"]]}]"""), "methods[0].branches[0].pre[0].imply");

    [Fact] public void Schema_RejectsTwoKeyCondition() =>
        AssertRejectedAt(MethodPre("""[{"and": [], "or": []}]"""), "methods[0].branches[0].pre[0]");

    [Fact] public void Schema_RejectsEmptyBranches() =>
        AssertRejectedAt("""{"domain": "d", "methods": [{"task": ["m"], "branches": []}]}""", "methods[0].branches");

    [Fact] public void Schema_RejectsOrderWithComparator() =>
        AssertRejectedAt(MethodPre("""{"sortBy": {"key": {"var": "k"}, "order": "asc", "comparator": "lt", "cond": []}}"""),
            "methods[0].branches[0].pre.sortBy");

    [Fact] public void Schema_RejectsCallArgsWithoutCall() =>
        AssertRejectedAt(MethodPre("""[{"args": []}]"""), "methods[0].branches[0].pre[0]");

    [Fact] public void Schema_RejectsCallInHead() =>
        AssertRejectedAt(Op("""["!a", {"call": "f", "args": []}]"""), "operators[0].task[1]");

    [Fact] public void Schema_RejectsQuestionMarkInEffectListVar() =>
        AssertRejectedAt(Op("""["!a"]""", """, "add": {"var": "?g"}"""), "operators[0].add");

    // ---- names (§5.1) ----

    [Fact] public void Schema_OperatorNameNeedsBang() => AssertRejectedAt(Op("""["move"]"""), "operators[0].task[0]");

    [Fact] public void Schema_MethodNameRejectsBang() =>
        AssertRejectedAt("""{"domain": "d", "methods": [{"task": ["!m"], "branches": [{}]}]}""", "methods[0].task[0]");

    [Fact] public void Schema_AxiomHeadRejectsKeyword() =>
        AssertRejectedAt("""{"domain": "d", "axioms": [{"head": [":p"], "branches": [{}]}]}""", "axioms[0].head[0]");

    [Fact] public void Schema_OptionKeyNeedsColon() =>
        AssertRejectedAt("""{"domain": "d", "options": {"unique-method-names": {"const": "t"}}}""", "options");

    [Fact] public void Schema_PredicateNameRejectsParen() =>
        AssertRejectedAt(MethodPre("""[["p(x)"]]"""), "methods[0].branches[0].pre[0][0]");

    // ---- problem documents (§4.8) ----

    [Fact] public void Schema_Problem_AcceptsBareStringsAndConst() =>
        AssertValid("""{"problem": "p", "facts": [["at", "r1", {"const": "hall"}, 3, ["a", "b"]]], "tasks": [{"ordered": [["go", "r1"]]}]}""");

    [Fact] public void Schema_Problem_RejectsVar() =>
        AssertRejectedAt("""{"problem": "p", "facts": [["at", {"var": "x"}]]}""", "facts[0][1]");

    [Fact] public void Schema_Problem_RejectsCallInTask() =>
        AssertRejectedAt("""{"problem": "p", "tasks": [["go", {"call": "f", "args": []}]]}""", "tasks[0][1]");

    [Fact] public void Schema_Problem_RejectsUnknownKey() => AssertRejectedAt("""{"problem": "p", "fact": []}""", "");

    // ---- syntax errors and robustness ----

    [Fact] public void Schema_SyntaxError_ReportsLineAndColumn()
    {
        var result = ShopJson.Validate("{\"domain\": \"d\",}");
        var error = Assert.Single(result.Errors);
        Assert.Contains("line 1", error.Message);
        Assert.Contains("column", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"domain\": ")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    public void Validate_BadDocument_ReportsInsteadOfThrowing(string json) => Assert.False(ShopJson.Validate(json).IsValid);

    [Fact] public void JsonDoc_Parse_SyntaxError_ThrowsJsonFormatException()
    {
        var ex = Assert.Throws<JsonFormatException>(() => JsonDoc.Parse("{\n  \"domain\": \"d\",\n}"));
        Assert.Contains("line 3", ex.Message);
        Assert.IsAssignableFrom<Shop3Exception>(ex);
        Assert.Single(ex.Errors);
    }

    [Fact] public void JsonFormatException_Message_HasOneLinePerError()
    {
        var ex = new JsonFormatException([new("a[0]", "first"), new("b", "second")]);
        Assert.Equal("a[0]: first" + Environment.NewLine + "b: second", ex.Message);
    }

    [Fact] public void JsonDoc_IsProblem_ByProblemKey()
    {
        Assert.True(JsonDoc.IsProblem(JsonDoc.Parse(DeliveryProblem)));
        Assert.False(JsonDoc.IsProblem(JsonDoc.Parse(DeliveryDomain)));
    }

    [Fact] public void SchemaValidator_Check_ReportsJsonPaths()
    {
        var errors = SchemaValidator.Check(JsonDoc.Parse(Op("""["!a", "x"]""")), isProblem: false);
        Assert.Contains(errors, e => e.Path == "operators[0].task[1]");
    }

    [Fact] public void Schemas_AreExposed()
    {
        foreach (var schema in new[] { ShopJson.DomainSchema, ShopJson.ProblemSchema })
        {
            Assert.NotNull(JsonNode.Parse(schema));
            Assert.Contains("\"$schema\": \"https://json-schema.org/draft/2020-12/schema\"", schema);
        }
    }

    // ---- names the Lisp reader would read as numbers (ToLisp would print a number, not the symbol) ----

    public static TheoryData<string> NumberLikeNames => ["123", "-2", "+7", "2.", "1.5", ".5", "1e3", "1.5D0", "1/2", ".", "..."];

    [Theory, MemberData(nameof(NumberLikeNames))]
    public void Schema_RejectsNumberLikeConst(string name) =>
        AssertRejectedAt(Op($$"""["!move", {"const": "{{name}}"}]"""), "operators[0].task[1]");

    [Theory, MemberData(nameof(NumberLikeNames))]
    public void Schema_RejectsNumberLikePredicate(string name) =>
        AssertRejectedAt(Op("""["!move"]""", $$""", "add": [["{{name}}"]]"""), "operators[0].add[0][0]");

    [Theory, MemberData(nameof(NumberLikeNames))]
    public void Schema_RejectsNumberLikeProblemConstant(string name)
    {
        AssertRejectedAt($$"""{"problem": "p", "facts": [["at", "{{name}}"]]}""", "facts[0][1]");
        AssertRejectedAt($$"""{"problem": "p", "facts": [["at", {"const": "{{name}}"}]]}""", "facts[0][1]");
    }

    [Theory, MemberData(nameof(NumberLikeNames))]
    public void Schema_RejectsNumberLikeTaskAndDomainNames(string name)
    {
        AssertRejectedAt($$"""{"domain": "{{name}}"}""", "domain");
        AssertRejectedAt($$"""{"problem": "p", "tasks": [["{{name}}"]]}""", "tasks[0][0]");
        AssertRejectedAt($$"""{"domain": "d", "methods": [{"task": ["{{name}}"], "branches": [{}]}]}""", "methods[0].task[0]");
        AssertRejectedAt($$"""{"domain": "d", "methods": [{"id": "{{name}}", "task": ["m"], "branches": [{}]}]}""", "methods[0].id");
    }

    [Theory]
    [InlineData("1+")]
    [InlineData("-")]
    [InlineData("+")]
    [InlineData("1a")]
    [InlineData("a.b")]
    [InlineData("1-2")]
    [InlineData("e5")]
    public void Schema_AcceptsSymbolNamesThatAreNotNumbers(string name)
    {
        AssertValid(Op($$"""["!move", {"const": "{{name}}"}]""", $$""", "add": [["{{name}}"]]"""));
        AssertValid($$"""{"problem": "p", "facts": [["at", "{{name}}"]]}""");
    }
}
