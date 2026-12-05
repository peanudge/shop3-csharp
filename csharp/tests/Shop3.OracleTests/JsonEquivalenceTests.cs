using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Shop3.Json;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.OracleTests;

/// <summary>
/// Existing <c>.lisp</c> fixture domains rewritten in the JSON domain language (tests/fixtures/json, see its README)
/// must plan exactly like the <c>.lisp</c> they copy (spec §8 equivalence tests, ADR-008).
/// A case is a problem file <c>json/&lt;name&gt;.&lt;case&gt;.problem.json</c>; its domains are
/// <c>json/&lt;name&gt;.domain.json</c> and <c>json/&lt;name&gt;.*.domain.json</c>; the original is the
/// <c>tests/fixtures/**/&lt;name&gt;.lisp</c> outside <c>json/</c>. Plans are compared as
/// <see cref="PlanFormatter.FormatOracle"/> text (steps and costs) so a difference reads as a diff.
/// </summary>
[Trait("Category", "Oracle")]
public class JsonEquivalenceTests
{
    static string JsonDir => Path.Combine(OracleFixtures.FixtureRoot, "json");

    /// <summary>
    /// Warnings a JSON domain cannot avoid without changing what it means, per domain file, as "path: message"; see
    /// tests/fixtures/json/README.md. Empty: since head variables of methods and axioms are never singletons
    /// (spec §5.2), every corpus domain loads without warnings.
    /// </summary>
    static readonly Dictionary<string, string[]> AllowedWarnings = new();

    /// <summary>
    /// The cases of the corpus (the middle part of <c>&lt;name&gt;.&lt;case&gt;.problem.json</c>), as listed in
    /// tests/fixtures/json/README.md, so a renamed or deleted file cannot shrink the corpus unnoticed.
    /// </summary>
    static readonly Dictionary<string, string[]> ExpectedCases = new()
    {
        ["axiom-else-bug"] = ["is-domain-ok", "testing-labeled-axioms"],
        ["connectives"] = ["p-connectives"],
        ["delivery"] = ["morning-mail"],
        ["effects"] = ["p-assert", "p-assert-retract", "p-fail-token", "p-forall", "p-forall-none"],
        ["lab-robot"] = ["choose-reachable-robot", "destination-occupied", "gripper-busy", "gripper-busy-other-robot",
                         "single-move", "two-moves-blocked", "two-moves-in-order"],
        ["ordering"] = ["p1", "p2", "p3"],
        ["protection-test"] = ["p-add-remove", "p-backtrack-bindings", "p-backtrack-method", "p-backtrack-unordered",
                               "p-count-twice-once", "p-count-twice-twice", "p-neg-add-remove", "p-neg-count-twice-once",
                               "p-neg-count-twice-twice", "p-neg-violation", "p-refresh", "p-remove-unprotected", "p-violation"],
        ["sort-by"] = ["simple-sort-by", "simple-sort-by-highest"],
        ["test-assign-star"] = ["get-many-things-no-choose1", "get-many-things-no-choose2", "get-many-things-no-var",
                                "get-something", "get-something-method", "get-something-with-choose", "shouldnt-work"],
        ["unbound"] = ["p1"],
        ["user-inop"] = ["unord-p"],
    };

    public static IEnumerable<object[]> ProblemFiles() =>
        Directory.EnumerateFiles(JsonDir, "*.problem.json").Select(Path.GetFileName).Order(StringComparer.Ordinal)
            .Select(f => new object[] { f! });

    public static IEnumerable<object[]> DomainFiles() =>
        Directory.EnumerateFiles(JsonDir, "*.domain.json").Select(Path.GetFileName).Order(StringComparer.Ordinal)
            .Select(f => new object[] { f! });

    static string FixtureName(string jsonFile) => jsonFile.Split('.')[0];

    static string LispFile(string fixtureName)
    {
        var found = Directory.EnumerateFiles(OracleFixtures.FixtureRoot, fixtureName + ".lisp", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(Path.GetDirectoryName(f)) != "json").ToList();
        Assert.True(found.Count == 1, $"expected one tests/fixtures/**/{fixtureName}.lisp, found {found.Count}");
        return found[0];
    }

    static IEnumerable<string> DomainFilesOf(string fixtureName) =>
        Directory.EnumerateFiles(JsonDir, "*.domain.json")
            .Where(f => Path.GetFileName(f) == fixtureName + ".domain.json"
                        || Path.GetFileName(f).StartsWith(fixtureName + ".", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    /// <summary>The library of the original <c>.lisp</c>, with the fixture's C# functions registered.</summary>
    static Shop3Library LispLibrary(string fixtureName)
    {
        var lib = new Shop3Library();
        FixtureFunctions.RegisterFor(fixtureName, lib.Functions);
        lib.LoadFile(LispFile(fixtureName));
        return lib;
    }

    /// <summary>The fixture's JSON domains read into a fresh library, and the JSON problem.</summary>
    static (Shop3Library Lib, Problem Problem) JsonLibrary(string problemFile)
    {
        var fixtureName = FixtureName(problemFile);
        var lib = new Shop3Library();
        FixtureFunctions.RegisterFor(fixtureName, lib.Functions);
        var domainFiles = DomainFilesOf(fixtureName).ToList();
        Assert.True(domainFiles.Count > 0, $"no json/{fixtureName}.domain.json for {problemFile}");
        foreach (var f in domainFiles) lib.AddDomain(ShopJson.ReadDomain(File.ReadAllText(f), lib.Functions));
        var text = File.ReadAllText(Path.Combine(JsonDir, problemFile));
        var domain = ProblemDomain(text) is { } d ? lib.GetDomain(d) : lib.LastDomain;
        return (lib, ShopJson.ReadProblem(text, domain));
    }

    static string? ProblemDomain(string problemJson) => (string?)JsonNode.Parse(problemJson)!["domain"];

    /// <summary>
    /// The original problem of the same name, and the options that plan it with the domain the JSON problem names
    /// (a <c>.lisp</c> problem without a domain is planned with <c>:domain</c>, as tests/sort-by does).
    /// </summary>
    static (Problem Problem, string? Domain) LispProblem(Shop3Library lisp, Problem jsonProblem, string? jsonDomain)
    {
        var p = lisp.GetProblem(jsonProblem.Name);
        if (p.DomainName.Length > 0)
        {
            Assert.True(jsonDomain is not null && string.Equals(jsonDomain, p.DomainName, StringComparison.OrdinalIgnoreCase),
                $"the JSON problem names domain '{jsonDomain}', the .lisp problem '{p.DomainName}'");
            return (p, null);
        }
        return (p, jsonDomain);
    }

    static string Plans(Shop3Library lib, Problem problem, Which which, string? domain) =>
        PlanFormatter.FormatOracle(lib.FindPlans(problem, new PlanOptions { Which = which, Domain = domain }));

    [Theory, MemberData(nameof(ProblemFiles))]
    public void JsonMatchesLisp(string problemFile)
    {
        var fixtureName = FixtureName(problemFile);
        var lisp = LispLibrary(fixtureName);
        var (json, jsonProblem) = JsonLibrary(problemFile);
        var jsonDomain = ProblemDomain(File.ReadAllText(Path.Combine(JsonDir, problemFile)));
        var (lispProblem, lispDomain) = LispProblem(lisp, jsonProblem, jsonDomain);

        foreach (var which in new[] { Which.First, Which.All })
        {
            var expected = Plans(lisp, lispProblem, which, lispDomain);
            var actual = Plans(json, jsonProblem, which, null);
            Assert.True(expected == actual, $"{problemFile} ({which}): JSON plans differ from .lisp:\n--- .lisp\n{expected}+++ JSON\n{actual}");
        }
    }

    [Theory, MemberData(nameof(ProblemFiles))]
    public void ToLispPlansTheSame(string problemFile)
    {
        var fixtureName = FixtureName(problemFile);
        var lisp = LispLibrary(fixtureName);
        var problemText = File.ReadAllText(Path.Combine(JsonDir, problemFile));
        var text = string.Join("\n", DomainFilesOf(fixtureName).Select(f => ShopJson.ToLisp(File.ReadAllText(f))))
                   + "\n" + ShopJson.ToLisp(problemText);

        var roundTrip = new Shop3Library();
        FixtureFunctions.RegisterFor(fixtureName, roundTrip.Functions);
        roundTrip.LoadText(text);
        var name = (string)JsonNode.Parse(problemText)!["problem"]!;
        var (lispProblem, lispDomain) = LispProblem(lisp, roundTrip.GetProblem(name), ProblemDomain(problemText));

        foreach (var which in new[] { Which.First, Which.All })
        {
            var expected = Plans(lisp, lispProblem, which, lispDomain);
            var actual = Plans(roundTrip, roundTrip.GetProblem(name), which, null);
            Assert.True(expected == actual, $"{problemFile} ({which}): ToLisp text plans differ from .lisp:\n--- .lisp\n{expected}+++ ToLisp\n{actual}\n{text}");
        }
    }

    /// <summary>
    /// ADR-009 on the whole corpus: the JSON plan output (every plan, with final state, and with tree) matches the plan schema,
    /// and every action written without a variable or a Lisp escape, put back into a problem document as a fact, reads
    /// as the same Lisp value.
    /// </summary>
    [Theory, MemberData(nameof(ProblemFiles))]
    public void PlanOutput_MatchesSchemaAndReadsBack(string problemFile)
    {
        var (lib, problem) = JsonLibrary(problemFile);
        var schema = JsonSchema.FromText(ShopJson.PlanSchema);
        // The plan tree too, where the search can build one: like SBCL's STRIP-TREE-TAGS, :plan-tree fails on a plan
        // with no step from a nonprimitive task (ShopPlanningException), a reproduced quirk outside the JSON output.
        try
        {
            var withTree = ShopJson.WritePlans(lib.FindPlans(problem, new PlanOptions { Which = Which.All, PlanTree = true }), problem);
            Assert.True(schema.Evaluate(JsonDocument.Parse(withTree).RootElement).IsValid, $"{problemFile}: the plan output with tree does not match the plan schema");
        }
        catch (ShopPlanningException) { }

        var result = lib.FindPlans(problem, new PlanOptions { Which = Which.All, CollectState = true });
        var text = ShopJson.WritePlans(result, problem);
        Assert.True(schema.Evaluate(JsonDocument.Parse(text).RootElement).IsValid, $"{problemFile}: the plan output does not match the plan schema");

        var doc = JsonNode.Parse(text)!;
        var actions = new List<(JsonNode Json, object Lisp)>();
        var plans = doc["plans"]!.AsArray();
        Assert.Equal(result.Plans.Count, plans.Count);
        for (int p = 0; p < plans.Count; p++)
            for (int i = 0; i < result.Plans[p].Steps.Count; i++)
            {
                var action = plans[p]!["steps"]![i]!["action"]!;
                var json = action.ToJsonString();
                if (!json.Contains("\"var\":") && !json.Contains("\"lisp\":")) actions.Add((action, result.Plans[p].Steps[i].Action));
            }
        if (actions.Count == 0) return;
        var facts = new JsonArray([.. actions.Select(a => a.Json.DeepClone())]);
        var back = ShopJson.ReadProblem(new JsonObject { ["problem"] = "read-back", ["facts"] = facts }.ToJsonString());
        Assert.Equal(actions.Select(a => SExprPrinter.Prin1(a.Lisp)), back.State.Select(f => SExprPrinter.Prin1(f)));
    }

    [Theory, MemberData(nameof(DomainFiles))]
    public void JsonHasNoWarnings(string domainFile)
    {
        var functions = new Evaluation.FunctionRegistry();
        FixtureFunctions.RegisterFor(FixtureName(domainFile), functions);
        var warnings = new List<JsonDiagnostic>();
        ShopJson.ReadDomain(File.ReadAllText(Path.Combine(JsonDir, domainFile)), functions, warnings);
        var actual = warnings.Select(w => $"{w.Path}: {w.Message}").ToList();
        var allowed = AllowedWarnings.TryGetValue(domainFile, out var a) ? a : [];
        Assert.Equal(allowed.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Corpus_HasExpectedCases()
    {
        var expected = ExpectedCases.SelectMany(kv => kv.Value.Select(c => $"{kv.Key}.{c}.problem.json"))
            .Order(StringComparer.Ordinal);
        var actual = ProblemFiles().Select(r => (string)r[0]).Order(StringComparer.Ordinal);
        Assert.Equal(expected, actual);
    }

    /// <summary>A domain file no problem uses would never be planned.</summary>
    [Fact]
    public void EveryDomainFileHasAProblem()
    {
        var fixtures = ProblemFiles().Select(r => FixtureName((string)r[0])).ToHashSet();
        foreach (var d in DomainFiles().Select(r => (string)r[0]))
            Assert.True(fixtures.Contains(FixtureName(d)), $"json/{d} has no json/{FixtureName(d)}.*.problem.json");
    }
}
