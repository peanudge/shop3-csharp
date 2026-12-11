using Shop3.Hybrid.Classical;
using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

/// <summary>
/// Small <see cref="Grounding"/>s written out by hand, for the tests of the parts that read one
/// (<see cref="SolverState"/>, <see cref="GoalTest"/>, <see cref="RelaxedPlanHeuristic"/>). The ground actions are
/// listed per domain; those whose positive preconditions the delete relaxation reaches from the state are kept, and
/// the atoms they reach get ids, the state's dynamic atoms first. The closure is the state plus those atoms.
/// </summary>
internal static class SmallGrounding
{
    internal sealed record Spec(string Head, int Order, string[] Pre, string[] Neg, string[] Del, string[] Add);

    /// <summary>The delivery domain's ground actions (<see cref="GrounderTests.Delivery"/>) over the state's objects.</summary>
    public static Grounding Delivery(GrounderTests.Setup s, MixedState state)
    {
        var facts = state.Atoms().Select(a => Lisp.Iterate(a).Select(x => SExprPrinter.Prin1(x).ToLowerInvariant()).ToArray()).ToList();
        string[] Of(string predicate) => [.. facts.Where(f => f[0] == predicate).Select(f => f[1])];
        var roads = facts.Where(f => f[0] == "connected").Select(f => (From: f[1], To: f[2])).ToList();
        var places = roads.SelectMany(r => new[] { r.From, r.To }).Distinct().ToList();
        var specs = new List<Spec>();
        foreach (var r in Of("robot"))
        {
            foreach (var (from, to) in roads)
                specs.Add(new($"(!move {r} {from} {to})", 0, [$"(at {r} {from})"], [], [$"(at {r} {from})"], [$"(at {r} {to})"]));
            foreach (var p in Of("package"))
                foreach (var l in places)
                    specs.Add(new($"(!pick {r} {p} {l})", 1, [$"(at {r} {l})", $"(at {p} {l})"], [$"(holding {r} {p})"],
                        [$"(at {p} {l})"], [$"(holding {r} {p})"]));
        }
        return Build(s, state, specs);
    }

    /// <summary>The light domain's ground actions (turn-on, turn-off, repair) for each lamp of the state.</summary>
    public static Grounding Lights(GrounderTests.Setup s, MixedState state)
    {
        var specs = new List<Spec>();
        foreach (var atom in state.Atoms())
        {
            var f = Lisp.Iterate(atom).Select(x => SExprPrinter.Prin1(x).ToLowerInvariant()).ToArray();
            if (f[0] != "lamp") continue;
            var l = f[1];
            specs.Add(new($"(!turn-on {l})", 0, [$"(off {l})"], [], [$"(off {l})"], [$"(on {l})"]));
            specs.Add(new($"(!turn-off {l})", 1, [$"(on {l})"], [], [$"(on {l})"], [$"(off {l})"]));
            specs.Add(new($"(!repair {l})", 2, [$"(broken {l})"], [], [$"(broken {l})"], [$"(off {l})"]));
        }
        return Build(s, state, specs);
    }

    static Grounding Build(GrounderTests.Setup s, MixedState state, List<Spec> specs)
    {
        var atoms = new AtomTable();
        foreach (var atom in state.Atoms())
            if (atom is Cons { Car: Symbol p } && !s.Statics.IsStatic(p)) atoms.GetOrAdd(atom);

        static object Read(string atom) => SExprReader.ReadOne(atom);
        var kept = new List<Spec>();
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (var spec in specs)
            {
                if (kept.Contains(spec) || !spec.Pre.All(a => atoms.TryGet(Read(a), out _))) continue;
                kept.Add(spec);
                foreach (var a in spec.Add) atoms.GetOrAdd(Read(a));
                changed = true;
            }
        }

        int[] Ids(string[] list) =>
            [.. list.Select(a => atoms.TryGet(Read(a), out var id) ? id : -1).Where(id => id >= 0).Order()];
        var actions = kept.Select(k => new GroundAction(Read(k.Head), k.Order, Ids(k.Pre), Ids(k.Neg), Ids(k.Del), Ids(k.Add)))
            .ToList();
        var closure = new MixedState(state.Atoms());
        for (int id = 0; id < atoms.Count; id++)
            if (!closure.Contains(atoms.Atom(id))) closure.Add(atoms.Atom(id));
        return new Grounding(atoms, actions, closure);
    }

    public static int Id(Grounding g, string atom)
    {
        Assert.True(g.Atoms.TryGet(SExprReader.ReadOne(atom), out var id), $"no id for {atom}");
        return id;
    }
}
