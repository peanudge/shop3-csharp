using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which ground actions could help reach the goal from this state? Builds a small <see cref="Grounding"/> backward
/// from the goal (design spec 2026-12-11 §5.5, ADR-027): each subgoal atom is matched against the actions' add
/// effects, and each achiever's precondition is bound against the start state. A dynamic precondition atom the start
/// state cannot bind is left as a further subgoal; a static one must hold. The result only feeds
/// <see cref="RelaxedPlanHeuristic"/>, which orders the search and never prunes it, so the projection need not be
/// complete: an atom with no achiever in it gets a "leaf" action that adds it with no precondition.
/// </summary>
internal static class GoalProjection
{
    static readonly Symbol Leaf = Symbol.Intern("LEAF"), Forall = Symbol.Intern("FORALL"),
        Protection = Symbol.Keyword("PROTECTION");

    const int LeafOrder = 999;

    /// <summary>One action conjunction, its positive literals in join order with their dynamic flags.</summary>
    sealed record Conjunction(object[] Literals, bool[] Dynamic, object[] DynamicPositives);

    /// <summary>An action with what the projection reads of it: its plain add atoms and its compiled conjunctions.</summary>
    sealed record Achiever(Grounder.LiftedOperator Op, Cons[] Adds, Conjunction[] Conjunctions);

    /// <summary>
    /// The goal projection of <paramref name="goal"/> from <paramref name="start"/>, which is only read. Throws
    /// <see cref="ClassicalSolverException"/> when the goal cannot be compiled or the projection has more than
    /// <see cref="ClassicalLimits.MaxProjectionActions"/> actions. <paramref name="checkLimits"/> is called once per
    /// subgoal.
    /// </summary>
    public static Grounding Build(IReadOnlyList<Grounder.LiftedOperator> actions, StaticAnalysis statics,
        TheoremProver prover, MixedState start, object goal, ClassicalLimits limits, Action checkLimits) =>
        new Builder(actions, statics, prover, start, limits, checkLimits).Run(goal);

    sealed class Builder
    {
        readonly Achiever[] achievers;
        readonly StaticAnalysis statics;
        readonly TheoremProver prover;
        readonly MixedState start;
        readonly ClassicalLimits limits;
        readonly Action checkLimits;

        readonly AtomTable atoms = new();
        readonly List<GroundAction> result = [];
        readonly HashSet<object> seenHeads = new(LispEqualComparer.Instance);
        readonly HashSet<object> queued = new(LispEqualComparer.Instance);
        readonly Queue<object> queue = new();

        public Builder(IReadOnlyList<Grounder.LiftedOperator> actions, StaticAnalysis statics, TheoremProver prover,
            MixedState start, ClassicalLimits limits, Action checkLimits)
        {
            this.statics = statics;
            this.prover = prover;
            this.start = start;
            this.limits = limits;
            this.checkLimits = checkLimits;
            achievers = new Achiever[actions.Count];
            for (int i = 0; i < actions.Count; i++) achievers[i] = Compile(actions[i]);
        }

        Achiever Compile(Grounder.LiftedOperator op)
        {
            var adds = Lisp.Iterate(op.Add).Where(IsPlainAtom).Cast<Cons>().ToArray();
            var conjunctions = new Conjunction[op.Dnf.Count];
            for (int i = 0; i < conjunctions.Length; i++)
            {
                var literals = JoinOrder.Order(op.Dnf[i].Positive, statics).ToArray();
                var dynamic = literals.Select(IsDynamic).ToArray();
                var dynamicPositives = op.Dnf[i].Positive.Where(IsDynamic).ToArray();
                conjunctions[i] = new Conjunction(literals, dynamic, dynamicPositives);
            }
            return new Achiever(op, adds, conjunctions);
        }

        public Grounding Run(object goal)
        {
            if (!FormulaCompiler.TryToDnf(goal, statics, out var dnf, out var tooLarge))
                throw new ClassicalSolverException(tooLarge
                    ? $"the goal has more than {ClassicalLimits.MaxGoalConjunctions} alternatives (ClassicalLimits)"
                    : "the goal cannot be grounded: it uses eval, call, a dynamic axiom or another form classical search does not "
                      + "support, or a negative literal whose variables no earlier positive atom binds");
            foreach (var conjunction in dnf) Seed(conjunction, Bindings.Empty);

            while (queue.Count > 0)
            {
                checkLimits();
                var target = queue.Dequeue();
                foreach (var achiever in achievers) Achieve(achiever, target);
            }

            AddLeaves();

            var closure = new MixedState(start.Atoms());
            for (int id = 0; id < atoms.Count; id++)
            {
                var atom = atoms.Atom(id);
                if (!closure.Contains(atom)) closure.Add(atom);
            }
            return new Grounding(atoms, result, closure);
        }

        /// <summary>
        /// Starts subgoals from a goal conjunction's positive dynamic atoms (negative literals are ignored, as h_FF
        /// ignores them). Every ground goal atom gets an id, so <see cref="GoalTest"/> can name it; a false one is
        /// queued. A non-ground atom that no start fact satisfies is queued as a pattern; the start facts that do
        /// satisfy it get ids. A FORALL contributes its body once per satisfier of its static bounds.
        /// </summary>
        void Seed(LiftedConjunction conjunction, Bindings outer)
        {
            foreach (var literal in conjunction.Positive)
            {
                if (!IsDynamic(literal)) continue;
                var atom = Unifier.Substitute(literal, outer);
                if (Unifier.IsGround(atom))
                {
                    atoms.GetOrAdd(atom);
                    if (!start.Contains(atom)) Enqueue(atom);
                    continue;
                }
                var holding = prover.FindSatisfiers(atom, start, Bindings.Empty, justOne: false);
                if (holding.Count == 0) Enqueue(atom);
                foreach (var b in holding)
                {
                    var fact = Unifier.Substitute(atom, b);
                    if (Unifier.IsGround(fact)) atoms.GetOrAdd(fact);
                }
            }
            foreach (var forall in conjunction.Foralls)
                foreach (var m in Grounder.Satisfiers(prover, Unifier.Substitute(forall.Bounds, outer), start))
                    Seed(forall.Body, Compose(outer, m));
        }

        void Enqueue(object atom)
        {
            if (queued.Add(atom)) queue.Enqueue(atom);
        }

        /// <summary>The achievers of <paramref name="target"/> from one action: one per add atom it unifies with.</summary>
        void Achieve(Achiever achiever, object target)
        {
            var targetCons = (Cons)target;
            foreach (var add in achiever.Adds)
            {
                if (!ReferenceEquals(add.Car, targetCons.Car)) continue;
                var unifier = Unifier.Unify(add, target);
                if (unifier is null) continue;
                // Keep only the action's variables bound to values: a variable of a pattern target binds nothing.
                var b = Bindings.Empty;
                foreach (var (v, value) in unifier.Pairs)
                    if (Unifier.IsGround(value) && !b.TryLookup(v, out _)) b = b.Bind(v, value);
                foreach (var conjunction in achiever.Conjunctions)
                    Bind(achiever, conjunction, 0, b);
            }
        }

        /// <summary>
        /// Binds literal <paramref name="i"/> and onward from the start state. A dynamic literal that no start answer
        /// carries to a complete binding is skipped, to become a subgoal; a static literal must hold. True when some
        /// complete binding was reached.
        /// </summary>
        bool Bind(Achiever achiever, Conjunction conjunction, int i, Bindings b)
        {
            if (i == conjunction.Literals.Length)
            {
                Emit(achiever, conjunction, b);
                return true;
            }
            bool any = false;
            foreach (var answer in prover.FindSatisfiers(conjunction.Literals[i], start, b, justOne: false))
                if (Bind(achiever, conjunction, i + 1, Compose(b, answer))) any = true;
            if (!any && conjunction.Dynamic[i]) any = Bind(achiever, conjunction, i + 1, b);
            return any;
        }

        void Emit(Achiever achiever, Conjunction conjunction, Bindings b)
        {
            var head = Unifier.Substitute(achiever.Op.Head, b);
            if (!Unifier.IsGround(head) || seenHeads.Contains(head)) return;

            var pre = new object[conjunction.DynamicPositives.Length];
            for (int k = 0; k < pre.Length; k++)
            {
                pre[k] = Unifier.Substitute(conjunction.DynamicPositives[k], b);
                if (!Unifier.IsGround(pre[k])) return;
            }
            seenHeads.Add(head);

            var preIds = new SortedSet<int>();
            foreach (var atom in pre)
            {
                preIds.Add(atoms.GetOrAdd(atom));
                if (!start.Contains(atom)) Enqueue(atom);
            }
            var addIds = new SortedSet<int>();
            foreach (var add in achiever.Adds)
            {
                var atom = Unifier.Substitute(add, b);
                if (Unifier.IsGround(atom)) addIds.Add(atoms.GetOrAdd(atom));
            }
            Add(new GroundAction(head, achiever.Op.Order, [.. preIds], [], [], [.. addIds]));
        }

        /// <summary>A leaf action for every atom no projection action adds.</summary>
        void AddLeaves()
        {
            var achieved = new bool[atoms.Count];
            foreach (var a in result)
                foreach (var id in a.Add) achieved[id] = true;
            for (int id = 0; id < achieved.Length; id++)
                if (!achieved[id])
                    Add(new GroundAction(Lisp.List(Leaf, atoms.Atom(id)), LeafOrder, [], [], [], [id]));
        }

        void Add(GroundAction action)
        {
            result.Add(action);
            if (result.Count > limits.MaxProjectionActions)
                throw new ClassicalSolverException(
                    $"the goal projection has more than {limits.MaxProjectionActions} actions (ClassicalLimits)");
        }

        bool IsDynamic(object atom) => atom is Cons { Car: Symbol p } && !statics.IsStatic(p);
    }

    /// <summary>
    /// <paramref name="b"/> extended with an answer proved under it. The answers do not repeat <paramref name="b"/>
    /// (<see cref="TheoremProver.FindSatisfiers"/>); a variable an answer leaves unbound maps to itself and is skipped.
    /// </summary>
    static Bindings Compose(Bindings b, Bindings answer)
    {
        foreach (var (v, value) in answer.Pairs)
            if (!ReferenceEquals(v, value) && !b.TryLookup(v, out _)) b = b.Bind(v, value);
        return b;
    }

    static bool IsPlainAtom(object x) =>
        x is Cons { Car: Symbol { IsVariable: false } s } && !ReferenceEquals(s, Forall) && !ReferenceEquals(s, Protection)
        && !s.IsKeyword;
}
