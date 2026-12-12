using Shop3.Evaluation;
using Shop3.Hybrid.Classical;
using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// "Move the blocker first" (issue #24, Bioflow "next flask"): the goal nest holds another piece, and where that piece
/// goes is not in the goal. The goal projection, built backward from the goal, has no action that puts the blocker
/// down, so once an arm holds it the only projection action that frees the arm is placing the goal piece, which
/// needs the arm free first. Without the fallback leaves (ADR-035) h was null there: the search ranked the state after
/// the whole plateau of unrelated moves (other arms shuffling their labware, all at the start's h) and never came
/// back to it.
/// </summary>
public class BlockerLabTests
{
    sealed record Lab(Domain Domain, TheoremProver Prover, MixedState Start, object Goal);

    static Lab Make(int busyArms, int nests = 8, int labware = 4) =>
        Make(BlockerLab.BuildProblem(busyArms, nests, labware), BlockerLab.Goal.Sexpr);

    static Lab MakeHand(int free, int occupied) =>
        Make(BlockerLab.BuildHandProblem(free, occupied), BlockerLab.HandGoal.Sexpr);

    static Grounding Project(Lab lab)
    {
        var statics = StaticAnalysis.Of(lab.Domain);
        return GoalProjection.Build(Grounder.Compile(lab.Domain, statics), statics, lab.Prover, lab.Start, lab.Goal,
            ClassicalLimits.Default, () => { });
    }

    static List<string> Heads(Grounding g) => g.Actions.Select(a => SExprPrinter.Prin1(a.Head)).Order().ToList();

    static Lab MakeSwap(int busyArms, int nests = 8, int labware = 4) =>
        Make(BlockerLab.BuildSwapProblem(busyArms, nests, labware), BlockerLab.SwapGoal.Sexpr);

    static Lab Make(Problem problem, object goal)
    {
        var domain = BlockerLab.BuildDomain();
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        return new Lab(domain, new TheoremProver(domain, new Evaluator(lib.Functions)), new MixedState(problem.State), goal);
    }

    /// <summary>h of <paramref name="state"/> over the goal projection built from <paramref name="lab"/>'s start.</summary>
    static int? H(Lab lab, MixedState state)
    {
        var statics = StaticAnalysis.Of(lab.Domain);
        var g = GoalProjection.Build(Grounder.Compile(lab.Domain, statics), statics, lab.Prover, lab.Start, lab.Goal,
            ClassicalLimits.Default, () => { });
        // As the search's heuristic does: atoms the projection does not know are left out.
        var ids = state.Atoms().Select(a => g.Atoms.TryGet(a, out var id) ? id : -1).Where(id => id >= 0);
        return new RelaxedPlanHeuristic(g).Evaluate(SolverState.FromIds(ids, g.Atoms.Count),
            GoalTest.Create(lab.Goal, g, statics, lab.Prover));
    }

    /// <summary><paramref name="state"/> with <paramref name="deletes"/> taken out and <paramref name="adds"/> put in.</summary>
    static MixedState After(MixedState state, string[] deletes, string[] adds)
    {
        var next = new MixedState(state.Atoms());
        foreach (var d in deletes) next.Delete(SExprReader.ReadOne(d));
        foreach (var a in adds) next.Add(SExprReader.ReadOne(a));
        return next;
    }

    static MixedState HoldingTheBlocker(Lab lab) => After(lab.Start,
        deletes: ["(location blocker dst)", "(occupied arm1 false)", "(occupied dst true)"],
        adds: ["(location blocker arm1)", "(occupied arm1 true)", "(occupied dst false)"]);

    /// <summary>
    /// A plan from <paramref name="lab"/>'s start, or null when the search gives up: <paramref name="budget"/> counts
    /// the calls to checkLimits, about one per expansion (the projection and the reachability check add a few dozen).
    /// </summary>
    static (IReadOnlyList<object>? Plan, int Expansions) Search(Lab lab, int budget)
    {
        var search = new ClassicalGoalSearch(lab.Domain, ClassicalLimits.Default, lab.Goal);
        int calls = 0;
        try
        {
            var plan = search.Plans(lab.Prover, lab.Start, lab.Goal, 100, () =>
            {
                if (++calls > budget) throw new OperationCanceledException("search budget");
            }).FirstOrDefault();
            return (plan, search.Stats.Expansions);
        }
        catch (OperationCanceledException)
        {
            return (null, calls);
        }
    }

    [Fact]
    public void Start_HeuristicIsThree()
    {
        // Pick the blocker, pick f1, place f1 on dst: the relaxed plan needs no place for the blocker.
        Assert.Equal(3, H(Make(busyArms: 2), Make(busyArms: 2).Start));
    }

    [Fact]
    public void HoldingTheBlocker_HeuristicIsFinite()
    {
        // The projection's only action that frees arm1 is placing f1 on dst, which needs f1 in arm1, which needs arm1
        // free: no relaxed plan. With the fallback leaf for (occupied arm1 false): that leaf, pick f1, place f1.
        var lab = Make(busyArms: 2);

        Assert.Equal(3, H(lab, HoldingTheBlocker(lab)));
    }

    [Fact]
    public void WithBusyArms_MovesTheBlockerWithinASmallSearch()
    {
        // Four actions. Every state the busy arms reach has h 3, a plateau of millions of states; the state holding
        // the blocker has h 3 too (it was null), and ties are expanded in insertion order, so it comes early.
        var (plan, expansions) = Search(Make(busyArms: 2), budget: 2_000);

        Assert.True(plan is not null, $"no plan within the budget ({expansions} checkLimits calls)");
        Assert.Equal(4, plan!.Count);
    }

    [Fact]
    public void HoldingTheBlocker_FirstLayerNeedsTheArmFree()
    {
        // The relaxed plan frees arm1 with a fallback leaf, so the atom it needs first is (occupied arm1 false): any
        // real action that adds it, such as putting the blocker on spare, is a helpful action (ADR-036), though the
        // projection has no such action.
        var lab = Make(busyArms: 2);
        var statics = StaticAnalysis.Of(lab.Domain);
        var g = GoalProjection.Build(Grounder.Compile(lab.Domain, statics), statics, lab.Prover, lab.Start, lab.Goal,
            ClassicalLimits.Default, () => { });
        var state = HoldingTheBlocker(lab);
        var ids = state.Atoms().Select(a => g.Atoms.TryGet(a, out var id) ? id : -1).Where(id => id >= 0);
        var needed = new List<int>();

        var h = new RelaxedPlanHeuristic(g).Evaluate(SolverState.FromIds(ids, g.Atoms.Count),
            GoalTest.Create(lab.Goal, g, statics, lab.Prover), needed);

        Assert.Equal(3, h);
        Assert.Equal(["(OCCUPIED ARM1 FALSE)"], needed.Select(id => SExprPrinter.Prin1(g.Atoms.Atom(id))));
    }

    [Fact]
    public void Hand_SomeFreePlace_OnlyFreePlacesAreBound()
    {
        // Putting x down binds the place. With e1 free at the start, the occupied places o1..o20 are not bound, so
        // none of them becomes a "clear o_i" subgoal pulling in the pick of w_i (ADR-037).
        var g = Project(MakeHand(free: 1, occupied: 20));

        Assert.Equal(["(!PICK F1 SRC ARM1)", "(!PLACE X E1 ARM1)"], Heads(g).Where(h => !h.StartsWith("(LEAF")));
    }

    [Fact]
    public void Hand_NoFreePlace_EveryPlaceIsBound()
    {
        // No binding holds at the start: every place is bound, as before ADR-037, and clearing one is a subgoal.
        var g = Project(MakeHand(free: 0, occupied: 2));

        Assert.Contains("(!PLACE X O1 ARM1)", Heads(g));
        Assert.Contains("(!PLACE X O2 ARM1)", Heads(g));
        Assert.Contains("(!PICK W1 O1 ARM1)", Heads(g));
    }

    [Fact]
    public void Hand_SomeFreePlace_PutsDownAndPicks()
    {
        var (plan, _) = Search(MakeHand(free: 1, occupied: 20), budget: 100);

        Assert.Equal(["(!PLACE X E1 ARM1)", "(!PICK F1 SRC ARM1)"], plan!.Select(h => SExprPrinter.Prin1(h)));
    }

    [Fact]
    public void Projection_FallbackLeaves_AreTheStartAtomsItAdds()
    {
        // The projection: pick f1, pick the blocker, place f1 on dst. Of the atoms they add, two hold at the start.
        var lab = Make(busyArms: 2);
        var statics = StaticAnalysis.Of(lab.Domain);
        var g = GoalProjection.Build(Grounder.Compile(lab.Domain, statics), statics, lab.Prover, lab.Start, lab.Goal,
            ClassicalLimits.Default, () => { });

        Assert.Equal(["(LEAF (OCCUPIED ARM1 FALSE))", "(LEAF (OCCUPIED DST TRUE))"],
            g.Fallback!.Select(a => SExprPrinter.Prin1(a.Head)).Order());
        Assert.DoesNotContain(g.Actions, a => g.Fallback!.Contains(a));
    }

    [Fact]
    public void Swap_WithBusyArms_WithinASmallSearch()
    {
        // Six actions, b through spare. b on spare is somewhere the projection does not know, so that step of the plan
        // raises h from 4 to 5 and every busy-arm state (h 4) comes first: GBFS alone expands the whole plateau.
        var (plan, expansions) = Search(MakeSwap(busyArms: 2), budget: 2_000);

        Assert.True(plan is not null, $"no plan within the budget ({expansions} checkLimits calls)");
        Assert.Equal(6, plan!.Count);
    }

    [Fact]
    public void WithoutBusyArms_MovesTheBlocker()
    {
        // The same problem without the plateau: the state holding the blocker is expanded early even when its h is
        // null, so the problem above was the plateau's, not the domain's.
        var (plan, _) = Search(Make(busyArms: 0), budget: 2_000);

        Assert.NotNull(plan);
        Assert.Equal(4, plan!.Count);
    }
}
