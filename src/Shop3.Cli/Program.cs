using System.Text.Json;
using Shop3.Json;
using Shop3.Planning;

namespace Shop3.Cli;

/// <summary>
/// <c>shop3 plan [--tree] [--which W] [--optimize-cost] FILE...</c>: the C# counterpart of <c>scripts/lisp/plan.sh</c>.
/// Loads the files (.lisp, or .json domain/problem documents), solves the last defined problem and prints the first plan.
/// Exit 0 = plan found, 1 = error or no plan. <c>shop3 to-lisp FILE.json...</c> prints the SHOP3 text of JSON documents;
/// <c>shop3 validate FILE.json...</c> reports their errors and warnings.
/// </summary>
public static class Program
{
    const string Usage = """
        Usage: shop3 plan [--tree] [--which first|all|shallowest|all-shallowest|id-first|id-all|random] [--optimize-cost] FILE...
          FILE...          .lisp files with defdomain + defproblem, or .json domain/problem documents (mixable);
                           the last problem defined is solved.
          --tree           also print the plan tree (on one line; plan.sh pretty-prints it).
          --which W        search mode (default first).
          --optimize-cost  keep searching for cheaper plans.
        Output: plan between two '=====' lines, one step per line. Exit: 0 = plan found, 1 = error or no plan.

        Usage: shop3 to-lisp FILE.json...
          Print each JSON domain/problem document as one line of SHOP3 text (DEFDOMAIN / DEFPROBLEM), one per line.
          Exit: 0 = ok, 1 = a document is invalid (message 'to-lisp: <path>: <message>').

        Usage: shop3 validate FILE.json...
          Check each JSON document. Per file: 'FILE: error: <path>: <message>', 'FILE: warning: <path>: <message>',
          and 'FILE: ok' when it has no errors. Exit: 0 = no errors in any file, 1 = otherwise.
        """;

    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h" or "help") { stdout.WriteLine(Usage); return 0; }
        if (args[0] == "to-lisp") return ToLisp(args[1..], stdout, stderr);
        if (args[0] == "validate") return Validate(args[1..], stdout, stderr);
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
            foreach (var f in files)
            {
                if (!f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) { lib.LoadFile(f); continue; }
                var text = File.ReadAllText(f);
                var jw = new List<JsonDiagnostic>();
                try
                {
                    if (IsProblem(text))
                    {
                        // Task checks need a domain: only when the problem names one the library has.
                        var named = ProblemDomainName(text);
                        Shop3.Model.Domain? d = null;
                        if (named is not null) try { d = lib.GetDomain(named); } catch (Exception) { }
                        else d = lib.LastDomain;
                        lib.AddProblem(ShopJson.ReadProblem(text, d, jw));
                    }
                    else lib.AddDomain(ShopJson.ReadDomain(text, lib.Functions, jw));
                }
                catch (JsonFormatException e)
                {
                    foreach (var w in jw) stderr.WriteLine($"plan: warning: {f}: {w.Path}: {w.Message}".ReplaceLineEndings(" "));
                    foreach (var d in e.Errors) stderr.WriteLine($"plan: {f}: {d.Path}: {d.Message}".ReplaceLineEndings(" "));
                    return 1;
                }
                foreach (var w in jw) stderr.WriteLine($"plan: warning: {f}: {w.Path}: {w.Message}".ReplaceLineEndings(" "));
            }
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

    static int ToLisp(string[] files, TextWriter stdout, TextWriter stderr)
    {
        if (files.Length == 0) return Fail(stderr, "to-lisp", "no input files");
        foreach (var f in files) if (!File.Exists(f)) return Fail(stderr, "to-lisp", $"no such file: {f}");
        var lines = new List<string>();
        foreach (var f in files)
        {
            try { lines.Add(ShopJson.ToLisp(File.ReadAllText(f))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return Fail(stderr, "to-lisp", $"{f}: {e.Message}".ReplaceLineEndings(" "));
            }
            catch (JsonFormatException e)
            {
                return Fail(stderr, "to-lisp", string.Join("; ", e.Errors.Select(d => $"{f}: {d.Path}: {d.Message}")).ReplaceLineEndings(" "));
            }
        }
        foreach (var l in lines) stdout.WriteLine(l);
        return 0;
    }

    static int Validate(string[] files, TextWriter stdout, TextWriter stderr)
    {
        if (files.Length == 0) return Fail(stderr, "validate", "no input files");
        foreach (var f in files) if (!File.Exists(f)) return Fail(stderr, "validate", $"no such file: {f}");
        bool failed = false;
        Shop3.Model.Domain? last = null;
        var domains = new Dictionary<string, Shop3.Model.Domain>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files)
        {
            string text;
            try { text = File.ReadAllText(f); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return Fail(stderr, "validate", $"{f}: {e.Message}".ReplaceLineEndings(" "));
            }
            // A domain's C# functions are not known here, so no registry is passed (registration check skipped).
            // A problem is checked against the domain it names (or the last valid domain read so far), when the
            // invocation has domain documents; a domain with errors is not remembered.
            Shop3.Model.Domain? domain = null;
            if (IsProblem(text))
            {
                var named = ProblemDomainName(text);
                domain = named is null ? last : domains.GetValueOrDefault(named);
            }
            var r = ShopJson.Validate(text, null, domain);
            if (!IsProblem(text) && r.Errors.Count == 0)
            {
                try { last = ShopJson.ReadDomain(text, null); domains[last.Name] = last; }
                catch (Exception ex) when (ex is JsonFormatException or Shop3.Shop3Exception) { }   // e.g. declared C# functions not registered here
            }
            foreach (var e in r.Errors) stdout.WriteLine($"{f}: error: {e.Path}: {e.Message.ReplaceLineEndings(" ")}");
            foreach (var w in r.Warnings) stdout.WriteLine($"{f}: warning: {w.Path}: {w.Message.ReplaceLineEndings(" ")}");
            if (r.Errors.Count == 0) stdout.WriteLine($"{f}: ok"); else failed = true;
        }
        return failed ? 1 : 0;
    }

    static JsonElement? Top(string text, string key)
    {
        try
        {
            using var d = JsonDocument.Parse(text);
            return d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty(key, out var v) ? v.Clone() : null;
        }
        catch (JsonException) { return null; }
    }

    static bool IsProblem(string text) => Top(text, "problem") is not null;

    static string? ProblemDomainName(string text) =>
        Top(text, "domain") is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    static int Fail(TextWriter stderr, string command, string message)
    {
        stderr.WriteLine($"{command}: {message}");
        return 1;
    }

    static int Fail(TextWriter stderr, string message)
    {
        stderr.WriteLine($"plan: {message}");
        return 1;
    }
}
