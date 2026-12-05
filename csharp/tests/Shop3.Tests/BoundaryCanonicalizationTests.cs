using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Planning;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Tests;

/// <summary>
/// Final review I1: S-expressions built in C# must mean what the reader would produce. A boxed <c>int</c> (or
/// <c>short</c>/<c>byte</c>) is a Lisp integer, i.e. the reader's <c>long</c>; before the fix it silently failed to match.
/// </summary>
public class BoundaryCanonicalizationTests
{
    static readonly Symbol Free = Symbol.Of("free"), S1 = Symbol.Of("s1"), Use = Symbol.Of("!use");

    const string Domain = """
        (defdomain d ((:operator (!use ?s) ((free ?s 3)) () ())
                      (:operator (!use-n ?n) ((count ?n)) () ())
                      (:operator (!three) ((assign ?n (call three)) (free s1 ?n)) () ())
                      (:operator (!digits) ((assign ?l (call digits)) (eval (equal '?l '(1 2 3)))) () ())))
        (defproblem p d ((free s1 3) (count -1)) ((!use s1)))
        """;

    static Shop3Library Lib()
    {
        var lib = new Shop3Library();
        lib.Functions.Register("three", (LispFunction)(_ => 3));
        lib.Functions.Register("digits", (LispFunction)(_ => Lisp.List(1, (short)2, (byte)3)));
        lib.LoadText(Domain);
        return lib;
    }

    [Fact] public void CreateProblem_IntInState_MatchesLongInPrecondition()
    {
        var lib = Lib();
        var p = lib.CreateProblem("d", [Lisp.List(Free, S1, 3)], Lisp.List(Lisp.List(Use, S1)));
        Assert.Single(lib.FindPlans(p).Plans);
    }

    [Fact] public void CreateProblem_IntInTasks_MatchesLongInState()
    {
        var lib = Lib();
        var p = lib.CreateProblem("d", [Lisp.List(Symbol.Of("count"), -1L)], Lisp.List(Lisp.List(Symbol.Of("!use-n"), -1)));
        Assert.Single(lib.FindPlans(p).Plans);
    }

    [Fact] public void AddProblem_IntInState_IsCanonicalized()
    {
        var lib = Lib();
        lib.AddProblem(new Problem("Q", "D", [Lisp.List(Free, S1, 3)], TaskNetOf(Lisp.List(Use, S1))));
        Assert.Single(lib.FindPlans("q").Plans);
    }

    [Fact] public void PlanOptionsTasks_Int_IsCanonicalized()
    {
        var lib = Lib();
        var tasks = TaskNetOf(Lisp.List(Symbol.Of("!use-n"), -1));
        Assert.Single(lib.FindPlans(lib.LastProblem!, new PlanOptions { Tasks = tasks }).Plans);
    }

    [Fact] public void RawLispFunction_IntResults_AreCanonicalized()
    {
        var lib = Lib();
        Assert.Single(lib.FindPlans(lib.LastProblem!, new PlanOptions { Tasks = TaskNetOf(Lisp.List(Symbol.Of("!three"))) }).Plans);
        Assert.Single(lib.FindPlans(lib.LastProblem!, new PlanOptions { Tasks = TaskNetOf(Lisp.List(Symbol.Of("!digits"))) }).Plans);
    }

    // Safety net for paths that skip canonicalization: EQL/EQUAL and the state hash treat int as long.
    [Fact] public void Eql_IntEqualsLong()
    {
        Assert.True(Lisp.Eql(3, 3L));
        Assert.True(Lisp.Equal(Lisp.List(Free, -1), Lisp.List(Free, -1L)));
        Assert.False(Lisp.Eql(3, 3.0f));
        Assert.True(new MixedState([Lisp.List(Free, -1L)]).Contains(Lisp.List(Free, -1)));
    }

    [Fact] public void SymbolOf_UpperCasesLikeTheReader()
    {
        Assert.Same(SExprReader.ReadOne("plate1"), Symbol.Of("plate1"));
        Assert.Same(Symbol.Keyword("K"), Symbol.Of(":k"));
    }

    static object TaskNetOf(object task) =>
        Lisp.List(Symbol.Keyword("ORDERED"), new Cons(Symbol.Keyword("TASK"), task));
}
