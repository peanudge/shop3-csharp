using System.Diagnostics;
using Shop3.Hybrid.Classical;
using Shop3.Hybrid.Goals;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Does the goal reducer solve goal tasks with the classical solver when asked to (<see cref="GoalSearch.Classical"/>)?
/// Goal methods first, then one <c>GOAL-PLAN</c> candidate per solver plan; a domain the solver cannot ground falls
/// back to the depth-first path, with the reason recorded.
/// </summary>
public class ClassicalIntegrationTests
{
    static (PlanResult R, GoalTaskReducer Reducer) Run(string text, HybridOptions hybrid, PlanOptions? options = null)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        var reducer = new GoalTaskReducer(hybrid);
        var r = lib.FindPlans(lib.LastProblem!, (options ?? new PlanOptions()) with { TaskReducer = reducer });
        return (r, reducer);
    }

    static readonly HybridOptions Classical = new() { GoalSearch = GoalSearch.Classical };

    static string[] Steps(PlanResult r, int plan = 0) =>
        [.. r.Plans[plan].Steps.Select(s => SExprPrinter.Prin1(s.Action))];

    static List<string> FinalState(PlanResult r) =>
        [.. r.FinalStates![0].Select(a => SExprPrinter.Prin1(a))];

    const string Lights = """
        (defdomain light
          ((:operator (!turn-on ?l) ((lamp ?l) (off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!turn-off ?l) ((lamp ?l) (on ?l)) ((on ?l)) ((off ?l)))
           (:operator (!repair ?l) ((lamp ?l) (broken ?l)) ((broken ?l)) ((off ?l)))))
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
        Assert.Empty(reducer.Fallbacks);
    }

    [Fact] public void Classical_GoalAlreadyHolds_NoSolverRun()
    {
        // Plan-tree extraction drops GOAL-HOLDS's empty reduction, leaving the goal node ((:GOAL g) NIL NIL), and
        // fails on a tree with no steps: the method adds !mark so the tree has one, and the test looks for that node.
        var (r, reducer) = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((lamp ?l) (off ?l)) ((off ?l)) ((on ?l)))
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
        Assert.Empty(reducer.Fallbacks);
    }

    [Fact] public void Classical_GoalVariableBindingFlowsToNextTask()
    {
        // r1 is at no place at the start, so the solver must place it; the re-posted goal binds ?where.
        var (r, _) = Run("""
            (defdomain robots
              ((:operator (!deploy ?r ?p) ((robot ?r) (spot ?p) (stored ?r)) ((stored ?r)) ((at ?r ?p)))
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
        Assert.Empty(reducer.Fallbacks);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1), $"elapsed {sw.Elapsed}");
    }

    [Fact] public void Classical_OuterFailure_SecondPlanFromGenerator()
    {
        // The first plan reaches b; !check-c then fails and the planner asks the solver for the next goal state, c.
        var (r, _) = Run("""
            (defdomain roads
              ((:operator (!drive ?r ?from ?to) ((robot ?r) (at ?r ?from) (connected ?from ?to)) ((at ?r ?from)) ((at ?r ?to)))
               (:operator (!check-c) ((at r1 c)) () ())))
            (defproblem p roads
              ((robot r1) (at r1 a) (connected a b) (connected a x) (connected x c))
              ((:goal (or (at r1 b) (at r1 c))) (!check-c)))
            """, Classical);
        Assert.Equal(["(!DRIVE R1 A X)", "(!DRIVE R1 X C)", "(!CHECK-C)"], Steps(r));
    }

    [Fact] public void Classical_TruckDomain_PlanApplies()
    {
        // ?from is not in the head: the planner replays (!drive t1 b) with its first satisfier, which the solver's
        // unambiguous ground action matches.
        var (r, _) = Run("""
            (defdomain trucks
              ((:operator (!drive ?t ?to) ((truck ?t) (at ?t ?from) (road ?from ?to)) ((at ?t ?from)) ((at ?t ?to)))))
            (defproblem p trucks
              ((truck t1) (at t1 a) (road a b) (road b c))
              ((:goal (at t1 c))))
            """, Classical, new PlanOptions { CollectState = true });
        Assert.Equal(2, Steps(r).Length);
        var state = FinalState(r);
        Assert.Contains("(AT T1 C)", state);
        Assert.DoesNotContain("(AT T1 A)", state);
    }

    [Fact] public void Classical_EvalOperator_FallsBackToDepthFirst()
    {
        var text = """
            (defdomain light
              ((:operator (!turn-on ?l) ((lamp ?l) (off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!turn-off ?l) ((lamp ?l) (on ?l)) ((on ?l)) ((off ?l)))
               (:operator (!repair ?l) ((lamp ?l) (broken ?l)) ((broken ?l)) ((off ?l)))
               (:operator (!noop) ((eval t)) () ())))
            (defproblem p light
              ((lamp lamp1) (lamp lamp2) (off lamp1) (broken lamp2))
              ((:goal (and (on lamp1) (on lamp2)))))
            """;
        var (classical, reducer) = Run(text, Classical, new PlanOptions { PlanTree = true });
        var (depthFirst, _) = Run(text, new HybridOptions { GoalSearch = GoalSearch.DepthFirst });
        Assert.Equal(Steps(depthFirst), Steps(classical));
        Assert.Equal([FallbackReason.OperatorNotGroundable], reducer.Fallbacks);
        Assert.Contains("GOAL-ACTION", SExprPrinter.Prin1(Assert.Single(classical.Trees!)));
    }

    [Fact] public void Classical_GoalMethodTriedFirst()
    {
        // GoalActionTests.MethodPartial_ActionsFillTheRest, with the solver.
        var (r, _) = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!turn-on-carefully ?l) ((off ?l)) ((off ?l)) ((on ?l)))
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

    [Fact] public void Classical_RegroundsWhenStateLeavesClosure()
    {
        // Only !turn-on is allowed, so the closure grounded in the first method's state holds (x) but not (y): the
        // second method's state leaves it, and the solver grounds again.
        var (r, reducer) = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((lamp ?l) (off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!make-x) () () ((x)))
               (:operator (!make-y) () () ((y)))
               (:operator (!fail) ((never)) () ())
               (:method (top) () ((!make-x) (:goal (on lamp1)) (!fail)))
               (:method (top) () ((!make-y) (:goal (on lamp1))))))
            (defproblem p light
              ((lamp lamp1) (off lamp1))
              ((top)))
            """, Classical with { Operators = ["!turn-on"] });
        Assert.Equal(["(!MAKE-Y)", "(!TURN-ON LAMP1)"], Steps(r));
        Assert.Equal(2, reducer.Solver!.Groundings);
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

    [Fact] public void Classical_UnorderedSiblingUndoesGoal_ContinuesPursuit()
    {
        // Under :unordered the planner may put !turn-off between the plan's !turn-on and the re-posted goal, which then
        // finds g false. It does not stop on that: it continues the pursuit, which here ends at once, because !turn-off
        // returned to the start state the pursuit already passed. The other interleavings give the plans.
        var text = """
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:unordered (:goal (on lamp1)) (!turn-off lamp1))))
            """;
        var all = new PlanOptions { Which = Which.All };
        var (classical, _) = Run(text, Classical, all);
        var (depthFirst, _) = Run(text, new HybridOptions { GoalSearch = GoalSearch.DepthFirst }, all);
        Assert.NotEmpty(classical.Plans);
        Assert.Equal(depthFirst.Plans.Count, classical.Plans.Count);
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
              ((:operator (!turn-on ?l) ((lamp ?l) (off ?l) (exists (?s) (switch ?s ?l))) ((off ?l)) ((on ?l)))))
            (defproblem p light
              ((lamp lamp1) (off lamp1) (switch s1 lamp1))
              ((:goal (on lamp1))))
            """;
        for (int i = 0; i < 20; i++)
            Assert.Single(Run(text, Classical).R.Plans);
        Assert.DoesNotContain(InternedNames(), n => n.Contains('~'));
    }

    [Fact] public void Classical_AmbiguousHeadOnlyPath_FallsBackAndMatchesDepthFirst()
    {
        // (!unload) has two ground actions in the start state with different effects, so the solver skips both and
        // runs out of plans. That is no proof the goal is unreachable: the pursuit falls back to the depth-first path.
        var text = """
            (defdomain unload
              ((:operator (!unload) ((in ?p)) ((in ?p)) ((here ?p)))))
            (defproblem p unload
              ((in p1) (in p2))
              ((:goal (here p2))))
            """;
        var (classical, reducer) = Run(text, Classical);
        var (depthFirst, _) = Run(text, new HybridOptions { GoalSearch = GoalSearch.DepthFirst });
        Assert.NotEmpty(depthFirst.Plans);
        Assert.Equal(Steps(depthFirst), Steps(classical));
        Assert.Equal([FallbackReason.Ambiguous], reducer.Fallbacks);
    }

    [Fact] public void Classical_AmbiguousTruck_FallsBackAndMatchesDepthFirst()
    {
        // t1 is at a and at b: (!drive t1 c) has two ground actions with different deletes, both skipped.
        var text = """
            (defdomain trucks
              ((:operator (!drive ?t ?to) ((truck ?t) (at ?t ?from) (road ?from ?to)) ((at ?t ?from)) ((at ?t ?to)))))
            (defproblem p trucks
              ((truck t1) (at t1 a) (at t1 b) (road a c) (road b c))
              ((:goal (and (at t1 c) (not (at t1 a)) (not (at t1 b))))))
            """;
        var (classical, reducer) = Run(text, Classical);
        var (depthFirst, _) = Run(text, new HybridOptions { GoalSearch = GoalSearch.DepthFirst });
        Assert.NotEmpty(depthFirst.Plans);
        Assert.Equal(Steps(depthFirst), Steps(classical));
        Assert.Equal([FallbackReason.Ambiguous], reducer.Fallbacks);
    }

    [Fact] public void Classical_UnorderedSiblingBreaksGoal_PursuitAsksSolverAgain()
    {
        // !break, put between the plan's !turn-on and the re-posted goal, leaves the lamp broken: a state the pursuit
        // has not passed. The re-posted goal is false, and the pursuit continues there: no goal method, so the solver
        // again, with the steps left, which plans !repair then !turn-on.
        var text = """
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!repair ?l) ((broken ?l)) ((broken ?l)) ((off ?l)))
               (:operator (!break ?l) ((on ?l)) ((on ?l)) ((broken ?l)))))
            (defproblem p light
              ((off lamp1))
              ((:unordered (:goal (on lamp1)) (!break lamp1))))
            """;
        var (r, reducer) = Run(text, Classical, new PlanOptions { Which = Which.All });
        Assert.Contains(r.Plans, p => p.Steps.Select(st => SExprPrinter.Prin1(st.Action)).SequenceEqual(
            ["(!TURN-ON LAMP1)", "(!BREAK LAMP1)", "(!REPAIR LAMP1)", "(!TURN-ON LAMP1)"]));
        Assert.True(reducer.FalsePlanRePosts > 0);
        Assert.Empty(reducer.Fallbacks);
    }

    [Fact] public void Classical_MethodAfterFallback_OneFallbackPerGoalTask()
    {
        // !noop makes the domain ungroundable. After the fallback's first action the goal method applies; the goal it
        // posts again belongs to the same pursuit, which stays depth-first and is not recorded again.
        var (r, reducer) = Run("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!noop) ((eval t)) () ())
               (:method (:goal (and (on lamp1) (on lamp2) (on lamp3)))
                 second
                 ((on lamp1) (off lamp2))
                 ((!turn-on lamp2)))))
            (defproblem p light
              ((off lamp1) (off lamp2) (off lamp3))
              ((:goal (and (on lamp1) (on lamp2) (on lamp3)))))
            """, Classical);
        Assert.Equal(["(!TURN-ON LAMP1)", "(!TURN-ON LAMP2)", "(!TURN-ON LAMP3)"], Steps(r));
        Assert.Equal([FallbackReason.OperatorNotGroundable], reducer.Fallbacks);
    }
}
