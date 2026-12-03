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

    /// <summary>
    /// Domain-local C# functions (the builder's lambdas and named functions). Planning resolves function names here
    /// first, then in the library's <see cref="Shop3Library.Functions"/>. Read-only (<see cref="FunctionRegistry.IsReadOnly"/>)
    /// for a domain made by <c>DomainBuilder.Build</c>.
    /// </summary>
    public FunctionRegistry LocalFunctions { get; } = new();

    /// <summary>The tasks that have methods.</summary>
    public IReadOnlyCollection<Symbol> MethodTasks => methods.Keys;

    /// <summary>The predicates that have axioms.</summary>
    public IReadOnlyCollection<Symbol> AxiomPredicates => axioms.Keys;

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
