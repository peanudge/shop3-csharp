using Shop3.Parsing;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Parsing;

public class ProblemParserTests
{
    static string P1(object x) => SExprPrinter.Prin1(x);

    [Fact] public void LegacyAndNewProblemForms_Agree()
    {
        var a = ProblemParser.Parse(R("(defproblem p1 dom ((at a)) ((go)))"));
        var b = ProblemParser.Parse(R("(defproblem (p1 :domain dom) ((at a)) ((go)))"));
        Assert.Equal((a.Name, a.DomainName, P1(a.Tasks)), (b.Name, b.DomainName, P1(b.Tasks)));
        Assert.Equal("P1", a.Name);
        Assert.Equal("DOM", a.DomainName);
        Assert.Equal("(:ORDERED (:TASK GO))", P1(a.Tasks));
        Assert.Equal(["(AT A)"], a.State.Select(P1));
    }

    [Fact] public void DomainOptionOverridesLegacyDomain()
    {
        var p = ProblemParser.Parse(R("(defproblem (p :domain d2) d1 () ((go)))"));
        Assert.Equal("D2", p.DomainName);
        Assert.Empty(p.State);
        Assert.Equal("(:ORDERED (:TASK GO))", P1(p.Tasks));
    }

    [Fact] public void EmptyTasksNormalizeToNoop()
    {
        var p = ProblemParser.Parse(R("(defproblem (p :domain d) ((at a)) ())"));
        Assert.Equal("(:ORDERED (:TASK !!INOP))", P1(p.Tasks));
    }

    [Fact] public void MakeProblemForm()
    {
        var p = ProblemParser.Parse(R("(make-problem 'p '((at a) (at b)) '((go) (stop)))"));
        Assert.Equal("P", p.Name);
        Assert.Equal(2, p.State.Count);
        Assert.Equal("(:ORDERED (:TASK GO) (:TASK STOP))", P1(p.Tasks));
    }

    [Fact] public void MakeProblemLegacyForm()
    {
        var p = ProblemParser.Parse(R("(make-problem 'p 'dom '((at a)) '((go)))"));
        Assert.Equal("DOM", p.DomainName);
        Assert.Equal(["(AT A)"], p.State.Select(P1));
    }

    [Fact] public void WrongArgumentCount_Throws() =>
        Assert.Throws<DomainParseException>(() => ProblemParser.Parse(R("(defproblem p ((at a)))")));

    [Fact] public void ProblemSet()
    {
        var s = ProblemParser.ParseSet(R("(def-problem-set sset (p1 p2 p3))"));
        Assert.Equal("SSET", s.Name);
        Assert.Equal(["P1", "P2", "P3"], s.ProblemNames);
    }
}
