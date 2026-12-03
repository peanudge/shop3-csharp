using Shop3.Syntax;

namespace Shop3.Parsing;

/// <summary>How a stored/raw task net must be treated when a method branch is expanded.</summary>
public enum TaskNetEvaluation
{
    /// <summary>Plain data: use the normalized net as is.</summary>
    None,
    /// <summary>Explicit <c>(quote net)</c>: strip the quote only; never evaluate anything inside.</summary>
    Quote,
    /// <summary>Explicit <c>(backquote net)</c>: evaluate only the <c>UNQUOTE</c>/<c>UNQUOTE-SPLICING</c> arguments.</summary>
    Backquote,
    /// <summary>Net containing <c>call</c> (Lisp <c>simple-backquote</c>/<c>quotify</c>): evaluate the <c>call</c> and <c>eval</c> sub-forms, everything else is data.</summary>
    SimpleBackquote,
}

/// <summary>Task-network normalization (input.lisp <c>process-task-list</c>, :633-645).</summary>
public static class TaskNet
{
    static readonly Symbol Task = Symbol.Keyword("TASK");
    static readonly Symbol Ordered = Symbol.Keyword("ORDERED");
    static readonly Symbol Unordered = Symbol.Keyword("UNORDERED");
    static readonly Symbol Inop = Symbol.Intern("!!INOP");

    public static object Normalize(object taskList)
    {
        if (Lisp.IsNil(taskList)) return Lisp.List(Ordered, Lisp.List(Task, Inop));
        if (taskList is not Cons c)
            throw new DomainParseException($"ill-formed task list: {SExprPrinter.Prin1(taskList)}", null, 0);
        var first = c.Car;
        if (ReferenceEquals(first, Ordered) || ReferenceEquals(first, Unordered))
            return new Cons(first, ListOf(Lisp.Iterate(c.Cdr).Select(Normalize)));
        if (ReferenceEquals(first, Task)) return taskList;
        if (first is not Cons) return new Cons(Task, taskList); // (atom ...): includes NIL, as in Lisp
        return new Cons(Ordered, ListOf(Lisp.Iterate(taskList).Select(Normalize)));
    }

    static object ListOf(IEnumerable<object> items) => Lisp.List([.. items]);

    /// <summary>Classifies a raw or stored task net (input.lisp :400-414).</summary>
    public static TaskNetEvaluation EvaluationKind(object net)
    {
        if (net is Cons { Car: Symbol { IsKeyword: false } s })
            switch (s.Name)
            {
                case "QUOTE": return TaskNetEvaluation.Quote;
                case "BACKQUOTE": return TaskNetEvaluation.Backquote;
                case "SIMPLE-BACKQUOTE": return TaskNetEvaluation.SimpleBackquote;
            }
        return SearchTree("CALL", net) ? TaskNetEvaluation.SimpleBackquote : TaskNetEvaluation.None;
    }

    public static bool NeedsEvaluation(object taskList) => EvaluationKind(taskList) != TaskNetEvaluation.None;

    /// <summary>input.lisp <c>search-tree</c>: is the (non-keyword) symbol found anywhere in the tree?</summary>
    internal static bool SearchTree(string symbolName, object tree)
    {
        while (true)
        {
            if (tree is Symbol { IsKeyword: false } s) return s.Name == symbolName;
            if (tree is not Cons c) return false;
            if (SearchTree(symbolName, c.Car)) return true;
            tree = c.Cdr;
        }
    }
}
