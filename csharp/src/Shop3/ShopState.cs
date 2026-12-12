using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3;

/// <summary>
/// The result of <see cref="ShopState.TryApply(object)"/>: the action as applied, or why it could not be.
/// </summary>
/// <param name="Action">The applied action, its variables bound by the precondition; null on failure.</param>
/// <param name="Cost">The operator's cost for this action; null on failure.</param>
/// <param name="Failure">Why the action could not be applied (ADR-040); null on success.</param>
public sealed record ApplyResult(object? Action, object? Cost, ApplyFailure? Failure)
{
    /// <summary>True when the action was applied and the state changed.</summary>
    public bool Succeeded => Failure is null;
}

/// <summary>
/// A world state of one domain that an embedding program asks, changes and rolls back the way the planner does
/// (ADR-042): <see cref="Holds(object)"/> and <see cref="Satisfiers(object)"/> answer with the planner's theorem
/// prover (axioms, evaluation, the domain's functions), <see cref="TryApply(object)"/> applies an operator as the
/// planner does (APPLY-OPERATOR, protections included), <see cref="Tag"/> and <see cref="RetractTo"/> undo,
/// <see cref="FluentAtoms"/> copies what planning can change, and <see cref="ApplicableActions"/> lists what can be
/// applied. Create one with <see cref="Shop3Library.CreateState(Problem)"/> or
/// <see cref="Shop3Library.CreateState(string, IEnumerable{object})"/>. A task reducer gets one over the planner's own
/// state as <see cref="TaskReductionContext.View"/> (ADR-043).
/// <para>
/// Atoms, queries and actions are s-expressions, as <see cref="SExprReader"/> reads them or the builder
/// <see cref="Building.Dsl"/> makes them; the <see cref="string"/> overloads read the text first. A state is not safe
/// to use from several threads at once.
/// </para>
/// </summary>
public sealed class ShopState
{
    readonly MixedState state;
    readonly TheoremProver prover;
    ProtectionList protections;
    // (journal tag before the apply that changed the protections, protections before it), oldest first
    readonly List<(int Tag, ProtectionList Before)> protectionHistory = [];
    // The tags Tag() gave that are still valid, ascending without repeats (ADR-043): RetractTo accepts only these.
    readonly List<int> liveTags = [];
    // A view's lease (ADR-043); null for a state of its own, which is always usable.
    readonly StateViewLease? lease;
    FluentPredicates? fluents;
    Planning.ApplicableActions? applicable;

    internal ShopState(Domain domain, FunctionRegistry functions, IEnumerable<object> atoms)
    {
        Domain = domain;
        state = new MixedState(atoms.Select(Lisp.Canonicalize));
        prover = new TheoremProver(domain, new Evaluator(functions));
        protections = ProtectionList.Empty;
    }

    /// <summary>
    /// A view over the planner's own <paramref name="state"/> and <paramref name="prover"/> (ADR-043): no copy, so it
    /// answers in the planner's atom order. Usable only while <paramref name="lease"/> is active.
    /// </summary>
    internal ShopState(Domain domain, TheoremProver prover, MixedState state, ProtectionList protections, StateViewLease lease)
    {
        Domain = domain;
        this.state = state;
        this.prover = prover;
        this.protections = protections;
        this.lease = lease;
    }

    /// <summary>The domain whose operators, axioms and functions this state uses.</summary>
    public Domain Domain { get; }

    /// <summary>The state itself, for <c>Shop3.Hybrid</c>'s classical search (ADR-043). Throws on a closed view.</summary>
    internal MixedState MixedState
    {
        get
        {
            EnsureUsable();
            return state;
        }
    }

    /// <summary>The prover this state answers with, for <c>Shop3.Hybrid</c>'s classical search (ADR-043). Throws on a closed view.</summary>
    internal TheoremProver Prover
    {
        get
        {
            EnsureUsable();
            return prover;
        }
    }

    /// <summary>Throws when this is a view used outside the reducer callback it was given in (ADR-043).</summary>
    internal void EnsureUsable()
    {
        if (lease is { Active: false })
            throw new InvalidOperationException(
                "This ShopState is a view of the planner's state during a task reduction (TaskReductionContext.View); " +
                "it can be used only while the reducer's code runs for that task, not after it returned or yielded.");
    }

    /// <summary>True when <paramref name="query"/>, a goal as in a precondition, has at least one satisfier.</summary>
    public bool Holds(object query)
    {
        EnsureUsable();
        return prover.FindSatisfiers(Lisp.Canonicalize(query), state, Bindings.Empty, justOne: true).Count > 0;
    }

    /// <inheritdoc cref="Holds(object)"/>
    public bool Holds(string query) => Holds(SExprReader.ReadOne(query));

    /// <summary>
    /// Every way <paramref name="query"/> holds, in the order the prover finds them: for each, the value of each
    /// variable of the query. A ground query that holds has one empty answer; one that does not has none.
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<Symbol, object>> Satisfiers(object query)
    {
        EnsureUsable();
        var goal = Lisp.Canonicalize(query);
        var variables = Unifier.Variables(goal);
        return [.. prover.FindSatisfiers(goal, state, Bindings.Empty, justOne: false)
            .Select(b => (IReadOnlyDictionary<Symbol, object>)variables.ToDictionary(v => v, v => Unifier.Substitute(v, b)))];
    }

    /// <inheritdoc cref="Satisfiers(object)"/>
    public IReadOnlyList<IReadOnlyDictionary<Symbol, object>> Satisfiers(string query) => Satisfiers(SExprReader.ReadOne(query));

    /// <summary>
    /// Applies <paramref name="action"/>, a task of one of the domain's operators such as <c>(!move r1 a b)</c>, as the
    /// planner does: it unifies with the operator's head, the precondition must hold (its first satisfier binds the
    /// remaining variables), then the deletions and additions change the state and no protection may be broken. On
    /// failure the state is unchanged and <see cref="ApplyResult.Failure"/> says why (ADR-040).
    /// </summary>
    /// <exception cref="ArgumentException">The action is not a list headed by one of the domain's operators.</exception>
    /// <exception cref="ShopPlanningException">The action's arity differs from the operator's, or the operator is
    /// ill-formed for this state (a non-ground addition, a protection added while false).</exception>
    public ApplyResult TryApply(object action)
    {
        EnsureUsable();
        var task = Lisp.Canonicalize(action);
        if (task is not Cons { Car: Symbol name } || !Domain.Operators.TryGetValue(name, out var op))
            throw new ArgumentException($"{SExprPrinter.Prin1(task)} is not a task of an operator of {Domain.Name}", nameof(action));
        int tag = state.Tag();
        var applied = OperatorApplication.TryApply(prover, state, task, op, null, protections, out var failure);
        if (applied is null) return new ApplyResult(null, null, failure);
        if (!ReferenceEquals(applied.Protections, protections))
        {
            protectionHistory.Add((tag, protections));
            protections = applied.Protections;
        }
        return new ApplyResult(applied.Action, applied.Cost, null);
    }

    /// <inheritdoc cref="TryApply(object)"/>
    public ApplyResult TryApply(string action) => TryApply(SExprReader.ReadOne(action));

    /// <summary>A point to come back to with <see cref="RetractTo"/>: the state and its protections as they are now.</summary>
    public int Tag()
    {
        EnsureUsable();
        int tag = state.Tag();
        if (liveTags.Count == 0 || liveTags[^1] < tag) liveTags.Add(tag);
        return tag;
    }

    /// <summary>
    /// Undoes every change made after <paramref name="tag"/> was taken, protections included. Tags taken after it are
    /// no longer valid; <paramref name="tag"/> itself stays valid.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="tag"/> is not one <see cref="Tag"/> of this state gave, or it
    /// is stale: a retract went back before it (ADR-043).</exception>
    public void RetractTo(int tag)
    {
        EnsureUsable();
        int at = liveTags.BinarySearch(tag);
        if (at < 0 || tag > state.Tag())
            throw new ArgumentException(
                $"Tag {tag} is stale or was not given by this state's Tag(): a RetractTo went back before it.", nameof(tag));
        liveTags.RemoveRange(at + 1, liveTags.Count - at - 1);
        state.RetractTo(tag);
        while (protectionHistory.Count > 0 && protectionHistory[^1].Tag >= tag)
        {
            protections = protectionHistory[^1].Before;
            protectionHistory.RemoveAt(protectionHistory.Count - 1);
        }
    }

    /// <summary>True when <paramref name="atom"/>, a ground atom, is in the state (no axioms, no evaluation).</summary>
    public bool Contains(object atom)
    {
        EnsureUsable();
        return state.Contains(Lisp.Canonicalize(atom));
    }

    /// <summary>A copy of every atom, in the planner's state-atoms order. Unaffected by later changes.</summary>
    public IReadOnlyList<object> Atoms()
    {
        EnsureUsable();
        return state.Atoms();
    }

    /// <summary>
    /// A copy of the atoms planning can change: those of a predicate some operator deletes or adds (ADR-041). Cheaper
    /// than <see cref="Atoms"/> to keep after every step; the rest are <see cref="StaticAtoms"/>, which stay as the
    /// state was created. Unaffected by later changes.
    /// </summary>
    public IReadOnlyList<object> FluentAtoms()
    {
        EnsureUsable();
        return state.FluentAtoms(fluents ??= FluentPredicates.Of(Domain));
    }

    /// <summary>A copy of the atoms no operator can change (ADR-041). With <see cref="FluentAtoms"/>, every atom.</summary>
    public IReadOnlyList<object> StaticAtoms()
    {
        EnsureUsable();
        return state.StaticAtoms(fluents ??= FluentPredicates.Of(Domain));
    }

    /// <summary>
    /// The ground actions whose precondition holds now (ADR-039): for each operator in the order the domain defines
    /// them, its heads in the order the prover finds the satisfiers, without duplicates. Internal operators
    /// (<c>!!</c>) are left out. Each can still fail in <see cref="TryApply(object)"/> by breaking a protection.
    /// </summary>
    public IReadOnlyList<object> ApplicableActions()
    {
        EnsureUsable();
        return [.. (applicable ??= new Planning.ApplicableActions(Domain)).In(prover, state).Select(a => a.Head)];
    }
}

/// <summary>
/// When a <see cref="ShopState"/> view of the planner's state may be used (ADR-043): the planner activates it only
/// while the reducer's code runs for the task, and never again once the reduction is done.
/// </summary>
internal sealed class StateViewLease
{
    public bool Active { get; set; }
}
