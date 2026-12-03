using Shop3.Parsing;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Parsing;

public class TaskNetTests
{
    static string P1(object x) => SExprPrinter.Prin1(x);
    static string N(string text) => P1(TaskNet.Normalize(R(text)));

    [Fact] public void Empty() => Assert.Equal("(:ORDERED (:TASK !!INOP))", N("()"));
    [Fact] public void SingleTask() => Assert.Equal("(:TASK GO ?X)", N("(go ?x)"));
    [Fact] public void Immediate() => Assert.Equal("(:ORDERED (:TASK :IMMEDIATE A ?X) (:TASK B))", N("((:immediate a ?x) (b))"));
    [Fact] public void ImmediateAlone() => Assert.Equal("(:TASK :IMMEDIATE A ?X)", N("(:immediate a ?x)"));
    [Fact] public void PlainListIsOrdered() => Assert.Equal("(:ORDERED (:TASK A) (:TASK B ?X))", N("((a) (b ?x))"));
    [Fact] public void NestedUnorderedKept() =>
        Assert.Equal("(:ORDERED (:UNORDERED (:TASK A) (:TASK B)) (:TASK C))", N("(:ordered (:unordered (a) (b)) (c))"));
    [Fact] public void NestedEmptyListBecomesNoop() => Assert.Equal("(:ORDERED (:ORDERED (:TASK !!INOP)))", N("(:ordered ())"));
    [Fact] public void ExplicitTaskKept() => Assert.Equal("(:TASK A)", N("(:task a)"));

    [Fact] public void NeedsEvaluation_Quote() => Assert.True(TaskNet.NeedsEvaluation(R("(quote ((a)))")));
    [Fact] public void NeedsEvaluation_Backquote() => Assert.True(TaskNet.NeedsEvaluation(R("`((a))")));
    [Fact] public void NeedsEvaluation_Call() => Assert.True(TaskNet.NeedsEvaluation(R("((a) (call f ?x))")));
    [Fact] public void NeedsEvaluation_Plain() => Assert.False(TaskNet.NeedsEvaluation(R("((a) (b ?x))")));

    [Fact] public void EvaluationKinds()
    {
        Assert.Equal(TaskNetEvaluation.Quote, TaskNet.EvaluationKind(R("(quote ((a)))")));
        Assert.Equal(TaskNetEvaluation.Backquote, TaskNet.EvaluationKind(R("`((a ,?x))")));
        Assert.Equal(TaskNetEvaluation.SimpleBackquote, TaskNet.EvaluationKind(R("((a) (call f ?x))")));
        Assert.Equal(TaskNetEvaluation.SimpleBackquote, TaskNet.EvaluationKind(R("(simple-backquote (:task a))")));
        Assert.Equal(TaskNetEvaluation.None, TaskNet.EvaluationKind(R("((a) (b))")));
        Assert.Equal(TaskNetEvaluation.None, TaskNet.EvaluationKind(TaskNet.Normalize(R("((a) (b))"))));
    }
}
