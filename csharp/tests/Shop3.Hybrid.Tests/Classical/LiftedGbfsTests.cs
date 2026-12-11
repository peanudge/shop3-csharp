using Shop3.Hybrid.Classical;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Which plans does greedy best-first search over lifted successors hand out, and when? One plan per distinct goal
/// state, produced lazily from a single open list, within a depth bound, reopening a state that a shorter path
/// reaches again.
/// </summary>
public class LiftedGbfsTests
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

    sealed record Setup(LiftedGbfs Search, LiftedSuccessors Successors);

    /// <summary>A search whose h_FF comes from the goal projection, or a custom heuristic over search states.</summary>
    static Setup Make(string domain, string state, string goal, Func<SearchState, int?>? custom = null)
    {
        var s = GrounderTests.Load(domain);
        var m = GrounderTests.State(state);
        var g = SExprReader.ReadOne(goal);
        var actions = Grounder.Compile(s.Domain, s.Statics);
        var successors = new LiftedSuccessors(s.Domain, actions, s.Statics, s.Prover, m);
        var projection = GoalProjection.Build(actions, s.Statics, s.Prover, m, g, ClassicalLimits.Default, () => { });
        var test = GoalTest.Create(g, projection, s.Statics, s.Prover);
        var ff = new RelaxedPlanHeuristic(projection);
        int? Heuristic(SearchState st)
        {
            var ids = new List<int>();
            foreach (var id in st.Ids)
                if (projection.Atoms.TryGet(successors.Atoms.Atom(id), out var pid)) ids.Add(pid);
            return ff.Evaluate(SolverState.FromIds(ids, projection.Atoms.Count), test);
        }
        bool IsGoal(MixedState working) => s.Prover.FindSatisfiers(g, working, Bindings.Empty, true).Count > 0;
        return new Setup(new LiftedGbfs(successors, custom ?? Heuristic, IsGoal), successors);
    }

    static string Show(IReadOnlyList<object> plan) => string.Join(" ", plan.Select(h => SExprPrinter.Prin1(h)));

    static List<string> AllPlans(Setup s, int maxDepth) => s.Search.Plans(maxDepth, () => { }).Select(Show).ToList();

    [Fact]
    public void FindsPlan_RepairThenTurnOn()
    {
        var s = Make(Lights, "((lamp lamp2) (broken lamp2))", "(on lamp2)");
        Assert.Equal("(!REPAIR LAMP2) (!TURN-ON LAMP2)", Show(s.Search.Plans(10, () => { }).First()));
    }

    [Fact]
    public void NullHeuristic_NodeKeptNotPruned()
    {
        var s = Make(Lights, "((lamp lamp2) (broken lamp2))", "(on lamp2)", _ => null);
        Assert.Equal("(!REPAIR LAMP2) (!TURN-ON LAMP2)", Show(s.Search.Plans(10, () => { }).First()));
    }

    [Fact]
    public void Counters_CountExpansions()
    {
        var s = Make(Lights, "((lamp lamp2) (broken lamp2))", "(on lamp2)");
        s.Search.Plans(10, () => { }).First();
        Assert.True(s.Search.Expansions > 0);
        Assert.True(s.Search.SuccessorTicks > 0);
        Assert.True(s.Search.HeuristicTicks >= 0);
    }

    [Fact]
    public void GoalAtStart_EmptyPlanFirst()
    {
        var s = Make(Lights, "((lamp lamp1) (on lamp1))", "(on lamp1)");
        Assert.Empty(s.Search.Plans(5, () => { }).First());
    }

    [Fact]
    public void Generator_YieldsDistinctGoalStates()
    {
        // Goal states are not expanded, so c is only reachable through x: the second plan needs one more expansion,
        // which makes laziness observable.
        var s = Make(Roads, "((robot r1) (at r1 a) (connected a b) (connected a x) (connected x c))", "(or (at r1 b) (at r1 c))");
        using var e = s.Search.Plans(5, () => { }).GetEnumerator();

        Assert.True(e.MoveNext());
        var first = Show(e.Current);
        int afterFirst = s.Search.Expansions;
        Assert.True(e.MoveNext());
        var second = Show(e.Current);
        int afterSecond = s.Search.Expansions;

        Assert.True(afterFirst < afterSecond);
        Assert.Equal("(!DRIVE R1 A B)", first);
        Assert.Equal("(!DRIVE R1 A X) (!DRIVE R1 X C)", second);
        Assert.False(e.MoveNext());
    }

    [Fact]
    public void DepthLimit_RespectedAndProvesNone()
    {
        var s = Make(Roads, "((robot r1) (at r1 a) (connected a b) (connected b c) (connected c d))", "(at r1 d)");
        Assert.Empty(AllPlans(s, 2));
        Assert.Single(AllPlans(s, 3));
        Assert.Equal(3, s.Search.Plans(3, () => { }).First().Count);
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
        Assert.Equal(["(!GOA) (!A2) (!QX) (!CLR)"], AllPlans(s, 4));
        Assert.Empty(AllPlans(Make(Reopen, "((s) (v))", "(and (x) (not (v)))"), 3));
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
        var plans = s.Search.Plans(5, () => { }).ToList();
        Assert.Single(plans);
        Assert.Equal(4, plans[0].Count);
    }

    [Fact]
    public void CheckLimits_CalledPerExpansion()
    {
        var s = Make(Roads, "((robot r1) (at r1 a) (connected a b) (connected b c) (connected c d))", "(at r1 d)");
        int calls = 0;
        var plans = s.Search.Plans(5, () => calls++).ToList();
        Assert.Single(plans);
        Assert.Equal(s.Search.Expansions, calls);
        Assert.True(calls > 0);

        var t = Make(Roads, "((robot r1) (at r1 a) (connected a b))", "(at r1 b)");
        Assert.Throws<OperationCanceledException>(() =>
            t.Search.Plans(5, () => throw new OperationCanceledException()).ToList());
    }
}
