using Shop3.Building;
using Shop3.Model;
using Shop3.Syntax;
using static Shop3.Building.Dsl;

namespace Shop3.Tests.Building;

/// <summary>The builder accepts a keyword-named method head, as the parser does: <c>(:method (:goal (on ?l)) ...)</c>.</summary>
public class KeywordMethodHeadTests
{
    static string Dump(Domain d)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var task in d.MethodTasks.OrderBy(s => s.Name, StringComparer.Ordinal))
            foreach (var m in d.MethodsFor(task))
            {
                sb.Append(SExprPrinter.Prin1(m.Head)).Append('\n');
                foreach (var b in m.Branches)
                    sb.Append(SExprPrinter.Prin1(b.Precondition)).Append(' ').Append(SExprPrinter.Prin1(b.TaskNet)).Append('\n');
            }
        return sb.ToString();
    }

    [Fact] public void KeywordHead_EqualsParsedDomain()
    {
        var l = Var("l");
        Domain built = new DomainBuilder("kw")
            .Operator(
                head: Task("!turn-on", l),
                pre: Fact("off", l),
                delete: [Fact("off", l)],
                add: [Fact("on", l)])
            .Method(
                head: new TaskExpr(Lisp.List(Symbol.Keyword("GOAL"), Fact("on", l).Sexpr)),
                precondition: Fact("off", l),
                subtasks: Task("!turn-on", l))
            .Build();

        var lib = new Shop3Library();
        lib.LoadText("""
            (defdomain kw
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:method (:goal (on ?l)) ((off ?l)) ((!turn-on ?l)))))
            """);
        var parsed = lib.GetDomain("kw");
        Assert.NotEmpty(built.MethodsFor(Symbol.Keyword("GOAL")));
        Assert.Equal(Dump(parsed), Dump(built));
    }

    [Fact] public void PrimitiveAndVariableHeads_StillThrow()
    {
        Assert.Throws<ArgumentException>(() => new DomainBuilder("x").Method(head: Task("!op"), precondition: Always));
        Assert.Throws<ArgumentException>(() => new DomainBuilder("x").Method(head: new TaskExpr(Lisp.List(Var("v").Sexpr)), precondition: Always));
    }
}
