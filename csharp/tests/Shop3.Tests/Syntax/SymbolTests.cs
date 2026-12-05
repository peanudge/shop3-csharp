using Shop3.Syntax;

namespace Shop3.Tests.Syntax;

public class SymbolTests
{
    [Fact] public void Intern_SameName_SameInstance() => Assert.Same(Symbol.Intern("AT"), Symbol.Intern("AT"));

    [Fact] public void Flags()
    {
        Assert.True(Symbol.Intern("?X").IsVariable);
        Assert.True(Symbol.Intern("?_X").IsAnonymousVariable);
        Assert.True(Symbol.Intern("!!INOP").IsInternal && Symbol.Intern("!!INOP").IsPrimitive);
        Assert.False(Symbol.Intern("!MOVE").IsInternal);
        Assert.NotSame(Symbol.Keyword("FIRST"), Symbol.Intern("FIRST"));
    }

    [Fact] public void Keyword_IsKeywordAndInterned()
    {
        Assert.True(Symbol.Keyword("FIRST").IsKeyword);
        Assert.Same(Symbol.Keyword("FIRST"), Symbol.Keyword("FIRST"));
        Assert.False(Symbol.Intern("FIRST").IsKeyword);
    }

    [Fact] public void NilAndT_AreInterned()
    {
        Assert.Same(Symbol.Nil, Symbol.Intern("NIL"));
        Assert.Same(Symbol.T, Symbol.Intern("T"));
        Assert.Equal("NIL", Symbol.Nil.ToString());
    }
}
