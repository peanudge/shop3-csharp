using Shop3.Building;
using Shop3.Hybrid.Building;
using Shop3.Model;
using static Shop3.Building.Dsl;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Synthetic lab with the <c>!Pick</c> shape of issue #24. An arm moves labware from one nest to an empty nest it can
/// reach. The precondition has two dynamic atoms that share no variable, <c>(location ?l ?from)</c> and
/// <c>(occupied ?to False)</c>, and the static <c>(reachable ?to ?from)</c> that relates them. A join order that proves
/// both dynamic atoms first builds (placed labware) × (empty nests) bindings before it filters.
/// <para>
/// Zones <c>z1..zZ</c> each have <c>S</c> nests <c>z{i}n{j}</c>. Within a zone, every nest reaches every other. Nest
/// 1 of each zone is a transfer nest that also reaches nest 1 of the neighbouring zones and holds any labware. The
/// other nests alternate between plate nests (odd) and tip nests (even). Labware fills nests from zone 1 on, skipping
/// transfer nests, plates on plate nests and tip racks on tip nests.
/// </para>
/// </summary>
internal static class PickLab
{
    public static Domain BuildDomain()
    {
        var l = Var("l");
        var from = Var("from");
        var to = Var("to");
        var lt = Var("lt");
        var ft = Var("ft");
        var lt2 = Var("lt2");
        var tt = Var("tt");
        return new DomainBuilder("pick-lab")
            .Action(
                head: Task("!pick", l, from, to, lt, ft, lt2, tt),
                pre: And(
                    Fact("location", l, from),
                    Fact("type-of", l, lt),
                    Fact("type-of", from, ft),
                    Fact("compatible", lt, ft),
                    Fact("reachable", to, from),
                    Fact("occupied", to, "false"),
                    Fact("type-of", l, lt2),
                    Fact("type-of", to, tt),
                    Fact("compatible", lt2, tt)),
                delete: [Fact("location", l, from), Fact("occupied", from, "true"), Fact("occupied", to, "false")],
                add: [Fact("location", l, to), Fact("occupied", from, "false"), Fact("occupied", to, "true")])
            .Build();
    }

    public static string Nest(int zone, int nest) => $"z{zone}n{nest}";

    /// <summary>The nests labware <c>w1..wN</c> start in, in order.</summary>
    public static IEnumerable<string> StartNests(int zones, int nests)
    {
        for (int z = 1; z <= zones; z++)
            for (int n = 2; n <= nests; n++)
                yield return Nest(z, n);
    }

    /// <summary>
    /// The lab with <paramref name="labware"/> pieces and one goal task: <paramref name="goal"/>, built from
    /// <c>(location w{i} nest)</c> pairs. <paramref name="nests"/> is the nests per zone, at least 3.
    /// </summary>
    public static Problem BuildProblem(int zones, int nests, int labware, IReadOnlyList<(int Labware, string Nest)> goal)
    {
        var facts = new List<Atom>
        {
            Fact("compatible", "plate", "plate-nest"),
            Fact("compatible", "tiprack", "tip-nest"),
            Fact("compatible", "plate", "transfer-nest"),
            Fact("compatible", "tiprack", "transfer-nest"),
        };
        for (int z = 1; z <= zones; z++)
        {
            for (int n = 1; n <= nests; n++)
            {
                var kind = n == 1 ? "transfer-nest" : n % 2 == 1 ? "plate-nest" : "tip-nest";
                facts.Add(Fact("type-of", Nest(z, n), kind));
                for (int m = 1; m <= nests; m++)
                    if (m != n) facts.Add(Fact("reachable", Nest(z, n), Nest(z, m)));
            }
            if (z > 1)
            {
                facts.Add(Fact("reachable", Nest(z, 1), Nest(z - 1, 1)));
                facts.Add(Fact("reachable", Nest(z - 1, 1), Nest(z, 1)));
            }
        }

        var occupied = new HashSet<string>();
        int placed = 0;
        foreach (var nest in StartNests(zones, nests))
        {
            if (placed == labware) break;
            placed++;
            bool plateNest = int.Parse(nest[(nest.IndexOf('n') + 1)..]) % 2 == 1;
            facts.Add(Fact("type-of", $"w{placed}", plateNest ? "plate" : "tiprack"));
            facts.Add(Fact("location", $"w{placed}", nest));
            occupied.Add(nest);
        }
        if (placed < labware) throw new ArgumentOutOfRangeException(nameof(labware), labware, "more labware than nests");
        for (int z = 1; z <= zones; z++)
            for (int n = 1; n <= nests; n++)
                facts.Add(Fact("occupied", Nest(z, n), occupied.Contains(Nest(z, n)) ? "true" : "false"));

        var atoms = goal.Select(g => (Cond)Fact("location", $"w{g.Labware}", g.Nest)).ToArray();
        return new ProblemBuilder("p", "pick-lab")
            .Facts([.. facts])
            .Tasks(HybridDsl.Goal(atoms.Length == 1 ? atoms[0] : And(atoms)))
            .Build();
    }
}
