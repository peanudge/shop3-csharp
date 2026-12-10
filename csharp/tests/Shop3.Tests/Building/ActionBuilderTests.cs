using Shop3.Building;
using Shop3.Model;
using Shop3.Parsing;
using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Building.Dsl;

namespace Shop3.Tests.Building;

/// <summary>Builder <c>.Action(...)</c>: an ActionSchema (operator of kind Action) checked at definition (rules R1/R2/R3a).</summary>
public class ActionBuilderTests
{
    static DomainBuilder WithDrive(DomainBuilder b)
    {
        var t = Var("t");
        var from = Var("from");
        var to = Var("to");
        return b.Action(
            head: Task("!drive", t, from, to),
            pre: And(Fact("truck", t), Fact("place", from), Fact("place", to), Fact("at", t, from), Fact("connected", from, to)),
            delete: [Fact("at", t, from)],
            add: [Fact("at", t, to)]);
    }

    [Fact] public void Action_Builds_KindAction()
    {
        var domain = WithDrive(new DomainBuilder("d")).Build();
        var op = domain.Operators[Symbol.Intern("!DRIVE")];
        Assert.Equal(OperatorKind.Action, op.Kind);
        Assert.Equal("(!DRIVE ?T ?FROM ?TO)", SExprPrinter.Prin1(op.Head));
    }

    [Fact] public void Operator_StillKindOperator()
    {
        var x = Var("x");
        var domain = new DomainBuilder("d").Operator(head: Task("!go", x)).Build();
        Assert.Equal(OperatorKind.Operator, domain.Operators[Symbol.Intern("!GO")].Kind);
    }

    [Fact] public void Action_FreeVariable_ThrowsArgumentException()
    {
        var t = Var("t");
        var other = Var("other");
        var ex = Assert.Throws<ArgumentException>(() => new DomainBuilder("d").Action(
            head: Task("!drive", t),
            pre: And(Fact("truck", t)),
            add: [Fact("at", t, other)]));
        Assert.Contains("?OTHER", ex.Message);
    }

    [Fact] public void Action_ParameterWithoutAtom_Throws()
    {
        var t = Var("t");
        var from = Var("from");
        Assert.Throws<ArgumentException>(() => new DomainBuilder("d").Action(
            head: Task("!drive", t, from),
            pre: And(Fact("truck", t)),
            add: [Fact("at", t, from)]));
    }

    [Fact] public void Action_Eval_Throws()
    {
        var t = Var("t");
        Assert.Throws<ArgumentException>(() => new DomainBuilder("d").Action(
            head: Task("!drive", t),
            pre: And(Fact("truck", t), Eval(Fn((long v) => v, t)))));
    }

    [Fact] public void Action_NonPrimitiveHead_Throws()
    {
        var t = Var("t");
        Assert.Throws<ArgumentException>(() => new DomainBuilder("d").Action(
            head: Task("drive", t),
            pre: And(Fact("truck", t))));
    }

    [Fact] public void Action_CalledFromMethod_Plans()
    {
        var t = Var("t");
        var to = Var("to");
        var from = Var("from");
        var domain = WithDrive(new DomainBuilder("d"))
            .Method(
                head: Task("go", t, to),
                precondition: And(Fact("at", t, from)),
                subtasks: [Task("!drive", t, from, to)])
            .Build();
        var problem = new ProblemBuilder("p", "d")
            .Facts(Fact("truck", "t1"), Fact("place", "a"), Fact("place", "b"), Fact("at", "t1", "a"), Fact("connected", "a", "b"))
            .Tasks(Task("go", "t1", "b"))
            .Build();
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        var plan = lib.FindPlans(problem).Plans[0];
        Assert.Equal(["(!DRIVE T1 A B)"], plan.Steps.Select(s => SExprPrinter.Prin1(s.Action)).ToList());
    }

    [Fact] public void Action_ConstantInHead_Throws()
    {
        var t = Var("t");
        Assert.Throws<ArgumentException>(() => new DomainBuilder("d").Action(
            head: Task("!drive", "t1"),
            pre: And(Fact("truck", t))));
    }

    [Fact] public void InternalActionItem_FromText_RunsActionRules()
    {
        var lib = new Shop3Library();
        Assert.Throws<DomainParseException>(() =>
            lib.LoadText("(defdomain d ((:%action (!a ?x) ((p ?x)) () ((q ?y)))))"));
    }
}
