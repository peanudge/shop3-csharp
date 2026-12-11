using Shop3.Hybrid.Classical;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// The join order of ADR-030: the cheapest order under a cost model of how the prover reads the state (a ground atom is
/// one hash lookup, any other atom scans its predicate's facts), estimated from the state's fact counts.
/// </summary>
public class JoinOrderTests
{
    const string Domain = """
        (defdomain d
          ((:action a
             :parameters (?x ?y)
             :precondition (and (t ?x) (rel ?x ?y) (dyn ?x) (u ?y) (dyn2 ?y))
             :effect (and (dyn ?y) (not (dyn2 ?y))))))
        """;

    const string Rack = """
        (defdomain rack
          ((:action pick-tube
             :parameters (?tube ?s ?r ?wb)
             :precondition (and (tube ?tube) (slot ?s) (rack ?r) (workbench ?wb)
                                (tube-in ?tube ?s) (slot-of ?s ?r) (rack-at ?r ?wb) (arm-free))
             :effect (and (not (tube-in ?tube ?s)) (not (arm-free)) (holding ?tube)))
           (:action move-rack
             :parameters (?r ?from ?to)
             :precondition (and (rack-at ?r ?from) (adjacent ?from ?to))
             :effect (and (not (rack-at ?r ?from)) (rack-at ?r ?to)))
           (:action place
             :parameters (?tube)
             :precondition (holding ?tube)
             :effect (and (not (holding ?tube)) (arm-free)))))
        """;

    static List<object> Positives(string atoms) => Lisp.Iterate(SExprReader.ReadOne("(" + atoms + ")")).ToList();

    static string Show(IReadOnlyList<object> atoms) => string.Join(" ", atoms.Select(a => SExprPrinter.Prin1(a)));

    static Symbol[] Vars(params string[] names) => [.. names.Select(n => Symbol.Intern(n))];

    /// <summary>Four racks of 40 slots at s1..s4, one at the workbench; 30 tubes.</summary>
    static JoinStats RackStats()
    {
        var atoms = new List<string> { "(arm-free)", "(workbench wb)" };
        for (int r = 1; r <= 4; r++)
        {
            atoms.Add($"(rack r{r})");
            atoms.Add($"(rack-at r{r} {(r == 1 ? "wb" : $"s{r}")})");
            for (int k = 1; k <= 40; k++)
            {
                atoms.Add($"(slot r{r}s{k})");
                atoms.Add($"(slot-of r{r}s{k} r{r})");
            }
        }
        for (int i = 1; i <= 30; i++)
        {
            atoms.Add($"(tube t{i})");
            atoms.Add($"(tube-in t{i} r2s{i})");
        }
        return JoinStats.Of(GrounderTests.State("(" + string.Join(" ", atoms) + ")"));
    }

    [Fact]
    public void Order_Uniform_OneScanBindsBothVariables_ThenChecks()
    {
        var statics = GrounderTests.Load(Domain).Statics;
        // With every predicate alike, one scan of (rel ?x ?y) binds both variables and the other four atoms become
        // hash lookups. Starting from (dyn ?x) would scan rel once per ?x.
        Assert.Equal("(REL ?X ?Y) (T ?X) (DYN ?X) (U ?Y) (DYN2 ?Y)",
            Show(JoinOrder.Order(Positives("(T ?X) (REL ?X ?Y) (DYN ?X) (U ?Y) (DYN2 ?Y)"), statics)));
    }

    [Fact]
    public void Order_GroundAtom_IsACheckFirst()
    {
        var statics = GrounderTests.Load(Domain).Statics;
        Assert.Equal("(REL A B) (DYN ?X)", Show(JoinOrder.Order(Positives("(DYN ?X) (REL A B)"), statics)));
    }

    [Fact]
    public void Order_RackPick_LargeRelationOnlyAsACheck()
    {
        // ADR-026 puts the type atoms first. (slot-of ?s ?r) has 160 facts: scanning it once per tube costs more than
        // binding ?r from the four racks, so it is proved only when ?s and ?r are both bound, as a hash lookup.
        var statics = GrounderTests.Load(Rack).Statics;
        var order = JoinOrder.Order(Positives(
            "(tube ?tube) (slot ?s) (rack ?r) (workbench ?wb) (tube-in ?tube ?s) (slot-of ?s ?r) (rack-at ?r ?wb) (arm-free)"),
            statics, RackStats()).Select(a => SExprPrinter.Prin1(a)).ToList();
        int slotOf = order.IndexOf("(SLOT-OF ?S ?R)");
        Assert.True(slotOf > order.IndexOf("(TUBE-IN ?TUBE ?S)") && slotOf > order.IndexOf("(RACK-AT ?R ?WB)"), string.Join(" ", order));
    }

    [Fact]
    public void Order_PickLab_ScanStartsFromTheTypePairs_IndexFromThePlacedLabware()
    {
        // Issue #24 / ADR-033: on a scanning state the tiny (compatible ?lt ?ft) binds the types first, so the large
        // type-of is read only as a check; on an argument index a bound ?l makes (type-of ?l ?lt) a short list, so the
        // join starts from where the labware is.
        var domain = PickLab.BuildDomain();
        var statics = StaticAnalysis.Of(domain);
        var start = new Shop3.State.MixedState([.. PickLab.BuildProblem(20, 30, 400, [(400, PickLab.Nest(15, 2))]).State]);
        var positives = Grounder.Compile(domain, statics).Single().Dnf[0].Positive;
        var scan = JoinOrder.Order(positives, statics, JoinStats.Of(start));
        var indexed = JoinOrder.Order(positives, statics, JoinStats.Of(start).Indexed());
        Assert.StartsWith("(COMPATIBLE ", SExprPrinter.Prin1(scan[0]));
        Assert.StartsWith("(LOCATION ", SExprPrinter.Prin1(indexed[0]));
    }

    [Fact]
    public void Order_TypeAtomsFirst_StillStartFromTheSmallDynamicAtom()
    {
        // (rack ?r) and (rack-at ?r ?from) are both small; (adjacent ?from ?to) is proved once ?from is bound.
        var statics = GrounderTests.Load(Rack).Statics;
        var stats = JoinStats.Of(GrounderTests.State(
            "((rack-at r1 s1) (adjacent s1 s2) (adjacent s2 s1) (adjacent s2 s3) (adjacent s3 s2))"));
        var order = Show(JoinOrder.Order(Positives("(adjacent ?from ?to) (rack-at ?r ?from)"), statics, stats));
        Assert.Equal("(RACK-AT ?R ?FROM) (ADJACENT ?FROM ?TO)", order);
    }

    [Fact]
    public void Order_BoundVariables_ChangeTheOrder()
    {
        // An achiever of (holding t1): the add effect binds ?tube before the precondition is proved, so (tube ?tube) is
        // a check, and (tube-in t1 ?s) leaves one binding: it comes before the scan of the racks.
        var statics = GrounderTests.Load(Rack).Statics;
        var positives = Positives("(rack-at ?r ?wb) (slot-of ?s ?r) (tube-in ?tube ?s) (tube ?tube)");
        var free = JoinOrder.Order(positives, statics, RackStats()).Select(a => SExprPrinter.Prin1(a)).ToList();
        var bound = JoinOrder.Order(positives, statics, RackStats(), Vars("?TUBE")).Select(a => SExprPrinter.Prin1(a)).ToList();
        Assert.Equal("(RACK-AT ?R ?WB)", free[0]);
        Assert.Equal("(TUBE-IN ?TUBE ?S)", bound[0]);
    }

    [Fact]
    public void Next_FollowsTheBindingsAsTheyAre()
    {
        // The goal projection asks again after a dynamic literal is skipped: with ?s left unbound, the first choice is
        // the one Order makes from the same bound variables.
        var statics = GrounderTests.Load(Rack).Statics;
        var positives = Positives("(tube-in ?tube ?s) (slot-of ?s ?r) (rack-at ?r ?wb) (arm-free)");
        var literals = new JoinOrder.JoinLiterals(positives, statics, RackStats());
        var done = new bool[positives.Count];
        done[0] = true; // tube-in skipped
        var bound = new HashSet<Symbol>(Vars("?TUBE"));
        int next = literals.Next(done, bound.Contains);
        var rest = JoinOrder.Order(positives.Skip(1).ToList(), statics, RackStats(), bound);
        Assert.Same(rest[0], positives[next]);
        Assert.Equal(next, literals.Next(done, bound.Contains)); // memoised
    }
}
