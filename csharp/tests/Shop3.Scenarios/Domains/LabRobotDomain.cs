using Shop3.Building;
using Shop3.Model;
using Shop3.Syntax;
using static Shop3.Building.Dsl;

namespace Shop3.Scenarios.Domains;

/// <summary>
/// A lab robot that moves labware between rack positions, written with the C# builder.
/// <list type="bullet">
/// <item>Positions are symbols <c>p-&lt;rack&gt;-&lt;row&gt;-&lt;col&gt;-&lt;level&gt;-&lt;slot&gt;</c> over 16 racks x 8 rows x
/// 2 columns x 8 levels x 8 slots, numbered from 1; labware is <c>lw-&lt;n&gt;</c>.</item>
/// <item>State: <c>(robot r)</c>, <c>(arm-at r pos)</c> (<c>home</c> to start), <c>(gripper-free r)</c> or
/// <c>(holding r lw)</c>, and per position either <c>(at lw pos)</c> or <c>(empty pos)</c>.</item>
/// <item>Tasks: <c>(move-labware lw dest)</c>, and <c>(move-all)</c> which carries out every
/// <c>(move-request lw dest)</c> fact.</item>
/// </list>
/// A move that cannot be done — destination occupied, no robot with a free gripper that reaches both positions —
/// has no plan: the system stops and a human handles it (no repair branches on purpose).
/// The Lisp twin is tests/fixtures/scenarios/lab-robot.lisp.
/// </summary>
public static class LabRobotDomain
{
    /// <summary>The domain name, for <see cref="ProblemBuilder"/>.</summary>
    public const string Name = "lab-robot";

    public const int Racks = 16, Rows = 8, Cols = 2, Levels = 8, Slots = 8;

    public static Domain Build()
    {
        var robot = Var("robot");
        var lw = Var("lw");
        var pos = Var("pos");
        var from = Var("from");
        var to = Var("to");
        var src = Var("src");
        var dest = Var("dest");

        return new DomainBuilder(Name)
            // ---- operators: what the robot can do, one step each ----

            .Operator(Task("!move-arm", robot, from, to),
                pre: Fact("arm-at", robot, from),
                delete: [Fact("arm-at", robot, from)],
                add: [Fact("arm-at", robot, to)])

            .Operator(Task("!pick", robot, lw, pos),
                pre: And(Fact("arm-at", robot, pos), Fact("at", lw, pos), Fact("gripper-free", robot)),
                delete: [Fact("at", lw, pos), Fact("gripper-free", robot)],
                add: [Fact("holding", robot, lw), Fact("empty", pos)])

            .Operator(Task("!place", robot, lw, pos),
                pre: And(Fact("arm-at", robot, pos), Fact("holding", robot, lw), Fact("empty", pos)),
                delete: [Fact("holding", robot, lw), Fact("empty", pos)],
                add: [Fact("at", lw, pos), Fact("gripper-free", robot)])

            // ---- methods: how tasks break down into steps ----

            .Method(Task("go-to", robot, to),
                Branch("already-there", Fact("arm-at", robot, to)),
                Branch("move-arm", Fact("arm-at", robot, from),
                    Task("!move-arm", robot, from, to)))

            // Pick a robot whose gripper is free and that reaches both positions (CanReach, plain C#); the first
            // one listed wins. First(...): the choice is final, the planner never comes back to try another robot.
            .Method(Task("move-labware", lw, dest),
                Branch("pick-and-place",
                    First(And(Fact("at", lw, src), Fact("empty", dest),
                        Fact("robot", robot), Fact("gripper-free", robot),
                        Test(CanReach, robot, src),
                        Test(CanReach, robot, dest))),
                    Task("go-to", robot, src),
                    Task("!pick", robot, lw, src),
                    Task("go-to", robot, dest),
                    Task("!place", robot, lw, dest)))

            // Carry out every (move-request lw dest) not done yet, greedily: take the first request whose destination
            // is free now, do it, repeat. When requests remain but none can be done, neither branch applies and there
            // is no plan (the "done" guard matters: without it a blocked request would end in a partial plan).
            // "First" means first in SHOP3's state lookup order, which is not the order the facts were written (the
            // full-lab scenario does its requests last to first); give requests an order key and use SortBy if the
            // order matters.
            //
            // Why greedy loses nothing here, and why it matters: without First(...) the planner would, on failure,
            // retry every order of the requests and every robot choice — factorial in the number of requests, so a
            // single impossible request took seconds at 7 requests and minutes at 9. Greedy is safe in this domain
            // because (1) destinations are distinct and each labware has one request, so doing a request never takes
            // a slot another request needs; (2) a move only frees its source, so a request doable now stays doable;
            // (3) the gripper is free again after every move; (4) which robot reaches what never changes. If your
            // domain breaks one of these — shared buffer slots, moves that consume a resource, robots that must hand
            // over, reach that depends on state — greedy can miss a plan that exists: either keep the search (and
            // bound it with PlanOptions.TimeLimit) or check the requests in C# first (FindBlockedRequests).
            .Method(Task("move-all"),
                Branch("next",
                    First(And(Fact("move-request", lw, dest), Not(Fact("at", lw, dest)), Fact("empty", dest))),
                    Task("move-labware", lw, dest),
                    Task("move-all")),
                Branch("done",
                    Not(And(Fact("move-request", lw, dest), Not(Fact("at", lw, dest))))))
            .Build();
    }

    /// <summary>
    /// Which robot reaches which position: R1 serves racks 1-10, R2 racks 7-16 (both reach 7-10). The planner
    /// passes symbols by their upper-cased name (<c>"R1"</c>, <c>"P-12-1-1-1-1"</c>); this compares ignoring case
    /// so <c>CanReach("r1", "p-1-1-1-1-1")</c> works too. Only rack positions and <c>home</c> occur; anything
    /// without a rack number is unreachable (the Lisp twin's <c>can-reach</c> agrees).
    /// </summary>
    public static bool CanReach(string robot, string position) =>
        RackOf(position) is int rack && robot.ToUpperInvariant() switch
        {
            "R1" => rack is >= 1 and <= 10,
            "R2" => rack is >= 7 and <= 16,
            _ => false,
        };

    /// <summary>The rack number of <c>p-&lt;rack&gt;-...</c>, or null if it is not a rack position (e.g. <c>home</c>).</summary>
    public static int? RackOf(string position)
    {
        var parts = position.Split('-');
        return parts.Length == 6 && parts[0] is "P" or "p" && int.TryParse(parts[1], out var rack) ? rack : null;
    }

    // ---- precheck ----

    /// <summary>
    /// Why the moves of <paramref name="problem"/> cannot all be done, one human-readable reason per blocked move;
    /// empty when nothing obvious blocks them. Looks at the <c>(move-request lw dest)</c> facts not yet done and
    /// the <c>(move-labware lw dest)</c> tasks.
    /// <para>Run it before planning, or after the planner returns no plan: the planner itself cannot explain a
    /// failure — "no plan" only says that no way was found. The checks mirror the domain's preconditions: the
    /// labware is somewhere, the destination is free or will be freed by another request (no cycle), destinations
    /// are not shared, and some robot with a free gripper reaches both positions.</para>
    /// </summary>
    public static IReadOnlyList<string> FindBlockedRequests(Problem problem)
    {
        var at = new Dictionary<string, string>();       // labware -> position
        var occupant = new Dictionary<string, string>(); // position -> labware
        var robots = new List<string>();
        var freeGrippers = new HashSet<string>();
        var moves = new List<(string Labware, string Dest)>();
        foreach (var fact in problem.State)
        {
            var f = Lisp.Iterate(fact).Select(x => x is Symbol s ? s.Name : SExprPrinter.Print(x)).ToArray();
            switch (f)
            {
                case ["AT", var l, var p]: at[l] = p; occupant[p] = l; break;
                case ["ROBOT", var r]: robots.Add(r); break;
                case ["GRIPPER-FREE", var r]: freeGrippers.Add(r); break;
                case ["MOVE-REQUEST", var l, var d]: moves.Add((l, d)); break;
            }
        }
        CollectMoveTasks(problem.Tasks, moves);
        moves = [.. moves.Where(m => !(at.TryGetValue(m.Labware, out var p) && p == m.Dest))];
        var requestedDest = moves.GroupBy(m => m.Labware).ToDictionary(g => g.Key, g => g.First().Dest);

        var reasons = new List<string>();
        foreach (var (lw, dest) in moves)
        {
            var move = $"move {lw} to {dest}";
            if (!at.TryGetValue(lw, out var src)) { reasons.Add($"{move}: {lw} is not at any position"); continue; }
            if (moves.Count(m => m.Dest == dest) > 1) reasons.Add($"{move}: {dest} is the destination of more than one request");
            if (WhyNotFreed(dest, occupant, requestedDest) is { } why) reasons.Add($"{move}: {why}");
            var candidates = robots.Where(freeGrippers.Contains).ToList();
            if (candidates.Count == 0)
                reasons.Add($"{move}: no robot has a free gripper");
            else if (!candidates.Any(r => CanReach(r, src) && CanReach(r, dest)))
                reasons.Add($"{move}: no robot with a free gripper reaches both {src} and {dest}");
        }
        return reasons;
    }

    /// <summary>Null when <paramref name="dest"/> is free or will be freed by a chain of requests ending in a free slot.</summary>
    static string? WhyNotFreed(string dest, Dictionary<string, string> occupant, Dictionary<string, string> requestedDest)
    {
        var seen = new HashSet<string>();
        for (var pos = dest; occupant.TryGetValue(pos, out var lw); )
        {
            if (!requestedDest.TryGetValue(lw, out var next))
                return pos == dest ? $"{dest} is occupied by {lw}" : $"{dest} is occupied, and the chain of requests to free it stops at {pos}, occupied by {lw}";
            if (!seen.Add(pos)) return $"{dest} is occupied and the requests to free it form a cycle with no free position";
            pos = next;
        }
        return null;
    }

    static void CollectMoveTasks(object tasks, List<(string, string)> moves)
    {
        if (tasks is not Cons c) return;
        if (c.Car is Symbol { IsKeyword: true, Name: "TASK" or "IMMEDIATE" } && c.Cdr is Cons task) c = task; // (:task move-labware ...)
        if (c.Car is Symbol { Name: "MOVE-LABWARE" } && Lisp.Iterate(c.Cdr).ToArray() is [Symbol l, Symbol d])
        {
            moves.Add((l.Name, d.Name));
            return;
        }
        foreach (var x in Lisp.Iterate(c)) CollectMoveTasks(x, moves);
    }

    // ---- problem helpers ----

    /// <summary>A robot at <c>home</c> with an empty gripper.</summary>
    public static Atom[] IdleRobot(string robot) =>
        [Fact("robot", robot), Fact("arm-at", robot, "home"), Fact("gripper-free", robot)];

    /// <summary>The position name <c>p-rack-row-col-level-slot</c>.</summary>
    public static string Position(int rack, int row, int col, int level, int slot) => $"p-{rack}-{row}-{col}-{level}-{slot}";

    /// <summary>
    /// Every position of the lab, in rack/row/col/level/slot order: <c>(empty pos)</c> for the
    /// <paramref name="emptyPositions"/>, else <c>(at lw-n pos)</c> with n the position's number (<see cref="LabwareAt"/>).
    /// </summary>
    public static Atom[] FullLab(IEnumerable<string> emptyPositions)
    {
        var empty = new HashSet<string>(emptyPositions, StringComparer.OrdinalIgnoreCase);
        var facts = new Atom[Racks * Rows * Cols * Levels * Slots];
        int n = 0;
        for (int rack = 1; rack <= Racks; rack++)
        for (int row = 1; row <= Rows; row++)
        for (int col = 1; col <= Cols; col++)
        for (int level = 1; level <= Levels; level++)
        for (int slot = 1; slot <= Slots; slot++)
        {
            var p = Position(rack, row, col, level, slot);
            facts[n] = empty.Contains(p) ? Fact("empty", p) : Fact("at", $"lw-{n + 1}", p);
            n++;
        }
        return facts;
    }

    /// <summary>The labware <see cref="FullLab"/> puts at <paramref name="position"/>: <c>lw-n</c>, n counting positions from 1.</summary>
    public static string LabwareAt(string position)
    {
        var v = position.Split('-').Skip(1).Select(int.Parse).ToArray();
        return $"lw-{((((v[0] - 1) * Rows + v[1] - 1) * Cols + v[2] - 1) * Levels + v[3] - 1) * Slots + v[4]}";
    }
}
