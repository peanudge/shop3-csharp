using Shop3.Planning;

namespace Shop3.Cli;

/// <summary>
/// <c>shop3 plan [--tree] [--which W] [--optimize-cost] FILE...</c>: the C# counterpart of <c>scripts/lisp/plan.sh</c>.
/// Loads the files, solves the last defined problem and prints the first plan. Exit 0 = plan found, 1 = error or no plan.
/// </summary>
public static class Program
{
    const string Usage = """
        Usage: shop3 plan [--tree] [--which first|all|shallowest|all-shallowest|id-first|id-all|random] [--optimize-cost] FILE...
          FILE...          .lisp files with defdomain + defproblem; the last problem defined is solved.
          --tree           also print the plan tree (on one line; plan.sh pretty-prints it).
          --which W        search mode (default first).
          --optimize-cost  keep searching for cheaper plans.
        Output: plan between two '=====' lines, one step per line. Exit: 0 = plan found, 1 = error or no plan.
        """;

    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h" or "help") { stdout.WriteLine(Usage); return 0; }
        if (args[0] != "plan") return Fail(stderr, $"unknown command: {args[0]}");

        var files = new List<string>();
        var options = new PlanOptions();
        bool tree = false;
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--help" or "-h": stdout.WriteLine(Usage); return 0;
                case "--tree": tree = true; options = options with { PlanTree = true }; break;
                case "--optimize-cost": options = options with { OptimizeCost = true }; break;
                case "--which":
                    if (++i >= args.Length) return Fail(stderr, "--which needs a value");
                    if (!Enum.TryParse<Which>(args[i].Replace("-", ""), ignoreCase: true, out var w)) return Fail(stderr, $"unknown --which value: {args[i]}");
                    options = options with { Which = w };
                    break;
                case var a when a.StartsWith("--"): return Fail(stderr, $"unknown option: {a}");
                case var f:
                    if (!File.Exists(f)) return Fail(stderr, $"no such file: {f}");
                    files.Add(f);
                    break;
            }
        }
        if (files.Count == 0) return Fail(stderr, "no input files");

        try
        {
            var lib = new Shop3Library();
            foreach (var f in files) lib.LoadFile(f);
            foreach (var w in lib.Warnings) stderr.WriteLine($"plan: warning: {w}");
            if (lib.LastProblem is not { } problem) return Fail(stderr, "no problem defined (use defproblem)");
            var result = lib.FindPlans(problem, options);
            if (result.Plans.Count == 0) return Fail(stderr, $"no plan for {problem.Name}");
            stdout.Write(PlanFormatter.FormatPlanSh(result.Plans[0]));
            // plan.lisp prints the tree with PPRINT (a newline, the form, then TERPRI). SBCL's pretty-printer layout
            // (line breaks, fill/fun-call styles per head symbol) is not reproduced: the form is printed on one line,
            // with PRIN1 escaping (keywords with ':', uninterned symbols with '#:').
            if (tree && result.Trees is { Count: > 0 } trees)
                stdout.Write("\n" + Shop3.Syntax.SExprPrinter.Prin1(trees[0], gensymPrefix: true) + "\n");
            return 0;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return Fail(stderr, e.Message.ReplaceLineEndings(" "));
        }
    }

    static int Fail(TextWriter stderr, string message)
    {
        stderr.WriteLine($"plan: {message}");
        return 1;
    }
}
