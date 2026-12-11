namespace Shop3.Hybrid.Classical;

/// <summary>
/// How many actions does the goal still need if nothing is ever deleted? The h_FF estimate over ground actions: grow
/// the set of reachable atoms layer by layer, then walk back from the cheapest goal conjunction through the first
/// action that achieved each atom, counting distinct actions. Negative preconditions and negative goal literals are
/// ignored, which only makes the estimate more optimistic. When no goal conjunction is reachable with the grounding's
/// actions, the estimate is made again with its <see cref="Grounding.Fallback"/> leaves added (ADR-035), so h is null
/// only when even they do not reach the goal. No state is kept between calls; the instance is safe to share.
/// </summary>
internal sealed class RelaxedPlanHeuristic
{
    readonly GroundAction[] actions;
    readonly int atomCount;
    // For each atom, the actions that list it as a precondition (compressed rows).
    readonly int[] consumerStart;
    readonly int[] consumers;
    readonly int[] preCount;
    readonly int[] noPreActions;
    readonly RelaxedPlanHeuristic? fallback;

    public RelaxedPlanHeuristic(Grounding grounding)
    {
        if (grounding.Fallback is { Count: > 0 } leaves)
            fallback = new RelaxedPlanHeuristic(grounding with { Actions = [.. grounding.Actions, .. leaves], Fallback = null });

        actions = [.. grounding.Actions];
        atomCount = grounding.Atoms.Count;

        consumerStart = new int[atomCount + 1];
        preCount = new int[actions.Length];
        var free = new List<int>();
        for (int i = 0; i < actions.Length; i++)
        {
            preCount[i] = actions[i].Pre.Length;
            if (preCount[i] == 0) free.Add(i);
            foreach (var p in actions[i].Pre) consumerStart[p + 1]++;
        }
        noPreActions = [.. free];
        for (int a = 0; a < atomCount; a++) consumerStart[a + 1] += consumerStart[a];
        consumers = new int[consumerStart[atomCount]];
        var fill = new int[atomCount];
        for (int i = 0; i < actions.Length; i++)
            foreach (var p in actions[i].Pre) consumers[consumerStart[p] + fill[p]++] = i;
    }

    /// <summary>
    /// The number of distinct actions in the relaxed plan to the best conjunction of <paramref name="goal"/>, or null
    /// when no conjunction is relaxed-reachable, even with the fallback leaves. The best conjunction is the first one
    /// whose positive atoms are all reached in the fewest layers. A fallback leaf counts as one action.
    /// </summary>
    public int? Evaluate(SolverState s, GoalTest goal) => Evaluate(s, goal, null);

    /// <summary>
    /// <see cref="Evaluate(SolverState, GoalTest)"/>, also filling <paramref name="firstLayer"/>, when given, with the
    /// atoms the relaxed plan needs at its first layer: the goal atoms and the preconditions of its actions that are
    /// reached by one action from <paramref name="s"/>. An applicable action that adds one of them is a helpful action
    /// (Hoffmann and Nebel's FF; ADR-036). Empty when h is null or 0.
    /// </summary>
    public int? Evaluate(SolverState s, GoalTest goal, List<int>? firstLayer)
    {
        firstLayer?.Clear();
        var h = Relaxed(s, goal, firstLayer);
        if (h is not null || fallback is null) return h;
        firstLayer?.Clear();
        return fallback.Relaxed(s, goal, firstLayer);
    }

    int? Relaxed(SolverState s, GoalTest goal, List<int>? firstLayer)
    {
        var layer = new int[atomCount];
        var achiever = new int[atomCount];
        var remaining = (int[])preCount.Clone();
        var queue = new int[atomCount];
        int head = 0, tail = 0;

        for (int a = 0; a < atomCount; a++)
        {
            achiever[a] = -1;
            if (s.Has(a)) { layer[a] = 0; queue[tail++] = a; }
            else layer[a] = -1;
        }
        foreach (var act in noPreActions) Fire(act, 0, layer, achiever, queue, ref tail);

        while (head < tail)
        {
            int atom = queue[head++];
            int next = layer[atom];
            for (int k = consumerStart[atom]; k < consumerStart[atom + 1]; k++)
            {
                int act = consumers[k];
                if (--remaining[act] == 0) Fire(act, next, layer, achiever, queue, ref tail);
            }
        }

        var conjunctions = goal.Conjunctions;
        int best = -1, bestLayer = int.MaxValue;
        for (int i = 0; i < conjunctions.Count; i++)
        {
            int worst = 0;
            bool reachable = true;
            foreach (var p in conjunctions[i].Pos)
            {
                if (layer[p] < 0) { reachable = false; break; }
                if (layer[p] > worst) worst = layer[p];
            }
            if (reachable && worst < bestLayer) { best = i; bestLayer = worst; }
        }
        if (best < 0) return null;

        var seenAtom = new bool[atomCount];
        var seenAction = new bool[actions.Length];
        var stack = new Stack<int>();
        foreach (var p in conjunctions[best].Pos) stack.Push(p);
        int count = 0;
        while (stack.Count > 0)
        {
            int atom = stack.Pop();
            if (seenAtom[atom]) continue;
            seenAtom[atom] = true;
            if (layer[atom] == 1) firstLayer?.Add(atom);
            int act = achiever[atom];
            if (act < 0 || seenAction[act]) continue;
            seenAction[act] = true;
            count++;
            foreach (var p in actions[act].Pre) stack.Push(p);
        }
        return count;
    }

    // The action's preconditions are all reached at layer `at`; its adds are reached one layer later.
    void Fire(int act, int at, int[] layer, int[] achiever, int[] queue, ref int tail)
    {
        foreach (var add in actions[act].Add)
        {
            if (layer[add] >= 0) continue;
            layer[add] = at + 1;
            achiever[add] = act;
            queue[tail++] = add;
        }
    }
}
