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
    static Setup Make(string domain, string state, string goal, Func<SearchState, int?>? custom = null,
        Func<LiftedSuccessors, Func<SearchState, Func<IReadOnlyList<int>, bool>?>>? preferred = null)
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
        return new Setup(new LiftedGbfs(successors, custom ?? Heuristic, IsGoal, preferred?.Invoke(successors)), successors);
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

    // a <-> b -> c, goal c: expanding a reaches b; expanding b gives a (stored already) and c. Three states, three
    // children, two expansions.
    const string BackAndForth = "((robot r1) (at r1 a) (connected a b) (connected b a) (connected b c))";

    [Fact]
    public void StatesReached_CountsDistinctStoredStates_StartIncluded_Generated_CountsDuplicates()
    {
        var s = Make(Roads, BackAndForth, "(at r1 c)");

        Assert.Equal(["(!DRIVE R1 A B) (!DRIVE R1 B C)"], AllPlans(s, 5));
        Assert.Equal(2, s.Search.Expansions);
        Assert.Equal(3, s.Search.StatesReached);
        Assert.Equal(3, s.Search.Generated);
    }

    [Fact]
    public void ProgressCallbacks_OncePerExpansionAndOncePerNewState_BeforeTheStep_Monotonic()
    {
        var s = Make(Roads, BackAndForth, "(at r1 c)");
        var log = new List<string>();

        var plans = s.Search.Plans(5, p => log.Add($"E{p}"), p => log.Add($"S{p}")).ToList();

        Assert.Single(plans);
        // Each call counts the step it announces: the start, expand a, reach b, expand b, reach c (a is a duplicate).
        Assert.Equal(
        [
            "S" + new ClassicalProgress(0, 1),
            "E" + new ClassicalProgress(1, 1),
            "S" + new ClassicalProgress(1, 2),
            "E" + new ClassicalProgress(2, 2),
            "S" + new ClassicalProgress(2, 3),
        ], log);
    }

    [Fact]
    public void NewStateCallback_Throwing_KeepsTheStateOut()
    {
        var s = Make(Roads, BackAndForth, "(at r1 c)");

        Assert.Throws<OperationCanceledException>(() => s.Search.Plans(5, _ => { }, p =>
        {
            if (p.StatesReached > 2) throw new OperationCanceledException();
        }).ToList());

        Assert.Equal(2, s.Search.StatesReached);
    }

    // A plateau: from a, six dead ends p1..p6 and x, which leads to the goal g. Every state has h 1, so plain GBFS takes
    // them in insertion order and expands the dead ends before x.
    const string Plateau = "((robot r1) (at r1 a) (connected a p1) (connected a p2) (connected a p3) (connected a p4) "
        + "(connected a p5) (connected a p6) (connected a x) (connected x g))";

    /// <summary>Prefers every child that puts r1 on one of <paramref name="places"/>.</summary>
    static Func<LiftedSuccessors, Func<SearchState, Func<IReadOnlyList<int>, bool>?>> PreferAt(params string[] places) =>
        successors => _ => added => added.Any(id =>
            places.Any(p => SExprPrinter.Prin1(successors.Atoms.Atom(id)) == $"(AT R1 {p.ToUpperInvariant()})"));

    [Fact]
    public void PreferredChild_ExpandedBeforeTheTiedPlateau()
    {
        var plain = Make(Roads, Plateau, "(at r1 g)", _ => 1);
        var dual = Make(Roads, Plateau, "(at r1 g)", _ => 1, PreferAt("x", "g"));

        Assert.Equal("(!DRIVE R1 A X) (!DRIVE R1 X G)", Show(plain.Search.Plans(5, () => { }).First()));
        Assert.Equal("(!DRIVE R1 A X) (!DRIVE R1 X G)", Show(dual.Search.Plans(5, () => { }).First()));
        // Plain: a, then all seven children of a (h ties, insertion order), and only then g. Dual: a, then x from the
        // preferred list; the open list's next entry is x again, already expanded, so g comes from the preferred list.
        Assert.Equal(8, plain.Search.Expansions);
        Assert.Equal(2, dual.Search.Expansions);
        Assert.Equal(1, dual.Search.PreferredExpansions);
    }

    [Fact]
    public void PreferringEverything_SameOrderAsPlainGbfs_NoStateExpandedTwice()
    {
        // Both lists hold the same entries in the same order; an entry taken from one is skipped when the other
        // offers it again.
        var plain = Make(Roads, Plateau, "(at r1 g)", _ => 1);
        var all = Make(Roads, Plateau, "(at r1 g)", _ => 1, _ => _ => _ => true);

        Assert.Equal(AllPlans(plain, 5), AllPlans(all, 5));
        Assert.Equal(plain.Search.Expansions, all.Search.Expansions);
    }

    [Fact]
    public void PreferringNothing_IsPlainGbfs()
    {
        var plain = Make(Roads, Plateau, "(at r1 g)", _ => 1);
        var none = Make(Roads, Plateau, "(at r1 g)", _ => 1, _ => _ => null);

        Assert.Equal(AllPlans(plain, 5), AllPlans(none, 5));
        Assert.Equal(plain.Search.Expansions, none.Search.Expansions);
        Assert.Equal(0, none.Search.PreferredExpansions);
    }
}
