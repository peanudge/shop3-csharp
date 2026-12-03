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
                sb.Append("TREE ").Append(SExprPrinter.Print(NormalizeGenerated(trees[n]))).Append('\n');
        }
        sb.Append("END\n");
        return sb.ToString();
    }

    /// <summary>
    /// The oracle's normalization of a TREE (scripts/oracle/emit.lisp NORMALIZE-GENERATED): every uninterned symbol —
    /// gensym'd method/branch labels and standardized variables, whose counters differ between SBCL and the port —
    /// becomes the string <c>#:PREFIX/Gn</c>: PREFIX is the symbol's name up to its first digit (so
    /// <c>METH-DELIVER4840--485</c> gives <c>#:METH-DELIVER/G1</c>, <c>?Z123</c> gives <c>#:?Z/G2</c>), n counts the
    /// distinct symbols in order of first appearance (depth first, car before cdr). Interned symbols are kept.
    /// Returns a copy; <paramref name="tree"/> is unchanged.
    /// </summary>
    public static object NormalizeGenerated(object tree)
    {
        var names = new Dictionary<Symbol, string>(ReferenceEqualityComparer.Instance);
        object Walk(object x)
        {
            switch (x)
            {
                case Cons c:
                    var a = Walk(c.Car);
                    return new Cons(a, Walk(c.Cdr));
                case Symbol { IsInterned: false } s:
                    if (!names.TryGetValue(s, out var name))
                    {
                        int digit = s.Name.IndexOfAny("0123456789".ToCharArray());
                        names[s] = name = $"#:{(digit < 0 ? s.Name : s.Name[..digit])}/G{names.Count + 1}";
                    }
                    return name;
                default:
                    return x;
            }
        }
        return Walk(tree);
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
