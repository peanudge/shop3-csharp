using System.Diagnostics;
using Shop3.Planning;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests;

/// <summary>
/// <see cref="HybridOptions.PruneUnreachableGoals"/> (ADR-019): a goal the delete relaxation proves unreachable gets no
/// candidates, so "no plan" comes at once, and the plans found never change.
/// </summary>
public class PruningTests
{
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    // PruneUnreachableGoals acts on the depth-first path; the classical solver (the default) prunes with h = infinity.
    static readonly HybridOptions Defaults = new() { GoalSearch = GoalSearch.DepthFirst };

    static string Lamps(int count, string goal) => $$"""
        (defdomain light
          ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!turn-off ?l) ((on ?l)) ((on ?l)) ((off ?l)))
           (:operator (!repair ?l) ((broken ?l)) ((broken ?l)) ((off ?l)))))
        (defproblem p light
          ({{string.Join(" ", Enumerable.Range(1, count).Select(i => $"(off lamp{i})"))}} (broken lamp0))
          ((:goal {{goal}})))
        """;

    static PlanResult Run(string text, HybridOptions hybrid, Which which = Which.First, TimeSpan? limit = null)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return new HybridShop3Library(lib).FindPlans(
            lib.LastProblem!, new PlanOptions { Which = which, TimeLimit = limit ?? Guard }, hybrid);
    }

    static string[][] AllPlans(PlanResult r) =>
        [.. r.Plans.Select(p => p.Steps.Select(s => SExprPrinter.Prin1(s.Action)).ToArray())];

    [Fact] public void Unreachable_ManyLamps_NoPlanAtOnce()
    {
        var sw = Stopwatch.StartNew();
        var r = Run(Lamps(8, "(on missing)"), Defaults);
        sw.Stop();
        Assert.False(r.TimedOut);
        Assert.Empty(r.Plans);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), $"elapsed {sw.Elapsed}");
    }

    [Fact] public void Unreachable_WithoutPruning_TimesOut()
    {
        var r = Run(Lamps(8, "(on missing)"), Defaults with { PruneUnreachableGoals = false },
            limit: TimeSpan.FromMilliseconds(300));
        Assert.True(r.TimedOut);
    }

    [Fact] public void UnreachableConjunct_NoPlanAtOnce()
    {
        var r = Run(Lamps(8, "(and (on lamp1) (powered house))"), Defaults);
        Assert.False(r.TimedOut);
        Assert.Empty(r.Plans);
    }

    [Fact] public void ReachableGoal_Unchanged() =>
        Assert.Equal(
            AllPlans(Run(Lamps(2, "(and (on lamp1) (on lamp0))"), Defaults with { PruneUnreachableGoals = false }, Which.All)),
            AllPlans(Run(Lamps(2, "(and (on lamp1) (on lamp0))"), Defaults, Which.All)));

    [Fact] public void ReachableOnlyThroughInternalOperator_NotPruned()
    {
        // The goal method uses !!wire, which is never an action: the relaxation must still count it.
        var r = Run("""
            (defdomain d
              ((:operator (!!wire ?l) ((off ?l)) () ((wired ?l)))
               (:operator (!turn-on ?l) ((wired ?l)) () ((on ?l)))
               (:method (:goal (on ?l)) ((off ?l)) ((!!wire ?l)))))
            (defproblem p d
              ((off lamp1))
              ((:goal (on lamp1))))
            """, Defaults);
        Assert.Equal([["(!!WIRE LAMP1)", "(!TURN-ON LAMP1)"]], AllPlans(r));
    }

    [Fact] public void ReachableOnlyThroughOperatorOutsideAllowed_NotPruned()
    {
        var r = Run("""
            (defdomain d
              ((:operator (!wire ?l) ((off ?l)) () ((wired ?l)))
               (:operator (!turn-on ?l) ((wired ?l)) () ((on ?l)))
               (:method (:goal (on ?l)) ((off ?l) (not (wired ?l))) ((!wire ?l)))))
            (defproblem p d
              ((off lamp1))
              ((:goal (on lamp1))))
            """, Defaults with { Operators = ["!turn-on"] });
        Assert.Equal([["(!WIRE LAMP1)", "(!TURN-ON LAMP1)"]], AllPlans(r));
    }
}
