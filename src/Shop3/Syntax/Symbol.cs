using System.Collections.Concurrent;

namespace Shop3.Syntax;

/// <summary>An interned Lisp symbol. Callers pass already upper-cased names.</summary>
public sealed class Symbol
{
    // Declared before Nil/T: static initializers run in textual order.
    static readonly ConcurrentDictionary<string, Symbol> Table = new();
    static readonly ConcurrentDictionary<string, Symbol> KeywordTable = new();

    public static readonly Symbol Nil = Intern("NIL");
    public static readonly Symbol T = Intern("T");

    Symbol(string name, bool isKeyword)
    {
        Name = name;
        IsKeyword = isKeyword;
    }

    public string Name { get; }
    public bool IsKeyword { get; }
    public bool IsVariable => !IsKeyword && Name.StartsWith('?');
    public bool IsAnonymousVariable => !IsKeyword && Name.StartsWith("?_", StringComparison.Ordinal);
    public bool IsPrimitive => !IsKeyword && Name.StartsWith('!');
    public bool IsInternal => !IsKeyword && Name.StartsWith("!!", StringComparison.Ordinal);

    public static Symbol Intern(string name) => Table.GetOrAdd(name, n => new Symbol(n, false));

    /// <summary>A fresh symbol not entered in the intern table (like GENSYM); flags derive from the name.</summary>
    public static Symbol MakeUninterned(string name) => new(name, false);

    public static Symbol Keyword(string name) => KeywordTable.GetOrAdd(name, n => new Symbol(n, true));

    public override string ToString() => IsKeyword ? ":" + Name : Name;
}
