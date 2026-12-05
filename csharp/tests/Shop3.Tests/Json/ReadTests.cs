using Shop3.Evaluation;
using Shop3.Json;
using Shop3.Model;
using Shop3.Parsing;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Tests.Json;

/// <summary>ShopJson.ReadDomain / ReadProblem (spec §5.3, §6): validate, convert, parse; errors carry JSON paths.</summary>
public class ReadTests
{
    static string RepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, relative))) dir = dir.Parent;
        return dir is null ? throw new FileNotFoundException(relative) : Path.Combine(dir.FullName, relative);
    }

    static List<string> Printed(PlanResult r) =>
        r.Plans.Select(p => SExprPrinter.Prin1(Lisp.List([.. p.Steps.Select(s => s.Action)])) + " @ " + SExprPrinter.Prin1(p.Cost)).ToList();

    [Fact] public void ReadDomain_Delivery_PlansLikeLisp()
    {
        var lisp = new Shop3Library();
        lisp.LoadFile(RepoFile("../docs/getting-started/delivery.lisp"));
        var expected = lisp.FindPlans(lisp.LastProblem!, new PlanOptions { Which = Which.All });

        var json = new Shop3Library();
        json.AddDomain(ShopJson.ReadDomain(SchemaTests.DeliveryDomain));
        var problem = ShopJson.ReadProblem(SchemaTests.DeliveryProblem);
        json.AddProblem(problem);
        var actual = json.FindPlans(problem, new PlanOptions { Which = Which.All });

        Assert.NotEmpty(expected.Plans);
        Assert.Equal(Printed(expected), Printed(actual));
    }

    [Fact] public void ReadDomain_SchemaError_ThrowsWithPath()
    {
        var e = Assert.Throws<JsonFormatException>(() =>
            ShopJson.ReadDomain("""{"domain": "d", "operators": [{"task": ["!a", "bare"]}]}"""));
        Assert.Equal("operators[0].task[1]", e.Errors[0].Path);
    }

    [Fact] public void ReadDomain_ParserError_HasItemPath()
    {
        var e = Assert.Throws<UnsupportedLispException>(() => ShopJson.ReadDomain("""
            {"domain": "d", "axioms": [{"head": ["p"], "branches": [{"body": [{"eval": {"lisp": "(let ((x 1)) x)"}}]}]}]}
            """));
        Assert.StartsWith("axioms[0]: ", e.Message);
    }

    [Fact] public void ReadDomain_ParserError_MapsOperatorsAndMethodsByCount()
    {
        var e = Assert.Throws<UnsupportedLispException>(() => ShopJson.ReadDomain("""
            {"domain": "d",
             "operators": [{"task": ["!a"]}],
             "methods": [{"task": ["m"], "branches": [{"pre": [], "subtasks": []}]},
                         {"task": ["n"], "branches": [{"pre": [{"eval": {"lisp": "(let ((x 1)) x)"}}], "subtasks": []}]}]}
            """));
        Assert.StartsWith("methods[1]: ", e.Message);
    }

    const string FunctionDomain = """
        {"domain": "d", "functions": ["door-open"],
         "operators": [{"task": ["!enter", {"var": "r"}], "add": [["in", {"var": "r"}]]}],
         "methods": [{"task": ["visit"], "branches": [
            {"pre": [["room", {"var": "r"}], {"call": "door-open", "args": [{"var": "r"}]}],
             "subtasks": [["!enter", {"var": "r"}]]}]}]}
        """;

    const string FunctionProblem = """
        {"problem": "p", "domain": "d", "facts": [["room", "closed"], ["room", "open"]], "tasks": [["visit"]]}
        """;

    [Fact] public void ReadDomain_CallsRegisteredFunction()
    {
        var lib = new Shop3Library();
        lib.Functions.Register("door-open", (LispFunction)(args => args[0] is Symbol { Name: "OPEN" } ? Symbol.T : Symbol.Nil));
        lib.AddDomain(ShopJson.ReadDomain(FunctionDomain, lib.Functions));
        var result = lib.FindPlans(ShopJson.ReadProblem(FunctionProblem));
        Assert.Equal("((!ENTER OPEN))", SExprPrinter.Prin1(Lisp.List([.. result.Plans.Single().Steps.Select(s => s.Action)])));
    }

    [Fact] public void ReadProblem_DomainOmitted_UsesLastDomain()
    {
        var problem = ShopJson.ReadProblem("""{"problem": "p", "facts": [["room", "a"]], "tasks": [["visit"]]}""");
        Assert.Equal("", problem.DomainName);
        var lib = new Shop3Library();
        lib.Functions.Register("door-open", (LispFunction)(_ => Symbol.T));
        lib.AddDomain(ShopJson.ReadDomain(FunctionDomain, lib.Functions));
        lib.AddProblem(problem);
        Assert.Single(lib.FindPlans(problem).Plans);
    }

    [Fact] public void ReadDomain_GivenProblemDocument_Throws()
    {
        var e = Assert.Throws<JsonFormatException>(() => ShopJson.ReadDomain(SchemaTests.DeliveryProblem));
        Assert.Equal("", e.Errors[0].Path);
    }

    [Fact] public void ReadProblem_GivenDomainDocument_Throws()
    {
        var e = Assert.Throws<JsonFormatException>(() => ShopJson.ReadProblem(SchemaTests.DeliveryDomain));
        Assert.Equal("", e.Errors[0].Path);
    }

    // ---- Validate runs the parser stage too (it matches ReadDomain's verdict) ----

    const string UnsupportedLetDomain = """
        {"domain": "d1",
         "operators": [{"task": ["!a", {"var": "x"}], "pre": [["p", {"var": "x"}]]}],
         "methods": [{"task": ["m"], "branches": [{"pre": [["p", {"var": "y"}], {"eval": {"lisp": "(let ((a 1)) a)"}}], "subtasks": [["!a", {"var": "y"}]]}]}]}
        """;

    [Fact] public void Validate_ParserStageError_ReportedAtItemPath()
    {
        Assert.Throws<UnsupportedLispException>(() => ShopJson.ReadDomain(UnsupportedLetDomain));
        var result = ShopJson.Validate(UnsupportedLetDomain);
        Assert.False(result.IsValid);
        var error = Assert.Single(result.Errors);
        Assert.Equal("methods[0]", error.Path);
        Assert.DoesNotContain("methods[0]: ", error.Message);
        Assert.Null(result.Domain);
    }

    [Fact] public void Validate_DomainDeclaringFunctions_ValidWithoutRegistry()
    {
        var result = ShopJson.Validate(FunctionDomain);
        Assert.True(result.IsValid, string.Join("\n", result.Errors));
        Assert.NotNull(result.Domain);
        Assert.Equal("D", result.Domain!.Name, ignoreCase: true);
        // ReadDomain keeps its contract: the parser needs the declared functions registered.
        Assert.Throws<UnsupportedLispException>(() => ShopJson.ReadDomain(FunctionDomain));
    }

    [Fact] public void Validate_ProblemDocument_HasNoDomain() => Assert.Null(ShopJson.Validate(FunctionProblem).Domain);

    // ---- a problem naming another domain than the one given ----

    [Fact] public void ReadProblem_DomainNameMismatch_ErrorAtDomain()
    {
        var delivery = ShopJson.ReadDomain(SchemaTests.DeliveryDomain);
        var e = Assert.Throws<JsonFormatException>(() =>
            ShopJson.ReadProblem("""{"problem": "p", "domain": "other", "tasks": [["deliver-all"]]}""", delivery));
        Assert.Equal("domain", Assert.Single(e.Errors).Path);
        Assert.Contains("'other'", e.Errors[0].Message);
        var v = ShopJson.Validate("""{"problem": "p", "domain": "other", "tasks": [["deliver-all"]]}""", domain: delivery);
        Assert.Equal("domain", Assert.Single(v.Errors).Path);
    }

    [Fact] public void ReadProblem_DomainNameDiffersOnlyInCase_Accepted()
    {
        var delivery = ShopJson.ReadDomain(SchemaTests.DeliveryDomain);
        Assert.Equal("p", ShopJson.ReadProblem("""{"problem": "p", "domain": "DELIVERY", "tasks": [["deliver-all"]]}""", delivery).Name, ignoreCase: true);
    }

    [Fact] public void ReadProblem_KeywordDomainName_MatchesItself()
    {
        var keyword = ShopJson.ReadDomain(SchemaTests.DeliveryDomain.Replace("\"domain\": \"delivery\"", "\"domain\": \":kd\""));
        Assert.Equal("p", ShopJson.ReadProblem("""{"problem": "p", "domain": ":kd", "tasks": [["deliver-all"]]}""", keyword).Name, ignoreCase: true);
    }
}
