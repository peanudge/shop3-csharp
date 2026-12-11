using Shop3.Building;
using Shop3.Hybrid.Building;
using Shop3.Model;
using Shop3.Syntax;
using static Shop3.Building.Dsl;
using static Shop3.Hybrid.Building.HybridDsl;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Synthetic rack lab for the lifted classical search (ADR-027). Storage positions <c>s1..sR</c> and workbenches
/// <c>w1</c>, <c>w2</c> sit in one line. Rack <c>i</c> stands at <c>s{i}</c> and has 96 slots <c>r{i}s1..r{i}s96</c>.
/// Tubes fill racks from <c>R-1</c> downward; rack <c>R</c> starts empty. The goal puts <c>t{i}</c> into
/// <c>r{R}s{97-i}</c>. Grounding the whole lab is huge, so it exposes any pre-grounding blow-up.
/// </summary>
internal static class RackLab
{
    const int SlotsPerRack = 96;

    sealed class Types
    {
        public readonly TypeHierarchy Hierarchy = new();
        public readonly TypeSpec Position, Workbench, Storage, Rack, Slot, Tube;

        public Types()
        {
            Position = Hierarchy.Type("position");
            Workbench = Hierarchy.Type("workbench", parent: Position);
            Storage = Hierarchy.Type("storage", parent: Position);
            Rack = Hierarchy.Type("rack");
            Slot = Hierarchy.Type("slot");
            Tube = Hierarchy.Type("tube");
        }
    }

    static readonly Types Shared = new();

    public static Domain BuildDomain()
    {
        var t = Shared;
        var r = Var("r", t.Rack);
        var from = Var("from", t.Position);
        var to = Var("to", t.Position);
        var tube = Var("tube", t.Tube);
        var s = Var("s", t.Slot);
        var wb = Var("wb", t.Workbench);
        return new DomainBuilder("rack-lab")
            .Types(t.Hierarchy)
            .Action(
                head: Task("!move-rack", r, from, to),
                pre: And(Fact("rack-at", r, from), Fact("adjacent", from, to), Fact("pos-free", to)),
                delete: [Fact("rack-at", r, from), Fact("pos-free", to)],
                add: [Fact("rack-at", r, to), Fact("pos-free", from)])
            .Action(
                head: Task("!pick-tube", tube, s, r, wb),
                pre: And(Fact("tube-in", tube, s), Fact("slot-of", s, r), Fact("rack-at", r, wb), Fact("arm-free")),
                delete: [Fact("tube-in", tube, s), Fact("arm-free")],
                add: [Fact("holding", tube), Fact("slot-free", s)])
            .Action(
                head: Task("!place-tube", tube, s, r, wb),
                pre: And(Fact("holding", tube), Fact("slot-free", s), Fact("slot-of", s, r), Fact("rack-at", r, wb)),
                delete: [Fact("holding", tube), Fact("slot-free", s)],
                add: [Fact("tube-in", tube, s), Fact("arm-free")])
            .Build();
    }

    public static Problem BuildProblem(int racks, int tubes, int goalTubes) =>
        BuildProblem(racks, tubes, GoalFormula(racks, goalTubes));

    /// <summary>The lab with <paramref name="goal"/> as its one goal task.</summary>
    public static Problem BuildProblem(int racks, int tubes, Cond goal)
    {
        var t = Shared;
        var objects = new List<(Term, TypeSpec)>();
        var facts = new List<Atom> { Fact("arm-free") };

        var line = Enumerable.Range(1, racks).Select(i => $"s{i}").Concat(["w1", "w2"]).ToList();
        foreach (var position in line)
            objects.Add((position, position.StartsWith('w') ? t.Workbench : t.Storage));
        for (int i = 0; i + 1 < line.Count; i++)
        {
            facts.Add(Fact("adjacent", line[i], line[i + 1]));
            facts.Add(Fact("adjacent", line[i + 1], line[i]));
        }
        facts.Add(Fact("pos-free", "w1"));
        facts.Add(Fact("pos-free", "w2"));

        for (int rack = 1; rack <= racks; rack++)
        {
            objects.Add(($"rack{rack}", t.Rack));
            facts.Add(Fact("rack-at", $"rack{rack}", $"s{rack}"));
            for (int slot = 1; slot <= SlotsPerRack; slot++)
            {
                objects.Add(($"r{rack}s{slot}", t.Slot));
                facts.Add(Fact("slot-of", $"r{rack}s{slot}", $"rack{rack}"));
            }
        }

        for (int i = 0; i < tubes; i++)
        {
            int rack = racks - 1 - i / SlotsPerRack, slot = i % SlotsPerRack + 1;
            objects.Add(($"t{i + 1}", t.Tube));
            facts.Add(Fact("tube-in", $"t{i + 1}", $"r{rack}s{slot}"));
        }
        for (int rack = 1; rack <= racks; rack++)
            for (int slot = 1; slot <= SlotsPerRack; slot++)
                if (rack == racks || (racks - 1 - rack) * SlotsPerRack + slot > tubes)
                    facts.Add(Fact("slot-free", $"r{rack}s{slot}"));

        return new ProblemBuilder("p", "rack-lab")
            .Objects([.. objects])
            .Facts([.. facts])
            .Tasks(HybridDsl.Goal(goal))
            .Build();
    }

    /// <summary>The goal formula's s-expression: the same object the problem's <c>(:goal ...)</c> task holds.</summary>
    public static object Goal(int racks, int goalTubes) => GoalFormula(racks, goalTubes).Sexpr;

    /// <summary>
    /// A goal with a variable: <c>t{tube}</c> in any slot of <c>rack{rack}</c>,
    /// <c>(and (tube-in t{tube} ?s) (slot-of ?s rack{rack}))</c>. Only the static literal binds <c>?s</c>.
    /// </summary>
    public static Cond AnySlotGoal(int tube, int rack)
    {
        var s = Var("s");
        return And(Fact("tube-in", $"t{tube}", s), Fact("slot-of", s, $"rack{rack}"));
    }

    static Cond GoalFormula(int racks, int goalTubes)
    {
        var placed = Enumerable.Range(1, goalTubes)
            .Select(i => (Cond)Fact("tube-in", $"t{i}", $"r{racks}s{SlotsPerRack - i + 1}"))
            .ToArray();
        return placed.Length == 1 ? placed[0] : And(placed);
    }
}
