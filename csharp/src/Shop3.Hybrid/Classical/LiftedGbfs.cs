using System.Diagnostics;
using Shop3.State;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which plans reach the goal, best-looking first? Greedy best-first search on h, the rules of ADR-023 over
/// <see cref="SearchState"/>s and <see cref="LiftedSuccessors"/>. <see cref="Plans"/> is lazy: each request for the
/// next plan resumes the same search. One plan per distinct goal state; operator cost is ignored. A state reached again
/// by a strictly shorter path is reopened, so the depth bound never hides a plan that a shorter route would have
/// allowed. A heuristic value of null (unknown) never prunes: the node is kept as if h were very large.
/// <para>
/// Two open lists, both ordered by (h, insertion order) (ADR-036): every child goes into the first; a child reached by
/// a preferred action also goes into the second: <paramref name="preferred"/> is asked once per expansion with the
/// expanded state, and the predicate it returns once per child with the ids of the atoms the child's action made true. The search takes from the two in turn, the first list first, and from whichever is not empty when one
/// is. Every child is in the first list, so the second only changes the order, never what is found. Without
/// <paramref name="preferred"/>, or when it prefers nothing, the second list stays empty and the order is plain GBFS.
/// A state is expanded once per depth it is reached at, whichever list it comes from.
/// </para>
/// </summary>
internal sealed class LiftedGbfs(LiftedSuccessors successors, Func<SearchState, int?> heuristic, Func<MixedState, bool> isGoal,
    Func<SearchState, Func<IReadOnlyList<int>, bool>?>? preferred = null)
{
    const int Unknown = int.MaxValue / 2;

    sealed class Node(int depth, int h, Node? parent, object? head)
    {
        public readonly int H = h;
        public int Depth = depth;
        /// <summary>The depth this state was last expanded at; int.MaxValue before its first expansion.</summary>
        public int ExpandedAt = int.MaxValue;
        public Node? Parent = parent;
        public object? Head = head;
    }

    /// <summary>
    /// Expansions so far: goal states yielded are not expanded, and a state reopened by a shorter path is expanded again.
    /// </summary>
    public int Expansions { get; private set; }

    /// <summary>Of <see cref="Expansions"/>, those taken from the preferred list.</summary>
    public int PreferredExpansions { get; private set; }

    /// <summary>Distinct states stored in the visited map so far, each search's start state included (ADR-044).</summary>
    public int StatesReached { get; private set; }

    /// <summary>Children produced by expansions so far, states already stored included (ADR-044).</summary>
    public int Generated { get; private set; }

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
    public IEnumerable<IReadOnlyList<object>> Plans(int maxDepth, Action checkLimits) =>
        Plans(maxDepth, _ => checkLimits(), null);

    /// <summary>
    /// The plans of <see cref="Plans(int, Action)"/>. <paramref name="onExpansion"/> runs before each expansion and
    /// <paramref name="onNewState"/>, if given, before each state not yet stored (the start included) is stored and
    /// evaluated (ADR-044). Either may throw to stop the search; a state whose call throws is not stored. The progress
    /// passed counts this enumeration only, the announced step included.
    /// </summary>
    public IEnumerable<IReadOnlyList<object>> Plans(int maxDepth, Action<ClassicalProgress> onExpansion,
        Action<ClassicalProgress>? onNewState)
    {
        var start = successors.Start;
        var nodes = new Dictionary<SearchState, Node>();
        var yielded = new HashSet<SearchState>();
        var open = new PriorityQueue<(SearchState State, int Depth), (int H, long Seq)>();
        var preferredOpen = new PriorityQueue<(SearchState State, int Depth), (int H, long Seq)>();
        long seq = 0;
        bool preferredTurn = false;

        int expansions = 0;
        onNewState?.Invoke(new ClassicalProgress(expansions, 1));
        nodes[start] = new Node(0, Evaluate(start), null, null);
        StatesReached++;
        open.Enqueue((start, 0), (nodes[start].H, seq++));

        while (open.Count + preferredOpen.Count > 0)
        {
            bool fromPreferred = preferredOpen.Count > 0 && (preferredTurn || open.Count == 0);
            var (state, depth) = fromPreferred ? preferredOpen.Dequeue() : open.Dequeue();
            preferredTurn = !preferredTurn;
            var node = nodes[state];
            if (depth > node.Depth) continue; // superseded by a shorter path
            if (node.ExpandedAt <= depth) continue; // already expanded from the other list

            long t = Stopwatch.GetTimestamp();
            var working = successors.Load(state);
            SuccessorTicks += Stopwatch.GetTimestamp() - t;

            if (isGoal(working))
            {
                if (yielded.Add(state)) yield return PathTo(node);
                continue; // a goal state is never expanded, yielded now or before
            }
            if (depth >= maxDepth) continue;

            onExpansion(new ClassicalProgress(expansions + 1, nodes.Count));
            expansions++;
            Expansions++;
            if (fromPreferred) PreferredExpansions++;
            node.ExpandedAt = depth;

            t = Stopwatch.GetTimestamp();
            var next = successors.Expand(state, working);
            SuccessorTicks += Stopwatch.GetTimestamp() - t;
            Generated += next.Count;

            t = Stopwatch.GetTimestamp();
            var isPreferred = preferred?.Invoke(state);
            HeuristicTicks += Stopwatch.GetTimestamp() - t;

            int nextDepth = depth + 1;
            foreach (var (head, child, added) in next)
            {
                int h;
                if (nodes.TryGetValue(child, out var known))
                {
                    if (nextDepth >= known.Depth) continue;
                    known.Depth = nextDepth;
                    known.Parent = node;
                    known.Head = head;
                    h = known.H;
                }
                else
                {
                    onNewState?.Invoke(new ClassicalProgress(expansions, nodes.Count + 1));
                    h = Evaluate(child);
                    nodes[child] = new Node(nextDepth, h, node, head);
                    StatesReached++;
                }
                open.Enqueue((child, nextDepth), (h, seq++));
                if (isPreferred is not null && Preferred(isPreferred, added))
                    preferredOpen.Enqueue((child, nextDepth), (h, seq++));
            }
        }
    }

    bool Preferred(Func<IReadOnlyList<int>, bool> isPreferred, IReadOnlyList<int> added)
    {
        long t = Stopwatch.GetTimestamp();
        var result = isPreferred(added);
        HeuristicTicks += Stopwatch.GetTimestamp() - t;
        return result;
    }

    static IReadOnlyList<object> PathTo(Node node)
    {
        var path = new List<object>(node.Depth);
        for (var n = node; n.Parent is not null; n = n.Parent) path.Add(n.Head!);
        path.Reverse();
        return path;
    }
}
