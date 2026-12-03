using System.Text;
using Shop3.Planning;
using Shop3.Syntax;
using Xunit.Sdk;

namespace Shop3.Scenarios;

/// <summary>Runs a <see cref="PlanningScenario"/> and compares the plans with what it expects.</summary>
public static class ScenarioAssert
{
    /// <summary>
    /// Plans the scenario's problem and asserts the plans equal <see cref="PlanningScenario.ExpectedPlans"/> step
    /// by step; on a mismatch the message names the first differing plan and step, shows expected vs actual, and
    /// lists every actual plan. Then, when <see cref="PlanningScenario.OracleExpectedPath"/> is set, asserts the
    /// oracle-format output equals that file. Returns the result for further checks (cost, timing).
    /// </summary>
    public static PlanResult Solves(PlanningScenario s)
    {
        var lib = new Shop3Library();
        lib.AddDomain(s.Domain);
        var result = lib.FindPlans(s.Problem, s.Options);

        var actual = result.Plans.Select(p => p.Steps.Select(st => SExprPrinter.Print(st.Action)).ToList()).ToList();
        if (FirstDifference(s.ExpectedPlans, actual) is { } difference)
            throw new XunitException($"Scenario '{s.Name}': {difference}\n\nActual plans:\n{Describe(result)}");

        if (s.OracleExpectedPath is { } path)
        {
            var expected = File.ReadAllText(Path.IsPathRooted(path) ? path : RepoPath(path));
            var oracle = PlanFormatter.FormatOracle(result);
            if (expected != oracle)
                throw new XunitException($"Scenario '{s.Name}': the plans differ from the oracle file {path}:\n{LineDiff(expected, oracle)}");
        }
        return result;
    }

    /// <summary>A description of the first place where the plans differ, or null when they are equal.</summary>
    internal static string? FirstDifference(IReadOnlyList<IReadOnlyList<string>> expected, IReadOnlyList<IReadOnlyList<string>> actual)
    {
        for (int p = 0; p < Math.Min(expected.Count, actual.Count); p++)
        {
            var (e, a) = (expected[p], actual[p]);
            for (int i = 0; i < Math.Max(e.Count, a.Count); i++)
            {
                var es = i < e.Count ? e[i] : null;
                var @as = i < a.Count ? a[i] : null;
                if (es == @as) continue;
                return $"plan {p + 1} differs at step {i + 1}:\n" +
                       $"  expected: {es ?? $"(no step: the expected plan has {e.Count} steps)"}\n" +
                       $"  actual:   {@as ?? $"(no step: the plan has {a.Count} steps)"}";
            }
        }
        if (expected.Count != actual.Count)
            return actual.Count == 0
                ? $"expected {expected.Count} plan(s), but the planner found no plan"
                : $"expected {Plans(expected.Count)}, but the planner found {Plans(actual.Count)}";
        return null;
    }

    static string Plans(int n) => n == 0 ? "no plan" : n == 1 ? "1 plan" : $"{n} plans";

    static string Describe(PlanResult r)
    {
        if (r.Plans.Count == 0) return "  (no plan)" + (r.TimedOut ? " - timed out" : "") + "\n";
        var sb = new StringBuilder();
        for (int p = 0; p < r.Plans.Count; p++)
        {
            sb.Append("  plan ").Append(p + 1).Append(", cost ").Append(Evaluation.Numbers.FormatCost(r.Plans[p].Cost)).Append(":\n");
            int i = 0;
            foreach (var step in r.Plans[p].Steps)
                sb.Append("    ").Append((++i).ToString().PadLeft(2)).Append(". \"").Append(SExprPrinter.Print(step.Action)).Append("\",\n");
        }
        return sb.ToString();
    }

    static string LineDiff(string expected, string actual)
    {
        var e = expected.Split('\n');
        var a = actual.Split('\n');
        var sb = new StringBuilder("--- expected (Lisp oracle)\n+++ actual (C#)\n");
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

    /// <summary>
    /// A repository-relative path made absolute (the repository root holds Shop3.slnx). Needs the tests to run from
    /// a build inside the repository (as <c>dotnet test</c> does); a copied-out test assembly cannot find the files.
    /// </summary>
    public static string RepoPath(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Shop3.slnx"))) dir = dir.Parent;
        if (dir == null) throw new InvalidOperationException("Shop3.slnx not found above " + AppContext.BaseDirectory);
        return Path.Combine(dir.FullName, relative);
    }
}
