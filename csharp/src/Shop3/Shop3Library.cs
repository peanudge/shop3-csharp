using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Parsing;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3;

/// <summary>
/// Public entry point: loads SHOP3 source files and owns the domain/problem tables
/// (the per-instance analogue of the original's global tables) and the C# function registry.
/// </summary>
/// <remarks>
/// <para><b>Thread safety.</b> Set a library up first, then plan:</para>
/// <list type="bullet">
/// <item>Setup — <see cref="LoadFile"/>, <see cref="LoadText"/>, <see cref="AddDomain"/>, <see cref="AddProblem"/>,
/// <see cref="CreateProblem"/> and <c>Functions.Register</c> — is not thread-safe: run it on one thread, and never
/// while a <see cref="FindPlans(Problem, PlanOptions?, CancellationToken)"/> call on the same library is running.</item>
/// <item>Once setup is finished, any number of <see cref="FindPlans(Problem, PlanOptions?, CancellationToken)"/> calls
/// may run concurrently on one library, on the same or different domains and problems. Each call has its own search
/// state (planner, state, binding cells, plan-tree tables); domains, problems and registered functions are only read.
/// C# functions a domain calls must themselves be safe to call concurrently.</item>
/// </list>
/// <para><b>Threads.</b> Each FindPlans call runs its search on a dedicated new thread with a 256 MB stack (reserved
/// address space; the search recurses a few frames per expansion, as the Lisp does) and blocks the calling thread
/// until the search ends. Call it from a worker thread (e.g. <c>Task.Run</c>), not from a UI or request thread you
/// must keep responsive.</para>
/// </remarks>
public sealed class Shop3Library
{
    readonly Dictionary<string, Domain> domains = new();
    readonly Dictionary<string, Problem> problems = new();
    readonly Dictionary<string, ProblemSet> problemSets = new();
    readonly List<string> warnings = [];

    public FunctionRegistry Functions { get; } = new();
    public IReadOnlyList<string> Warnings => warnings;
    public Problem? LastProblem { get; private set; }

    /// <summary>The domain defined last (the Lisp <c>*domain*</c>): used for a problem that names no domain.</summary>
    public Domain? LastDomain { get; private set; }

    public void LoadFile(string path)
    {
        var full = Path.GetFullPath(path);
        LoadText(File.ReadAllText(full), full, Path.GetDirectoryName(full));
    }

    public void LoadText(string text, string? fileName = null, string? baseDirectory = null)
    {
        var baseDir = baseDirectory ?? (fileName is null ? null : Path.GetDirectoryName(Path.GetFullPath(fileName)));
        foreach (var form in SExprReader.ReadAll(text, fileName))
        {
            var head = form is Cons { Car: Symbol { IsKeyword: false } h } ? h.Name : null;
            switch (head)
            {
                case "DEFDOMAIN": LoadDomain(form, baseDir); break;
                case "DEFPROBLEM" or "MAKE-PROBLEM": LoadProblem(form); break;
                case "DEF-PROBLEM-SET" or "MAKE-PROBLEM-SET":
                    var set = ProblemParser.ParseSet(form);
                    problemSets[set.Name.ToUpperInvariant()] = set;
                    break;
                case "IN-PACKAGE": break;
                case not null when IsUnknownDefinition(head):
                    // SBCL: "The function COMMON-LISP-USER::DEFPROBLME is undefined." while loading (ledger 142).
                    var (file, line) = SourcePositions.TryGet(form, out var pos) ? pos : (fileName, 0);
                    throw new DomainParseException(
                        $"undefined top-level form {head}: not a SHOP3 or Common Lisp definition (misspelled defdomain/defproblem?)",
                        file ?? fileName, line);
                default:
                    warnings.Add($"{Where(form, fileName)}ignored top-level form {Describe(form)}");
                    break;
            }
        }
    }

    /// <summary>
    /// The DEF*/MAKE-* operators SBCL defines in SHOP-USER (CL and SHOP3; listed by do-symbols + fboundp), other than
    /// the ones <see cref="LoadText"/> handles. A top-level form with one of these heads is real Lisp the port does not
    /// run, so it is ignored with a warning; any other DEF*/MAKE-* head is an undefined function in SBCL.
    /// </summary>
    static readonly HashSet<string> KnownLispDefinitions =
    [
        "DEFCLASS", "DEFCONSTANT", "DEFGENERIC", "DEFINE-COMPILER-MACRO", "DEFINE-CONDITION", "DEFINE-METHOD-COMBINATION",
        "DEFINE-MODIFY-MACRO", "DEFINE-SETF-EXPANDER", "DEFINE-SYMBOL-MACRO", "DEFMACRO", "DEFMETHOD", "DEFPACKAGE",
        "DEFPARAMETER", "DEFSETF", "DEFSTRUCT", "DEFTYPE", "DEFUN", "DEFVAR",
        "MAKE-ARRAY", "MAKE-BROADCAST-STREAM", "MAKE-CONCATENATED-STREAM", "MAKE-CONDITION",
        "MAKE-DISPATCH-MACRO-CHARACTER", "MAKE-ECHO-STREAM", "MAKE-HASH-TABLE", "MAKE-INSTANCE", "MAKE-INSTANCES-OBSOLETE",
        "MAKE-LIST", "MAKE-LOAD-FORM", "MAKE-LOAD-FORM-SAVING-SLOTS", "MAKE-PACKAGE", "MAKE-PATHNAME", "MAKE-RANDOM-STATE",
        "MAKE-SEQUENCE", "MAKE-STRING", "MAKE-STRING-INPUT-STREAM", "MAKE-STRING-OUTPUT-STREAM", "MAKE-SYMBOL",
        "MAKE-SYNONYM-STREAM", "MAKE-TWO-WAY-STREAM",
        "MAKE-BINDING", "MAKE-BINDING-LIST", "MAKE-COMPLEX-NODE",
    ];

    static bool IsUnknownDefinition(string head) =>
        (head.StartsWith("DEF", StringComparison.Ordinal) || head.StartsWith("MAKE-", StringComparison.Ordinal))
        && !KnownLispDefinitions.Contains(head);

    void LoadDomain(object form, string? baseDir)
    {
        var domain = DomainParser.Parse(form, new Evaluator(Functions), item => ResolveInclude(item, baseDir));
        if (domains.ContainsKey(Key(domain.Name)) && !RedefineOk(domain.Options))
            warnings.Add($"{Where(form, null)}redefining domain {domain.Name}");
        domains[Key(domain.Name)] = domain;
        LastDomain = domain;
    }

    void LoadProblem(object form)
    {
        var problem = ProblemParser.Parse(form);
        var nameEtc = Lisp.Iterate(((Cons)form).Cdr).First();
        if (nameEtc is Cons { Car: Symbol, Cdr: var opts } && RedefineOk(opts)) { /* silent */ }
        else if (problems.ContainsKey(Key(problem.Name)))
            warnings.Add($"{Where(form, null)}redefining problem {problem.Name}");
        problems[Key(problem.Name)] = problem;
        LastProblem = problem;
    }

    public Domain GetDomain(string name) =>
        domains.TryGetValue(Key(name), out var d) ? d : throw new KeyNotFoundException($"No domain named {Key(name)}");

    public Problem GetProblem(string name) =>
        problems.TryGetValue(Key(name), out var p) ? p : throw new KeyNotFoundException($"No problem named {Key(name)}");

    public ProblemSet GetProblemSet(string name) =>
        problemSets.TryGetValue(Key(name), out var s) ? s : throw new KeyNotFoundException($"No problem set named {Key(name)}");

    public void AddDomain(Domain d)
    {
        domains[Key(d.Name)] = d;
        LastDomain = d;
    }

    /// <summary>
    /// Registers a problem. C# <c>int</c>s (and other small integer types) in its state and tasks are stored as Lisp
    /// integers (<c>long</c>). The tasks must be a normalized net; <see cref="Building.ProblemBuilder"/> builds one.
    /// </summary>
    public void AddProblem(Problem p)
    {
        p = Canonical(p);
        problems[Key(p.Name)] = p;
        LastProblem = p;
    }

    /// <summary>
    /// Builds a problem without registering it (the analogue of <c>make-problem</c> instance creation). The state and
    /// tasks are S-expressions as the reader makes them: build symbols with <see cref="Symbol.Of"/> (it upper-cases, as
    /// the reader does); C# <c>int</c>s are converted to Lisp integers (<c>long</c>). <see cref="Building.ProblemBuilder"/>
    /// does all of this for you and is the easier way to build a problem in C#.
    /// </summary>
    public Problem CreateProblem(string domainName, IEnumerable<object> state, object tasks, string? name = null) =>
        new((name ?? "ANONYMOUS").ToUpperInvariant(), domainName.ToUpperInvariant(), [.. state.Select(Lisp.Canonicalize)],
            TaskNet.Normalize(Lisp.Canonicalize(tasks)));

    static Problem Canonical(Problem p)
    {
        var state = p.State.Select(Lisp.Canonicalize).ToList();
        var tasks = Lisp.Canonicalize(p.Tasks);
        return state.Zip(p.State).All(x => ReferenceEquals(x.First, x.Second)) && ReferenceEquals(tasks, p.Tasks)
            ? p : p with { State = state, Tasks = tasks };
    }

    /// <summary>
    /// Finds plans for a problem (the analogue of <c>find-plans</c>, shop3.lisp:93). The domain is
    /// <see cref="PlanOptions.Domain"/> if given, else the one the problem names, else the domain defined last. No plan is an empty <see cref="PlanResult.Plans"/>, not an exception.
    /// When <see cref="PlanOptions.TimeLimit"/> (wall-clock) expires, the plans found so far are returned with
    /// <see cref="PlanResult.TimedOut"/> set; a cancelled <paramref name="cancellationToken"/> throws
    /// <see cref="OperationCanceledException"/>. Both are checked at every search node and every
    /// 256 theorem-prover inferences.
    /// </summary>
    public PlanResult FindPlans(Problem problem, PlanOptions? options = null, CancellationToken cancellationToken = default)
    {
        // shop3.lisp:186-195
        var domain = options?.Domain is { } domainName ? GetDomain(domainName)
            : problem.DomainName.Length > 0 ? GetDomain(problem.DomainName)
            : LastDomain ?? throw new InvalidOperationException("Domain not supplied and problem does not specify domain.");
        // Domain-local functions (builder lambdas) first, then the library's.
        var functions = domain.LocalFunctions.IsEmpty ? Functions : domain.LocalFunctions.Over(Functions);
        options ??= new PlanOptions();
        if (options.CostBound is { } bound)
        {
            // :optimize-cost <number> sets both; a bound alone would be half applied (ledger 161).
            if (!options.OptimizeCost)
                throw new ArgumentException("PlanOptions.CostBound requires OptimizeCost = true (it is :optimize-cost <number>)", nameof(options));
            if (!Numbers.IsNumber(Lisp.Canonicalize(bound)))
                throw new ArgumentException($"PlanOptions.CostBound must be a number, got {SExprPrinter.Prin1(bound)}", nameof(options));
        }
        if (options.Tasks is { } tasks && !ReferenceEquals(Lisp.Canonicalize(tasks), tasks))
            options = options with { Tasks = Lisp.Canonicalize(tasks) };
        if (options.CostBound is { } cb && !ReferenceEquals(Lisp.Canonicalize(cb), cb))
            options = options with { CostBound = Lisp.Canonicalize(cb) };
        return new Planner(domain, new Evaluator(functions), options, cancellationToken).Run(Canonical(problem));
    }

    /// <summary>
    /// A <see cref="ShopState"/> of <paramref name="domainName"/>'s domain holding <paramref name="atoms"/>, to ask and
    /// change the way the planner does (ADR-042). It uses the domain's functions, then this library's.
    /// </summary>
    public ShopState CreateState(string domainName, IEnumerable<object> atoms) => CreateState(GetDomain(domainName), atoms);

    /// <summary>A <see cref="ShopState"/> of <paramref name="domain"/> holding <paramref name="atoms"/> (ADR-042).</summary>
    public ShopState CreateState(Domain domain, IEnumerable<object> atoms) =>
        new(domain, domain.LocalFunctions.IsEmpty ? Functions : domain.LocalFunctions.Over(Functions), atoms);

    /// <summary>
    /// A <see cref="ShopState"/> holding <paramref name="problem"/>'s initial state, of the problem's domain or, if it
    /// names none, the last domain defined (ADR-042). The problem's tasks are not used.
    /// </summary>
    public ShopState CreateState(Problem problem) =>
        CreateState(problem.DomainName.Length > 0 ? GetDomain(problem.DomainName)
            : LastDomain ?? throw new InvalidOperationException("The problem does not specify a domain and none is defined."),
            problem.State);

    public PlanResult FindPlans(string problemName, PlanOptions? options = null, CancellationToken cancellationToken = default) =>
        FindPlans(GetProblem(problemName), options, cancellationToken);

    static string Key(string name) => name.ToUpperInvariant();

    static bool RedefineOk(object options)
    {
        var l = Lisp.Iterate(options).ToList();
        for (int i = 0; i + 1 < l.Count; i += 2)
            if (l[i] is Symbol { IsKeyword: true, Name: "REDEFINE-OK" }) return !Lisp.IsNil(l[i + 1]);
        return false;
    }

    static string Describe(object form) =>
        form is Cons { Car: Symbol s } ? s.Name : SExprPrinter.Prin1(form);

    static string Where(object form, string? fileName) =>
        SourcePositions.TryGet(form, out var p) && p.File is not null ? $"{p.File}:{p.Line}: " :
        fileName is not null ? $"{fileName}: " : "";

    // ---- :include (input.lisp translate-include / domain-include-search / domain-include-parse) ----

    IReadOnlyList<object> ResolveInclude(object item, string? fallbackDir) => ResolveInclude(item, fallbackDir, []);

    /// <param name="active">The includes being expanded (file and domain), to stop a cycle (ledger 70).</param>
    IReadOnlyList<object> ResolveInclude(object item, string? fallbackDir, List<string> active)
    {
        var parts = Lisp.IsList(item) ? Lisp.Iterate(item).ToList() : [];
        if (parts.Count is < 2 or > 3 || parts[1] is not Symbol domainName)
            throw IncludeError(item, $"ill-formed include item: {SExprPrinter.Prin1(item)}");
        // (unless pathname (make-pathname :name (string-downcase (symbol-name domain-name)) :type "lisp"))
        string relative = parts.Count == 3 && !Lisp.IsNil(parts[2])
            ? parts[2] as string ?? throw IncludeError(item, $"include path must be a string: {SExprPrinter.Prin1(parts[2])}")
            : domainName.Name.ToLowerInvariant() + ".lisp";

        // Relative to the including file's directory (falling back to the LoadText base directory).
        var includingDir = SourcePositions.TryGet(item, out var pos) && pos.File is not null && Path.IsPathRooted(pos.File)
            ? Path.GetDirectoryName(pos.File) : fallbackDir;
        var full = Path.IsPathRooted(relative) ? relative : Path.GetFullPath(relative, includingDir ?? Directory.GetCurrentDirectory());
        if (!File.Exists(full)) throw IncludeError(item, $"No such include file: {relative}");

        var key = $"{domainName.Name.ToUpperInvariant()} in {full}";
        if (active.Contains(key))
            throw IncludeError(item, $"cyclic :include: {string.Join(" -> ", active.Append(key))}");
        var forms = SExprReader.ReadAll(File.ReadAllText(full), full);
        foreach (var f in forms)
        {
            if (f is not Cons { Car: Symbol { IsKeyword: false, Name: "DEFDOMAIN" }, Cdr: Cons rest } || rest.Car is null) continue;
            var nm = rest.Car is Cons { Car: Symbol n1 } ? n1 : rest.Car as Symbol;
            if (nm is null || !string.Equals(nm.Name, domainName.Name, StringComparison.OrdinalIgnoreCase)) continue;
            var items = rest.Cdr is Cons { Car: var list } ? Lisp.Iterate(list).ToList() : [];
            // expand-include on the included items, relative to the included file
            var result = new List<object>();
            foreach (var it in items)
            {
                if (it is Cons { Car: Symbol { IsKeyword: true, Name: "INCLUDE" } })
                {
                    active.Add(key);
                    try { result.AddRange(ResolveInclude(it, Path.GetDirectoryName(full), active)); }
                    finally { active.RemoveAt(active.Count - 1); }
                }
                else result.Add(it);
            }
            return result;
        }
        throw IncludeError(item, $"Did not find definition of domain named {domainName.Name} in file {full}");
    }

    static DomainParseException IncludeError(object item, string message) =>
        SourcePositions.TryGet(item, out var p) ? new(message, p.File, p.Line) : new(message, null, 0);
}
