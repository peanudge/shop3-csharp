using Shop3.Syntax;

namespace Shop3.Parsing;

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

    /// <summary>True when the task list is an explicit quote/backquote form or contains a <c>call</c> (input.lisp :400-414).</summary>
    public static bool NeedsEvaluation(object taskList)
    {
        if (taskList is Cons { Car: Symbol { IsKeyword: false } s } && s.Name is "QUOTE" or "BACKQUOTE" or "SIMPLE-BACKQUOTE")
            return true;
        return SearchTree("CALL", taskList);
    }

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
