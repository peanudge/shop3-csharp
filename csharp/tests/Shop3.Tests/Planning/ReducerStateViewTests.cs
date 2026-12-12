using Shop3.Parsing;
using Shop3.Planning;
using Shop3.Syntax;
using Shop3.Unification;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Planning;

/// <summary>
/// <see cref="TaskReductionContext.View"/> (ADR-043): a public <see cref="ShopState"/> over the planner's own state
/// during a reducer callback. No copy, the prover's answer order, the path's protections, and usable only while the
/// reducer's code runs.
/// </summary>
public class ReducerStateViewTests
{
    static readonly Symbol Goal = Symbol.Keyword("GOAL");

    const string Domain = """
        (defdomain view
          ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!protect) () () ((:protection (prop))))
           (:operator (!drop) () ((prop)) ())))
        """;

    /// <summary>A reducer that runs <paramref name="body"/> as its code for each claimed task, then yields an empty reduction.</summary>
    sealed class ViewReducer(Action<TaskReductionContext> body, int candidates = 1) : ITaskReducer
    {
        public bool Claims(Symbol taskName) => ReferenceEquals(taskName, Goal);

        public IEnumerable<TaskReductionCandidate> Reduce(TaskReductionContext context)
        {
            for (int i = 0; i < candidates; i++)
            {
                body(context);
                yield return new TaskReductionCandidate(Symbol.Intern("VIEWED"), TaskNet.Normalize(Symbol.Nil), context.InUnifier);
            }
        }
    }

    static PlanResult Run(string tasks, ITaskReducer reducer, string facts = "((off lamp3) (off lamp1) (off lamp2) (prop))", Which which = Which.First)
    {
        var lib = new Shop3Library();
        lib.LoadText(Domain + $"""

            (defproblem p view
              {facts}
              {tasks})
            """);
        return lib.FindPlans(lib.LastProblem!, new PlanOptions { TaskReducer = reducer, Which = which });
    }

    [Fact] public void View_IsThePlannersState_NotACopy_InTheProversOrder()
    {
        bool checkedView = false;
        var reducer = new ViewReducer(context =>
        {
            var view = context.View;
            Assert.Same(context.State, view.MixedState);
            Assert.Same(context.Prover, view.Prover);
            Assert.Same(view, context.View); // one view per reduction

            // The step before the goal task changed the planner's state in place; the view sees it.
            Assert.True(view.Holds("(on lamp1)"));
            Assert.False(view.Holds("(off lamp1)"));

            // Same answers in the same order as the planner's prover on its state.
            var query = R("(off ?l)");
            var expected = context.Prover.FindSatisfiers(query, context.State, Bindings.Empty, justOne: false)
                .Select(b => P(Unifier.Substitute(Symbol.Intern("?L"), b))).ToList();
            Assert.Equal(["LAMP3", "LAMP2"], expected);
            Assert.Equal(expected, view.Satisfiers(query).Select(a => P(a[Symbol.Intern("?L")])));
            Assert.Equal(context.State.Atoms().Select(P), view.Atoms().Select(P));

            // A change through the view is a change of the planner's state, undone with the view's tag.
            int tag = view.Tag();
            Assert.True(view.TryApply("(!turn-on lamp2)").Succeeded);
            Assert.True(context.State.Contains(R("(on lamp2)")));
            view.RetractTo(tag);
            Assert.False(context.State.Contains(R("(on lamp2)")));
            checkedView = true;
        });

        var r = Run("((!turn-on lamp1) (:goal x))", reducer);

        Assert.True(checkedView);
        Assert.Equal(["(!TURN-ON LAMP1)"], r.Plans[0].Steps.Select(s => P(s.Action)));
    }

    [Fact] public void View_KeepsThePathsProtections()
    {
        ApplyResult? drop = null;
        var reducer = new ViewReducer(context => drop = context.View.TryApply("(!drop)"));

        Run("((!protect) (:goal x))", reducer);

        Assert.Equal("(PROP)", P(Assert.IsType<ApplyFailure.ProtectionViolated>(drop!.Failure).Protection));
    }

    [Fact] public void View_UsedAfterTheReduction_Throws()
    {
        ShopState? kept = null;
        var reducer = new ViewReducer(context => kept = context.View);

        Run("((:goal x))", reducer);

        Assert.NotNull(kept);
        Assert.Throws<InvalidOperationException>(() => kept!.Holds("(off lamp1)"));
        Assert.Throws<InvalidOperationException>(() => kept!.Atoms());
        Assert.Throws<InvalidOperationException>(() => kept!.Tag());
    }

    [Fact] public void View_UsedWhileTheSearchBelowACandidateRuns_Throws_AndWorksAgainWhenResumed()
    {
        // The first goal task's view is kept; the second goal task, reduced below the first's candidate, tries it.
        ShopState? first = null;
        Exception? below = null;
        int resumed = 0;
        var reducer = new ViewReducer(context =>
        {
            if (((Symbol)((Cons)((Cons)context.TaskBody).Cdr).Car).Name == "X")
            {
                if (first is null) first = context.View;
                else
                {
                    Assert.True(first.Holds("(off lamp1)")); // resumed for its second candidate: usable again
                    resumed++;
                }
            }
            else below = Record.Exception(() => first!.Holds("(off lamp1)"));
        }, candidates: 2);

        Run("((:goal x) (:goal y))", reducer, which: Which.All);

        Assert.IsType<InvalidOperationException>(below);
        Assert.Equal(1, resumed);
    }

    [Fact] public void View_RetractToATagItDidNotGive_Throws()
    {
        // Tag 0 is before the planner's own change: retracting to it would undo the planner's step.
        Exception? e = null;
        var reducer = new ViewReducer(context => e = Record.Exception(() => context.View.RetractTo(0)));

        Run("((!turn-on lamp1) (:goal x))", reducer);

        Assert.IsType<ArgumentException>(e);
    }
}
