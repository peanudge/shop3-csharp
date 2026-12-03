using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.OracleTests;

/// <summary>
/// Compares the port against fixtures generated from the Lisp oracle (scripts/oracle/generate.sh).
/// Every tests/fixtures/**/&lt;name&gt;.&lt;case&gt;.options has a sibling &lt;name&gt;.lisp and &lt;name&gt;.&lt;case&gt;.expected.
/// </summary>
[Trait("Category", "Oracle")]
public class OracleFixtureTests
{
    static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Shop3.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Shop3.slnx not found above " + AppContext.BaseDirectory);
    }

    public static IEnumerable<object[]> Cases()
    {
        var root = Path.Combine(RepoRoot(), "tests", "fixtures");
        foreach (var opts in Directory.EnumerateFiles(root, "*.options", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            yield return [Path.GetRelativePath(root, opts).Replace('\\', '/')];
    }

    [Theory, MemberData(nameof(Cases))]
    public void MatchesOracle(string optionsRelPath)
    {
        var root = Path.Combine(RepoRoot(), "tests", "fixtures");
        var optionsFile = Path.Combine(root, optionsRelPath);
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
