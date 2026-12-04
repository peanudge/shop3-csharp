using System.Collections.Concurrent;

namespace Shop3.Syntax;

/// <summary>
/// An interned Lisp symbol. <see cref="Intern"/> and <see cref="Keyword"/> take the name exactly as stored, i.e. as
/// the reader upper-cases it (<c>"PLATE1"</c>); <c>Symbol.Intern("plate1")</c> is a different symbol that no domain
/// text can name. From C#, prefer <see cref="Of"/>, which upper-cases like the reader.
/// </summary>
public sealed class Symbol
{
    // Declared before Nil/T: static initializers run in textual order.
    static readonly ConcurrentDictionary<string, Symbol> Table = new();
    static readonly ConcurrentDictionary<string, Symbol> KeywordTable = new();

    public static readonly Symbol Nil = Intern("NIL");
    public static readonly Symbol T = Intern("T");

    /// <summary>
    /// SHOP3's own no-op <c>SHOP::!!INOP</c>, which <c>defdomain</c> defines (io/input.lisp:689), empty task networks
    /// expand to (:635), GET-IMMEDIATE-LIST treats as immediate (search.lisp:433) and STRIP-NOPS drops
    /// (task-reductions.lisp:485). Uninterned, so the reader never produces it: a domain's own <c>!!inop</c> is
    /// <c>SHOP-USER::!!INOP</c> in the Lisp, an ordinary internal operator that stays in the plan. It is kept out of
    /// the intern table but reports <see cref="IsInterned"/> true, because the Lisp symbol is interned (in SHOP).
    /// </summary>
    internal static readonly Symbol ShopInop = new("!!INOP", false, isInterned: true);

    Symbol(string name, bool isKeyword, bool isInterned = true)
    {
        Name = name;
        IsKeyword = isKeyword;
        IsInterned = isInterned;
    }

    public string Name { get; }
    public bool IsKeyword { get; }
    /// <summary>
    /// Whether the Lisp symbol is interned: false exactly for <see cref="MakeUninterned"/> symbols (gensyms: generated
    /// method labels, standardized variables). True for reader symbols, keywords and SHOP3's own <c>!!inop</c>.
    /// </summary>
    public bool IsInterned { get; }
    public bool IsVariable => !IsKeyword && Name.StartsWith('?');
    public bool IsAnonymousVariable => !IsKeyword && Name.StartsWith("?_", StringComparison.Ordinal);
    public bool IsPrimitive => !IsKeyword && Name.StartsWith('!');
    public bool IsInternal => !IsKeyword && Name.StartsWith("!!", StringComparison.Ordinal);

    /// <summary>The symbol with exactly this (already upper-cased) name. See <see cref="Of"/> for reader-style names.</summary>
    public static Symbol Intern(string name) => Table.GetOrAdd(name, n => new Symbol(n, false));

    /// <summary>
    /// The symbol the reader would produce for <paramref name="name"/>: upper-cased (invariant culture), and a keyword
    /// when it starts with <c>:</c>. <c>Symbol.Of("plate1")</c> is the domain text's <c>plate1</c>.
    /// </summary>
    public static Symbol Of(string name) =>
        name.StartsWith(':') ? Keyword(name[1..].ToUpperInvariant()) : Intern(name.ToUpperInvariant());

    /// <summary>A fresh symbol not entered in the intern table (like GENSYM); flags derive from the name.</summary>
    public static Symbol MakeUninterned(string name) => new(name, false, isInterned: false);

    public static Symbol Keyword(string name) => KeywordTable.GetOrAdd(name, n => new Symbol(n, true));

    public override string ToString() => IsKeyword ? ":" + Name : Name;
}
