using Shop3.Syntax;

namespace Shop3.Building;

/// <summary>
/// One PDDL-style type hierarchy for the builder (ADR-026). Every type is made here, so registering the hierarchy
/// with <see cref="DomainBuilder.Types"/> registers all of them: none can be left out. Types stay readable after they
/// become atoms (<see cref="Types"/>, <see cref="SubtypesOf"/>), for tools built on top of the builder.
/// <para>A hierarchy only grows: types can be added at any time and are never removed or changed. A domain or problem
/// reads it when it is built (<see cref="DomainBuilder.Build"/> writes the <c>(:types ...)</c> item from the types
/// made so far), so make every type before building. It is not thread-safe: make the types on one thread, or before
/// sharing it; reading it from several threads once no more types are added is safe.</para>
/// </summary>
public sealed class TypeHierarchy
{
    readonly List<TypeSpec> types = [];

    /// <summary>The types in the order they were made.</summary>
    public IReadOnlyList<TypeSpec> Types => types;

    /// <summary>
    /// Makes the type <paramref name="name"/> under <paramref name="parent"/> (made earlier in this hierarchy), or
    /// directly under PDDL's <c>object</c> when it is omitted. <c>object</c> itself cannot be made.
    /// </summary>
    public TypeSpec Type(string name, TypeSpec? parent = null)
    {
        var symbol = Dsl.ToSymbol(name, "type name");
        if (symbol.IsKeyword || Lisp.IsNil(symbol))
            throw new ArgumentException($"type name '{name}' must be a plain symbol", nameof(name));
        if (symbol.Name == "OBJECT")
            throw new ArgumentException("type name 'object' is PDDL's top type: leave out parent instead of making it", nameof(name));
        if (types.Any(t => ReferenceEquals(t.Symbol, symbol)))
            throw new ArgumentException($"type {symbol.Name} is already in this hierarchy", nameof(name));
        if (parent is not null && !Contains(parent))
            throw new ArgumentException($"parent type {parent.Name} of {symbol.Name} belongs to another TypeHierarchy", nameof(parent));
        var type = new TypeSpec(symbol, parent, this);
        types.Add(type);
        return type;
    }

    /// <summary>Was <paramref name="type"/> made by this hierarchy?</summary>
    public bool Contains(TypeSpec type) => ReferenceEquals(type?.Hierarchy, this);

    /// <summary>Every type below <paramref name="type"/>, at any depth, in the order they were made.</summary>
    public IReadOnlyList<TypeSpec> SubtypesOf(TypeSpec type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (!Contains(type)) throw new ArgumentException($"type {type.Name} belongs to another TypeHierarchy", nameof(type));
        return [.. types.Where(t => t != type && t.IsUnder(type))];
    }
}

/// <summary>A type of a <see cref="TypeHierarchy"/>. Compared by reference: the same name in another hierarchy is another type.</summary>
public sealed class TypeSpec
{
    internal TypeSpec(Symbol symbol, TypeSpec? parent, TypeHierarchy hierarchy)
    {
        Symbol = symbol;
        Parent = parent;
        Hierarchy = hierarchy;
    }

    /// <summary>The Lisp symbol name, upper-cased as SHOP3 prints it (<c>"ROOM"</c>).</summary>
    public string Name => Symbol.Name;

    /// <summary>The type directly above, or null under PDDL's <c>object</c>.</summary>
    public TypeSpec? Parent { get; }

    /// <summary>The hierarchy that made this type.</summary>
    public TypeHierarchy Hierarchy { get; }

    internal Symbol Symbol { get; }

    /// <summary>Is this type <paramref name="ancestor"/> or below it?</summary>
    internal bool IsUnder(TypeSpec ancestor)
    {
        for (var t = this; t is not null; t = t.Parent)
            if (t == ancestor) return true;
        return false;
    }

    public override string ToString() => Name;
}
