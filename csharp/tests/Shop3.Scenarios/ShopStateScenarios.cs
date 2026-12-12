using Shop3.Building;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Building.Dsl;

namespace Shop3.Scenarios;

/// <summary>
/// An embedding program checks a plan step by step with the public <see cref="ShopState"/> only (ADR-042): this
/// project has no access to Shop3's internals. Create a state, apply steps, check the goal, undo.
/// </summary>
public class ShopStateScenarios
{
    static Domain Moves()
    {
        var r = Var("r");
        var from = Var("from");
        var to = Var("to");
        return new DomainBuilder("moves")
            .Operator(
                head: Task("!move", r, from, to),
                pre: And(Fact("robot", r), Fact("at", r, from), Fact("connected", from, to), Fact("free", to)),
                delete: [Fact("at", r, from), Fact("free", to)],
                add: [Fact("at", r, to), Fact("free", from)])
            .Axiom(
                head: Fact("adjacent", from, to),
                branches: AxiomBranch(Or(Fact("connected", from, to), Fact("connected", to, from))))
            .Build();
    }

    static Problem Start(string domain) => new ProblemBuilder("start", domain)
        .Facts(
            Fact("robot", "r1"),
            Fact("at", "r1", "a"),
            Fact("connected", "a", "b"),
            Fact("connected", "b", "c"),
            Fact("free", "b"),
            Fact("free", "c"))
        .Build();

    static ShopState NewState()
    {
        var lib = new Shop3Library();
        var domain = Moves();
        lib.AddDomain(domain);
        return lib.CreateState(Start(domain.Name));
    }

    static string P(object x) => SExprPrinter.Print(x);

    [Fact]
    public void CheckAPlan_StepByStep_ThenTheGoal()
    {
        var state = NewState();

        foreach (var step in new[] { "(!move r1 a b)", "(!move r1 b c)" })
            Assert.True(state.TryApply(step).Succeeded, step);

        Assert.True(state.Holds("(at r1 c)"));
        Assert.False(state.Holds("(at r1 a)"));
    }

    [Fact]
    public void AStepThatCannotBeApplied_SaysWhy_AndChangesNothing()
    {
        var state = NewState();
        var before = state.Atoms().Select(P).ToList();

        var result = state.TryApply("(!move r1 b c)");

        Assert.False(result.Succeeded);
        Assert.Null(result.Action);
        var failed = Assert.IsType<ApplyFailure.PreconditionFailed>(result.Failure);
        Assert.Equal("(AT R1 B)", P(failed.Literal));
        Assert.Equal(before, state.Atoms().Select(P));
    }

    [Fact]
    public void Apply_BindsTheActionsVariables_AndReportsTheCost()
    {
        var state = NewState();

        var result = state.TryApply("(!move r1 ?from b)");

        Assert.Equal("(!MOVE R1 A B)", P(result.Action!));
        Assert.Equal(1L, Convert.ToInt64(result.Cost));
    }

    [Fact]
    public void Satisfiers_AnswerWithAxioms_InProverOrder()
    {
        var state = NewState();

        var answers = state.Satisfiers("(adjacent b ?x)");

        Assert.Equal(["A", "C"], answers.Select(a => P(a[Symbol.Intern("?X")])));
        Assert.Single(state.Satisfiers("(robot r1)"));
        Assert.Empty(state.Satisfiers("(robot r2)"));
    }

    [Fact]
    public void TagAndRetractTo_UndoSteps()
    {
        var state = NewState();
        int tag = state.Tag();
        state.TryApply("(!move r1 a b)");

        state.RetractTo(tag);

        Assert.True(state.Holds("(at r1 a)"));
        Assert.True(state.Contains(SExprReader.ReadOne("(free b)")));
    }

    [Fact]
    public void FluentAtoms_AreTheChangingAtoms_AndTheCopyStaysAsTaken()
    {
        var state = NewState();
        var copy = state.FluentAtoms();

        state.TryApply("(!move r1 a b)");

        Assert.Equal(["(FREE C)", "(FREE B)", "(AT R1 A)"], copy.Select(P));
        Assert.Equal(["(CONNECTED A B)", "(CONNECTED B C)", "(ROBOT R1)"], state.StaticAtoms().Select(P).Order());
        Assert.Equal(state.Atoms().Select(P).Order(), state.FluentAtoms().Concat(state.StaticAtoms()).Select(P).Order());
    }

    [Fact]
    public void ApplicableActions_ListWhatTryApplyAccepts()
    {
        var state = NewState();

        var actions = state.ApplicableActions();

        Assert.Equal(["(!MOVE R1 A B)"], actions.Select(P));
        Assert.All(actions, a => Assert.True(NewState().TryApply(a).Succeeded));
    }

    [Fact]
    public void Protections_AreKept_AndUndoneWithRetractTo()
    {
        var lib = new Shop3Library();
        lib.LoadText("""
            (defdomain guard
              ((:operator (!protect) () () ((:protection (prop))))
               (:operator (!unprotect) () ((:protection (prop))) ())
               (:operator (!drop) () ((prop)) ())))
            """);
        var state = lib.CreateState("guard", [SExprReader.ReadOne("(prop)")]);
        int tag = state.Tag();

        Assert.True(state.TryApply("(!protect)").Succeeded);
        var drop = state.TryApply("(!drop)");
        Assert.Equal("(PROP)", P(Assert.IsType<ApplyFailure.ProtectionViolated>(drop.Failure).Protection));

        state.RetractTo(tag);
        Assert.True(state.TryApply("(!drop)").Succeeded);
    }

    [Fact]
    public void RetractTo_AStaleTag_Throws_AndTheValidTagStillWorks()
    {
        var state = NewState();
        int start = state.Tag();
        state.TryApply("(!move r1 a b)");
        int afterFirst = state.Tag();
        state.RetractTo(start);
        state.TryApply("(!move r1 a b)");
        state.TryApply("(!move r1 b c)");

        // afterFirst was taken after start, and RetractTo(start) went back before it (ADR-043).
        Assert.Throws<ArgumentException>(() => state.RetractTo(afterFirst));
        Assert.Throws<ArgumentException>(() => state.RetractTo(12345));
        Assert.True(state.Holds("(at r1 c)"));

        state.RetractTo(start);
        Assert.True(state.Holds("(at r1 a)"));
    }

    [Fact]
    public void AnActionOfNoOperator_IsAnArgumentError()
    {
        var state = NewState();

        Assert.Throws<ArgumentException>(() => state.TryApply("(!fly r1 a c)"));
    }
}
