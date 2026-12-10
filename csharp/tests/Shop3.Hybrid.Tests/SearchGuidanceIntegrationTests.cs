using System.Diagnostics;
using Shop3.Evaluation;
using Shop3.Hybrid.Goals;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// ADR-019's pruning and RelaxedPlan ordering together with the planner's search options: the plans and final states
/// found never change with pruning (also when it cuts in the middle of the search), cases that are not a proof are
/// never cut, every plan ends in a state where the goals hold, every ordering finds the same plans, OptimizeCost still
/// finds the cheapest plan, plan trees, <c>:unordered</c>, time limit and cancellation while the relaxed analysis is in
/// use, and concurrent calls.
/// </summary>
public class SearchGuidanceIntegrationTests
{
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    // ADR-019's pruning and ordering act on the depth-first path; the classical solver (the default) uses neither.
    static readonly HybridOptions Defaults = new() { GoalSearch = GoalSearch.DepthFirst };

    static readonly HybridOptions[] Variants =
    [
        Defaults with { PruneUnreachableGoals = false },
        Defaults,
        Defaults with { ActionOrdering = ActionOrdering.GoalCount },
        Defaults with { ActionOrdering = ActionOrdering.RelaxedPlan },
        Defaults with { ActionOrdering = ActionOrdering.RelaxedPlan, PruneUnreachableGoals = false },
    ];

    /// <summary>
    /// Every hybrid scenario of the test suite: (text, problem name, a formula every plan's final state satisfies).
    /// The formula is what holds when the plan ends, not every goal task's goal: a later task may break an earlier
    /// goal (ADR-021), as in carpet-first.
    /// </summary>
    static readonly (string Text, string Problem, string FinalGoal)[] AllScenarios =
    [
        (IntegrationTests.BrokenLamp, "broken-lamp-problem", "(and (on lamp1) (on lamp2) (on lamp3))"),
        (IntegrationTests.PlugInOrBattery, "plug-in-or-battery-problem", "(and (on lamp1) (phone-charged))"),
        (DocsExamplesTests.LightsLisp, "two-lamps", "(and (on lamp1) (on lamp2))"),
        (DocsExamplesTests.RoomLisp, "carpet-first", "(painted)"),
        (DocsExamplesTests.RoomLisp, "paint-first", "(carpeted)"),
        (DocsExamplesTests.RoomLisp, "both", "(and (carpeted) (painted))"),
        (DocsExamplesTests.RoomWithMethod, "both", "(and (carpeted) (painted))"),
        (Unreachable, "p", "(on lamp1)"),
        (BlockedByDeletes(3), "p", "(off lamp1)"),
        (IrreversibleDetour(3), "p", "(on lamp1)"),
        (InnerGoalUnreachable_NextMethod, "p", "(on lamp1)"),
        (GoalMethodInnerGoalUnreachable, "p", "(on lamp1)"),
        (NonMonotoneAxiom, "p", "(touched a)"),
        (NonGroundAdd, "p", "(value 2)"),
        (SetofGoal, "p", "(on lamp1)"),
    ];

    /// <summary>
    /// The scenarios for the classical solver, which plans with declared actions only (spec 2026-12-11 §4.4): each
    /// scenario's operators become actions (<c>:%action</c>, the operator-form action the builder emits). Left out:
    /// NonMonotoneAxiom (!touch needs the dynamic axiom FREE, so the solver throws, R3b) and SetofGoal (the solver
    /// cannot ground a SETOF goal, so it throws). NonGroundAdd keeps its operator, which cannot be an action (R2): the
    /// goal method solves it.
    /// </summary>
    static readonly (string Text, string Problem, string FinalGoal)[] ClassicalScenarios =
    [
        .. AllScenarios
            .Where(c => c.Text != NonMonotoneAxiom && c.Text != SetofGoal)
            .Select(c => c.Text == NonGroundAdd ? c : (AsActions(c.Text), c.Problem, c.FinalGoal)),
    ];

    static string AsActions(string text) => text.Replace("(:operator ", "(:%action ");

    public static TheoryData<string, string, string> ClassicalScenariosWithFinalGoal
    {
        get
        {
            var data = new TheoryData<string, string, string>();
            foreach (var (text, problem, finalGoal) in ClassicalScenarios) data.Add(text, problem, finalGoal);
            return data;
        }
    }

    public static TheoryData<string, string> Scenarios
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var (text, problem, _) in AllScenarios) data.Add(text, problem);
            return data;
        }
    }

    public static TheoryData<string, string, string> ScenariosWithFinalGoal
    {
        get
        {
            var data = new TheoryData<string, string, string>();
            foreach (var (text, problem, finalGoal) in AllScenarios) data.Add(text, problem, finalGoal);
            return data;
        }
    }

    const string Unreachable = """
        (defdomain light
          ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))))
        (defproblem p light
          ((off lamp1) (off lamp2))
          ((:goal (on lamp1)) (:goal (and (on lamp2) (powered house)))))
        """;

    /// <summary>
    /// A goal the relaxation reaches but the real search does not: (on lamp1) and (off lamp1) at once. Pruning cannot
    /// cut it, so the search runs through every on/off state of the lamps.
    /// </summary>
    static string BlockedByDeletes(int lamps)
    {
        var names = Enumerable.Range(1, lamps).Select(i => $"lamp{i}").ToArray();
        return $$"""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))))
            (defproblem p light
              ({{string.Join(" ", names.Select(l => $"(off {l})"))}})
              ((:goal (and {{string.Join(" ", names.Select(l => $"(on {l})"))}} (off lamp1)))))
            """;
    }

    /// <summary>
    /// Pruning in the middle of the search: !smash, first in definition order, makes (on lamp1) unreachable for good.
    /// Pruning cuts the goal posted again after it; without pruning the search runs through every switch position
    /// before it backtracks to !turn-on. The switches are reversible and irrelevant to the goal.
    /// </summary>
    static string IrreversibleDetour(int switches)
    {
        var names = Enumerable.Range(1, switches).Select(i => $"s{i}");
        return $$"""
            (defdomain lab
              ((:operator (!smash ?l) ((off ?l)) ((off ?l)) ((smashed ?l)))
               (:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!flip-up ?s) ((down ?s)) ((down ?s)) ((up ?s)))
               (:operator (!flip-down ?s) ((up ?s)) ((up ?s)) ((down ?s)))))
            (defproblem p lab
              ((off lamp1) {{string.Join(" ", names.Select(s => $"(down {s})"))}})
              ((:goal (on lamp1))))
            """;
    }

    /// <summary>
    /// A goal inside an ordinary method is unreachable (no operator adds (powered relay)): the method fails and the
    /// planner backtracks to the next method for the same task.
    /// </summary>
    const string InnerGoalUnreachable_NextMethod = """
        (defdomain lab
          ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))
           (:method (light-room) via-relay () ((:goal (powered relay)) (!turn-on lamp1)))
           (:method (light-room) via-switch () ((:goal (on lamp1))))))
        (defproblem p lab
          ((off lamp1))
          ((light-room)))
        """;

    /// <summary>
    /// A goal method whose subtasks hold an unreachable goal: the method's reduction fails, and the outer goal falls
    /// back to the actions (rules 2–3).
    /// </summary>
    const string GoalMethodInnerGoalUnreachable = """
        (defdomain lab
          ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))
           (:method (:goal (on ?l)) via-relay ((off ?l)) ((:goal (powered relay)) (!turn-on ?l)))))
        (defproblem p lab
          ((off lamp1))
          ((:goal (on lamp1))))
        """;

    // Cases the relaxation cannot over-approximate (ADR-019): pruning must not cut them, so the plan is still found.

    /// <summary>
    /// (free a) comes from an axiom with NOT in its body. Ignoring deletes, (held a) stays true forever, so a
    /// relaxation that evaluated the axiom on the relaxed state would call (touched a) unreachable.
    /// </summary>
    const string NonMonotoneAxiom = """
        (defdomain d
          ((:operator (!release ?x) ((held ?x)) ((held ?x)) ())
           (:operator (!touch ?x) ((free ?x)) () ((touched ?x)))
           (:- (free ?x) ((thing ?x) (not (held ?x))))))
        (defproblem p d
          ((thing a) (held a))
          ((:goal (touched a))))
        """;

    /// <summary>
    /// !set's add (value ?x) is not ground (?x is not bound by the precondition), so it is never an action; the goal
    /// method binds it. A relaxation that dropped non-ground adds would call (value 2) unreachable.
    /// </summary>
    const string NonGroundAdd = """
        (defdomain d
          ((:operator (!set ?x) () () ((value ?x)))
           (:method (:goal (value ?v)) write ((not (value ?v))) ((!set ?v)))))
        (defproblem p d
          ((value 1))
          ((:goal (value 2))))
        """;

    /// <summary>A SETOF goal: it fails with no answers, so it holds only after !turn-on.</summary>
    const string SetofGoal = """
        (defdomain light
          ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))))
        (defproblem p light
          ((off lamp1))
          ((:goal (setof ?l (on ?l) ?all))))
        """;

    static (HybridShop3Library Hybrid, Shop3Library Library) Load(string text)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return (new HybridShop3Library(lib), lib);
    }

    static string[] Steps(PlanResult r, int plan = 0) =>
        [.. r.Plans[plan].Steps.Select(s => SExprPrinter.Prin1(s.Action))];

    static string Everything(PlanResult r) =>
        PlanFormatter.FormatOracle(r) + "\n" +
        string.Join("\n", r.FinalStates!.Select(s => string.Join(" ", s.Select(a => SExprPrinter.Prin1(a)))));

    static string PlansAndStates(PlanResult r) =>
        string.Join("\n", r.Plans.Select((p, i) =>
            string.Join(" ", p.Steps.Select(s => SExprPrinter.Prin1(s.Action))) + " | cost " + SExprPrinter.Prin1(p.Cost)
            + " | " + string.Join(" ", r.FinalStates![i].Select(a => SExprPrinter.Prin1(a)))));

    /// <remarks>
    /// Plan trees are not compared: the plan-tree bookkeeping keeps what failed reductions recorded, as the Lisp does
    /// (tests/fixtures/toy/tree-quirks.lisp), and pruning leaves less of a failed branch to record. See
    /// <see cref="PlanTree_FailedBranchLeftovers_DependOnPruning"/>.
    /// </remarks>
    [Theory, MemberData(nameof(Scenarios))]
    public void Pruning_SamePlansAndStates(string text, string problem)
    {
        var (hybrid, lib) = Load(text);
        foreach (var ordering in new[] { ActionOrdering.DefinitionOrder, ActionOrdering.GoalCount, ActionOrdering.RelaxedPlan })
        {
            string Run(bool prune)
            {
                var r = hybrid.FindPlans(lib.GetProblem(problem),
                    new PlanOptions { Which = Which.All, CollectState = true, TimeLimit = Guard },
                    Defaults with { ActionOrdering = ordering, PruneUnreachableGoals = prune });
                Assert.False(r.TimedOut);
                return PlansAndStates(r);
            }
            Assert.Equal(Run(prune: false), Run(prune: true));
        }
    }

    [Fact] public void PlanTree_FailedBranchLeftovers_DependOnPruning()
    {
        // The goal method via-relay fails on its inner goal (powered relay); !turn-on as an action makes the plan.
        // Its tree still shows via-relay, the failed method (the label is looked up on the first child, Lisp quirk).
        // Without pruning, the inner goal tried !turn-on and recorded a GOAL-ACTION reduction under itself; with
        // pruning it is cut before any reduction, so the leftover is a bare leaf. The plan is the same.
        var (hybrid, lib) = Load(GoalMethodInnerGoalUnreachable);
        string Tree(bool prune)
        {
            var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { PlanTree = true, TimeLimit = Guard },
                Defaults with { PruneUnreachableGoals = prune });
            Assert.Equal(["(!TURN-ON LAMP1)"], Steps(r));
            return SExprPrinter.Prin1(Assert.Single(r.Trees!));
        }
        Assert.Equal(
            "(((:GOAL (ON LAMP1)) VIA-RELAY (((:GOAL (POWERED RELAY)) GOAL-ACTION (((:GOAL (POWERED RELAY)) NIL NIL))) "
            + "((:GOAL (ON LAMP1)) NIL NIL) (1.0 (!TURN-ON LAMP1) 0) ((:GOAL (ON LAMP1)) NIL NIL))))",
            Tree(prune: false));
        Assert.Equal(
            "(((:GOAL (ON LAMP1)) VIA-RELAY (((:GOAL (POWERED RELAY)) NIL NIL) "
            + "((:GOAL (ON LAMP1)) NIL NIL) (1.0 (!TURN-ON LAMP1) 0) ((:GOAL (ON LAMP1)) NIL NIL))))",
            Tree(prune: true));
    }

    /// <summary>Does <paramref name="formula"/> hold in <paramref name="atoms"/>? Proved as a goal task proves it.</summary>
    static bool Holds(Shop3Library lib, IReadOnlyList<object> atoms, string formula) =>
        new TheoremProver(lib.LastDomain!, new Evaluator(lib.Functions))
            .FindSatisfiers(SExprReader.ReadOne(formula), new MixedState(atoms), Bindings.Empty, justOne: true).Count > 0;

    static string[][] SortedPlans(PlanResult r) =>
        [.. r.Plans.Select(p => p.Steps.Select(s => SExprPrinter.Prin1(s.Action)).ToArray())
            .OrderBy(steps => string.Join(" ", steps), StringComparer.Ordinal)];

    [Theory, MemberData(nameof(ScenariosWithFinalGoal))]
    public void EveryVariant_PlansSatisfyGoals_SameCheapestCost(string text, string problem, string finalGoal)
    {
        // Every plan any variant finds, applied to the initial state, ends in a state where finalGoal holds. With
        // OptimizeCost every variant finds a plan of the same lowest cost (or none), whatever order it tries.
        var (hybrid, lib) = Load(text);
        var costs = Variants.Select(v =>
        {
            var all = hybrid.FindPlans(lib.GetProblem(problem),
                new PlanOptions { Which = Which.All, CollectState = true, TimeLimit = Guard }, v);
            Assert.False(all.TimedOut);
            Assert.All(all.FinalStates!, state => Assert.True(Holds(lib, state, finalGoal),
                $"{finalGoal} does not hold in {string.Join(" ", state.Select(a => SExprPrinter.Prin1(a)))}"));

            var r = hybrid.FindPlans(lib.GetProblem(problem), new PlanOptions { OptimizeCost = true, TimeLimit = Guard }, v);
            Assert.False(r.TimedOut);
            return r.Plans.Count == 0 ? "none" : SExprPrinter.Prin1(r.Plans[0].Cost);
        }).ToArray();
        Assert.All(costs, c => Assert.Equal(costs[0], c));
    }

    [Theory, MemberData(nameof(ClassicalScenariosWithFinalGoal))]
    public void Classical_PlansSatisfyGoals_NoFalsePlanRePost(string text, string problem, string finalGoal)
    {
        // The default (classical solver) against the same oracle: every plan ends in a state where finalGoal holds.
        // Costs are not compared: the solver ignores operator cost. A goal posted again after a GOAL-PLAN is false
        // only when the planner and the solver disagree on the plan's effects (or an :unordered sibling broke it,
        // which none of these scenarios has), so none is. The solver finds a plan exactly when depth-first over the
        // same actions does, so the oracle is never checked on an empty result by accident.
        var (hybrid, lib) = Load(text);
        var reducer = new GoalTaskReducer(new HybridOptions());
        var all = lib.FindPlans(lib.GetProblem(problem),
            new PlanOptions { Which = Which.All, CollectState = true, TimeLimit = Guard, TaskReducer = reducer });
        Assert.False(all.TimedOut);
        Assert.All(all.FinalStates!, state => Assert.True(Holds(lib, state, finalGoal),
            $"{finalGoal} does not hold in {string.Join(" ", state.Select(a => SExprPrinter.Prin1(a)))}"));
        Assert.Equal(0, reducer.FalsePlanRePosts);
        var depthFirst = hybrid.FindPlans(lib.GetProblem(problem), new PlanOptions { TimeLimit = Guard }, Defaults);
        Assert.Equal(depthFirst.Plans.Count > 0, all.Plans.Count > 0);
    }

    [Theory, MemberData(nameof(Scenarios))]
    public void EveryVariant_SamePlanSet(string text, string problem)
    {
        // The ordering decides which plan comes first, never which plans exist: Which.All explores every candidate.
        var (hybrid, lib) = Load(text);
        var sets = Variants.Select(v =>
        {
            var r = hybrid.FindPlans(lib.GetProblem(problem), new PlanOptions { Which = Which.All, TimeLimit = Guard }, v);
            Assert.False(r.TimedOut);
            return SortedPlans(r);
        }).ToArray();
        Assert.All(sets, set => Assert.Equal(sets[0], set));
    }

    // ---- Pruning in the middle of the search (ADR-019) ----

    [Fact] public void Irreversible_PrunedMidSearch_FindsPlan()
    {
        var (hybrid, lib) = Load(IrreversibleDetour(3));
        foreach (var v in Variants)
            Assert.Equal(["(!TURN-ON LAMP1)"], Steps(hybrid.FindPlans(lib.LastProblem!, new PlanOptions { TimeLimit = Guard }, v)));

        // Which.All with one switch: !turn-on now, or after flipping the switch up (flipping it back returns to a
        // passed state). No plan goes through !smash.
        (hybrid, lib) = Load(IrreversibleDetour(1));
        var all = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, TimeLimit = Guard }, Defaults);
        Assert.Equal([["(!FLIP-UP S1)", "(!TURN-ON LAMP1)"], ["(!TURN-ON LAMP1)"]], SortedPlans(all));
    }

    [Fact] public void Irreversible_WithoutPruning_TimesOut_WithPruning_AtOnce()
    {
        // 12 switches: after !smash the unpruned search walks simple paths through 4,096 switch positions.
        var (hybrid, lib) = Load(IrreversibleDetour(12));
        var off = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { TimeLimit = TimeSpan.FromMilliseconds(300) },
            Defaults with { PruneUnreachableGoals = false });
        Assert.True(off.TimedOut);

        var sw = Stopwatch.StartNew();
        var on = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { TimeLimit = Guard }, Defaults);
        sw.Stop();
        Assert.Equal(["(!TURN-ON LAMP1)"], Steps(on));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), $"elapsed {sw.Elapsed}");
    }

    [Fact] public void InnerGoalUnreachable_BacktracksToNextMethod()
    {
        var (hybrid, lib) = Load(InnerGoalUnreachable_NextMethod);
        foreach (var v in Variants)
        {
            var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, CollectState = true, TimeLimit = Guard }, v);
            Assert.Equal([["(!TURN-ON LAMP1)"]], SortedPlans(r));
            Assert.Contains("(ON LAMP1)", r.FinalStates![0].Select(a => SExprPrinter.Prin1(a)));
        }
    }

    [Fact] public void GoalMethodInnerGoalUnreachable_FallsBackToActions()
    {
        var (hybrid, lib) = Load(GoalMethodInnerGoalUnreachable);
        foreach (var v in Variants)
        {
            var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, CollectState = true, TimeLimit = Guard }, v);
            Assert.Equal([["(!TURN-ON LAMP1)"]], SortedPlans(r));
            Assert.Contains("(ON LAMP1)", r.FinalStates![0].Select(a => SExprPrinter.Prin1(a)));
        }
    }

    // ---- Not a proof: pruning on, the plan is still found (ADR-019) ----

    [Theory]
    [InlineData(nameof(NonMonotoneAxiom), "(!RELEASE A)|(!TOUCH A)")]
    [InlineData(nameof(NonGroundAdd), "(!SET 2)")]
    [InlineData(nameof(SetofGoal), "(!TURN-ON LAMP1)")]
    public void NotAProof_NotPruned_PlanFound(string scenario, string expected)
    {
        var text = scenario switch
        {
            nameof(NonMonotoneAxiom) => NonMonotoneAxiom,
            nameof(NonGroundAdd) => NonGroundAdd,
            _ => SetofGoal,
        };
        var (hybrid, lib) = Load(text);
        foreach (var v in Variants)
        {
            var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, TimeLimit = Guard }, v);
            Assert.Equal([expected.Split('|')], SortedPlans(r));
        }
    }

    [Fact] public void NotAProof_LayerLimit_LongPlanFound()
    {
        // (count 70) is 70 ticks away, past the relaxation's 64 layers: "unknown", never pruned.
        var (hybrid, lib) = Load("""
            (defdomain d
              ((:operator (!tick) ((count ?n) (assign ?m (+ ?n 1))) ((count ?n)) ((count ?m)))))
            (defproblem p d
              ((count 0))
              ((:goal (count 70))))
            """);
        foreach (var ordering in new[] { ActionOrdering.DefinitionOrder, ActionOrdering.RelaxedPlan })
        {
            var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { TimeLimit = Guard },
                Defaults with { ActionOrdering = ordering, MaxStepsPerGoal = 80 });
            Assert.Equal(Enumerable.Repeat("(!TICK)", 70), Steps(r));
        }
    }

    [Fact] public void OptimizeCost_RelaxedPlan_PrefersShortButFindsCheapest()
    {
        // RelaxedPlan tries the one-step !teleport (cost 10) first; branch and bound still ends with the cheaper walk.
        var (hybrid, lib) = Load("""
            (defdomain trip
              ((:operator (!walk ?a ?b) ((at ?a) (road ?a ?b)) ((at ?a)) ((at ?b)) 1)
               (:operator (!teleport ?a) ((at ?a)) ((at ?a)) ((at goal)) 10)))
            (defproblem p trip
              ((at home) (road home mid) (road mid goal))
              ((:goal (at goal))))
            """);
        var hybridOptions = Defaults with { ActionOrdering = ActionOrdering.RelaxedPlan };
        var first = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { TimeLimit = Guard }, hybridOptions);
        Assert.Equal(["(!TELEPORT HOME)"], Steps(first));

        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { OptimizeCost = true, TimeLimit = Guard }, hybridOptions);
        Assert.Equal(["(!WALK HOME MID)", "(!WALK MID GOAL)"], Steps(r));
        Assert.Equal("2", SExprPrinter.Prin1(r.Plans[0].Cost));
    }

    [Fact] public void PlanTree_RelaxedPlan_Labels()
    {
        var (hybrid, lib) = Load(DocsExamplesTests.LightsLisp);
        var r = hybrid.FindPlans(lib.GetProblem("two-lamps"),
            new PlanOptions { PlanTree = true, CollectState = true, TimeLimit = Guard },
            Defaults with { ActionOrdering = ActionOrdering.RelaxedPlan });
        var tree = SExprPrinter.Prin1(Assert.Single(r.Trees!));
        Assert.Contains("GOAL-ACTION", tree);
        Assert.DoesNotContain("GOAL-HOLDS", tree);
        var atoms = Assert.Single(r.FinalStates!).Select(a => SExprPrinter.Prin1(a)).ToList();
        Assert.Contains("(ON LAMP1)", atoms);
        Assert.Contains("(ON LAMP2)", atoms);
    }

    [Fact] public void Unordered_UnreachableGoal_NoPlan()
    {
        var (hybrid, lib) = Load("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
               (:operator (!open-door) () () ((door-open)))))
            (defproblem p light
              ((off lamp1))
              ((:unordered (:goal (on missing)) (!open-door))))
            """);
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, TimeLimit = Guard }, Defaults);
        Assert.False(r.TimedOut);
        Assert.Empty(r.Plans);
    }

    [Fact] public void Unordered_GoalReachableOnlyAfterSibling_NotPruned()
    {
        // (powered) comes only from the sibling task's internal operator, which is never an action. Tried before the
        // sibling, the goal is still relaxed-reachable (every operator counts), so it is not pruned there either.
        var (hybrid, lib) = Load("""
            (defdomain light
              ((:operator (!turn-on ?l) ((off ?l) (powered)) ((off ?l)) ((on ?l)))
               (:operator (!!plug-in) () () ((powered)))))
            (defproblem p light
              ((off lamp1))
              ((:unordered (:goal (on lamp1)) (!!plug-in))))
            """);
        foreach (var v in Variants)
        {
            var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All, TimeLimit = Guard }, v);
            Assert.Equal([["(!!PLUG-IN)", "(!TURN-ON LAMP1)"]], r.Plans.Select(p => p.Steps.Select(s => SExprPrinter.Prin1(s.Action)).ToArray()));
        }
    }

    [Theory]
    [InlineData(ActionOrdering.DefinitionOrder)]
    [InlineData(ActionOrdering.RelaxedPlan)]
    public void TimeLimit_WhileAnalysisInUse(ActionOrdering ordering)
    {
        var (hybrid, lib) = Load(BlockedByDeletes(24));
        var sw = Stopwatch.StartNew();
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { TimeLimit = TimeSpan.FromMilliseconds(200) },
            Defaults with { ActionOrdering = ordering, MaxStepsPerGoal = 50 });
        sw.Stop();
        Assert.True(r.TimedOut);
        Assert.Empty(r.Plans);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"elapsed {sw.Elapsed}");
    }

    [Theory]
    [InlineData(ActionOrdering.DefinitionOrder)]
    [InlineData(ActionOrdering.RelaxedPlan)]
    public void Cancellation_WhileAnalysisInUse(ActionOrdering ordering)
    {
        var (hybrid, lib) = Load(BlockedByDeletes(24));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var sw = Stopwatch.StartNew();
        Assert.ThrowsAny<OperationCanceledException>(() => hybrid.FindPlans(lib.LastProblem!, null,
            Defaults with { ActionOrdering = ordering, MaxStepsPerGoal = 50 }, cts.Token));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"elapsed {sw.Elapsed}");
    }

    [Fact] public void Concurrent_SameResultsAsSequential()
    {
        var (hybrid, lib) = Load(IntegrationTests.BrokenLamp + IntegrationTests.PlugInOrBattery + Unreachable.Replace("defproblem p", "defproblem unreachable"));
        string[] problems = ["broken-lamp-problem", "plug-in-or-battery-problem", "unreachable"];
        var cases = problems.SelectMany(p => Variants.Select(v => (Problem: p, Hybrid: v))).ToArray();
        string Run((string Problem, HybridOptions Hybrid) c) =>
            Everything(hybrid.FindPlans(lib.GetProblem(c.Problem),
                new PlanOptions { Which = Which.All, PlanTree = true, CollectState = true, TimeLimit = Guard }, c.Hybrid));

        var expected = cases.Select(Run).ToArray();
        var work = Enumerable.Range(0, 90).Select(i => i % cases.Length).ToArray();
        var actual = new string[work.Length];
        Parallel.For(0, work.Length, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i => actual[i] = Run(cases[work[i]]));

        for (int i = 0; i < work.Length; i++) Assert.Equal(expected[work[i]], actual[i]);
    }

    // ADR-020: with 10,000 bindings of (!pair ?a ?b) the prover used to spend seconds in repeated shop-union between
    // limit checks (about 3 s here, 25 s with 200 objects); the linear union keeps the whole analysis short.
    [Fact]
    public void TimeLimit_HeavyAnalysis_Responsive()
    {
        var objects = string.Join(" ", Enumerable.Range(0, 100).Select(i => $"(n o{i})"));
        var (hybrid, lib) = Load($$"""
            (defdomain d ((:operator (!pair ?a ?b) ((n ?a) (n ?b)) () ((p ?a ?b)))))
            (defproblem p d ({{objects}}) ((:goal (q))))
            """);
        var sw = Stopwatch.StartNew();
        var r = hybrid.FindPlans(lib.LastProblem!, new PlanOptions { TimeLimit = TimeSpan.FromMilliseconds(200) },
            Defaults with { Operators = [] });
        sw.Stop();
        Assert.Empty(r.Plans);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), $"elapsed {sw.Elapsed}");
    }
}
