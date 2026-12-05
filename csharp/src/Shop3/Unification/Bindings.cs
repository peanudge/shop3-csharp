using Shop3.Syntax;

namespace Shop3.Unification;

/// <summary>Immutable binding list; newest binding first (as Lisp ACONS/PUSH).</summary>
internal sealed class Bindings
{
    public static readonly Bindings Empty = new(null, null, null);

    readonly Symbol? _var;
    readonly object? _value;
    readonly Bindings? _next;

    Bindings(Symbol? v, object? value, Bindings? next)
    {
        _var = v;
        _value = value;
        _next = next;
    }

    public bool IsEmpty => _var is null;

    public Bindings Bind(Symbol v, object value) => new(v, value, this);

    public bool TryLookup(Symbol v, out object value)
    {
        for (var b = this; b._var is not null; b = b._next!)
        {
            if (ReferenceEquals(b._var, v)) { value = b._value!; return true; }
        }
        value = Symbol.Nil;
        return false;
    }

    public IEnumerable<(Symbol, object)> Pairs
    {
        get
        {
            for (var b = this; b._var is not null; b = b._next!)
                yield return (b._var, b._value!);
        }
    }
}
