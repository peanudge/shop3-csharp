using System.Diagnostics;
using Shop3.State;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which plans reach the goal, best-looking first? Greedy best-first search on h over one open list ordered by
/// (h, insertion order), the rules of ADR-023 over <see cref="SearchState"/>s and <see cref="LiftedSuccessors"/>.
/// <see cref="Plans"/> is lazy: each request for the next plan resumes the same search. One plan per distinct goal
/// state; operator cost is ignored. A state reached again by a strictly shorter path is reopened, so the depth bound
/// never hides a plan that a shorter route would have allowed. A heuristic value of null (unknown) never prunes: the
/// node is kept as if h were very large.
/// </summary>
internal sealed class LiftedGbfs(LiftedSuccessors successors, Func<SearchState, int?> heuristic, Func<MixedState, bool> isGoal)
{
    const int Unknown = int.MaxValue / 2;

    sealed class Node(int depth, int h, Node? parent, object? head)
    {
        public readonly int H = h;
        public int Depth = depth;
        public Node? Parent = parent;
        public object? Head = head;
    }

    /// <summary>States expanded so far (goal states yielded are not expanded).</summary>
    public int Expansions { get; private set; }

    /// <summary>Stopwatch ticks spent materializing and expanding states.</summary>
    public long SuccessorTicks { get; private set; }

    /// <summary>Stopwatch ticks spent evaluating the heuristic.</summary>
    public long HeuristicTicks { get; private set; }

    int Evaluate(SearchState s)
    {
        long t = Stopwatch.GetTimestamp();
        var h = heuristic(s);
        HeuristicTicks += Stopwatch.GetTimestamp() - t;
        return h ?? Unknown;
    }

    /// <summary>
    /// Plans (lists of ground heads) from the start state of at most <paramref name="maxDepth"/> actions, one per
    /// distinct goal state. <paramref name="checkLimits"/> runs once per expansion and may throw to stop the search.
    /// </summary>
    public IEnumerable<IReadOnlyList<object>> Plans(int maxDepth, Action checkLimits)
    {
        var start = successors.Start;
        var nodes = new Dictionary<SearchState, Node>();
        var yielded = new HashSet<SearchState>();
        var open = new PriorityQueue<(SearchState State, int Depth), (int H, long Seq)>();
        long seq = 0;

        nodes[start] = new Node(0, Evaluate(start), null, null);
        open.Enqueue((start, 0), (nodes[start].H, seq++));

        while (open.TryDequeue(out var entry, out _))
        {
            var (state, depth) = entry;
            var node = nodes[state];
            if (depth > node.Depth) continue; // superseded by a shorter path

            long t = Stopwatch.GetTimestamp();
            var working = successors.Materialize(state);
            SuccessorTicks += Stopwatch.GetTimestamp() - t;

            if (isGoal(working))
            {
                if (yielded.Add(state)) yield return PathTo(node);
                continue; // a goal state is never expanded, yielded now or before
            }
            if (depth >= maxDepth) continue;

            checkLimits();
            Expansions++;

            t = Stopwatch.GetTimestamp();
            var next = successors.Expand(state, working);
            SuccessorTicks += Stopwatch.GetTimestamp() - t;

            int nextDepth = depth + 1;
            foreach (var (head, child) in next)
            {
                if (nodes.TryGetValue(child, out var known))
                {
                    if (nextDepth >= known.Depth) continue;
                    known.Depth = nextDepth;
                    known.Parent = node;
                    known.Head = head;
                    open.Enqueue((child, nextDepth), (known.H, seq++));
                }
                else
                {
                    int h = Evaluate(child);
                    nodes[child] = new Node(nextDepth, h, node, head);
                    open.Enqueue((child, nextDepth), (h, seq++));
                }
            }
        }
    }

    static IReadOnlyList<object> PathTo(Node node)
    {
        var path = new List<object>(node.Depth);
        for (var n = node; n.Parent is not null; n = n.Parent) path.Add(n.Head!);
        path.Reverse();
        return path;
    }
}
