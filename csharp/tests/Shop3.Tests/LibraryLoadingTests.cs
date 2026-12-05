using Shop3.Evaluation;
using Shop3.Parsing;
using Shop3.Syntax;

namespace Shop3.Tests;

public class LibraryLoadingTests
{
    [Fact] public void LoadFile_Delivery()
    {
        var lib = new Shop3Library(); lib.LoadFile(TestPaths.Repo("../docs/getting-started/delivery.lisp"));
        Assert.Equal("MORNING-MAIL", lib.LastProblem!.Name);
        Assert.Equal("DELIVERY", lib.GetDomain("delivery").Name);
    }

    [Fact] public void LoadFile_UnregisteredFunction_FailsWithNameAndLine()
    {
        var ex = Assert.Throws<UnsupportedLispException>(() => new Shop3Library().LoadText("(defdomain d (\n(:method (m ?a ?b) ((call distance ?a ?b)) ())))", "d.lisp"));
        Assert.Contains("DISTANCE", ex.Message); Assert.Equal(2, ex.Line);
    }

    [Fact] public void LoadText_RedefineDomain_ReplacesAndWarns()
    {
        var lib = new Shop3Library();
        lib.LoadText("(defdomain d ((:operator (!a) () ())))"); lib.LoadText("(defdomain d ((:operator (!b) () ())))");
        Assert.True(lib.GetDomain("d").Operators.ContainsKey(Symbol.Intern("!B")));
        Assert.Single(lib.Warnings, w => w.Contains("redefin", StringComparison.OrdinalIgnoreCase));
    }

    [Fact] public void LoadText_RedefineOk_NoWarning()
    {
        var lib = new Shop3Library();
        lib.LoadText("(defdomain (d :redefine-ok t) ((:operator (!a) () ())))"); lib.LoadText("(defdomain (d :redefine-ok t) ((:operator (!b) () ())))");
        Assert.Empty(lib.Warnings);
        lib.LoadText("(defproblem (p :redefine-ok t) d () ((!b)))"); lib.LoadText("(defproblem (p :redefine-ok t) d () ((!b)))");
        Assert.Empty(lib.Warnings);
    }

    [Fact] public void LoadText_RedefineProblem_Warns()
    {
        var lib = new Shop3Library();
        lib.LoadText("(defproblem p d () ((!b)))"); lib.LoadText("(defproblem p d () ((!c)))");
        Assert.Single(lib.Warnings, w => w.Contains("redefin", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("D", lib.GetProblem("P").DomainName);
    }

    [Fact] public void Include_SplicesItems()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "b.lisp"), "(in-package :shop-user)\n(defdomain b ((:operator (!y) () ())))");
            var a = Path.Combine(dir, "a.lisp");
            File.WriteAllText(a, "(defdomain a ((:include b \"b.lisp\") (:operator (!x) () ())))");
            var lib = new Shop3Library(); lib.LoadFile(a);
            var ops = lib.GetDomain("a").Operators;
            Assert.True(ops.ContainsKey(Symbol.Intern("!X")));
            Assert.True(ops.ContainsKey(Symbol.Intern("!Y")));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact] public void Include_DefaultPathFromName_AndLoadTextBaseDirectory()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "b.lisp"), "(defdomain b ((:operator (!y) () ())))");
            var lib = new Shop3Library();
            lib.LoadText("(defdomain a ((:include b)))", "a.lisp", dir);
            Assert.True(lib.GetDomain("a").Operators.ContainsKey(Symbol.Intern("!Y")));
        }
        finally { Directory.Delete(dir, true); }
    }

    // Ledger 70: a cyclic :include recursed until the stack overflowed, which kills the process.
    [Theory]
    [InlineData("(defdomain b (\n(:include c)))", "(defdomain c ((:include b)))")] // b -> c -> b
    [InlineData("(defdomain b (\n(:include b)))", null)]                          // b -> b
    public void Include_Cycle_FailsWithLine(string b, string? c)
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "b.lisp"), b);
            if (c is not null) File.WriteAllText(Path.Combine(dir, "c.lisp"), c);
            var ex = Assert.Throws<DomainParseException>(() => new Shop3Library().LoadText("(defdomain a ((:include b)))", "a.lisp", dir));
            Assert.Contains("cyclic :include", ex.Message);
            Assert.Contains("B", ex.Message);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact] public void Include_MissingFile_FailsWithLine()
    {
        var ex = Assert.Throws<DomainParseException>(() => new Shop3Library().LoadText("(defdomain a (\n(:include nowhere)))", "a.lisp", Path.GetTempPath()));
        Assert.Contains("nowhere", ex.Message); Assert.Equal(2, ex.Line);
    }

    // Ledger 142: SBCL loads a misspelled (defproblme ...) as a call of an undefined function and stops; ignoring it
    // would silently solve the previous problem.
    [Theory]
    [InlineData("defproblme")] [InlineData("defdomian")] [InlineData("make-problme")] [InlineData("shop3:defproblme")]
    public void TopLevelUnknownDefinition_Throws(string head)
    {
        var ex = Assert.Throws<DomainParseException>(() => new Shop3Library().LoadText($"(defdomain d ())\n({head} p d () ())", "x.lisp"));
        Assert.Contains(head.Split(':')[^1].ToUpperInvariant(), ex.Message);
        Assert.Equal("x.lisp", ex.File);
        Assert.Equal(2, ex.Line);
    }

    // Common Lisp and SHOP3 definitions SBCL knows (defun, defparameter, ...) keep the warning: they are real forms
    // the port does not run (C# functions replace defuns).
    [Theory]
    [InlineData("(defun f (x) x)")] [InlineData("(defparameter *p* 1)")] [InlineData("(defmacro m () nil)")]
    [InlineData("(define-condition c (error) ())")] [InlineData("(make-hash-table)")] [InlineData("(defpackage :p)")]
    public void TopLevelKnownLispDefinition_IgnoredWithWarning(string form)
    {
        var lib = new Shop3Library();
        lib.LoadText(form);
        Assert.Single(lib.Warnings);
    }

    [Fact] public void TopLevelFindPlans_IgnoredWithWarning()
    {
        var lib = new Shop3Library();
        lib.LoadText("(defdomain d ()) (find-plans 'p)");
        Assert.Single(lib.Warnings);
        Assert.Contains("FIND-PLANS", lib.Warnings[0]);
        Assert.NotNull(lib.GetDomain("d"));
    }

    [Fact] public void ProblemSet_IsStored()
    {
        var lib = new Shop3Library();
        lib.LoadText("(def-problem-set ps (p1 p2))");
        Assert.Equal(["P1", "P2"], lib.GetProblemSet("ps").ProblemNames);
    }

    [Fact] public void CreateProblem_DoesNotRegister_AndDefaultsName()
    {
        var lib = new Shop3Library();
        var p = lib.CreateProblem("d", [TestPaths.R("(at a)")], TestPaths.R("((!go))"));
        Assert.Equal("ANONYMOUS", p.Name);
        Assert.Throws<KeyNotFoundException>(() => lib.GetProblem("ANONYMOUS"));
        lib.AddProblem(p);
        Assert.Same(p, lib.GetProblem("anonymous")); Assert.Same(p, lib.LastProblem);
    }

    [Fact] public void AllFixtureSourcesParse()
    {
        var root = TestPaths.Repo("tests/fixtures");
        Assert.True(Directory.Exists(root), $"fixture directory missing: {root}");
        var files = Directory.EnumerateFiles(root, "*.lisp", SearchOption.AllDirectories).ToList();
        Assert.NotEmpty(files);
        foreach (var f in files)
        {
            var lib = new Shop3Library();
            // sort.lisp names the Lisp helper TEST-COMPARE in a :sort-by; the loader checks that it exists.
            lib.Functions.Register("test-compare", (Func<object, object, bool>)((_, _) => false));
            // examples/apply-operator-bug.lisp and test-assign-star.lisp call these Lisp functions.
            lib.Functions.Register("pprint-t", (Func<object, bool>)(_ => true));
            lib.Functions.Register("variablep", (Func<object, bool>)(_ => false));
            lib.Functions.Register("print-current-state", (Func<bool>)(() => true));
            // scenarios/lab-robot.lisp: its own (defun can-reach ...), which the loader ignores.
            lib.Functions.Register("can-reach", (Func<object, object, bool>)((_, _) => true));
            lib.LoadFile(f);
        }
    }
}
