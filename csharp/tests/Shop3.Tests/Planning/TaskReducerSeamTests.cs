using Shop3.Parsing;
using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Planning;

/// <summary>
/// The internal <see cref="ITaskReducer"/> seam in SeekPlansNonprimitive: a reducer claims task names and supplies
/// their reductions as candidates, tried in order with the planner's usual backtracking.
/// </summary>
public class TaskReducerSeamTests
{
    const string LightDomain = """
        (defdomain light
          ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:method (all-on)
             ((off ?l))
             ((!turn-on ?l)))))
        (defproblem light-problem light
          ((off lamp1))
          ((all-on)))
        """;

    const string SeamDomain = """
        (defdomain seam
          ((:operator (!turn-on ?l) ((off ?l)) ((off ?l)) ((on ?l)))
           (:operator (!plug ?l) () ((outlet-free)) ((powered ?l)))
           (:operator (!battery ?l) () () ((powered ?l)))
           (:operator (!charge) ((outlet-free)) () ((charged)))))
        """;

    static readonly Symbol Goal = Symbol.Keyword("GOAL");

    sealed class FakeReducer(Symbol claimed, params (string Label, string Net)[] candidates) : ITaskReducer
    {
        public int ReduceCalls { get; private set; }
        public int Requested { get; private set; }
        public bool Disposed { get; private set; }
        public List<IReadOnlyList<object>> StatesSeen { get; } = [];

        public bool Claims(Symbol taskName) => ReferenceEquals(taskName, claimed);

        public IEnumerable<TaskReductionCandidate> Reduce(TaskReductionContext context)
        {
            ReduceCalls++;
            try
            {
                foreach (var (label, net) in candidates)
                {
                    Requested++;
                    StatesSeen.Add(context.State.Atoms());
                    yield return new TaskReductionCandidate(Symbol.Intern(label), TaskNet.Normalize(R(net)), context.InUnifier);
                }
            }
            finally { Disposed = true; }
        }
    }

    static PlanResult Run(string text, PlanOptions options)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return lib.FindPlans(lib.LastProblem!, options);
    }

    static string[] Steps(PlanResult r, int plan = 0) => [.. r.Plans[plan].Steps.Select(s => P(s.Action))];

    static string SeamProblem(string tasks) => SeamDomain + $"""

        (defproblem seam-problem seam
          ((off lamp1) (outlet-free))
          {tasks})
        """;

    [Fact] public void NoReducer_SameAsBefore()
    {
        var without = Run(LightDomain, new PlanOptions());
        var withNull = Run(LightDomain, new PlanOptions { TaskReducer = null });
        Assert.Equal(["(!TURN-ON LAMP1)"], Steps(without));
        Assert.Equal(Steps(without), Steps(withNull));
    }

    [Fact] public void ReducerDoesNotClaim_MethodsUsed()
    {
        var fake = new FakeReducer(Symbol.Intern("FOO"), ("NEVER", "((!battery lamp1))"));
        var r = Run(LightDomain, new PlanOptions { TaskReducer = fake });
        Assert.Equal(["(!TURN-ON LAMP1)"], Steps(r));
        Assert.Equal(0, fake.ReduceCalls);
    }

    [Fact] public void ClaimedTask_CandidatesApplied()
    {
        var fake = new FakeReducer(Goal, ("TURN-IT-ON", "((!turn-on lamp1))"));
        var r = Run(SeamProblem("((:goal x))"), new PlanOptions { TaskReducer = fake });
        Assert.Equal(["(!TURN-ON LAMP1)"], Steps(r));
        Assert.Equal(1, fake.ReduceCalls);
    }

    [Fact] public void ClaimedTask_BacktracksToNextCandidate()
    {
        var fake = new FakeReducer(Goal, ("PLUG", "((!plug lamp1))"), ("BATTERY", "((!battery lamp1))"));
        var r = Run(SeamProblem("((:goal x) (!charge))"), new PlanOptions { TaskReducer = fake });
        Assert.Equal(["(!BATTERY LAMP1)", "(!CHARGE)"], Steps(r));
        Assert.Equal(2, fake.Requested);
    }

    [Fact] public void ClaimedTask_StopsAndDisposesWhenDone()
    {
        var fake = new FakeReducer(Goal,
            ("FIRST", "((!turn-on lamp1))"), ("SECOND", "((!battery lamp1))"), ("THIRD", "((!plug lamp1))"));
        var r = Run(SeamProblem("((:goal x))"), new PlanOptions { Which = Which.First, TaskReducer = fake });
        Assert.Equal(["(!TURN-ON LAMP1)"], Steps(r));
        Assert.Equal(1, fake.Requested); // the second and third candidates are never requested
        Assert.True(fake.Disposed);
    }

    [Fact] public void ClaimedTask_StateRestoredBetweenCandidates()
    {
        var fake = new FakeReducer(Goal, ("PLUG", "((!plug lamp1))"), ("BATTERY", "((!battery lamp1))"));
        Run(SeamProblem("((:goal x) (!charge))"), new PlanOptions { TaskReducer = fake });
        Assert.Equal(2, fake.StatesSeen.Count);
        static string[] Sorted(IReadOnlyList<object> atoms) => [.. atoms.Select(P).Order(StringComparer.Ordinal)];
        Assert.Equal(Sorted(fake.StatesSeen[0]), Sorted(fake.StatesSeen[1]));
    }

    [Fact] public void ClaimedTask_PlanTreeRecordsLabel()
    {
        var fake = new FakeReducer(Goal, ("SEAM-LABEL", "((!turn-on lamp1))"));
        var r = Run(SeamProblem("((:goal x))"), new PlanOptions { PlanTree = true, TaskReducer = fake });
        Assert.Contains("SEAM-LABEL", P(Assert.Single(r.Trees!)));
    }
}
