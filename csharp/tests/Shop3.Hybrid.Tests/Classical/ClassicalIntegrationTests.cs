using System.Diagnostics;
using Shop3.Building;
using Shop3.Evaluation;
using Shop3.Hybrid.Classical;
using Shop3.Hybrid.Goals;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Does the goal reducer solve goal tasks with classical search?
/// Goal methods first, then one <c>GOAL-PLAN</c> candidate per solver plan over the domain's <c>:action</c>s.
/// </summary>
public class ClassicalIntegrationTests
{
    static (PlanResult R, GoalTaskReducer Reducer) Run(string text, HybridOptions hybrid, PlanOptions? options = null,
        ClassicalLimits? limits = null)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        var reducer = new GoalTaskReducer(hybrid) { Limits = limits ?? ClassicalLimits.Default };
        var r = lib.FindPlans(lib.LastProblem!, (options ?? new PlanOptions()) with { TaskReducer = reducer });
        return (r, reducer);
    }

    static readonly HybridOptions Classical = new();

    static string[] Steps(PlanResult r, int plan = 0) =>
        [.. r.Plans[plan].Steps.Select(s => SExprPrinter.Prin1(s.Action))];

    static List<string> FinalState(PlanResult r) =>
        [.. r.FinalStates![0].Select(a => SExprPrinter.Prin1(a))];

    const string Lights = """
        (defdomain light
          ((:action turn-on
            :parameters (?l)
            :precondition (and (lamp ?l) (off ?l))
            :effect (and (not (off ?l)) (on ?l)))
           (:action turn-off
            :parameters (?l)
            :precondition (and (lamp ?l) (on ?l))
            :effect (and (not (on ?l)) (off ?l)))
           (:action repair
            :parameters (?l)
            :precondition (and (lamp ?l) (broken ?l))
            :effect (and (not (broken ?l)) (off ?l)))))
        """;

    [Fact] public void Classical_LightDomain_PlanLabeledGoalPlan()
    {
        var (r, reducer) = Run(Lights + """
            (defproblem p light
              ((lamp lamp1) (lamp lamp2) (off lamp1) (broken lamp2))
              ((:goal (and (on lamp1) (on lamp2)))))
            """, Classical, new PlanOptions { PlanTree = true });
        Assert.Equal(3, Steps(r).Length);
        Assert.Contains("GOAL-PLAN", SExprPrinter.Prin1(Assert.Single(r.Trees!)));
        Assert.Equal(1, reducer.Solver!.Stats.Projections);
    }

    [Fact] public void Classical_GoalAlreadyHolds_NoSolverRun()
    {
        // Plan-tree extraction drops GOAL-HOLDS's empty reduction, leaving the goal node ((:GOAL g) NIL NIL), and
        // fails on a tree with no steps: the method adds !mark so the tree has one, and the test looks for that node.
        var (r, reducer) = Run("""
            (defdomain light
              ((:action turn-on
                :parameters (?l)
                :precondition (and (lamp ?l) (off ?l))
                :effect (and (not (off ?l)) (on ?l)))
               (:operator (!mark) () () ((marked)))
               (:method (go) () ((:goal (on lamp1)) (!mark)))))
            (defproblem p light
              ((lamp lamp1) (on lamp1))
              ((go)))
            """, Classical, new PlanOptions { PlanTree = true });
        Assert.Equal(["(!MARK)"], Steps(r));
        var tree = SExprPrinter.Prin1(Assert.Single(r.Trees!));
        Assert.Contains("((:GOAL (ON LAMP1)) NIL NIL)", tree);
        Assert.DoesNotContain("GOAL-PLAN", tree);
        Assert.Equal(0, reducer.Solver!.Stats.Projections);
    }

    [Fact] public void Classical_GoalVariableBindingFlowsToNextTask()
    {
        // r1 is at no place at the start, so the solver must place it; the re-posted goal binds ?where.
        var (r, _) = Run("""
            (defdomain robots
              ((:action deploy
                :parameters (?r ?p)
                :precondition (and (robot ?r) (spot ?p) (stored ?r))
                :effect (and (not (stored ?r)) (at ?r ?p)))
               (:operator (!report ?w) () () ((reported ?w)))))
            (defproblem p robots
              ((robot r1) (spot a) (spot b) (stored r1))
              ((:goal (at r1 ?where)) (!report ?where)))
            """, Classical, new PlanOptions { CollectState = true });
        var state = FinalState(r);
        var at = Assert.Single(state, a => a.StartsWith("(AT R1 "));
        var place = at["(AT R1 ".Length..^1];
        Assert.Contains($"(REPORTED {place})", state);
    }

    [Fact] public void Classical_UnreachableGoal_NoPlanFast()
    {
        var sw = Stopwatch.StartNew();
        var (r, reducer) = Run(Lights + """
            (defproblem p light
              ((lamp lamp1) (off lamp1))
              ((:goal (on missing))))
            """, Classical);
        sw.Stop();
        Assert.Empty(r.Plans);
        Assert.False(r.TimedOut);
        Assert.Equal(1, reducer.Solver!.Stats.Projections);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1), $"elapsed {sw.Elapsed}");
    }

    [Fact] public void UnreachableGoal_VerdictCounted()
    {
        // Classical_UnreachableGoal_NoPlanFast, counted: the relaxed reachability check proves the goal unreachable.
        var (r, reducer) = Run(Lights + """
            (defproblem p light
              ((lamp lamp1) (off lamp1))
              ((:goal (on missing))))
            """, Classical);
        Assert.Empty(r.Plans);
        Assert.Equal(1, reducer.Solver!.Stats.UnreachableVerdicts);
        Assert.Equal(Reachability.Unreachable, reducer.Solver!.Stats.LastReachability);
    }

    [Fact] public void ReachabilityUnknown_UnreachableGoal_NoPlanNoException()
    {
        // With no budget the check gives up ("unknown"), so the search runs and exhausts its open list: still no plan.
        var (r, reducer) = Run(Lights + """
            (defproblem p light
              ((lamp l1) (off l1) (lamp l2) (off l2))
              ((:goal (on l3))))
            """, Classical, limits: ClassicalLimits.Default with { MaxReachabilityAtoms = 0 });
        Assert.Empty(r.Plans);
        Assert.False(r.TimedOut);
        Assert.Equal(Reachability.Unknown, reducer.Solver!.Stats.LastReachability);
        Assert.Equal(0, reducer.Solver!.Stats.UnreachableVerdicts);
        Assert.True(reducer.Solver!.Stats.Expansions > 0);
    }

    [Fact] public void GoalAtStart_SkipsReachability()
    {
        // The reducer's GOAL-HOLDS check never lets a true goal reach the solver, so the solver is asked directly:
        // one empty plan, and neither a projection nor a reachability check (whose zero budget would answer "unknown").
        var lib = new Shop3Library();
        lib.LoadText(Lights);
        var domain = lib.LastDomain!;
        var goal = SExprReader.ReadOne("(on l1)");
        var search = new ClassicalGoalSearch(domain, ClassicalLimits.Default with { MaxReachabilityAtoms = 0 }, goal);
        var prover = new TheoremProver(domain, new Evaluator(lib.Functions));
        var state = new MixedState([.. Lisp.Iterate(SExprReader.ReadOne("((lamp l1) (on l1))"))]);
        var plans = search.Plans(prover, state, goal, 10, () => { }).ToList();
        Assert.Empty(Assert.Single(plans));
        Assert.Null(search.Stats.LastReachability);
        Assert.Equal(0, search.Stats.Projections);
    }

    [Fact] public void RackLab_EightRacks_PlansWithinTenSeconds()
    {
        var lib = new Shop3Library();
        var domain = RackLab.BuildDomain();
        lib.AddDomain(domain);
        var problem = RackLab.BuildProblem(8, 96, 2);
        var r = new HybridShop3Library(lib).FindPlans(problem,
            options: new PlanOptions { TimeLimit = TimeSpan.FromSeconds(10) },
            hybrid: new HybridOptions { MaxStepsPerGoal = 400 });
        Assert.False(r.TimedOut);
        Assert.NotEmpty(r.Plans);
        var steps = r.Plans[0].Steps;

        // Independent check: the plain planner, given the plan's steps as tasks, applies every one of them, and its
        // final state meets the goal.
        var replay = new ProblemBuilder("replay", problem.DomainName)
            .Tasks([.. steps.Select(s => new TaskExpr(s.Action))])
            .Build() with { State = problem.State };
        var replayed = lib.FindPlans(replay, new PlanOptions { CollectState = true });
        Assert.NotEmpty(replayed.Plans);
        Assert.Equal(steps.Count, replayed.Plans[0].Steps.Count);
        var prover = new TheoremProver(domain, new Evaluator(lib.Functions));
        var final = new MixedState([.. replayed.FinalStates![0]]);
        Assert.NotEmpty(prover.FindSatisfiers(RackLab.Goal(8, 2), final, Bindings.Empty, justOne: true));
    }

    [Fact] public void RackLab_EightRacks_VariableGoal_PlansWithinTwoSeconds()
    {
        // "t1 into any slot of rack8": the goal's variable is bound only by a static literal (ADR-027 final review I1).
        var lib = new Shop3Library();
        var domain = RackLab.BuildDomain();
        lib.AddDomain(domain);
        var goal = RackLab.AnySlotGoal(tube: 1, rack: 8);
        var problem = RackLab.BuildProblem(8, 96, goal);
        var clock = Stopwatch.StartNew();
        var r = new HybridShop3Library(lib).FindPlans(problem,
            options: new PlanOptions { TimeLimit = TimeSpan.FromSeconds(10), CollectState = true },
            hybrid: new HybridOptions { MaxStepsPerGoal = 400 });
        clock.Stop();

        Assert.False(r.TimedOut);
        Assert.NotEmpty(r.Plans);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2), $"took {clock.Elapsed.TotalMilliseconds:F0} ms");
        var prover = new TheoremProver(domain, new Evaluator(lib.Functions));
        var final = new MixedState([.. r.FinalStates![0]]);
        Assert.NotEmpty(prover.FindSatisfiers(goal.Sexpr, final, Bindings.Empty, justOne: true));
    }

    [Fact] public void PickLab_DisjointDynamicAtoms_PlansWithinTenSeconds()
    {
        // Issue #24: !pick's (location ?l ?from) and (occupied ?to false) share no variable. With the fixed join order
        // of ADR-027 one expansion took about 2.6 s here and the goal timed out; the cost-based order (ADR-030) plans
        // it in about 1.3 s.
        var lib = new Shop3Library();
        var domain = PickLab.BuildDomain();
        lib.AddDomain(domain);
        // w400 (a tip rack in z14n24) and w399 (a plate in z14n23) go to the empty zone 15, through the transfer nests.
        var goal = new[] { (400, PickLab.Nest(15, 2)), (399, PickLab.Nest(15, 3)) };
        var problem = PickLab.BuildProblem(20, 30, 400, goal);
        var r = new HybridShop3Library(lib).FindPlans(problem,
            options: new PlanOptions { TimeLimit = TimeSpan.FromSeconds(10), CollectState = true },
            hybrid: new HybridOptions { MaxStepsPerGoal = 400 });
        Assert.False(r.TimedOut);
        Assert.NotEmpty(r.Plans);
        var prover = new TheoremProver(domain, new Evaluator(lib.Functions));
        var final = new MixedState([.. r.FinalStates![0]]);
        foreach (var (w, nest) in goal)
            Assert.Contains($"(LOCATION W{w} {nest.ToUpperInvariant()})", final.Atoms().Select(a => SExprPrinter.Prin1(a)));
    }

    [Fact] public void Classical_OuterFailure_SecondPlanFromGenerator()
    {
        // The first plan reaches b; !check-c then fails and the planner asks the solver for the next goal state, c.
        var (r, _) = Run("""
            (defdomain roads
              ((:action drive
                :parameters (?r ?from ?to)
                :precondition (and (robot ?r) (at ?r ?from) (connected ?from ?to))
                :effect (and (not (at ?r ?from)) (at ?r ?to)))
               (:operator (!check-c) ((at r1 c)) () ())))
            (defproblem p roads
              ((robot r1) (at r1 a) (connected a b) (connected a x) (connected x c))
              ((:goal (or (at r1 b) (at r1 c))) (!check-c)))
            """, Classical);
        Assert.Equal(["(!DRIVE R1 A X)", "(!DRIVE R1 X C)", "(!CHECK-C)"], Steps(r));
    }

    [Fact] public void Classical_TruckDomain_PlanApplies()
    {
        // The planner replays each (!drive t1 from to) the solver planned, and ends where the solver said.
        var (r, _) = Run("""
            (defdomain trucks
              ((:action drive
                :parameters (?t ?from ?to)
                :precondition (and (truck ?t) (at ?t ?from) (road ?from ?to))
                :effect (and (not (at ?t ?from)) (at ?t ?to)))))
            (defproblem p trucks
              ((truck t1) (at t1 a) (road a b) (road b c))
              ((:goal (at t1 c))))
            """, Classical, new PlanOptions { CollectState = true });
        Assert.Equal(2, Steps(r).Length);
        var state = FinalState(r);
        Assert.Contains("(AT T1 C)", state);
        Assert.DoesNotContain("(AT T1 A)", state);
    }

    [Fact] public void Classical_GoalMethodTriedFirst()
    {
        // GoalActionTests.MethodPartial_ActionsFillTheRest, with the solver.
        var (r, _) = Run("""
            (defdomain light
              ((:action turn-on
                :parameters (?l)
                :precondition (off ?l)
                :effect (and (not (off ?l)) (on ?l)))
               (:action turn-on-carefully
                :parameters (?l)
                :precondition (off ?l)
                :effect (and (not (off ?l)) (on ?l)))
               (:method (:goal (and (on lamp1) (on lamp2)))
                 partial
                 ((off lamp1))
                 ((!turn-on-carefully lamp1)))))
            (defproblem p light
              ((off lamp1) (off lamp2))
              ((:goal (and (on lamp1) (on lamp2)))))
            """, Classical);
        Assert.Equal("(!TURN-ON-CAREFULLY LAMP1)", Steps(r)[0]);
    }

    [Fact] public void Classical_TwoGoalTasks_OneProjectionEach()
    {
        // The goal task is reached twice, after !make-x (whose branch then fails) and after !make-y: each call of the
        // solver builds its own goal projection from its state.
        var (r, reducer) = Run("""
            (defdomain light
              ((:action turn-on
                :parameters (?l)
                :precondition (and (lamp ?l) (off ?l))
                :effect (and (not (off ?l)) (on ?l)))
               (:operator (!make-x) () () ((x)))
               (:operator (!make-y) () () ((y)))
               (:operator (!fail) ((never)) () ())
               (:method (top) () ((!make-x) (:goal (on lamp1)) (!fail)))
               (:method (top) () ((!make-y) (:goal (on lamp1))))))
            (defproblem p light
              ((lamp lamp1) (off lamp1))
              ((top)))
            """, Classical);
        Assert.Equal(["(!MAKE-Y)", "(!TURN-ON LAMP1)"], Steps(r));
        Assert.Equal(2, reducer.Solver!.Stats.Projections);
    }

    [Fact] public void Classical_TimeLimit_Honored()
    {
        var lamps = Enumerable.Range(1, 12).Select(i => $"lamp{i}").ToArray();
        var (r, _) = Run(Lights + $$"""
            (defproblem p light
              ({{string.Join(" ", lamps.Select(l => $"(lamp {l}) (broken {l})"))}})
              ((:goal (and {{string.Join(" ", lamps.Select(l => $"(on {l})"))}}))))
            """, Classical, new PlanOptions { TimeLimit = TimeSpan.FromMilliseconds(1) });
        Assert.True(r.TimedOut);
    }

    // ADR-020: proving (!pair ?a ?b) over 100 objects asks the prover for 10,000 bindings (now in the relaxed
    // reachability check, ADR-027). With the old repeated shop-union that took seconds between limit checks (about 3 s
    // here, 25 s with 200 objects); the linear union keeps it short, so the 200 ms TimeLimit is honoured well within 2 s.
    [Fact] public void Classical_TimeLimit_HeavyGrounding_Responsive()
    {
        var objects = string.Join(" ", Enumerable.Range(0, 100).Select(i => $"(n o{i})"));
        var sw = Stopwatch.StartNew();
        var (r, reducer) = Run($$"""
            (defdomain d
              ((:action pair
                :parameters (?a ?b)
                :precondition (and (n ?a) (n ?b))
                :effect (p ?a ?b))))
            (defproblem p d ({{objects}}) ((:goal (q))))
            """, Classical, new PlanOptions { TimeLimit = TimeSpan.FromMilliseconds(200) });
        sw.Stop();
        Assert.Empty(r.Plans);
        Assert.Equal(1, reducer.Solver!.Stats.Projections);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), $"elapsed {sw.Elapsed}");
    }

    [Fact] public void Classical_UnorderedSiblingUndoesGoal_ContinuesPursuit()
    {
        // Under :unordered the planner may put !turn-off between the plan's !turn-on and the re-posted goal, which then
        // finds g false. It does not stop on that: it continues the pursuit, which here ends at once, because !turn-off
        // returned to the start state the pursuit already passed. The other interleaving gives the plan.
        var text = """
            (defdomain light
              ((:action turn-on
                :parameters (?l)
                :precondition (off ?l)
                :effect (and (not (off ?l)) (on ?l)))
               (:action turn-off
                :parameters (?l)
                :precondition (on ?l)
                :effect (and (not (on ?l)) (off ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:unordered (:goal (on lamp1)) (!turn-off lamp1))))
            """;
        var all = new PlanOptions { Which = Which.All };
        var (classical, _) = Run(text, Classical, all);
        // One plan, as depth-first search over the same actions found (fixed when depth-first was removed).
        Assert.Equal(["(!TURN-ON LAMP1) (!TURN-OFF LAMP1)"],
            classical.Plans.Select(p => string.Join(" ", p.Steps.Select(s => SExprPrinter.Prin1(s.Action)))));
    }

    static IReadOnlyCollection<string> InternedNames()
    {
        var table = (System.Collections.IDictionary)typeof(Symbol)
            .GetField("Table", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .GetValue(null)!;
        return [.. table.Keys.Cast<string>()];
    }

    [Fact] public void Classical_ExistsPrecondition_InternTableDoesNotGrow()
    {
        // The solver renames an exists variable per compile. The new names must not enter the process-wide intern
        // table, or a long-running host leaks memory on every FindPlans. Only the solver writes names with '~'.
        var text = """
            (defdomain light
              ((:action turn-on
                :parameters (?l)
                :precondition (and (lamp ?l) (off ?l) (exists (?s) (switch ?s ?l)))
                :effect (and (not (off ?l)) (on ?l)))))
            (defproblem p light
              ((lamp lamp1) (off lamp1) (switch s1 lamp1))
              ((:goal (on lamp1))))
            """;
        for (int i = 0; i < 20; i++)
            Assert.Single(Run(text, Classical).R.Plans);
        Assert.DoesNotContain(InternedNames(), n => n.Contains('~'));
    }

    [Fact] public void Classical_UnorderedSiblingBreaksGoal_PursuitAsksSolverAgain()
    {
        // !break, put between the plan's !turn-on and the re-posted goal, leaves the lamp broken: a state the pursuit
        // has not passed. The re-posted goal is false, and the pursuit continues there: no goal method, so the solver
        // again, with the steps left, which plans !repair then !turn-on.
        var text = """
            (defdomain light
              ((:action turn-on
                :parameters (?l)
                :precondition (off ?l)
                :effect (and (not (off ?l)) (on ?l)))
               (:action repair
                :parameters (?l)
                :precondition (broken ?l)
                :effect (and (not (broken ?l)) (off ?l)))
               (:operator (!break ?l) ((on ?l)) ((on ?l)) ((broken ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:unordered (:goal (on lamp1)) (!break lamp1))))
            """;
        var (r, reducer) = Run(text, Classical, new PlanOptions { Which = Which.All });
        Assert.Contains(r.Plans, p => p.Steps.Select(st => SExprPrinter.Prin1(st.Action)).SequenceEqual(
            ["(!TURN-ON LAMP1)", "(!BREAK LAMP1)", "(!REPAIR LAMP1)", "(!TURN-ON LAMP1)"]));
        Assert.True(reducer.FalsePlanRePosts > 0);
    }
}
