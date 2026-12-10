using Shop3.Hybrid.Classical;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Which plans does greedy best-first search hand out, and when? One plan per distinct goal state, produced lazily
/// from a single open list, within a depth bound, reopening a state that a shorter path reaches again.
/// </summary>
public class GbfsSearchTests
{
    const string Lights = """
        (defdomain light
          ((:action turn-on
             :parameters (?l)
             :precondition (and (lamp ?l) (off ?l))
             :effect (and (not (off ?l)) (on ?l)))
           (:action repair
             :parameters (?l)
             :precondition (and (lamp ?l) (broken ?l))
             :effect (and (not (broken ?l)) (off ?l)))))
        """;

    const string Roads = """
        (defdomain roads
          ((:action drive
             :parameters (?r ?from ?to)
             :precondition (and (robot ?r) (at ?r ?from) (connected ?from ?to))
             :effect (and (not (at ?r ?from)) (at ?r ?to)))))
        """;

    sealed record Setup(GbfsSearch Search, SolverState Start, Grounding Grounding, GoalTest Goal);

    static Setup Make(string domain, string state, string goal)
    {
        var s = GrounderTests.Load(domain);
        var m = GrounderTests.State(state);
        var g = GrounderTests.GroundOk(s, m);
        var t = GoalTest.Create(SExprReader.ReadOne(goal), g, s.Statics, s.Prover);
        var start = SolverState.From(m, g, s.Statics)!;
        return new Setup(new GbfsSearch(g, t, new RelaxedPlanHeuristic(g)), start, g, t);
    }

    static string Show(IReadOnlyList<GroundAction> plan) =>
        string.Join(" ", plan.Select(a => SExprPrinter.Prin1(a.Head)));

    static List<string> AllPlans(Setup s, int maxDepth) =>
        s.Search.Plans(s.Start, maxDepth, () => { }).Select(Show).ToList();

    [Fact]
    public void FindsPlan_RepairThenTurnOn()
    {
        var s = Make(Lights, "((lamp lamp2) (broken lamp2))", "(on lamp2)");
        Assert.Equal("(!REPAIR LAMP2) (!TURN-ON LAMP2)", Show(s.Search.Plans(s.Start, 10, () => { }).First()));
    }

    [Fact]
    public void GoalAtStart_EmptyPlanFirst()
    {
        var s = Make(Lights, "((lamp lamp1) (on lamp1))", "(on lamp1)");
        Assert.Empty(s.Search.Plans(s.Start, 5, () => { }).First());
    }

    [Fact]
    public void Generator_YieldsDistinctGoalStates()
    {
        // Goal states are not expanded, so c is only reachable through x: the second plan needs one more expansion,
        // which makes laziness observable.
        var s = Make(Roads, "((robot r1) (at r1 a) (connected a b) (connected a x) (connected x c))", "(or (at r1 b) (at r1 c))");
        using var e = s.Search.Plans(s.Start, 5, () => { }).GetEnumerator();

        Assert.True(e.MoveNext());
        var first = e.Current;
        int afterFirst = s.Search.Expansions;
        Assert.True(e.MoveNext());
        var second = e.Current;
        int afterSecond = s.Search.Expansions;

        Assert.True(afterFirst < afterSecond);
        Assert.NotEqual(End(s, first), End(s, second));
        Assert.False(e.MoveNext());
    }

    static SolverState End(Setup s, IReadOnlyList<GroundAction> plan)
    {
        var state = s.Start;
        foreach (var a in plan) { Assert.True(state.IsApplicable(a)); state = state.Apply(a); }
        return state;
    }

    [Fact]
    public void DepthLimit_RespectedAndProvesNone()
    {
        var s = Make(Roads, "((robot r1) (at r1 a) (connected a b) (connected b c) (connected c d))", "(at r1 d)");
        Assert.Empty(AllPlans(s, 2));
        Assert.Single(AllPlans(s, 3));
        Assert.Equal(3, s.Search.Plans(s.Start, 3, () => { }).First().Count);
    }

    // The goal is (and (x) (not (v))); h counts only positive goal atoms and ignores negative preconditions.
    //   S = {s v}. Two ways to X = {v x}:
    //   A route (real depth 3 to X): goA, a2, qx. h(A) = 2 (a2, qx), the highest value in the open list.
    //   B route (real depth 4 to X): mkp, then clm1 and clm2, then px. px needs not m1 and not m2, which the
    //     relaxation ignores, so h(S1) = h(C) = 1 and GBFS runs the whole B route first and reaches X at depth 4.
    //   With maxDepth 4 that X is not expanded. Only when A (h = 2) is popped later does the A route reach X at
    //   depth 3 < 4; X must be reopened, and clr (needs x) then gives the goal {x} at depth 4.
    // Without reopening, the plan is missed.
    const string Reopen = """
        (defdomain reopen
          ((:action mkp
             :precondition (s)
             :effect (and (not (s)) (p) (m1) (m2)))
           (:action goa
             :precondition (s)
             :effect (and (not (s)) (q1)))
           (:action a2
             :precondition (q1)
             :effect (and (not (q1)) (q2)))
           (:action qx
             :precondition (q2)
             :effect (and (not (q2)) (x)))
           (:action clm1
             :precondition (m1)
             :effect (not (m1)))
           (:action clm2
             :precondition (m2)
             :effect (not (m2)))
           (:action px
             :precondition (and (p) (not (m1)) (not (m2)))
             :effect (and (not (p)) (x)))
           (:action clr
             :precondition (and (x) (v))
             :effect (not (v)))))
        """;

    [Fact]
    public void ShorterPathReopens()
    {
        var s = Make(Reopen, "((s) (v))", "(and (x) (not (v)))");
        var plans = AllPlans(s, 4);
        Assert.Equal(["(!GOA) (!A2) (!QX) (!CLR)"], plans);
        Assert.Empty(AllPlans(s, 3));
    }

    [Fact]
    public void StartIsGoal_IsNotExpanded()
    {
        // Expanding the start would reach b, a second goal state. A goal state is yielded and never expanded.
        var s = Make(Roads, "((robot r1) (at r1 a) (connected a b))", "(or (at r1 a) (at r1 b))");
        Assert.Equal([""], AllPlans(s, 5));
        Assert.Equal(0, s.Search.Expansions);
    }

    [Fact]
    public void ReopenedGoalState_IsNotExpanded()
    {
        // Goal (x): X is yielded first via the depth-4 B route, then reached at depth 3 and reopened. Expanding it
        // would give clr -> {x}, a second goal state; no further plan may pass through a goal state.
        var s = Make(Reopen, "((s) (v))", "(x)");
        var plans = s.Search.Plans(s.Start, 5, () => { }).ToList();
        Assert.Single(plans);
        Assert.Equal(4, plans[0].Count);
    }

    [Fact]
    public void CheckLimits_CalledPerExpansion()
    {
        var s = Make(Roads, "((robot r1) (at r1 a) (connected a b) (connected b c) (connected c d))", "(at r1 d)");
        int calls = 0;
        var plans = s.Search.Plans(s.Start, 5, () => calls++).ToList();
        Assert.Single(plans);
        Assert.Equal(s.Search.Expansions, calls);
        Assert.True(calls > 0);

        var t = Make(Roads, "((robot r1) (at r1 a) (connected a b))", "(at r1 b)");
        Assert.Throws<OperationCanceledException>(() =>
            t.Search.Plans(t.Start, 5, () => throw new OperationCanceledException()).ToList());
    }
}
