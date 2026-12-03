using Shop3.Building;
using Shop3.Model;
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

        // Plain C# as a precondition: Test(reaches, robot, src) holds when CanReach(robot, src) returns true.
        // (A typed delegate is needed: Test(CanReach, ...) with a bare method group does not compile.)
        Func<string, string, bool> reaches = CanReach;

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

            // Pick a robot whose gripper is free and that reaches both positions; the first one listed wins.
            .Method(Task("move-labware", lw, dest),
                Branch("pick-and-place",
                    And(Fact("at", lw, src), Fact("empty", dest),
                        Fact("robot", robot), Fact("gripper-free", robot),
                        Test(reaches, robot, src),
                        Test(reaches, robot, dest)),
                    Task("go-to", robot, src),
                    Task("!pick", robot, lw, src),
                    Task("go-to", robot, dest),
                    Task("!place", robot, lw, dest)))

            // Every (move-request lw dest) not yet done. If one request blocks another (its destination is still
            // occupied), the planner tries another order; if no order works there is no plan.
            .Method(Task("move-all"),
                Branch("next", And(Fact("move-request", lw, dest), Not(Fact("at", lw, dest))),
                    Task("move-labware", lw, dest),
                    Task("move-all")),
                Branch("done"))
            .Build();
    }

    /// <summary>
    /// Which robot reaches which position: R1 serves racks 1-10, R2 racks 7-16 (both reach 7-10). Symbols arrive
    /// by name, upper-cased (<c>"R1"</c>, <c>"P-12-1-1-1-1"</c>).
    /// </summary>
    public static bool CanReach(string robot, string position) =>
        RackOf(position) is int rack && robot switch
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
