using System.Text.RegularExpressions;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.OracleTests;

/// <summary>
/// Compares the port against fixtures generated from the Lisp oracle (scripts/oracle/generate.sh).
/// Every tests/fixtures/**/&lt;name&gt;.&lt;case&gt;.options has a sibling &lt;name&gt;.lisp and &lt;name&gt;.&lt;case&gt;.expected.
/// The slow fixtures listed in tests/fixtures/large.txt run in <see cref="OracleLargeFixtureTests"/> instead
/// (xUnit traits attach to methods, not to theory rows), so the inner loop can skip them with
/// <c>dotnet test --filter "Category!=OracleLarge"</c>.
/// </summary>
[Trait("Category", "Oracle")]
public class OracleFixtureTests
{
    public static IEnumerable<object[]> Cases() => OracleFixtures.Cases(large: false);

    [Theory, MemberData(nameof(Cases))]
    public void MatchesOracle(string optionsRelPath) => OracleFixtures.AssertMatches(optionsRelPath);

    /// <summary>A stale pattern in large.txt would silently move nothing; each must match at least one fixture.</summary>
    [Fact]
    public void LargeList_EveryPatternMatches()
    {
        var all = OracleFixtures.AllOptions().ToList();
        foreach (var pattern in OracleFixtures.LargePatterns())
            Assert.True(all.Any(pattern.IsMatch), $"tests/fixtures/large.txt: pattern {pattern} matches no fixture");
    }
}

/// <summary>
/// The oracle fixtures listed in tests/fixtures/large.txt: about 2 s or more each in Debug.
/// </summary>
[Trait("Category", "OracleLarge")]
public class OracleLargeFixtureTests
{
    public static IEnumerable<object[]> Cases() => OracleFixtures.Cases(large: true);

    [Theory, MemberData(nameof(Cases))]
    public void MatchesOracle(string optionsRelPath) => OracleFixtures.AssertMatches(optionsRelPath);
}

static class OracleFixtures
{
    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Shop3.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Shop3.slnx not found above " + AppContext.BaseDirectory);
    }

    internal static string FixtureRoot => Path.Combine(RepoRoot(), "tests", "fixtures");

    public static IEnumerable<string> AllOptions() =>
        Directory.EnumerateFiles(FixtureRoot, "*.options", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(FixtureRoot, f).Replace('\\', '/'))
            .OrderBy(f => f, StringComparer.Ordinal);

    public static IReadOnlyList<Regex> LargePatterns() =>
        File.ReadAllLines(Path.Combine(FixtureRoot, "large.txt"))
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => new Regex("^" + Regex.Escape(l).Replace(@"\*", "[^/]*") + "$"))
            .ToList();

    public static IEnumerable<object[]> Cases(bool large)
    {
        var patterns = LargePatterns();
        foreach (var rel in AllOptions())
            if (patterns.Any(p => p.IsMatch(rel)) == large)
                yield return [rel];
    }

    public static void AssertMatches(string optionsRelPath)
    {
        var optionsFile = Path.Combine(FixtureRoot, optionsRelPath);
        var stem = optionsFile[..^".options".Length];                 // dir/name.case
        var fixtureName = Path.GetFileName(stem).Split('.')[0];       // name
        var lispFile = Path.Combine(Path.GetDirectoryName(optionsFile)!, fixtureName + ".lisp");
        var expected = File.ReadAllText(stem + ".expected");

        var lib = new Shop3Library();
        FixtureFunctions.RegisterFor(fixtureName, lib.Functions);
        lib.LoadFile(lispFile);
        var options = PlanOptions.FromPlist(SExprReader.ReadOne(File.ReadAllText(optionsFile)), out var problemName);
        var problem = problemName is null
            ? lib.LastProblem ?? throw new InvalidOperationException($"{lispFile} defines no problem")
            : lib.GetProblem(problemName);

        var actual = PlanFormatter.FormatOracle(lib.FindPlans(problem, options));
        Assert.True(expected == actual, $"{optionsRelPath} differs from oracle:\n{Diff(expected, actual)}");
    }

    static string Diff(string expected, string actual)
    {
        var e = expected.Split('\n');
        var a = actual.Split('\n');
        var sb = new System.Text.StringBuilder("--- expected (Lisp)\n+++ actual (C#)\n");
        for (int i = 0; i < Math.Max(e.Length, a.Length); i++)
        {
            var el = i < e.Length ? e[i] : null;
            var al = i < a.Length ? a[i] : null;
            if (el == al) sb.Append("  ").Append(el).Append('\n');
            else
            {
                if (el != null) sb.Append("- ").Append(el).Append('\n');
                if (al != null) sb.Append("+ ").Append(al).Append('\n');
            }
        }
        return sb.ToString();
    }
}
