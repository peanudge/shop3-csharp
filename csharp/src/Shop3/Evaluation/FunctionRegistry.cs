using System.Numerics;
using System.Reflection;
using Shop3.Syntax;

namespace Shop3.Evaluation;

public delegate object LispFunction(object[] args);

/// <summary>Named C# functions callable from Lisp expressions in domains.</summary>
public sealed class FunctionRegistry
{
    readonly Dictionary<Symbol, LispFunction> functions;

    /// <summary>An empty registry.</summary>
    public FunctionRegistry() => functions = [];

    FunctionRegistry(Dictionary<Symbol, LispFunction> shared) => functions = shared;

    internal bool IsEmpty => functions.Count == 0;

    /// <summary>
    /// A view of this registry's own functions (not a copy: later registrations show) that falls back to
    /// <paramref name="parent"/>. Lets a domain's functions chain to a library's without mutating the domain.
    /// </summary>
    internal FunctionRegistry Over(FunctionRegistry parent) => new(functions) { Parent = parent };

    /// <summary>Registry consulted when a name is not found here. Fixed once the registry is read-only.</summary>
    public FunctionRegistry? Parent
    {
        get => parent;
        set
        {
            ThrowIfReadOnly("a parent");
            parent = value;
        }
    }

    FunctionRegistry? parent;

    /// <summary>True once frozen (a built domain's <c>LocalFunctions</c>): <c>Register</c> then throws.</summary>
    public bool IsReadOnly { get; private set; }

    internal void Freeze() => IsReadOnly = true;

    /// <summary>
    /// Registers a raw function. Its arguments arrive as the engine's values; its result may use C# <c>int</c> (and
    /// other small integer types) anywhere, which are converted to Lisp integers (<c>long</c>).
    /// </summary>
    public void Register(string name, LispFunction fn)
    {
        ThrowIfReadOnly(name);
        functions[Symbol.Intern(name.ToUpperInvariant())] = args => Lisp.Canonicalize(fn(args));
    }

    void ThrowIfReadOnly(string name)
    {
        if (IsReadOnly)
            throw new InvalidOperationException($"cannot register {name}: this function registry is read-only (a built domain's functions are fixed by Build)");
    }

    public void Register(string name, Delegate fn)
    {
        ThrowIfReadOnly(name);
        if (fn is LispFunction lf) { Register(name, lf); return; }
        var method = fn.Method;
        var ps = method.GetParameters();
        foreach (var p in ps)
            if (!IsSupportedParam(p.ParameterType))
                throw new ArgumentException($"unsupported parameter type {p.ParameterType} for function {name}");
        if (!IsSupportedReturn(method.ReturnType))
            throw new ArgumentException($"unsupported return type {method.ReturnType} for function {name}");
        string upper = name.ToUpperInvariant();
        Register(name, args =>
        {
            if (args.Length != ps.Length)
                throw new ShopEvaluationException($"{upper}: expected {ps.Length} argument(s), got {args.Length}");
            var converted = new object?[ps.Length];
            for (int i = 0; i < ps.Length; i++) converted[i] = ConvertArg(upper, args[i], ps[i].ParameterType);
            object? result;
            try { result = fn.DynamicInvoke(converted); }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                throw;
            }
            return ConvertResult(result, method.ReturnType);
        });
    }

    public bool TryGet(Symbol name, out LispFunction fn)
    {
        for (var r = this; r != null; r = r.Parent)
            if (r.functions.TryGetValue(name, out fn!)) return true;
        fn = null!;
        return false;
    }

    static bool IsNumeric(Type t) =>
        t == typeof(long) || t == typeof(int) || t == typeof(double) || t == typeof(float);

    static bool IsSupportedParam(Type t) =>
        IsNumeric(t) || t == typeof(string) || t == typeof(Symbol) || t == typeof(object);

    static bool IsSupportedReturn(Type t) =>
        IsNumeric(t) || t == typeof(string) || t == typeof(Symbol) || t == typeof(object) || t == typeof(bool)
        || t == typeof(void) || t == typeof(short) || t == typeof(byte) || t == typeof(uint) || t == typeof(BigInteger);

    static object ConvertArg(string fname, object arg, Type t)
    {
        if (t == typeof(object)) return arg;
        if (t == typeof(Symbol))
            return arg as Symbol ?? throw Bad(fname, arg, "a symbol");
        if (t == typeof(string))
            return arg switch
            {
                string s => s,
                Symbol s => s.Name,
                _ => throw Bad(fname, arg, "a string or symbol"),
            };
        if (!Numbers.IsNumber(arg)) throw Bad(fname, arg, "a number");
        if (t == typeof(double)) return Numbers.ToDouble(arg);
        if (t == typeof(float)) return Numbers.ToFloat(arg);
        long l = arg switch
        {
            long x => x,
            int x => x,
            BigInteger b when b >= long.MinValue && b <= long.MaxValue => (long)b,
            _ => throw Bad(fname, arg, "an integer"),
        };
        if (t == typeof(long)) return l;
        if (l < int.MinValue || l > int.MaxValue) throw Bad(fname, arg, "a 32-bit integer");
        return (int)l;
    }

    static ShopEvaluationException Bad(string fname, object arg, string expected) =>
        new($"{fname}: argument {SExprPrinter.Print(arg)} is not {expected}");

    static object ConvertResult(object? r, Type t)
    {
        if (t == typeof(void) || r is null) return Symbol.Nil;
        return r switch
        {
            bool b => b ? Symbol.T : Symbol.Nil,
            string s => Symbol.Intern(s.ToUpperInvariant()),
            int i => (long)i,
            short i => (long)i,
            byte i => (long)i,
            uint i => (long)i,
            _ => r,
        };
    }
}
