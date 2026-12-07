using Shop3.Building;
using Shop3.Model;
using static Shop3.Building.Dsl;

namespace GettingStarted;

/// <summary>A package to deliver: where it is now and where it must go.</summary>
public sealed record Package(string Name, string At, string Destination);

/// <summary>
/// The delivery domain and its problems, defined in C# with the builder.
/// The same domain written as SHOP3 text is ../docs/getting-started/delivery.lisp; both give the same plans.
/// </summary>
public static class DeliveryExamples
{
    /// <summary>The domain: what the robot can do.</summary>
    public static Domain Build()
    {
        // Variables are C# locals: a typo such as `robto` is a compile error.
        var robot = Var("robot");
        var from = Var("from");
        var to = Var("to");
        var pkg = Var("pkg");
        var room = Var("room");

        return new DomainBuilder("delivery")
            // ---- Operators: primitive actions (names start with !) ----
            // pre: when the action can be done. delete/add: which facts it removes and adds.
            .Operator(Task("!move", robot, from, to),
                pre: And(Fact("at", robot, from), Fact("connected", from, to)),
                delete: [Fact("at", robot, from)],
                add: [Fact("at", robot, to)])
            .Operator(Task("!pick-up", robot, pkg, room),
                pre: And(Fact("at", robot, room), Fact("at", pkg, room), Fact("hand-empty", robot)),
                delete: [Fact("at", pkg, room), Fact("hand-empty", robot)],
                add: [Fact("holding", robot, pkg)])
            .Operator(Task("!drop", robot, pkg, room),
                pre: And(Fact("at", robot, room), Fact("holding", robot, pkg)),
                delete: [Fact("holding", robot, pkg)],
                add: [Fact("at", pkg, room), Fact("hand-empty", robot)])

            // ---- Methods: how to break a task into subtasks ----
            // Branches are tried in order; the first whose precondition holds is used.
            .Method(Task("go-to", robot, to),
                Branch("already-there", Fact("at", robot, to)),
                Branch("one-step",
                    And(Fact("at", robot, from), Fact("connected", from, to)),
                    Task("!move", robot, from, to)),
                Branch("via-hall",
                    And(Fact("at", robot, from), Fact("connected", from, "hall"), Fact("connected", "hall", to)),
                    Task("!move", robot, from, "hall"), Task("!move", robot, "hall", to)))
            .Method(Task("deliver", pkg, to),
                Branch(And(Fact("at", pkg, from), Fact("robot", robot)),
                    Task("go-to", robot, from),
                    Task("!pick-up", robot, pkg, from),
                    Task("go-to", robot, to),
                    Task("!drop", robot, pkg, to)))
            // Repetition is recursion: deliver one package, then deliver-all again; stop when none is left.
            .Method(Task("deliver-all"),
                Branch("next",
                    And(Fact("destination", pkg, to), Not(Fact("at", pkg, to))),
                    Task("deliver", pkg, to), Task("deliver-all")),
                Branch("done"))
            .Build();
    }

    /// <summary>The building: hall connects to every room, both ways.</summary>
    public static readonly string[] Rooms = ["office", "lab", "kitchen"];

    /// <summary>This morning's mail.</summary>
    public static readonly Package[] Mail =
    [
        new("letter", At: "office", Destination: "lab"),
        new("parcel", At: "kitchen", Destination: "office"),
    ];

    /// <summary>The morning-mail problem of delivery.lisp: robot r1 in the hall, <see cref="Mail"/> to deliver.</summary>
    public static Problem MorningMail() => Problem("morning-mail", robotAt: "hall", Rooms, Mail);

    /// <summary>
    /// A problem made from plain C# data: the state is a list of facts, the task is (deliver-all).
    /// In an application this data comes from a database or the devices.
    /// </summary>
    public static Problem Problem(string name, string robotAt, IEnumerable<string> rooms, IEnumerable<Package> packages)
    {
        List<Atom> facts = [Fact("robot", "r1"), Fact("at", "r1", robotAt), Fact("hand-empty", "r1")];
        foreach (var room in rooms)
            facts.AddRange([Fact("connected", "hall", room), Fact("connected", room, "hall")]);
        foreach (var p in packages)
            facts.AddRange([Fact("at", p.Name, p.At), Fact("destination", p.Name, p.Destination)]);

        return new ProblemBuilder(name, "delivery")
            .Facts([.. facts])
            .Tasks(Task("deliver-all"))
            .Build();
    }
}
