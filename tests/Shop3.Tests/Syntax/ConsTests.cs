using System.Numerics;
using Shop3.Syntax;

namespace Shop3.Tests.Syntax;

public class ConsTests
{
    static Symbol S(string n) => Symbol.Intern(n);

    [Fact] public void List_Empty_IsNil() => Assert.Same(Symbol.Nil, Lisp.List());
    [Fact] public void Equal_IsStructural() => Assert.True(Lisp.Equal(Lisp.List(S("A"), 1L), Lisp.List(S("A"), 1L)));
    [Fact] public void Eql_DistinguishesNumberTypes() => Assert.False(Lisp.Eql(1L, 1.0f));
    // CL EQUALP compares characters with CHAR-EQUAL (case-insensitive); EQUAL with EQL (ledger 85, M9).
    [Fact] public void EqualP_CharsCaseInsensitive()
    {
        Assert.True(Lisp.EqualP('a', 'A'));
        Assert.True(Lisp.EqualP(Lisp.List('x'), Lisp.List('X')));
        Assert.False(Lisp.EqualP('a', 'b'));
        Assert.False(Lisp.Equal('a', 'A'));
    }

    [Fact] public void EqualP_ComparesNumbersByValue() => Assert.True(Lisp.EqualP(1L, 1.0f));

    [Fact] public void Eql_ConsIsReferenceAndNumbersByValue()
    {
        Assert.False(Lisp.Eql(Lisp.List(1L), Lisp.List(1L)));
        Assert.True(Lisp.Eql(5L, 5L));
        Assert.True(Lisp.Eql(S("A"), S("A")));
    }

    [Fact] public void Equal_StringsByValueCaseSensitive()
    {
        Assert.True(Lisp.Equal("abc", "abc"));
        Assert.False(Lisp.Equal("abc", "ABC"));
        Assert.False(Lisp.Equal(1L, 1.0f));
    }

    [Fact] public void EqualP_StringsCaseInsensitiveAndConsStructural()
    {
        Assert.True(Lisp.EqualP("abc", "ABC"));
        Assert.True(Lisp.EqualP(Lisp.List("a", 1L), Lisp.List("A", 1.0)));
        Assert.True(Lisp.EqualP(new BigInteger(3), 3L));
        Assert.False(Lisp.EqualP(1L, 2L));
    }

    [Fact] public void ListStar_BuildsDottedTail()
    {
        var l = (Cons)Lisp.ListStar(1L, 2L, 3L);
        Assert.Equal(1L, l.Car);
        Assert.Equal(2L, ((Cons)l.Cdr).Car);
        Assert.Equal(3L, ((Cons)l.Cdr).Cdr);
        Assert.False(Lisp.IsList(l));
    }

    [Fact] public void Iterate_Length_Reverse_IsNil_IsList()
    {
        var l = Lisp.List(1L, 2L, 3L);
        Assert.Equal(new object[] { 1L, 2L, 3L }, Lisp.Iterate(l).ToArray());
        Assert.Equal(3, Lisp.Length(l));
        Assert.Equal(0, Lisp.Length(Symbol.Nil));
        Assert.True(Lisp.Equal(Lisp.List(3L, 2L, 1L), Lisp.Reverse(l)));
        Assert.Same(Symbol.Nil, Lisp.Reverse(Symbol.Nil));
        Assert.True(Lisp.IsNil(Symbol.Nil));
        Assert.False(Lisp.IsNil(l));
        Assert.True(Lisp.IsList(l));
        Assert.True(Lisp.IsList(Symbol.Nil));
        Assert.False(Lisp.IsList(5L));
    }
}
