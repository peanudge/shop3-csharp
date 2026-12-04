using System.Runtime.CompilerServices;
using Shop3.Evaluation;
using Shop3.Model;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Proving;

/// <summary>
/// Port of the SHOP3 theorem prover (shop3/theorem-prover/theorem-prover.lisp): atoms against the state, axioms
/// with branch cuts, the connectives AND, OR, NOT, IMPLY, FORALL, EXISTS, SETOF, BAGOF, ASSIGN,
/// ASSIGN*, CALL, EVAL, ENFORCE, :EXTERNAL, and the query prefixes :FIRST, :SORT-BY, :RANDOM. As in the Lisp, no binding environment is
/// threaded through the search: the remaining goals and the list of query-variable values are substituted with
/// each new unifier, and every unification is against EMPTY bindings. Answer order reproduces the Lisp
/// <c>shop-union</c> call sites exactly. Not thread-safe (the cut-handler stack is per instance).
/// </summary>
internal sealed class TheoremProver(Domain domain, Evaluator evaluator)
{
    static readonly Symbol And = Symbol.Intern("AND"), Or = Symbol.Intern("OR"), Not = Symbol.Intern("NOT"),
        Imply = Symbol.Intern("IMPLY"), Cut = Symbol.Intern("%CUT%"), Forall = Symbol.Intern("FORALL"),
        Exists = Symbol.Intern("EXISTS"), Setof = Symbol.Intern("SETOF"),
        Bagof = Symbol.Intern("BAGOF"), Assign = Symbol.Intern("ASSIGN"), AssignStar = Symbol.Intern("ASSIGN*"),
        Call = Symbol.Intern("CALL"), EvalOp = Symbol.Intern("EVAL"), Enforce = Symbol.Intern("ENFORCE"),
        External = Symbol.Keyword("EXTERNAL"), LessThan = Symbol.Intern("<"),
        First = Symbol.Keyword("FIRST"), SortBy = Symbol.Keyword("SORT-BY"), Random = Symbol.Keyword("RANDOM");

    /// <summary>Seed of <see cref="RandomSource"/> for a prover used without a planner (the planner supplies PlanOptions.RandomSeed).</summary>
    public const int DefaultRandomSeed = 0;

    // Shared failure result: an empty array, so no caller can add to it.
    static readonly IReadOnlyList<object> NoAnswers = Array.Empty<object>();

    // Dynamically active cut-commit handlers (handler-bind in do-conjunct-from-axiom), innermost last.
    readonly List<StrongBox<bool>> cutHandlers = [];

    public Domain Domain { get; } = domain;

    public Evaluator Evaluator { get; } = evaluator;

    /// <summary>Number of REAL-SEEK-SATISFIERS calls (the Lisp *inferences*). Diagnostic only.</summary>
    public int Inferences { get; private set; }

    /// <summary>Generator for <c>:random</c> queries (the Lisp <c>*random-state*</c>).</summary>
    public Random RandomSource { get; set; } = new(DefaultRandomSeed);

    /// <summary>
    /// Called every <see cref="CheckInterval"/> inferences, so a caller can stop one long proof (time limit,
    /// cancellation) by throwing. Null: never called. Not part of the Lisp; it does not change any answer.
    /// </summary>
    public Action? Check { get; set; }

    /// <summary>How many inferences between calls of <see cref="Check"/>. Must be positive.</summary>
    public int CheckInterval
    {
        get => checkInterval;
        set => checkInterval = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(CheckInterval), value, "must be positive");
    }

    int checkInterval = 256;

    static readonly Symbol[] Unexplained = [Symbol.Intern("SORT-BY"), Not, EvalOp, Call, Assign, Imply, Forall];

    /// <summary>
    /// EXPLAIN-SATISFIER (theorem-prover.lisp:1047) for <c>:explanation t</c>: the part of a (substituted) goal that
    /// holds in <paramref name="state"/>. Atoms explain themselves; AND keeps its members' non-NIL explanations if the
    /// whole conjunction holds (else NIL); OR explains its first satisfiable disjunct; a list of goals is an implicit
    /// AND; <c>:external</c> is transparent (no attribution sources are kept, so ADD-SOURCE adds nothing); NOT, EVAL,
    /// CALL, ASSIGN, IMPLY, FORALL and (non-keyword) SORT-BY explain as NIL. The proofs count as inferences.
    /// </summary>
    public object ExplainSatisfier(object goal, MixedState state)
    {
        var first = Car(goal);
        if (first is Symbol s && Array.IndexOf(Unexplained, s) >= 0) return Symbol.Nil;
        if (ReferenceEquals(first, External)) return ExplainSatisfier(Cdr(goal), state);
        if (ReferenceEquals(first, Or))
        {
            if (Lisp.IsNil(Cdr(goal))) return Symbol.Nil;
            var disjunct = Car(Cdr(goal));
            if (FindSatisfiersCore(disjunct, state, false).Count == 0)
                return ExplainSatisfier(new Cons(Or, Cdr(Cdr(goal))), state);
            return ExplainSatisfier(disjunct, state);
        }
        if (ReferenceEquals(first, And))
        {
            var parts = new List<object>();
            foreach (var g in Lisp.Iterate(Cdr(goal)))
            {
                var e = ExplainSatisfier(g, state);
                if (!Lisp.IsNil(e)) parts.Add(e);
            }
            if (FindSatisfiersCore(goal, state, false).Count == 0) return Symbol.Nil;
            return new Cons(And, Lisp.List([.. parts]));
        }
        if (Lisp.IsList(first)) return ExplainSatisfier(new Cons(And, goal), state); // implicit AND (also for NIL)
        return goal; // a logical atom
    }

    /// <summary>
    /// FIND-SATISFIERS. <paramref name="goal"/> is substituted with <paramref name="initial"/> first (what the Lisp
    /// callers do before calling); each answer binds every variable of the substituted goal, in order of first
    /// occurrence (unbound ones to themselves). The answers do not repeat <paramref name="initial"/>: callers
    /// compose it themselves, as task-reductions.lisp does with COMPOSE-SUBSTITUTIONS.
    /// </summary>
    public IReadOnlyList<Bindings> FindSatisfiers(object goal, MixedState state, Bindings initial, bool justOne) =>
        FindSatisfiersCore(initial.IsEmpty ? goal : Unifier.Substitute(goal, initial), state, justOne);

    // FIND-SATISFIERS (:139-211), including the :FIRST, :SORT-BY and :RANDOM query prefixes.
    List<Bindings> FindSatisfiersCore(object goals, MixedState state, bool justOne)
    {
        var head = Car(goals);
        bool sortBy = ReferenceEquals(head, SortBy);
        object sought =
            ReferenceEquals(head, First) ? Cdr(goals)
            : sortBy ? Nth(goals, Lisp.Length(goals) == 3 ? 2 : 3)
            : ReferenceEquals(head, Random) ? Nth(goals, 1)
            : goals;
        var variables = ExtractVariables(sought);
        var answers = Seek(sought, state, ListOf(variables), ReferenceEquals(head, First) || justOne);
        var satisfiers = new List<Bindings>(answers.Count);
        foreach (var values in answers)
            satisfiers.Add(MakeBindingList(variables, values));
        if (sortBy) return SortSatisfiers(goals, satisfiers);
        if (ReferenceEquals(head, Random))
            // (random n) is evaluated before the (> n 0) test; SBCL nonetheless returns NIL for no satisfiers
            // (oracle random-empty), so the empty case just returns the empty list.
            return satisfiers.Count > 0 ? [satisfiers[RandomSource.Next(satisfiers.Count)]] : satisfiers;
        return satisfiers;
    }

    // :SORT-BY (:176-183): (sort satisfiers pred :key (eval (apply-substitution key sat))), pred #'< by default or
    // the evaluated third element. SBCL's SORT on a list is a stable merge sort, so ties keep the answer order.
    // Each key is evaluated once up front (the Lisp evaluates it per comparison; keys are pure Lisp expressions).
    List<Bindings> SortSatisfiers(object goals, List<Bindings> satisfiers)
    {
        object keyExpr = Nth(goals, 1);
        object predicate = Lisp.Length(goals) == 3 ? LessThan : Evaluator.Eval(Nth(goals, 2));
        // SORT never calls :KEY (or the predicate) on a list of fewer than two elements.
        if (satisfiers.Count < 2) return satisfiers;
        var items = satisfiers.Select(sat => (Sat: sat, Key: Evaluator.Eval(Unifier.Substitute(keyExpr, sat)))).ToArray();
        bool Less((Bindings Sat, object Key) a, (Bindings Sat, object Key) b) =>
            !Lisp.IsNil(Evaluator.Funcall(predicate, a.Key, b.Key));
        StableMergeSort(items, Less);
        return [.. items.Select(i => i.Sat)];
    }

    // Stable merge sort with a strict "less" predicate: an element of the right run goes first only when it is
    // strictly less than the current left element, as in SBCL's STABLE-SORT-LIST merge.
    static void StableMergeSort<T>(T[] items, Func<T, T, bool> less)
    {
        if (items.Length < 2) return;
        var buffer = new T[items.Length];
        for (int width = 1; width < items.Length; width *= 2)
        {
            for (int lo = 0; lo < items.Length; lo += 2 * width)
            {
                int mid = Math.Min(lo + width, items.Length), hi = Math.Min(lo + 2 * width, items.Length);
                int i = lo, j = mid, k = lo;
                while (i < mid && j < hi) buffer[k++] = less(items[j], items[i]) ? items[j++] : items[i++];
                while (i < mid) buffer[k++] = items[i++];
                while (j < hi) buffer[k++] = items[j++];
            }
            Array.Copy(buffer, items, items.Length);
        }
    }

    // SEEK-SATISFIERS macro (:69-91)
    IReadOnlyList<object> Seek(object goals, MixedState state, object varVals, bool just1) =>
        Lisp.IsNil(goals) ? [varVals] : RealSeek(goals, state, varVals, just1);

    // REAL-SEEK-SATISFIERS (:234-264)
    IReadOnlyList<object> RealSeek(object goals, MixedState state, object varVals, bool just1)
    {
        Inferences++;
        if (Check is not null && Inferences % CheckInterval == 0) Check();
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
    IReadOnlyList<object> Dispatch(object goal, object other, MixedState state, object varVals, bool just1)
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
            if (ReferenceEquals(s, EvalOp)) return SatisfiersForEval(Cdr(goal), other, state, varVals, just1);
            if (ReferenceEquals(s, Call)) return SatisfiersForCall(Cdr(goal), other, state, varVals, just1);
            if (ReferenceEquals(s, AssignStar)) return SatisfiersForAssignStar(Cdr(goal), other, state, varVals, just1);
            if (ReferenceEquals(s, Assign)) return SatisfiersForAssign(Cdr(goal), other, state, varVals, just1);
            // SHOP-FORALL is deliberately absent: the Lisp connective is SHOP3.THEOREM-PROVER:SHOP-FORALL, which
            // SHOP-USER does not import, so a domain's SHOP-FORALL is an ordinary predicate in SBCL.
            if (ReferenceEquals(s, Forall)) return SatisfiersForForall(Cdr(goal), other, state, varVals, just1);
            if (ReferenceEquals(s, Exists)) return SatisfiersForExists(Cdr(goal), other, state, varVals, just1);
            if (ReferenceEquals(s, Setof)) return SetofBagofHelper(true, Cdr(goal), other, state, varVals, just1);
            if (ReferenceEquals(s, Bagof)) return SetofBagofHelper(false, Cdr(goal), other, state, varVals, just1);
            if (ReferenceEquals(s, External)) return SatisfiersForExternal(Cdr(goal), other, state, varVals, just1);
            if (ReferenceEquals(s, Enforce)) return SatisfiersForEnforce(Cdr(goal), other, state, varVals, just1);
        }
        return DoConjunct(goal, other, state, varVals, just1);
    }

    // INCORPORATE-UNIFIERS (:475-501), non-dependency branch
    IReadOnlyList<object> IncorporateUnifiers(List<Bindings> unifiers, object remaining, bool justOne, MixedState state, object varVals)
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
    IReadOnlyList<object> SatisfiersForNot(object arguments, object other, MixedState state, object varVals, bool just1)
    {
        if (Seek(arguments, state, Symbol.Nil, true).Count > 0) return NoAnswers;
        return Seek(other, state, varVals, just1);
    }

    // STANDARD-SATISFIERS-FOR-EVAL (:538-544)
    IReadOnlyList<object> SatisfiersForEval(object arguments, object other, MixedState state, object varVals, bool just1)
    {
        if (Lisp.Length(arguments) != 1) // (assert (= (length arguments) 1))
            throw new TheoremProverException($"Ill-formed EVAL expression: {SExprPrinter.Prin1(new Cons(EvalOp, arguments))}");
        return IsTrue(Evaluator.Eval(Car(arguments))) ? Seek(other, state, varVals, just1) : NoAnswers;
    }

    // STANDARD-SATISFIERS-FOR-CALL (:546-551): (eval arguments), i.e. the goal's tail is the function form.
    IReadOnlyList<object> SatisfiersForCall(object arguments, object other, MixedState state, object varVals, bool just1) =>
        IsTrue(Evaluator.Eval(arguments)) ? Seek(other, state, varVals, just1) : NoAnswers;

    // STANDARD-SATISFIERS-FOR-ASSIGN* (:554-583)
    IReadOnlyList<object> SatisfiersForAssignStar(object arguments, object other, MixedState state, object varVals, bool just1)
    {
        var variable = Car(arguments);
        var values = Evaluator.Eval(Car(Cdr(arguments)));
        IReadOnlyList<object> resultingAnswers = NoAnswers;
        // NEW-ANSWERS is an ITER WITH variable: it keeps its value across iterations whose WHEN test fails.
        IReadOnlyList<object> newAnswers = NoAnswers;
        foreach (var ans in Lisp.Iterate(values))
        {
            if (variable is Symbol { IsVariable: true } v)
            {
                var binding = Bindings.Empty.Bind(v, ans);
                newAnswers = Seek(Unifier.Substitute(other, binding), state, Unifier.Substitute(varVals, binding), just1);
            }
            else if (Lisp.EqualP(variable, ans)) // a binding of a non-variable substitutes nothing
                newAnswers = Seek(other, state, varVals, just1);
            if (newAnswers.Count > 0)
            {
                if (just1) return newAnswers;
                // theorem-prover.lisp:582 (answer-set-union new-answers resulting-answers ...) -> :951
                resultingAnswers = ShopUnion.Union(newAnswers, resultingAnswers, Lisp.Equal);
            }
        }
        return resultingAnswers;
    }

    // STANDARD-SATISFIERS-FOR-ASSIGN (:585-612): bind an unbound variable; a bound one is compared with EQUALP.
    IReadOnlyList<object> SatisfiersForAssign(object arguments, object other, MixedState state, object varVals, bool just1)
    {
        var variable = Car(arguments);
        var ans = Evaluator.Eval(Car(Cdr(arguments)));
        if (variable is Symbol { IsVariable: true } v)
        {
            var binding = Bindings.Empty.Bind(v, ans);
            return Seek(Unifier.Substitute(other, binding), state, Unifier.Substitute(varVals, binding), just1);
        }
        return Lisp.EqualP(variable, ans) ? Seek(other, state, varVals, just1) : NoAnswers;
    }

    // STANDARD-SATISFIERS-FOR-ENFORCE (:614-622)
    IReadOnlyList<object> SatisfiersForEnforce(object arguments, object other, MixedState state, object varVals, bool just1)
    {
        var clause = Car(arguments);
        var newAnswers = FindSatisfiersCore(Lisp.List(clause), state, just1);
        if (newAnswers.Count == 0) throw EnforceError(clause, Cdr(arguments));
        return IncorporateUnifiers(newAnswers, other, just1, state, varVals);
    }

    // (apply #'error error-args): the arguments are the goal's, substituted but not evaluated. A format control
    // string gives the formatted message; other designators (condition types) are not supported.
    static ShopEvaluationException EnforceError(object clause, object errorArgs)
    {
        var args = Lisp.Iterate(errorArgs).ToArray();
        if (args.Length > 0 && args[0] is string control)
            return new ShopEvaluationException(Evaluator.FormatControl(control, args[1..]));
        return new ShopEvaluationException(
            $"ENFORCE failed: no satisfier for {SExprPrinter.Prin1(clause)}" + (args.Length > 0 ? $" {SExprPrinter.Prin1(errorArgs)}" : ""));
    }

    // STANDARD-SATISFIERS-FOR-IMPLY (:628-639)
    IReadOnlyList<object> SatisfiersForImply(object arguments, object other, MixedState state, object varVals, bool just1)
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
    IReadOnlyList<object> SatisfiersForOr(object arguments, object other, MixedState state, object varVals, bool just1)
    {
        IReadOnlyList<object> answers = NoAnswers;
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

    // STANDARD-SATISFIERS-FOR-FORALL (:693-726): every answer to the bounds must satisfy the conditions; nothing
    // is exported.
    IReadOnlyList<object> SatisfiersForForall(object arguments, object other, MixedState state, object varVals, bool just1)
    {
        var bounds = Nth(arguments, 1);
        var conditions = Nth(arguments, 2);
        foreach (var m2 in FindSatisfiersCore(bounds, state, false))
            if (Seek(Unifier.Substitute(conditions, m2), state, varVals, true).Count == 0)
                return NoAnswers;
        return Seek(other, state, varVals, just1);
    }

    // STANDARD-SATISFIERS-FOR-EXISTS (:728-747): some answer to the bounds satisfies the conditions; nothing is
    // exported.
    IReadOnlyList<object> SatisfiersForExists(object arguments, object other, MixedState state, object varVals, bool just1)
    {
        var bounds = Nth(arguments, 1);
        var conditions = Nth(arguments, 2);
        foreach (var m2 in FindSatisfiersCore(bounds, state, false))
            if (Seek(Unifier.Substitute(conditions, m2), state, varVals, true).Count > 0)
                return Seek(other, state, varVals, just1);
        return NoAnswers;
    }

    // SETOF-BAGOF-HELPER (:765-789): (setof|bagof term bounds outvar). SETOF drops EQUAL duplicates keeping the
    // first occurrence (PUSHNEW then NREVERSE); BAGOF keeps every value. No answers to the bounds: failure.
    IReadOnlyList<object> SetofBagofHelper(bool setof, object arguments, object other, MixedState state, object varVals, bool just1)
    {
        if (Lisp.Length(arguments) != 3)
            throw new TheoremProverException($"Ill-formed {(setof ? "SETOF" : "BAGOF")} expression: {SExprPrinter.Prin1(new Cons(setof ? Setof : Bagof, arguments))}");
        var term = Nth(arguments, 0);
        var bounds = Nth(arguments, 1);
        var outvar = Nth(arguments, 2);
        var rawResults = FindSatisfiersCore(Lisp.List(bounds), state, false);
        if (rawResults.Count == 0) return NoAnswers;
        var collected = new List<object>(rawResults.Count);
        foreach (var bindingList in rawResults)
        {
            var val = Unifier.Substitute(term, bindingList);
            if (!setof || !collected.Any(prev => Lisp.Equal(val, prev))) collected.Add(val);
        }
        var list = Lisp.List([.. collected]);
        if (outvar is not Symbol { IsVariable: true } v) // a binding of a non-variable substitutes nothing
            return Seek(other, state, varVals, just1);
        var binding = Bindings.Empty.Bind(v, list);
        return Seek(Unifier.Substitute(other, binding), state, Unifier.Substitute(varVals, binding), just1);
    }

    // STANDARD-SATISFIERS-FOR-EXTERNAL (:791-800). The port has no external query source (*external-access*
    // is never set), so this is always the fallback: FIND-SATISFIERS on the arguments.
    IReadOnlyList<object> SatisfiersForExternal(object arguments, object other, MixedState state, object varVals, bool just1)
    {
        var newUnifiers = FindSatisfiersCore(arguments, state, false);
        return newUnifiers.Count > 0 ? IncorporateUnifiers(newUnifiers, other, just1, state, varVals) : NoAnswers;
    }

    // STANDARD-SATISFIERS-FOR-AND (:802-807)
    IReadOnlyList<object> SatisfiersForAnd(object arguments, object other, MixedState state, object varVals, bool just1) =>
        IncorporateUnifiers(FindSatisfiersCore(arguments, state, false), other, just1, state, varVals);

    // %CUT% (:455-467): signal CUT-COMMIT; the innermost dynamically active handler marks its axiom committed and
    // continues. With no handler the signal returns NIL, so RESTART-CASE returns NIL: no answers.
    IReadOnlyList<object> SatisfiersForCut(object other, MixedState state, object varVals, bool just1)
    {
        if (cutHandlers.Count == 0) return NoAnswers;
        cutHandlers[^1].Value = true;
        return Seek(other, state, varVals, just1);
    }

    // DO-CONJUNCT (:833-867)
    IReadOnlyList<object> DoConjunct(object goal1, object remaining, MixedState state, object varVals, bool just1)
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
    (IReadOnlyList<object>, bool) DoConjunctFromAtoms(object goal1, object remaining, MixedState state, object varVals, bool just1)
    {
        IReadOnlyList<object> answers = NoAnswers;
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
                // theorem-prover.lisp:902 (answer-set-union new-answers answers ...) -> :951
                answers = ShopUnion.Union(newAnswers, answers, Lisp.Equal);
            }
        }
        return (answers, foundMatch);
    }

    // DO-CONJUNCT-FROM-AXIOMS (:911-930)
    (IReadOnlyList<object>, bool) DoConjunctFromAxioms(object goal1, object remaining, MixedState state, object varVals, bool just1)
    {
        IReadOnlyList<object> answers = NoAnswers;
        bool foundMatch = false;
        if (Car(goal1) is not Symbol predicate) return (answers, foundMatch);
        foreach (var axiom in Domain.AxiomsFor(predicate))
        {
            var (axiomAnswers, axiomFoundMatch) = DoConjunctFromAxiom(axiom, goal1, remaining, state, varVals, just1);
            if (just1 && axiomAnswers.Count > 0) return (axiomAnswers, axiomFoundMatch);
            foundMatch = foundMatch || axiomFoundMatch;
            // theorem-prover.lisp:924 (answer-set-union axiom-answers answers ...) -> :951
            answers = ShopUnion.Union(axiomAnswers, answers, Lisp.Equal);
        }
        return (answers, foundMatch);
    }

    // DO-CONJUNCT-FROM-AXIOM (:958-1020)
    (IReadOnlyList<object>, bool) DoConjunctFromAxiom(AxiomDef axiom, object goal1, object remaining, MixedState state, object varVals, bool just1)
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
            IReadOnlyList<object> newAnswers;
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

    static bool IsTrue(object x) => !Lisp.IsNil(x);

    static object Nth(object list, int n)
    {
        for (; n > 0; n--) list = Cdr(list);
        return Car(list);
    }

    static bool IsListP(object x) => x is Cons || Lisp.IsNil(x);

    static object Car(object x) => x is Cons c ? c.Car
        : Lisp.IsNil(x) ? Symbol.Nil
        : throw new TheoremProverException($"Ill-formed goal: {SExprPrinter.Prin1(x)} is not a list");

    static object Cdr(object x) => x is Cons c ? c.Cdr
        : Lisp.IsNil(x) ? Symbol.Nil
        : throw new TheoremProverException($"Ill-formed goal: {SExprPrinter.Prin1(x)} is not a list");
}

/// <summary>Base of the theorem prover's errors (the Lisp THEOREM-PROVER-CONDITION errors).</summary>
public class TheoremProverException(string message) : Shop3Exception(message);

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
