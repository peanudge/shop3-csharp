using System.Text.Json.Nodes;
using Shop3.Json;
using Shop3.Model;
using Shop3.Planning;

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
    /// Warnings a JSON domain cannot avoid without changing what it means; see tests/fixtures/json/README.md.
    /// Each entry is "path: message" as the cross-check reports it.
    /// </summary>
    static readonly Dictionary<string, string[]> AllowedWarnings = new()
    {
        // (test-imply ?b): the fallback branch-no does not use ?b, and a method has one head for all its branches.
        ["connectives.domain.json"] =
        [
            "methods[8].task[1]: variable 'b' occurs only once in method 'test-imply' (branch 1)",
        ],
        // (finish ?x ?y): the fallback branch reduces to (!!inop) and uses neither head variable.
        ["user-inop.domain.json"] =
        [
            "methods[2].task[1]: variable 'x' occurs only once in method 'finish' (branch 1)",
            "methods[2].task[2]: variable 'y' occurs only once in method 'finish' (branch 1)",
        ],
        // The head variable of a shared axiom head is unused in some branches; SHOP3 axioms have one head for all
        // branches, so the variable cannot be renamed per branch.
        ["axiom-else-bug.domain.json"] =
        [
            "axioms[0].head[1]: variable 'x' occurs only once in axiom 'ok-precondition' (branch 1)",
            "axioms[2].head[1]: variable 'x' occurs only once in axiom 'labeled-precondition' (branch 1)",
            "axioms[3].head[1][2]: variable 'y' occurs only once in axiom 'check-constraint' (branch 0)",
            "axioms[3].head[1][1]: variable 'x' occurs only once in axiom 'check-constraint' (branch 1)",
        ],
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

    /// <summary>A domain file no problem uses would never be planned.</summary>
    [Fact]
    public void EveryDomainFileHasAProblem()
    {
        var fixtures = ProblemFiles().Select(r => FixtureName((string)r[0])).ToHashSet();
        foreach (var d in DomainFiles().Select(r => (string)r[0]))
            Assert.True(fixtures.Contains(FixtureName(d)), $"json/{d} has no json/{FixtureName(d)}.*.problem.json");
    }
}
