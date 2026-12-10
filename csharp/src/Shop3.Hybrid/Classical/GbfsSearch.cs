using Shop3.Syntax;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which plans reach the goal, best-looking first? Greedy best-first search on h_FF over one open list ordered by
/// (h, insertion order). <see cref="Plans"/> is lazy: each request for the next plan resumes the same search, so a
/// caller that backtracks gets another plan without starting over. One plan per distinct goal state; operator cost is
/// ignored. A state reached again by a strictly shorter path is reopened, so the depth bound never hides a plan that
/// a shorter route would have allowed.
/// </summary>
internal sealed class GbfsSearch(Grounding grounding, GoalTest goal, RelaxedPlanHeuristic heuristic)
{
    sealed class Node(int depth, int h, Node? parent, GroundAction? action)
    {
        public readonly int H = h;
        public int Depth = depth;
        public Node? Parent = parent;
        public GroundAction? Action = action;
    }

    /// <summary>States expanded so far (goal states yielded are not expanded).</summary>
    public int Expansions { get; private set; }

    /// <summary>
    /// Did the search skip a successor because its head was ambiguous (two applicable ground actions with that head
    /// but different effects)? Running out of plans proves the goal unreachable within the depth only when this
    /// stays false.
    /// </summary>
    public bool SkippedAmbiguous { get; private set; }

    /// <summary>
    /// Plans from <paramref name="start"/> of at most <paramref name="maxDepth"/> actions, one per distinct goal state.
    /// <paramref name="checkLimits"/> runs once per expansion and may throw to stop the search.
    /// </summary>
    public IEnumerable<IReadOnlyList<GroundAction>> Plans(SolverState start, int maxDepth, Action checkLimits)
    {
        var actions = grounding.Actions;
        var nodes = new Dictionary<SolverState, Node>();
        var yielded = new HashSet<SolverState>();
        var open = new PriorityQueue<(SolverState State, int Depth), (int H, long Seq)>();
        long seq = 0;

        bool startIsGoal = goal.IsSatisfied(start);
        var h0 = heuristic.Evaluate(start, goal);
        if (h0 is null && !startIsGoal) yield break;
        nodes[start] = new Node(0, h0 ?? 0, null, null);
        if (startIsGoal)
        {
            // A goal state is yielded and never expanded.
            yielded.Add(start);
            yield return [];
            yield break;
        }
        open.Enqueue((start, 0), (h0!.Value, seq++));

        var applicable = new List<GroundAction>();
        var firstOfHead = new Dictionary<object, GroundAction>(LispEqualComparer.Instance);
        var ambiguous = new HashSet<object>(LispEqualComparer.Instance);

        while (open.TryDequeue(out var entry, out _))
        {
            var (state, depth) = entry;
            var node = nodes[state];
            if (depth > node.Depth) continue; // superseded by a shorter path

            if (goal.IsSatisfied(state))
            {
                if (yielded.Add(state)) yield return PathTo(node);
                continue; // a goal state is never expanded, yielded now or before
            }
            if (depth >= maxDepth) continue;

            checkLimits();
            Expansions++;

            applicable.Clear();
            firstOfHead.Clear();
            ambiguous.Clear();
            for (int i = 0; i < actions.Count; i++)
            {
                var a = actions[i];
                if (!state.IsApplicable(a)) continue;
                applicable.Add(a);
                if (!firstOfHead.TryAdd(a.Head, a))
                {
                    if (!SameEffects(firstOfHead[a.Head], a)) ambiguous.Add(a.Head);
                }
            }

            if (ambiguous.Count > 0) SkippedAmbiguous = true;
            for (int i = 0; i < applicable.Count; i++)
            {
                var a = applicable[i];
                if (ambiguous.Contains(a.Head)) continue;
                var next = state.Apply(a);
                int nextDepth = depth + 1;
                if (nodes.TryGetValue(next, out var known))
                {
                    if (nextDepth >= known.Depth) continue;
                    known.Depth = nextDepth;
                    known.Parent = node;
                    known.Action = a;
                }
                else
                {
                    var h = heuristic.Evaluate(next, goal);
                    if (h is null) continue;
                    nodes[next] = new Node(nextDepth, h.Value, node, a);
                    open.Enqueue((next, nextDepth), (h.Value, seq++));
                    continue;
                }
                open.Enqueue((next, nextDepth), (known.H, seq++));
            }
        }
    }

    static bool SameEffects(GroundAction x, GroundAction y) =>
        x.Del.AsSpan().SequenceEqual(y.Del) && x.Add.AsSpan().SequenceEqual(y.Add);

    static IReadOnlyList<GroundAction> PathTo(Node node)
    {
        var path = new List<GroundAction>(node.Depth);
        for (var n = node; n.Parent is not null; n = n.Parent) path.Add(n.Action!);
        path.Reverse();
        return path;
    }
}
