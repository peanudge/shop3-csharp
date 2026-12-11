using Shop3.Building;
using Shop3.Hybrid.Building;
using Shop3.Model;
using static Shop3.Building.Dsl;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Synthetic lab with the "move the blocker first" shape of issue #24 (Bioflow "next flask"). An arm picks labware
/// from a nest and places it on an empty nest it reaches; an arm holds one piece at a time, and a held piece's
/// <c>location</c> is the arm.
/// <para>
/// <c>arm1</c> reaches <c>src</c>, <c>dst</c> and <c>spare</c>. <c>f1</c> is on <c>src</c>, <c>blocker</c> on
/// <c>dst</c>, <c>spare</c> is empty. The goal <c>(location f1 dst)</c> takes four actions: pick the blocker, place it
/// on <c>spare</c>, pick <c>f1</c>, place it on <c>dst</c>. Where the blocker goes is not in the goal, so a projection
/// built backward from the goal has no action that puts it down.
/// </para>
/// <para>
/// Busy arms <c>arm2..</c> each reach their own cell of nests holding labware. Their moves touch no atom of the goal's
/// projection, so every state they reach has the start's h: a plateau far larger than any search budget.
/// </para>
/// </summary>
internal static class BlockerLab
{
    public static Domain BuildDomain()
    {
        var l = Var("l");
        var from = Var("from");
        var to = Var("to");
        var arm = Var("arm");
        return new DomainBuilder("blocker-lab")
            .Action(
                head: Task("!pick", l, from, arm),
                pre: And(
                    Fact("location", l, from),
                    Fact("reachable", arm, from),
                    Fact("occupied", arm, "false")),
                delete: [Fact("location", l, from), Fact("occupied", arm, "false"), Fact("occupied", from, "true")],
                add: [Fact("location", l, arm), Fact("occupied", arm, "true"), Fact("occupied", from, "false")])
            .Action(
                head: Task("!place", l, to, arm),
                pre: And(
                    Fact("location", l, arm),
                    Fact("reachable", arm, to),
                    Fact("occupied", to, "false")),
                delete: [Fact("location", l, arm), Fact("occupied", arm, "true"), Fact("occupied", to, "false")],
                add: [Fact("location", l, to), Fact("occupied", arm, "false"), Fact("occupied", to, "true")])
            .Build();
    }

    /// <summary>The goal: <c>f1</c> on <c>dst</c>.</summary>
    public static Cond Goal => Fact("location", "f1", "dst");

    /// <summary>
    /// The lab with <paramref name="busyArms"/> busy arms, each reaching <paramref name="nests"/> nests of its own that
    /// hold <paramref name="labware"/> pieces (the first nests of the cell).
    /// </summary>
    public static Problem BuildProblem(int busyArms, int nests, int labware) => Build(
        [
            Fact("reachable", "arm1", "src"),
            Fact("reachable", "arm1", "dst"),
            Fact("reachable", "arm1", "spare"),
            Fact("location", "f1", "src"),
            Fact("location", "blocker", "dst"),
            Fact("occupied", "src", "true"),
            Fact("occupied", "dst", "true"),
            Fact("occupied", "spare", "false"),
            Fact("occupied", "arm1", "false"),
        ], Goal, busyArms, nests, labware);

    /// <summary>The swap goal: <c>a</c> and <c>b</c> trade places.</summary>
    public static Cond SwapGoal => And(Fact("location", "a", "p2"), Fact("location", "b", "p1"));

    /// <summary>
    /// <c>arm1</c> reaches <c>p1</c>, <c>p2</c> and <c>spare</c>; <c>a</c> is on <c>p1</c>, <c>b</c> on <c>p2</c>,
    /// <c>spare</c> is empty, and the goal is <see cref="SwapGoal"/>: six actions, one piece through <c>spare</c>. A
    /// piece on <c>spare</c> is somewhere the goal projection does not know, so the step that puts it there raises h.
    /// The busy arms are those of <see cref="BuildProblem"/>.
    /// </summary>
    public static Problem BuildSwapProblem(int busyArms, int nests, int labware) => Build(
        [
            Fact("reachable", "arm1", "p1"),
            Fact("reachable", "arm1", "p2"),
            Fact("reachable", "arm1", "spare"),
            Fact("location", "a", "p1"),
            Fact("location", "b", "p2"),
            Fact("occupied", "p1", "true"),
            Fact("occupied", "p2", "true"),
            Fact("occupied", "spare", "false"),
            Fact("occupied", "arm1", "false"),
        ], SwapGoal, busyArms, nests, labware);

    static Problem Build(List<Atom> facts, Cond goal, int busyArms, int nests, int labware)
    {
        for (int a = 2; a <= busyArms + 1; a++)
        {
            facts.Add(Fact("occupied", $"arm{a}", "false"));
            for (int n = 1; n <= nests; n++)
            {
                var nest = $"a{a}n{n}";
                facts.Add(Fact("reachable", $"arm{a}", nest));
                facts.Add(Fact("occupied", nest, n <= labware ? "true" : "false"));
                if (n <= labware) facts.Add(Fact("location", $"a{a}w{n}", nest));
            }
        }
        return new ProblemBuilder("p", "blocker-lab")
            .Facts([.. facts])
            .Tasks(HybridDsl.Goal(goal))
            .Build();
    }
}
