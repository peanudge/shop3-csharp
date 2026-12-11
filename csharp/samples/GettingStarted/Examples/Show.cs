using Shop3.Evaluation;
using Shop3.Planning;
using Shop3.Syntax;

namespace GettingStarted.Examples;

/// <summary>Console output shared by the examples.</summary>
public static class Show
{
    /// <summary>The heading of one example, e.g. <c>##### 01. lights</c>.</summary>
    public static void Heading(string text)
    {
        Console.WriteLine();
        Console.WriteLine($"##### {text}");
        Console.WriteLine();
    }

    /// <summary>
    /// Every plan of <paramref name="result"/>: one numbered step per line (operator, arguments, step cost) and the plan cost.
    /// "no plan" is not an error: the result is empty, and <see cref="PlanResult.TimedOut"/> says whether time ran out.
    /// </summary>
    public static void Plans(string title, PlanResult result, int maxPlans = 10)
    {
        Console.WriteLine($"== {title}");
        if (result.Plans.Count == 0)
        {
            Console.WriteLine(result.TimedOut ? "   no plan (time limit reached)" : "   no plan");
            Console.WriteLine();
            return;
        }
        for (int p = 0; p < result.Plans.Count && p < maxPlans; p++)
        {
            var plan = result.Plans[p];
            Console.WriteLine($"   plan {p + 1}: {plan.Steps.Count} steps, cost {Numbers.FormatCost(plan.Cost)}");
            int i = 0;
            foreach (var step in plan.Steps)
            {
                // step.Operator is the action name (!MOVE); step.Arguments its arguments. Symbols print in upper case.
                Console.WriteLine($"   {++i,3}. {step.Operator} {string.Join(' ', step.Arguments.Select(a => SExprPrinter.Prin1(a)))}   ; cost {Numbers.FormatCost(step.Cost)}");
            }
        }
        if (result.Plans.Count > maxPlans) Console.WriteLine($"   ... and {result.Plans.Count - maxPlans} more plans");
        Console.WriteLine();
    }

    /// <summary>Every plan on one line each, e.g. <c>cost 4.00: (!WALK HOME PARK) (!BUS PARK OFFICE)</c>.</summary>
    public static void PlanLines(string title, PlanResult result)
    {
        Console.WriteLine($"== {title}: {result.Plans.Count} plan(s)");
        foreach (var plan in result.Plans)
            Console.WriteLine($"   cost {Numbers.FormatCost(plan.Cost),6}: {string.Join(' ', plan.Steps.Select(s => SExprPrinter.Prin1(s.Action)))}");
        if (result.Plans.Count == 0) Console.WriteLine(result.TimedOut ? "   (time limit reached)" : "   (no plan)");
        Console.WriteLine();
    }
}
