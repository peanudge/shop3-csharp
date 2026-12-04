using Shop3.Evaluation;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Evaluation;

public class EvaluatorTests
{
    static object Eval(string s) => new Evaluator(new FunctionRegistry()).Eval(R(s));
    static string Show(string s) => P(Eval(s));

    [Fact] public void Arithmetic() => Assert.Equal(20.0f, Eval("(* .1 200)"));
    [Fact] public void NaryAndUnary() { Assert.Equal(6L, Eval("(+ 1 2 3)")); Assert.Equal(-5L, Eval("(- 5)")); Assert.Equal(new Ratio(1, 2), Eval("(/ 2)")); Assert.Equal(7L, Eval("(- 10 1 2)")); }
    [Fact] public void IncDecMaxMinAbsFloat() { Assert.Equal(4L, Eval("(1+ 3)")); Assert.Equal(2L, Eval("(1- 3)")); Assert.Equal(9L, Eval("(max 1 9 3)")); Assert.Equal(1L, Eval("(min 1 9 3)")); Assert.Equal(3L, Eval("(abs -3)")); Assert.Equal(3.0f, Eval("(float 3)")); }
    [Fact] public void Comparisons() { Assert.Equal(Symbol.T, Eval("(< 1 2 3)")); Assert.Equal(Symbol.Nil, Eval("(< 1 3 2)")); Assert.Equal(Symbol.T, Eval("(= 2 2.0)")); Assert.Equal(Symbol.T, Eval("(/= 1 2)")); Assert.Equal(Symbol.T, Eval("(>= 3 3)")); }
    [Fact] public void EqualityPredicates() { Assert.Equal(Symbol.T, Eval("(eq 'a 'a)")); Assert.Equal(Symbol.T, Eval("(equal '(1 2) '(1 2))")); Assert.Equal(Symbol.Nil, Eval("(eql 1 1.0)")); Assert.Equal(Symbol.T, Eval("(equalp \"AB\" \"ab\")")); Assert.Equal(Symbol.T, Eval("(null nil)")); Assert.Equal(Symbol.T, Eval("(not nil)")); }
    [Fact] public void MemberWithQuotedList() => Assert.NotSame(Symbol.Nil, Eval("(member 'b '(a b c))"));
    [Fact] public void MemberReturnsTail() => Assert.Equal("(B C)", Show("(member 'b '(a b c))"));
    [Fact] public void MemberMissing() => Assert.Same(Symbol.Nil, Eval("(member 'z '(a b c))"));
    [Fact] public void ListOps()
    {
        Assert.Equal("(1 2 3)", Show("(cons 1 '(2 3))"));
        Assert.Equal("(1 2 . 3)", Show("(list* 1 2 3)"));
        Assert.Equal("(1 2)", Show("(list 1 2)"));
        Assert.Equal("1", Show("(car '(1 2))")); Assert.Equal("(2)", Show("(cdr '(1 2))"));
        Assert.Equal("2", Show("(second '(1 2 3))")); Assert.Equal("3", Show("(third '(1 2 3))"));
        Assert.Equal("(2 3)", Show("(rest '(1 2 3))")); Assert.Equal("1", Show("(first '(1 2 3))"));
        Assert.Equal("3", Show("(length '(1 2 3))"));
        Assert.Equal("(1 2 3 4)", Show("(append '(1 2) '(3) '(4))"));
        Assert.Equal("(3 2 1)", Show("(reverse '(1 2 3))"));
        Assert.Equal("c", Show("(nth 2 '(a b c))").ToLowerInvariant());
        Assert.Equal("NIL", Show("(car nil)"));
    }
    [Fact] public void SpecialForms()
    {
        Assert.Equal(1L, Eval("(if t 1 2)")); Assert.Equal(2L, Eval("(if nil 1 2)")); Assert.Same(Symbol.Nil, Eval("(if nil 1)"));
        Assert.Equal(3L, Eval("(when t 1 3)")); Assert.Same(Symbol.Nil, Eval("(when nil 1)"));
        Assert.Equal(1L, Eval("(unless nil 1)"));
        Assert.Equal(2L, Eval("(and 1 2)")); Assert.Same(Symbol.Nil, Eval("(and 1 nil 2)")); Assert.Equal(Symbol.T, Eval("(and)"));
        Assert.Equal(1L, Eval("(or nil 1 2)")); Assert.Same(Symbol.Nil, Eval("(or)"));
        Assert.Equal(3L, Eval("(progn 1 2 3)"));
        Assert.Equal("(A B)", Show("(quote (a b))"));
    }
    [Fact] public void ShortCircuit() => Assert.Equal(1L, Eval("(or 1 (error \"boom\"))"));
    [Fact] public void ZeroIsTrue() => Assert.Equal(1L, Eval("(if 0 1 2)"));
    // SBCL: "The variable #:?TOX579 is unbound." (final review C2). A quoted variable stays data.
    [Fact] public void UnboundVariable_Throws() =>
        Assert.Contains("unbound variable: ?X", Assert.Throws<ShopEvaluationException>(() => Eval("?x")).Message);
    [Fact] public void QuotedVariable_IsData() => Assert.Same(Symbol.Intern("?X"), Eval("'?x"));
    [Fact] public void Format_ToString()
    {
        Assert.Equal("a=FOO b=\"hi\" c=42\n", Eval("(format nil \"a=~a b=~s c=~d~%\" 'foo \"hi\" 42)"));
        Assert.Equal("x 1.5 (1 2)", Eval("(format nil \"~a ~a ~a\" \"x\" 1.5 '(1 2))"));
    }
    [Fact] public void Format_ToTerminal()
    {
        var old = Console.Out; var sw = new StringWriter(); Console.SetOut(sw);
        try { Assert.Same(Symbol.Nil, Eval("(format t \"hi ~a~%\" 1)")); } finally { Console.SetOut(old); }
        Assert.Equal("hi 1\n", sw.ToString());
    }
    [Fact] public void ErrorThrows() => Assert.Throws<ShopEvaluationException>(() => Eval("(error \"bad ~a\" 1)"));
    [Fact] public void RegisteredTypedDelegate()
    {
        var reg = new FunctionRegistry(); reg.Register("dist", (Func<long, long, long>)((a, b) => Math.Abs(a - b)));
        Assert.Equal(3L, new Evaluator(reg).Eval(R("(dist 5 2)")));
    }
    [Fact] public void TypedDelegate_BoolStringIntDouble()
    {
        var reg = new FunctionRegistry();
        reg.Register("big", (Func<double, bool>)(d => d > 1.5));
        reg.Register("nm", (Func<string, string>)(s => s + "x"));
        reg.Register("cnt", (Func<int>)(() => 7));
        reg.Register("half", (Func<double, double>)(d => d / 2));
        var ev = new Evaluator(reg);
        Assert.Equal(Symbol.T, ev.Eval(R("(big 2)")));
        Assert.Same(Symbol.Intern("ABX"), ev.Eval(R("(nm 'ab)")));
        Assert.Equal(7L, ev.Eval(R("(cnt)")));
        Assert.Equal(1.0, ev.Eval(R("(half 2)")));
    }
    [Fact] public void TypedDelegate_UnsupportedParamType() =>
        Assert.Throws<ArgumentException>(() => new FunctionRegistry().Register("f", (Func<DateTime, long>)(d => 1)));
    [Fact] public void RegistryParentFallback()
    {
        var parent = new FunctionRegistry(); parent.Register("one", (Func<long>)(() => 1));
        var child = new FunctionRegistry { Parent = parent };
        Assert.Equal(1L, new Evaluator(child).Eval(R("(one)")));
        Assert.False(parent.TryGet(Symbol.Intern("NOPE"), out _));
    }
    [Fact] public void SortPredicateFunctionObject() => Assert.Equal(Symbol.T, Eval("(funcall #'> 3 2)"));
    [Fact] public void FunctionYieldsCallable()
    {
        var ev = new Evaluator(new FunctionRegistry());
        var f = Assert.IsType<LispFunction>(ev.Eval(R("#'>")));
        Assert.Equal(Symbol.T, f([3L, 2L]));
    }
    [Fact] public void ApplyAndCall()
    {
        Assert.Equal(6L, Eval("(apply #'+ 1 '(2 3))"));
        Assert.Equal(Symbol.T, Eval("(call < 1 3)"));
    }
    [Fact] public void Validate_AcceptsSupported()
    {
        var ev = new Evaluator(new FunctionRegistry());
        ev.Validate(R("(if (call < ?x 3) (+ ?x 1) (list 'a \"s\" :k))"), "test");
        ev.Validate(R("(funcall #'> 1 2)"), "test");
    }
    [Fact] public void Validate_RejectsLet() => Assert.Throws<UnsupportedLispException>(() => new Evaluator(new()).Validate(R("(let ((x 1)) x)"), "test"));
    [Fact] public void Validate_RejectsLetMessage()
    {
        var ex = Assert.Throws<UnsupportedLispException>(() => new Evaluator(new()).Validate(R("(let ((x 1)) x)"), "test"));
        Assert.Contains("unsupported Lisp form: LET", ex.Message);
    }
    [Fact] public void Validate_RejectsUnknownFunction()
    {
        var ex = Assert.Throws<UnsupportedLispException>(() => new Evaluator(new()).Validate(R("(distance 1 2)"), "test"));
        Assert.Contains("DISTANCE", ex.Message);
    }
    [Fact] public void Validate_NestedUnknownReportsPosition()
    {
        var forms = SExprReader.ReadAll("\n\n(if t\n (+ 1 (mystery 2)))", "dom.lisp");
        var ex = Assert.Throws<UnsupportedLispException>(() => new Evaluator(new()).Validate(forms[0], "test"));
        Assert.Equal("dom.lisp", ex.File); Assert.Equal(4, ex.Line);
    }
    [Fact] public void Validate_FormWithoutPositionFallsBackToEnclosing()
    {
        var forms = SExprReader.ReadAll("\n\n(if t nil)", "dom.lisp");
        var outer = (Cons)forms[0];
        var generated = Lisp.List(Symbol.Intern("MYSTERY"), 2L);
        ((Cons)((Cons)outer.Cdr).Cdr).Car = generated; // (if t (mystery 2))
        Assert.False(SourcePositions.TryGet(generated, out _));
        var ex = Assert.Throws<UnsupportedLispException>(() => new Evaluator(new()).Validate(outer, "test"));
        Assert.Equal("dom.lisp", ex.File); Assert.Equal(3, ex.Line);
    }
    [Fact] public void Validate_ForbiddenFormWithoutPositionFallsBackToEnclosing()
    {
        var forms = SExprReader.ReadAll("\n(progn nil)", "dom.lisp");
        var outer = (Cons)forms[0];
        ((Cons)outer.Cdr).Car = Lisp.List(Symbol.Intern("LET"), Symbol.Nil);
        var ex = Assert.Throws<UnsupportedLispException>(() => new Evaluator(new()).Validate(outer, "test"));
        Assert.Equal("dom.lisp", ex.File); Assert.Equal(2, ex.Line);
    }
    [Theory]
    [InlineData("(format t \"~&x\")")] [InlineData("(format t \"~10a\" 1)")] [InlineData("(format t \"~a ~a\" 1)")]
    [InlineData("(format t 5)")] [InlineData("(error \"~a\")")] [InlineData("(error 5)")] [InlineData("(format nil \"abc~\")")]
    public void Validate_RejectsBadFormatStrings(string s)
    {
        var ex = Assert.Throws<UnsupportedLispException>(() => new Evaluator(new()).Validate(SExprReader.ReadAll("\n" + s, "d.lisp")[0], "t"));
        Assert.Equal("d.lisp", ex.File); Assert.Equal(2, ex.Line);
    }
    [Theory]
    [InlineData("(format t \"~A ~s ~D ~% ~~\" 1 2 3)")] [InlineData("(format nil \"x\")")] [InlineData("(error \"bad ~a\" ?x)")]
    [InlineData("(format t ?ctl 1)")]
    public void Validate_AcceptsGoodFormatStrings(string s) => new Evaluator(new()).Validate(R(s), "t");
    // shop3/tests/misc.lisp: (eval (error '%bad-backtrack-cond)) names a condition type instead of a control string.
    [Fact] public void Error_WithConditionTypeSymbol_ValidatesAndThrows()
    {
        var ev = new Evaluator(new());
        ev.Validate(R("(error '%bad-backtrack-cond)"), "t");
        var ex = Assert.Throws<ShopEvaluationException>(() => ev.Eval(R("(error '%bad-backtrack-cond)")));
        Assert.Contains("%BAD-BACKTRACK-COND", ex.Message);
    }
    [Fact] public void Validate_AcceptsRegistered()
    {
        var reg = new FunctionRegistry(); reg.Register("dist", (Func<long, long, long>)((a, b) => a));
        new Evaluator(reg).Validate(R("(dist 1 2)"), "t");
    }
    [Fact] public void Validate_FunctionRequiresKnown()
    {
        var ev = new Evaluator(new());
        ev.Validate(R("#'>"), "t");
        Assert.Throws<UnsupportedLispException>(() => ev.Validate(R("#'nosuch"), "t"));
    }
    [Fact] public void Validate_QuotedDataNotWalked() => new Evaluator(new()).Validate(R("(quote (let foo))"), "t");
    [Theory]
    [InlineData("(setf x 1)")] [InlineData("(lambda (x) x)")] [InlineData("(loop)")] [InlineData("(defun f ())")] [InlineData("(setq x 1)")]
    public void Validate_RejectsForbidden(string s) => Assert.Throws<UnsupportedLispException>(() => new Evaluator(new()).Validate(R(s), "t"));
}
