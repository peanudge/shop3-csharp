using Shop3.Evaluation;
using Shop3.Hybrid.Classical;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Does the planner's <see cref="ApplicableActions"/> (ADR-039), which proves over a <see cref="MixedState"/>, list the
/// same ground actions as the classical search's <see cref="LiftedSuccessors"/>, which works on search states? Both are
/// walked along random paths from the same start.
/// </summary>
public class ApplicableActionsTests
{
    sealed record Lab(Domain Domain, TheoremProver Prover, MixedState Start);

    static Lab Make(Domain domain, IEnumerable<object> state)
    {
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        return new Lab(domain, new TheoremProver(domain, new Evaluator(lib.Functions)), new MixedState([.. state]));
    }

    /// <summary>
    /// Walks <paramref name="walks"/> random paths of <paramref name="steps"/> actions, comparing the two sets of heads at
    /// every state. Returns the number of states compared.
    /// </summary>
    static int WalkAndCompare(Lab lab, int walks, int steps, int seed)
    {
        var statics = StaticAnalysis.Of(lab.Domain);
        var successors = new LiftedSuccessors(lab.Domain, Grounder.Compile(lab.Domain, statics), statics, lab.Prover, lab.Start);
        var applicable = new ApplicableActions(lab.Domain);
        var random = new Random(seed);
        int compared = 0;
        for (int w = 0; w < walks; w++)
        {
            var node = successors.Start;
            for (int step = 0; step <= steps; step++)
            {
                var state = successors.Materialize(node);
                var listed = applicable.In(lab.Prover, state).Select(a => SExprPrinter.Prin1(a.Head)).ToList();
                var next = successors.Expand(node, successors.Materialize(node));
                var expected = next.Select(e => SExprPrinter.Prin1(e.Head)).ToList();

                Assert.Equal(listed.Count, listed.Distinct().Count());
                Assert.True(new HashSet<string>(expected).SetEquals(listed),
                    $"walk {w} step {step}: only listed {string.Join(" ", listed.Except(expected))}; " +
                    $"only successors {string.Join(" ", expected.Except(listed))}");
                compared++;
                if (next.Count == 0) break;
                node = next[random.Next(next.Count)].Next;
            }
        }
        return compared;
    }

    [Fact]
    public void BlockerLab_SameActionsAsLiftedSuccessors()
    {
        var lab = Make(BlockerLab.BuildDomain(), BlockerLab.BuildSwapProblem(busyArms: 2, nests: 4, labware: 2).State);
        Assert.Equal(5 * 9, WalkAndCompare(lab, walks: 5, steps: 8, seed: 20261212));
    }

    [Fact]
    public void PickLab_SameActionsAsLiftedSuccessors()
    {
        var problem = PickLab.BuildProblem(2, 6, 6, [(1, PickLab.Nest(2, 2))]);
        var lab = Make(PickLab.BuildDomain(), problem.State);
        Assert.Equal(3 * 7, WalkAndCompare(lab, walks: 3, steps: 6, seed: 20261212));
    }

    [Fact]
    public void RichDelivery_RandomStates_SameActionsAsLiftedSuccessors()
    {
        // Negative preconditions, a FORALL and static axioms (GrounderTests.RichDelivery), from random small states.
        var s = GrounderTests.Load(GrounderTests.RichDelivery);
        var random = new Random(20261212);
        int compared = 0;
        for (int i = 0; i < 30; i++)
            compared += WalkAndCompare(new Lab(s.Domain, s.Prover, GrounderTests.RandomSmallState(random)), walks: 1, steps: 3,
                seed: i);
        Assert.True(compared >= 30);
    }
}
