using Shop3.Syntax;

namespace Shop3.Planning;

/// <summary>
/// The <c>:plan-tree</c> bookkeeping and tree extraction of the classic search, ported from
/// shop3/planning-tree/tree-reductions.lisp. During search it records, by object identity (the Lisp EQ hash tables),
/// the parent task of every subtask of every reduction tried and its method label (RECORD-REDUCTION :68), and the
/// task of every operator applied (RECORD-OPERATOR :89). Nothing is undone on backtracking and the tables are
/// shared by all plans of one search, as in the Lisp, so a failed reduction can leave nonprimitive children under
/// a task (see tests/fixtures/toy/tree-quirks.lisp).
/// </summary>
/// <remarks>
/// A tree is a forest (a Lisp list of root nodes). A complex node is <c>(task label children)</c> with the
/// <c>:task</c>/<c>:immediate</c> tags stripped (tree-accessors.lisp:57 MAKE-COMPLEX-NODE); a primitive node is
/// <c>(cost action position)</c> (:83 MAKE-PRIMITIVE-NODE), position counting plan steps from 0.
/// </remarks>
internal sealed class PlanTree
{
    static readonly Symbol TaskKw = Symbol.Keyword("TASK"), Immediate = Symbol.Keyword("IMMEDIATE");

    // *subtask-parents*: iterated by CREATE-NODE-CHILDREN-TABLE, so insertion order matters (SBCL EQ tables iterate
    // in insertion order; an overwritten key keeps its place).
    readonly OrderedDictionary<object, object> subtaskParents = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<object, Symbol> reductionLabels = new(ReferenceEqualityComparer.Instance); // *reduction-labels*
    readonly Dictionary<object, object> operatorTasks = new(ReferenceEqualityComparer.Instance);  // *operator-tasks*
    readonly Dictionary<object, object> taskOperator = new(ReferenceEqualityComparer.Instance);   // *task-operator*

    /// <summary>A primitive node: (cost task position). A class, so nodes compare by identity as the Lisp lists do.</summary>
    sealed class PrimitiveNode(object cost, object action, int position)
    {
        public object Cost { get; } = cost;
        public object Action { get; set; } = action;
        public int Position { get; } = position;
    }

    /// <summary>RECORD-REDUCTION (:68): every subtask of <paramref name="reduction"/> gets parent and label.</summary>
    public void RecordReduction(object task1, object reduction, Symbol label)
    {
        var all = new List<object>();
        ExtractSubtasks(reduction, all);
        foreach (var subtask in all) subtaskParents[subtask] = task1;
        foreach (var subtask in all) reductionLabels[subtask] = label;
    }

    /// <summary>EXTRACT-SUBTASKS (:80): every list headed by <c>:task</c>, depth first.</summary>
    static void ExtractSubtasks(object reduction, List<object> acc)
    {
        while (reduction is Cons c)
        {
            if (ReferenceEquals(c.Car, TaskKw)) { acc.Add(c); return; }
            ExtractSubtasks(c.Car, acc);
            reduction = c.Cdr;
        }
    }

    /// <summary>RECORD-OPERATOR (:89).</summary>
    public void RecordOperator(object task1, object action)
    {
        operatorTasks[action] = task1;
        taskOperator[task1] = action;
    }

    /// <summary>EXTRACT-TREE (:96) of a plan (the steps as stored, <c>!!inop</c> already stripped).</summary>
    public object ExtractTree(IReadOnlyList<PlanStep> plan)
    {
        var operatorNodes = new List<object>(plan.Count); // PLAN-OPERATOR-NODES
        for (int i = 0; i < plan.Count; i++) operatorNodes.Add(new PrimitiveNode(plan[i].Cost, plan[i].Action, i));
        var allNodes = PlanTreeNodes(operatorNodes);
        var children = CreateNodeChildrenTable(allNodes, operatorNodes);
        var roots = new List<object>();
        foreach (var root in children.Roots) roots.Add(ExtractSubtree(root, children.Table));
        // STRIP-TREE-TAGS takes an empty forest, NIL, for a COMPLEX-NODE and fails setting its task (SBCL:
        // (setf (elt nil 0) ...)). That happens when no plan step descends from a nonprimitive task.
        if (roots.Count == 0)
            throw new ShopPlanningException("The index 0 is too large for a list of length 0. "
                + "(SBCL's STRIP-TREE-TAGS fails on an empty plan tree: no plan step comes from a nonprimitive task.)");
        foreach (var root in roots) StripTags(root);
        return Lisp.List([.. roots.Select(ToSExpr)]);
    }

    /// <summary>OPERATOR-TASK (:270).</summary>
    object OperatorTask(PrimitiveNode node) =>
        operatorTasks.TryGetValue(node.Action, out var task) ? task
            : throw new ShopPlanningException($"Unable to find the task for primitive tree node {SExprPrinter.Prin1(node.Action)}");

    /// <summary>PLAN-TREE-NODES (:232): the plan's primitive nodes plus all their ancestor tasks.</summary>
    List<object> PlanTreeNodes(List<object> baseNodes)
    {
        while (true)
        {
            // EXTEND-PLAN-TREE-NODES (:248): each node followed by its parent, then REMOVE-DUPLICATES :from-end t.
            var extended = new List<object>();
            var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach (var node in baseNodes)
            {
                var task = node is PrimitiveNode p ? OperatorTask(p) : node;
                if (seen.Add(node)) extended.Add(node);
                if (subtaskParents.TryGetValue(task, out var parent) && seen.Add(parent)) extended.Add(parent);
            }
            var baseSet = new HashSet<object>(baseNodes, ReferenceEqualityComparer.Instance);
            if (!extended.Any(n => !baseSet.Contains(n))) return baseNodes;
            baseNodes = extended;
        }
    }

    sealed record ChildrenTable(Dictionary<object, List<object>> Table, List<object> Roots);

    /// <summary>CREATE-NODE-CHILDREN-TABLE (:162) with ALL-ROOTS (:182).</summary>
    ChildrenTable CreateNodeChildrenTable(List<object> allNodes, List<object> primitiveNodes)
    {
        var table = new Dictionary<object, List<object>>(ReferenceEqualityComparer.Instance);
        foreach (var (task, parent) in subtaskParents)
        {
            var decoded = DecodeTask(task, primitiveNodes);
            if (decoded is null) continue; // NIL (SHOP3's !!inop) or :FAIL
            if (!table.TryGetValue(parent, out var list)) table[parent] = list = [];
            list.Add(decoded);
        }
        var roots = allNodes.Where(n => n is not PrimitiveNode && !subtaskParents.ContainsKey(n)).ToList();
        return new ChildrenTable(table, roots);
    }

    /// <summary>
    /// DECODE-TASK (:194): null for SHOP3's own <c>!!inop</c> and for a primitive task with no step in this plan
    /// (the Lisp :FAIL), the step's node for one that has, else the task itself.
    /// </summary>
    object? DecodeTask(object task, List<object> primitiveNodes)
    {
        var name = TaskName(task);
        if (ReferenceEquals(name, Symbol.ShopInop)) return null;
        if (name is Symbol { IsPrimitive: true })
        {
            if (!taskOperator.TryGetValue(task, out var action)) return null;
            return primitiveNodes.FirstOrDefault(n => ReferenceEquals(((PrimitiveNode)n).Action, action));
        }
        return task;
    }

    /// <summary>TASK-NAME (tree-accessors.lisp:132).</summary>
    static object TaskName(object task)
    {
        while (true)
        {
            var first = task is Cons c ? c.Car : Symbol.Nil;
            if (ReferenceEquals(first, TaskKw)) { task = ((Cons)task).Cdr; continue; }
            if (ReferenceEquals(first, Immediate)) return ((Cons)task).Cdr is Cons d ? d.Car : Symbol.Nil;
            return first;
        }
    }

    /// <summary>A complex node under construction: (task label children).</summary>
    sealed class ComplexNode(object task, Symbol? label, List<object> children)
    {
        public object Task { get; set; } = task;
        public Symbol? Label { get; } = label;
        public List<object> Children { get; } = children;
    }

    /// <summary>EXTRACT-SUBTREE (:143).</summary>
    object ExtractSubtree(object root, Dictionary<object, List<object>> table)
    {
        var children = root is PrimitiveNode ? null : table.GetValueOrDefault(root);
        if (children is { Count: > 0 })
        {
            // LOOKUP-REDUCTION-LABEL (:136) of the FIRST child.
            var labelKey = children[0] is PrimitiveNode p ? OperatorTask(p) : children[0];
            if (!reductionLabels.TryGetValue(labelKey, out var label))
                throw new ShopPlanningException($"Didn't record a reduction label for a child of {SExprPrinter.Prin1(root)}");
            return new ComplexNode(root, label, [.. children.Select(c => ExtractSubtree(c, table))]);
        }
        return root is PrimitiveNode ? root : new ComplexNode(root, null, []);
    }

    /// <summary>STRIP-TREE-TAGS (:110): drops the leading <c>:task</c> (and <c>:immediate</c>) of every node's task.</summary>
    static void StripTags(object node)
    {
        switch (node)
        {
            case PrimitiveNode p:
                p.Action = StripTags1(p.Action);
                break;
            case ComplexNode c:
                c.Task = StripTags1(c.Task);
                foreach (var child in c.Children) StripTags(child);
                break;
        }
    }

    static object StripTags1(object sexp)
    {
        if (sexp is Cons { Car: var first, Cdr: var rest } && ReferenceEquals(first, TaskKw))
            return rest is Cons { Car: var second, Cdr: var rest2 } && ReferenceEquals(second, Immediate) ? rest2 : rest;
        return sexp;
    }

    static object ToSExpr(object node) => node switch
    {
        PrimitiveNode p => Lisp.List(p.Cost, p.Action, (long)p.Position),
        ComplexNode c => Lisp.List(c.Task, (object?)c.Label ?? Symbol.Nil, Lisp.List([.. c.Children.Select(ToSExpr)])),
        _ => throw new InvalidOperationException("not a tree node"),
    };
}
