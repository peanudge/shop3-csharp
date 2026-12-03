using System.Text;
using Shop3.Evaluation;
using Shop3.Syntax;

namespace Shop3.Planning;

/// <summary>Text renderings of plans. <see cref="FormatOracle"/> must match scripts/oracle/emit.lisp byte for byte.</summary>
public static class PlanFormatter
{
    /// <summary>The <c>====</c> block printed by <c>scripts/lisp/plan.sh</c>.</summary>
    public static string FormatPlanSh(Plan plan)
    {
        var sb = new StringBuilder();
        string sep = new string('=', 70);
        sb.Append(sep).Append('\n');
        AppendSteps(sb, plan);
        sb.Append(sep).Append('\n');
        return sb.ToString();
    }

    /// <summary>The oracle expected-output format (see scripts/oracle/emit.lisp).</summary>
    public static string FormatOracle(PlanResult r)
    {
        var sb = new StringBuilder();
        sb.Append("PLANS ").Append(r.Plans.Count).Append('\n');
        for (int n = 0; n < r.Plans.Count; n++)
        {
            var plan = r.Plans[n];
            sb.Append("PLAN ").Append(n + 1).Append(" COST ").Append(Numbers.FormatCost(plan.Cost)).Append('\n');
            AppendSteps(sb, plan);
            if (r.Trees is { } trees && n < trees.Count)
                sb.Append("TREE ").Append(SExprPrinter.Print(trees[n])).Append('\n');
        }
        sb.Append("END\n");
        return sb.ToString();
    }

    // Lisp: (format t "~3d: ~a: ~,2f~%" i step cost). !!inop steps never reach a Plan: the engine strips them
    // (strip-NOPs, task-reductions.lisp:481, applied in search.lisp:320).
    static void AppendSteps(StringBuilder sb, Plan plan)
    {
        int i = 0;
        foreach (var step in plan.Steps)
        {
            sb.Append((++i).ToString().PadLeft(3)).Append(": ")
              .Append(SExprPrinter.Print(step.Action)).Append(": ")
              .Append(Numbers.FormatCost(step.Cost)).Append('\n');
        }
    }
}
