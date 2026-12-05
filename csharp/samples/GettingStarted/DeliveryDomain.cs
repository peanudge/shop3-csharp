using Shop3.Building;
using Shop3.Model;
using static Shop3.Building.Dsl;

namespace GettingStarted;

/// <summary>
/// The delivery domain of ../docs/getting-started/delivery.lisp, written with the C# builder.
/// It produces the same plans as the .lisp file.
/// </summary>
public static class DeliveryDomain
{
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
            .Method(Task("deliver-all"),
                Branch("next",
                    And(Fact("destination", pkg, to), Not(Fact("at", pkg, to))),
                    Task("deliver", pkg, to), Task("deliver-all")),
                Branch("done"))
            .Build();
    }

    /// <summary>The morning-mail problem of delivery.lisp.</summary>
    public static Problem MorningMail() =>
        new ProblemBuilder("morning-mail", "delivery")
            .Facts(
                Fact("robot", "r1"), Fact("at", "r1", "hall"), Fact("hand-empty", "r1"),
                Fact("connected", "hall", "office"), Fact("connected", "office", "hall"),
                Fact("connected", "hall", "lab"), Fact("connected", "lab", "hall"),
                Fact("connected", "hall", "kitchen"), Fact("connected", "kitchen", "hall"),
                Fact("at", "letter", "office"), Fact("destination", "letter", "lab"),
                Fact("at", "parcel", "kitchen"), Fact("destination", "parcel", "office"))
            .Tasks(Task("deliver-all"))
            .Build();
}
