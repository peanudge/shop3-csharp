using System.Runtime.CompilerServices;
using Shop3.Evaluation;
using Shop3.Model;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Proving;

/// <summary>
/// Port of the SHOP3 theorem prover core (shop3/theorem-prover/theorem-prover.lisp): atoms against the state,
/// axioms with branch cuts, and the connectives AND, OR, NOT, IMPLY. As in the Lisp, no binding environment is
/// threaded through the search: the remaining goals and the list of query-variable values are substituted with
/// each new unifier, and every unification is against EMPTY bindings. Answer order reproduces the Lisp
/// <c>shop-union</c> call sites exactly. Not thread-safe (the cut-handler stack is per instance).
/// </summary>
public sealed class TheoremProver(Domain domain, Evaluator evaluator)
{
    static readonly Symbol And = Symbol.Intern("AND"), Or = Symbol.Intern("OR"), Not = Symbol.Intern("NOT"),
        Imply = Symbol.Intern("IMPLY"), Cut = Symbol.Intern("%CUT%"), Forall = Symbol.Intern("FORALL"),
        First = Symbol.Keyword("FIRST"), SortBy = Symbol.Keyword("SORT-BY"), Random = Symbol.Keyword("RANDOM");

    /// <summary>Logical keywords that Task 10 implements; dispatch lands here until then.</summary>
    static readonly HashSet<Symbol> NotYetImplemented =
    [
        Symbol.Intern("EVAL"), Symbol.Intern("CALL"), Symbol.Intern("ASSIGN*"), Symbol.Intern("ASSIGN"),
        Forall, Symbol.Intern("SHOP-FORALL"), Symbol.Intern("EXISTS"), Symbol.Intern("SETOF"),
        Symbol.Intern("BAGOF"), Symbol.Keyword("EXTERNAL"), Symbol.Intern("ENFORCE"),
    ];

    static readonly List<object> NoAnswers = [];

    // Dynamically active cut-commit handlers (handler-bind in do-conjunct-from-axiom), innermost last.
    readonly List<StrongBox<bool>> cutHandlers = [];

    public Domain Domain { get; } = domain;

    public Evaluator Evaluator { get; } = evaluator;

    /// <summary>Number of REAL-SEEK-SATISFIERS calls (the Lisp *inferences*). Diagnostic only.</summary>
    public int Inferences { get; private set; }

    /// <summary>
    /// FIND-SATISFIERS. <paramref name="goal"/> is substituted with <paramref name="initial"/> first (what the Lisp
    /// callers do before calling); each answer binds every variable of the substituted goal, in order of first
    /// occurrence (unbound ones to themselves). The answers do not repeat <paramref name="initial"/>: callers
    /// compose it themselves, as task-reductions.lisp does with COMPOSE-SUBSTITUTIONS.
    /// </summary>
    public IReadOnlyList<Bindings> FindSatisfiers(object goal, MixedState state, Bindings initial, bool justOne) =>
        FindSatisfiersCore(initial.IsEmpty ? goal : Unifier.Substitute(goal, initial), state, justOne);

    // theorem-prover.lisp:139-211
    List<Bindings> FindSatisfiersCore(object goals, MixedState state, bool justOne)
    {
        var head = Car(goals);
        if (ReferenceEquals(head, First) || ReferenceEquals(head, SortBy) || ReferenceEquals(head, Random))
            throw new NotImplementedException($"{SExprPrinter.Print(head)} goals are not implemented yet (Task 10): {SExprPrinter.Prin1(goals)}");
        var variables = ExtractVariables(goals);
        var answers = Seek(goals, state, ListOf(variables), justOne);
        var result = new List<Bindings>(answers.Count);
        foreach (var values in answers)
            result.Add(MakeBindingList(variables, values));
        return result;
    }

    // SEEK-SATISFIERS macro (:69-91)
    List<object> Seek(object goals, MixedState state, object varVals, bool just1) =>
        Lisp.IsNil(goals) ? [varVals] : RealSeek(goals, state, varVals, just1);

    // REAL-SEEK-SATISFIERS (:234-264)
    List<object> RealSeek(object goals, MixedState state, object varVals, bool just1)
    {
        Inferences++;
        object goal1 = goals, remaining = Symbol.Nil;
        if (IsListP(Car(goals)))
        {
            goal1 = Car(goals);
            remaining = Cdr(goals);
            if (IsListP(Car(goal1)))
                goal1 = Lisp.Length(goal1) == 1 ? Car(goal1) : new Cons(And, goal1);
        }
        return Dispatch(goal1, remaining, state, varVals, just1);
    }

    // REAL-SEEK-SATISFIERS-FOR methods (:358-470)
    List<object> Dispatch(object goal, object other, MixedState state, object varVals, bool just1)
    {
        if (Car(goal) is Symbol s)
        {
            if (ReferenceEquals(s, Not))
            {
                if (Lisp.Length(goal) != 2) // :before method, :372-375
                    throw new IncorrectArityException(Not, 1, goal);
                return SatisfiersForNot(Cdr(goal), other, state, varVals, just1);
            }
            if (ReferenceEquals(s, And)) return SatisfiersForAnd(Cdr(goal), other, state, varVals, just1);
            if (ReferenceEquals(s, Or)) return SatisfiersForOr(Cdr(goal), other, state, varVals, just1);
            if (ReferenceEquals(s, Imply)) return SatisfiersForImply(Cdr(goal), other, state, varVals, just1);
            if (ReferenceEquals(s, Cut)) return SatisfiersForCut(other, state, varVals, just1);
            if (NotYetImplemented.Contains(s))
                throw new NotImplementedException($"Logical connective {SExprPrinter.Print(s)} is not implemented yet (Task 10): {SExprPrinter.Prin1(goal)}");
        }
        return DoConjunct(goal, other, state, varVals, just1);
    }

    // INCORPORATE-UNIFIERS (:475-501), non-dependency branch
    List<object> IncorporateUnifiers(List<Bindings> unifiers, object remaining, bool justOne, MixedState state, object varVals)
    {
        var answers = NoAnswers;
        foreach (var unifier in unifiers)
        {
            var newAnswers = Seek(Unifier.Substitute(remaining, unifier), state, Unifier.Substitute(varVals, unifier), justOne);
            if (newAnswers.Count > 0)
            {
                if (justOne) return newAnswers;
                answers = ShopUnion.Union(newAnswers, answers, Lisp.Equal); // theorem-prover.lisp:500
            }
        }
        return answers;
    }

    // STANDARD-SATISFIERS-FOR-NOT (:505-530)
    List<object> SatisfiersForNot(object arguments, object other, MixedState state, object varVals, bool just1)
    {
        if (Seek(arguments, state, Symbol.Nil, true).Count > 0) return NoAnswers;
        return Seek(other, state, varVals, just1);
    }

    // STANDARD-SATISFIERS-FOR-IMPLY (:628-639)
    List<object> SatisfiersForImply(object arguments, object other, MixedState state, object varVals, bool just1)
    {
        if (Lisp.Length(arguments) != 2)
            throw new TheoremProverException($"Ill-formed IMPLY expression: {SExprPrinter.Prin1(new Cons(Imply, arguments))}");
        var conditionA = Car(arguments);
        var conditionB = Car(Cdr(arguments));
        if (!Unifier.IsGround(conditionA))
            throw new NonGroundException(FindVariable(conditionA)!, conditionA);
        var answers = FindSatisfiersCore(Lisp.List(Or, Lisp.List(Not, conditionA), conditionB), state, false);
        return answers.Count > 0 ? IncorporateUnifiers(answers, other, just1, state, varVals) : NoAnswers;
    }

    // STANDARD-SATISFIERS-FOR-OR (:641-675), non-dependency branch
    List<object> SatisfiersForOr(object arguments, object other, MixedState state, object varVals, bool just1)
    {
        var answers = NoAnswers;
        foreach (var arg in Lisp.Iterate(arguments))
        {
            var mgu1 = FindSatisfiersCore(arg, state, false);
            foreach (var tempmgu in mgu1)
            {
                var newAnswers = Seek(Unifier.Substitute(other, tempmgu), state, Unifier.Substitute(varVals, tempmgu), just1);
                if (newAnswers.Count > 0)
                {
                    if (just1) return newAnswers;
                    // theorem-prover.lisp:674 (answer-set-union new-answers answers ...) -> :951 shop-union
                    answers = ShopUnion.Union(newAnswers, answers, Lisp.Equal);
                }
            }
        }
        return answers;
    }

    // STANDARD-SATISFIERS-FOR-AND (:802-807)
    List<object> SatisfiersForAnd(object arguments, object other, MixedState state, object varVals, bool just1) =>
        IncorporateUnifiers(FindSatisfiersCore(arguments, state, false), other, just1, state, varVals);

    // %CUT% (:455-467): signal CUT-COMMIT; the innermost dynamically active handler marks its axiom committed and
    // continues. With no handler the signal returns NIL, so RESTART-CASE returns NIL: no answers.
    List<object> SatisfiersForCut(object other, MixedState state, object varVals, bool just1)
    {
        if (cutHandlers.Count == 0) return NoAnswers;
        cutHandlers[^1].Value = true;
        return Seek(other, state, varVals, just1);
    }

    // DO-CONJUNCT (:833-867)
    List<object> DoConjunct(object goal1, object remaining, MixedState state, object varVals, bool just1)
    {
        var (answers, foundMatch) = DoConjunctFromAtoms(goal1, remaining, state, varVals, just1);
        if (answers.Count > 0 && just1) return answers;
        var (axiomAnswers, axiomFoundMatch) = DoConjunctFromAxioms(goal1, remaining, state, varVals, just1);
        if (axiomAnswers.Count > 0 && just1) return axiomAnswers;
        return foundMatch || axiomFoundMatch
            ? ShopUnion.Union(answers, axiomAnswers, Lisp.Equal) // theorem-prover.lisp:863 (answer-set-union answers axiom-answers ...) -> :951
            : NoAnswers;
    }

    // DO-CONJUNCT-FROM-ATOMS (:873-905)
    (List<object>, bool) DoConjunctFromAtoms(object goal1, object remaining, MixedState state, object varVals, bool just1)
    {
        var answers = NoAnswers;
        bool foundMatch = false;
        foreach (var r in state.Candidates(goal1))
        {
            var mgu1 = Unifier.Unify(goal1, r, Bindings.Empty);
            if (mgu1 is null) continue;
            foundMatch = true;
            var newAnswers = Seek(Unifier.Substitute(remaining, mgu1), state, Unifier.Substitute(varVals, mgu1), just1);
            if (newAnswers.Count > 0)
            {
                if (just1) return (newAnswers, foundMatch);
                // theorem-prover.lisp:901 (answer-set-union new-answers answers ...) -> :951
                answers = ShopUnion.Union(newAnswers, answers, Lisp.Equal);
            }
        }
        return (answers, foundMatch);
    }

    // DO-CONJUNCT-FROM-AXIOMS (:911-930)
    (List<object>, bool) DoConjunctFromAxioms(object goal1, object remaining, MixedState state, object varVals, bool just1)
    {
        var answers = NoAnswers;
        bool foundMatch = false;
        if (Car(goal1) is not Symbol predicate) return (answers, foundMatch);
        foreach (var axiom in Domain.AxiomsFor(predicate))
        {
            var (axiomAnswers, axiomFoundMatch) = DoConjunctFromAxiom(axiom, goal1, remaining, state, varVals, just1);
            if (just1 && axiomAnswers.Count > 0) return (axiomAnswers, axiomFoundMatch);
            foundMatch = foundMatch || axiomFoundMatch;
            // theorem-prover.lisp:923 (answer-set-union axiom-answers answers ...) -> :951
            answers = ShopUnion.Union(axiomAnswers, answers, Lisp.Equal);
        }
        return (answers, foundMatch);
    }

    // DO-CONJUNCT-FROM-AXIOM (:958-1020)
    (List<object>, bool) DoConjunctFromAxiom(AxiomDef axiom, object goal1, object remaining, MixedState state, object varVals, bool just1)
    {
        // STANDARDIZE the whole axiom, so head and every branch share one fresh-variable map.
        var parts = new List<object>(axiom.Branches.Count + 1) { axiom.Head };
        parts.AddRange(axiom.Branches.Select(b => b.Body));
        var standardized = Lisp.Iterate(Unifier.Standardize(Lisp.List([.. parts]))).ToList();

        var mgu1 = Unifier.Unify(goal1, standardized[0], Bindings.Empty);
        if (mgu1 is null) return (NoAnswers, false);
        var committed = new StrongBox<bool>(false);
        for (int i = 1; i < standardized.Count; i++)
        {
            var axBranch = standardized[i];
            bool newJust1 = just1;
            if (ReferenceEquals(Car(axBranch), First))
            {
                newJust1 = true;
                axBranch = Cdr(axBranch);
            }
            // (append (list ax-branch) '((%cut%)) remaining)
            var goals = Unifier.Substitute(new Cons(axBranch, new Cons(Lisp.List(Cut), remaining)), mgu1);
            List<object> newAnswers;
            cutHandlers.Add(committed);
            try
            {
                newAnswers = Seek(goals, state, Unifier.Substitute(varVals, mgu1), newJust1);
            }
            finally
            {
                cutHandlers.RemoveAt(cutHandlers.Count - 1);
            }
            if (newAnswers.Count > 0) return (newAnswers, true);
            if (committed.Value) break; // don't look at any more axiom tails
        }
        // The Lisp falls through to a bare NIL here, so FOUND-MATCH is reported false on failure.
        return (NoAnswers, false);
    }

    // EXTRACT-VARIABLES (:214-221): first-occurrence order via shop-union; a cons headed by FORALL contributes nothing.
    static List<Symbol> ExtractVariables(object expr)
    {
        if (expr is Symbol { IsVariable: true } v) return [v];
        if (expr is Cons c && !ReferenceEquals(c.Car, Forall))
            return ShopUnion.Union(ExtractVariables(c.Car), ExtractVariables(c.Cdr), ReferenceEquals); // theorem-prover.lisp:220
        return [];
    }

    // MAKE-BINDING-LIST (unify.lisp:179): pairs in variable order.
    static Bindings MakeBindingList(List<Symbol> variables, object values)
    {
        var vals = Lisp.Iterate(values).ToList();
        int n = Math.Min(variables.Count, vals.Count);
        var b = Bindings.Empty;
        for (int i = n - 1; i >= 0; i--) b = b.Bind(variables[i], vals[i]); // Pairs enumerate newest first
        return b;
    }

    // FIND-VARIABLE (:624-626): first variable in a preorder, car-before-cdr walk.
    static Symbol? FindVariable(object tree) => tree switch
    {
        Symbol { IsVariable: true } s => s,
        Cons c => FindVariable(c.Car) ?? FindVariable(c.Cdr),
        _ => null,
    };

    static object ListOf(List<Symbol> items) => Lisp.List([.. items]);

    static bool IsListP(object x) => x is Cons || Lisp.IsNil(x);

    static object Car(object x) => x is Cons c ? c.Car
        : Lisp.IsNil(x) ? Symbol.Nil
        : throw new TheoremProverException($"Ill-formed goal: {SExprPrinter.Prin1(x)} is not a list");

    static object Cdr(object x) => x is Cons c ? c.Cdr
        : Lisp.IsNil(x) ? Symbol.Nil
        : throw new TheoremProverException($"Ill-formed goal: {SExprPrinter.Prin1(x)} is not a list");
}

/// <summary>Base of the theorem prover's errors (the Lisp THEOREM-PROVER-CONDITION errors).</summary>
public class TheoremProverException(string message) : Exception(message);

/// <summary>NON-GROUND-ERROR (decls.lisp:224): a variable where a ground expression is required.</summary>
public sealed class NonGroundException(Symbol variable, object expression)
    : TheoremProverException($"Variable {SExprPrinter.Print(variable)} is not ground in {SExprPrinter.Print(expression)}, but must be.")
{
    public Symbol Variable { get; } = variable;
    public object Expression { get; } = expression;
}

/// <summary>INCORRECT-ARITY-ERROR (decls.lisp:238).</summary>
public sealed class IncorrectArityException(Symbol op, int correctArity, object expression)
    : TheoremProverException($"Operator {SExprPrinter.Print(op)} takes {correctArity} arguments. Used incorrectly in {SExprPrinter.Print(expression)}.")
{
    public Symbol Op { get; } = op;
    public int CorrectArity { get; } = correctArity;
    public object Expression { get; } = expression;
}
