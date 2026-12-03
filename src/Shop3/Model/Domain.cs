using Shop3.Evaluation;
using Shop3.Syntax;

namespace Shop3.Model;

/// <summary>A parsed planning domain. Methods and axioms are kept in source order.</summary>
public sealed class Domain(string name, object options)
{
    static readonly IReadOnlyList<MethodDef> NoMethods = [];
    static readonly IReadOnlyList<AxiomDef> NoAxioms = [];

    readonly Dictionary<Symbol, OperatorDef> operators = new();
    readonly Dictionary<Symbol, List<MethodDef>> methods = new();
    readonly Dictionary<Symbol, List<AxiomDef>> axioms = new();

    public string Name { get; } = name;

    /// <summary>The domain header plist (everything after the name in <c>(defdomain (name . options) ...)</c>), unmodified.</summary>
    public object Options { get; } = options;

    public IReadOnlyDictionary<Symbol, OperatorDef> Operators => operators;

    /// <summary>Domain-local Lisp functions; the library registers them.</summary>
    public FunctionRegistry LocalFunctions { get; } = new();

    public IReadOnlyList<MethodDef> MethodsFor(Symbol task) => methods.TryGetValue(task, out var l) ? l : NoMethods;

    public IReadOnlyList<AxiomDef> AxiomsFor(Symbol predicate) => axioms.TryGetValue(predicate, out var l) ? l : NoAxioms;

    internal bool HasOperator(Symbol name) => operators.ContainsKey(name);

    internal void AddOperator(Symbol name, OperatorDef op) => operators[name] = op;

    /// <summary>Items are parsed in reverse, each PUSHed onto the front, which yields source order.</summary>
    internal void PushMethod(Symbol task, MethodDef m)
    {
        if (!methods.TryGetValue(task, out var l)) methods[task] = l = [];
        l.Insert(0, m);
    }

    internal void PushAxiom(Symbol predicate, AxiomDef a)
    {
        if (!axioms.TryGetValue(predicate, out var l)) axioms[predicate] = l = [];
        l.Insert(0, a);
    }
}
