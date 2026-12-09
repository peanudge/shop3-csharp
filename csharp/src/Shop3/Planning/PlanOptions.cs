using Shop3.Evaluation;
using Shop3.Syntax;

namespace Shop3.Planning;

public enum Which { First, All, Shallowest, AllShallowest, IdFirst, IdAll, Random }

/// <summary>Options of <c>find-plans</c>.</summary>
public sealed record PlanOptions
{
    public Which Which { get; init; } = Which.First;
    public bool OptimizeCost { get; init; }
    /// <summary>
    /// The number when <c>:optimize-cost</c> is a number, else null. Requires <see cref="OptimizeCost"/> = true:
    /// FindPlans rejects a bound without it (a numeric <c>:optimize-cost</c> sets both).
    /// </summary>
    public object? CostBound { get; init; }
    public int PlanNumLimit { get; init; } = 1;
    /// <summary>Wall-clock limit (the Lisp measures CPU time); on expiry the plans found so far are returned with <c>TimedOut</c>.</summary>
    public TimeSpan? TimeLimit { get; init; }
    public int? DepthCutoff { get; init; }
    public bool PlanTree { get; init; }
    public bool CollectState { get; init; }
    public bool Explanation { get; init; }
    /// <summary>
    /// Replaces the problem's tasks (<c>:tasks</c>). Used as given, as in the Lisp: pass a normalized net such as
    /// <c>(:ordered (:task deliver letter office))</c>, e.g. the <see cref="Model.Problem.Tasks"/> of a problem made by
    /// <see cref="Building.ProblemBuilder"/> or <see cref="Shop3Library.CreateProblem"/>, which normalize. Null: the problem's.
    /// </summary>
    public object? Tasks { get; init; }
    /// <summary>
    /// Seed of the generator behind <c>:which :random</c> and <c>(:random ...)</c> queries. Same seed, same plans; the
    /// Lisp's random choices themselves cannot be reproduced.
    /// </summary>
    public int RandomSeed { get; init; }
    /// <summary>
    /// Name of the domain to plan in (<c>:domain</c>), instead of the one the problem names or the domain defined last
    /// (shop3.lisp:186-195). Null: the problem's.
    /// </summary>
    public string? Domain { get; init; }
    /// <summary>
    /// <c>:verbose</c> level, parsed and kept but ignored: the planner never writes to the console (a service has no
    /// console to write to). Use <see cref="PlanResult"/>'s counters and elapsed time instead.
    /// </summary>
    public int Verbose { get; init; }
    /// <summary>
    /// Supplies the reductions of the task names it claims, in place of methods (used by Shop3.Hybrid). Null: methods
    /// only, as in the Lisp.
    /// </summary>
    internal ITaskReducer? TaskReducer { get; init; }

    /// <summary>
    /// Parses a <c>find-plans</c> keyword plist, e.g. <c>(:which :all :optimize-cost t :problem p)</c>.
    /// <c>:problem</c> is returned in <paramref name="problemName"/>. Unknown keys throw <see cref="ArgumentException"/>.
    /// </summary>
    public static PlanOptions FromPlist(object plist, out string? problemName)
    {
        problemName = null;
        var o = new PlanOptions();
        var items = Lisp.Iterate(plist).ToList();
        if (items.Count % 2 != 0) throw new ArgumentException("odd number of elements in options plist");
        for (int i = 0; i < items.Count; i += 2)
        {
            if (items[i] is not Symbol { IsKeyword: true } key)
                throw new ArgumentException($"option key is not a keyword: {SExprPrinter.Prin1(items[i])}");
            var v = items[i + 1];
            switch (key.Name)
            {
                case "WHICH": o = o with { Which = ParseWhich(v) }; break;
                case "OPTIMIZE-COST":
                    o = Numbers.IsNumber(v) ? o with { OptimizeCost = true, CostBound = v } : o with { OptimizeCost = !IsFalse(v), CostBound = null };
                    break;
                case "PLAN-NUM-LIMIT": o = o with { PlanNumLimit = ToInt(key, v) }; break;
                case "TIME-LIMIT":
                    o = o with { TimeLimit = IsFalse(v) ? null : TimeSpan.FromSeconds(Numbers.ToDouble(v)) }; break;
                case "DEPTH-CUTOFF": o = o with { DepthCutoff = IsFalse(v) ? null : ToInt(key, v) }; break;
                case "PLAN-TREE": o = o with { PlanTree = !IsFalse(v) }; break;
                case "COLLECT-STATE": o = o with { CollectState = !IsFalse(v) }; break;
                case "EXPLANATION": o = o with { Explanation = !IsFalse(v) }; break;
                case "TASKS": o = o with { Tasks = v }; break;
                case "RANDOM-SEED": o = o with { RandomSeed = ToInt(key, v) }; break;
                case "VERBOSE": o = o with { Verbose = ParseVerbose(v) }; break;
                case "DOMAIN": o = o with { Domain = v is Symbol ds ? ds.Name : v as string ?? throw new ArgumentException($":DOMAIN expects a domain name, got {SExprPrinter.Prin1(v)}") }; break;
                case "PROBLEM": problemName = v is Symbol s ? s.Name : v as string; break;
                case "GC" or "PP" or "STATE-TYPE": break; // accepted and ignored (:mixed semantics always)
                default: throw new ArgumentException($"unknown find-plans option {SExprPrinter.Prin1(key)}");
            }
        }
        return o;
    }

    static bool IsFalse(object v) => Lisp.IsNil(v);

    static int ToInt(Symbol key, object v) =>
        v is long l ? checked((int)l) : v is int i ? i : throw new ArgumentException($"{SExprPrinter.Prin1(key)} expects an integer, got {SExprPrinter.Prin1(v)}");

    static Which ParseWhich(object v) => v is Symbol { IsKeyword: true, Name: var n } ? n switch
    {
        "FIRST" => Which.First,
        "ALL" => Which.All,
        "SHALLOWEST" => Which.Shallowest,
        "ALL-SHALLOWEST" => Which.AllShallowest,
        "ID-FIRST" => Which.IdFirst,
        "ID-ALL" => Which.IdAll,
        "RANDOM" => Which.Random,
        _ => throw new ArgumentException($"unknown :which value :{n}"),
    } : throw new ArgumentException($"bad :which value {SExprPrinter.Prin1(v)}");

    static int ParseVerbose(object v) => v switch
    {
        _ when IsFalse(v) => 0,
        Symbol { IsKeyword: true, Name: "STATS" } => 1,
        Symbol { IsKeyword: true, Name: "PLANS" } => 2,
        Symbol { IsKeyword: true, Name: "LONG-PLANS" } => 3,
        long l => checked((int)l),
        int i => i,
        _ => throw new ArgumentException($"bad :verbose value {SExprPrinter.Prin1(v)}"),
    };
}
