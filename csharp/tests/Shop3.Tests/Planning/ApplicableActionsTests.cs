using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Planning;

/// <summary>
/// Which ground actions does <see cref="ApplicableActions"/> list in a state (ADR-039), and in what order? The answer
/// must be what <see cref="OperatorApplication.Apply"/> accepts in that state.
/// </summary>
public class ApplicableActionsTests
{
    const string Moves = """
        (defdomain moves
          ((:operator (!move ?r ?from ?to)
             ((robot ?r) (at ?r ?from) (connected ?from ?to))
             ((at ?r ?from))
             ((at ?r ?to)))
           (:operator (!wave ?r)
             ((robot ?r) (at ?r ?anywhere))
             ()
             ())
           (:operator (!idle)
             ()
             ()
             ())
           (:operator (!fly ?r ?to)
             ((robot ?r))
             ()
             ((at ?r ?to)))))
        """;

    sealed record Setup(Domain Domain, TheoremProver Prover);

    static Setup Load()
    {
        var lib = new Shop3Library();
        lib.LoadText(Moves);
        var domain = lib.GetDomain("moves");
        return new Setup(domain, new TheoremProver(domain, new Evaluator(lib.Functions)));
    }

    static MixedState State(string atoms) => new([.. Lisp.Iterate(R(atoms))]);

    static List<string> List(Setup s, MixedState state) =>
        [.. new ApplicableActions(s.Domain).In(s.Prover, state).Select(a => P(a.Head))];

    [Fact]
    public void ListsEveryGroundHead_InDomainThenProverOrder()
    {
        var s = Load();
        // Operators in definition order (!fly's head stays non-ground; SHOP3's !!INOP is internal), then the prover's.
        var state = State("((robot r1) (at r1 a) (connected a b) (connected a c))");

        Assert.Equal(["(!MOVE R1 A B)", "(!MOVE R1 A C)", "(!WAVE R1)", "(!IDLE)"], List(s, state));
    }

    [Fact]
    public void Order_FollowsTheOrderAtomsWereAdded_NotSorted()
    {
        // The same atoms as above, (connected ...) added the other way round: the moves come the other way round.
        var s = Load();
        var state = State("((robot r1) (at r1 a) (connected a c) (connected a b))");

        Assert.Equal(["(!MOVE R1 A C)", "(!MOVE R1 A B)", "(!WAVE R1)", "(!IDLE)"], List(s, state));
    }

    [Fact]
    public void HeadListedOnce_WhenSatisfiersDifferOnlyInOtherVariables()
    {
        // !wave's ?anywhere is not in its head: two places give one action.
        var s = Load();
        var state = State("((robot r1) (at r1 a) (at r1 b))");

        Assert.Equal(1, List(s, state).Count(h => h == "(!WAVE R1)"));
    }

    [Fact]
    public void NonGroundHead_IsSkipped()
    {
        // !fly's ?to is bound by nothing in its precondition.
        var s = Load();
        Assert.DoesNotContain(List(s, State("((robot r1))")), h => h.StartsWith("(!FLY"));
    }

    [Fact]
    public void OnlyStaticAtoms_ListsTheActionsTheyAllow()
    {
        // No operator adds or deletes robot or connected: the state holds static atoms only.
        var s = Load();
        Assert.Equal(["(!IDLE)"], List(s, State("((robot r1) (connected a b))")));
    }

    [Fact]
    public void NothingApplicable_IsEmpty()
    {
        var lib = new Shop3Library();
        lib.LoadText("(defdomain d ((:operator (!go ?x) ((ready ?x)) () ())))");
        var domain = lib.GetDomain("d");
        var s = new Setup(domain, new TheoremProver(domain, new Evaluator(lib.Functions)));

        Assert.Empty(List(s, State("((other a))")));
        Assert.Empty(List(s, State("()")));
    }

    [Fact]
    public void EveryListedAction_IsAcceptedByApply_AndTheStateIsUnchanged()
    {
        var s = Load();
        var state = State("((robot r1) (at r1 a) (connected a b) (connected a c))");
        var before = state.Atoms().Select(P).ToList();
        var listed = new ApplicableActions(s.Domain).In(s.Prover, state);
        Assert.Equal(before, state.Atoms().Select(P));

        foreach (var a in listed)
        {
            int tag = state.Tag();
            Assert.NotNull(OperatorApplication.Apply(s.Prover, state, a.Head, a.Operator, null, ProtectionList.Empty));
            state.RetractTo(tag);
        }
    }
}
