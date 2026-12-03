using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Parsing;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Planning;

/// <summary>
/// Port of the method side of shop3/planning-engine/task-reductions.lisp: APPLY-METHOD (:262-372), the
/// FORCE-IMMEDIATE family (:407-448), task names/bodies (:450-465), STRIP-NOPS (:481) and the task-list bookkeeping
/// (:496-703). Task networks stay Lisp lists (<see cref="Cons"/>), so the destructive list surgery of
/// DELETE-TASK-MAIN-LIST is reproduced cell for cell on the copy that COPY-TASK-TREE makes.
/// </summary>
internal static class TaskReduction
{
    static readonly Symbol TaskKw = Symbol.Keyword("TASK"), Immediate = Symbol.Keyword("IMMEDIATE"),
        Ordered = Symbol.Keyword("ORDERED"), Unordered = Symbol.Keyword("UNORDERED");
    static readonly Symbol Inop = Symbol.ShopInop, Call = Symbol.Intern("CALL"), EvalSym = Symbol.Intern("EVAL"),
        Unquote = Symbol.Intern("UNQUOTE"), UnquoteSplicing = Symbol.Intern("UNQUOTE-SPLICING"), Backquote = Symbol.Intern("BACKQUOTE");

    static object Nil => Symbol.Nil;
    static bool IsNil(object x) => Lisp.IsNil(x);
    static object Car(object x) => x is Cons c ? c.Car : Nil;
    static object Cdr(object x) => x is Cons c ? c.Cdr : Nil;
    static object Second(object x) => Car(Cdr(x));
    static object Third(object x) => Car(Cdr(Cdr(x)));
    static object Cddr(object x) => Cdr(Cdr(x));

    static object ListOf(IEnumerable<object> items, object? tail = null)
    {
        var l = items as IList<object> ?? [.. items];
        object result = tail ?? Nil;
        for (int i = l.Count - 1; i >= 0; i--) result = new Cons(l[i], result);
        return result;
    }

    /// <summary>LIST-LENGTH of a proper list (SBCL signals an error on a dotted list).</summary>
    static int ListLength(object list)
    {
        int n = 0;
        for (; list is Cons c; list = c.Cdr) n++;
        if (!IsNil(list)) throw new ShopPlanningException($"not a proper list: {SExprPrinter.Prin1(list)}");
        return n;
    }

    static ShopPlanningException EcaseError(object l) =>
        new($"ill-formed task network (expected :ordered, :unordered or :task): {SExprPrinter.Prin1(l)}");

    // ---- task names and bodies (:450-465) ----

    /// <summary>GET-TASK-NAME (:450).</summary>
    public static object GetTaskName(object task1) =>
        ReferenceEquals(Car(task1), TaskKw)
            ? (ReferenceEquals(Second(task1), Immediate) ? Third(task1) : Second(task1))
            : Car(task1);

    /// <summary>GET-TASK-BODY (:462): strips leading :TASK / :IMMEDIATE.</summary>
    public static object GetTaskBody(object task1)
    {
        while (Car(task1) is Symbol s && (ReferenceEquals(s, TaskKw) || ReferenceEquals(s, Immediate))) task1 = Cdr(task1);
        return task1;
    }

    // ---- search.lisp:431 get-immediate-list ----

    /// <summary>
    /// GET-IMMEDIATE-LIST (search.lisp:431): the first top task marked <c>:immediate</c> or that is SHOP3's own
    /// <c>!!inop</c> (<see cref="Symbol.ShopInop"/>; a domain's own <c>!!inop</c> is not immediate), as a one-element
    /// list; else NIL.
    /// </summary>
    public static object GetImmediateList(object topTasks)
    {
        foreach (var obj in Lisp.Iterate(topTasks))
        {
            var second = Second(obj);
            if (ReferenceEquals(second, Immediate) || ReferenceEquals(second, Inop)) return new Cons(obj, Nil);
        }
        return Nil;
    }

    // ---- force-immediate (:407-448) ----

    /// <summary>FORCE-IMMEDIATE-REDUCTION (:410): returns a Lisp list of reductions.</summary>
    public static object ForceImmediateReduction(object reduction) => ListOf(ForceImmediate(reduction));

    static List<object> ForceImmediate(object reduction)
    {
        if (IsNil(reduction)) return [];
        if (AlreadyImmediate(reduction)) return [reduction];
        var first = Car(reduction);
        if (ReferenceEquals(first, TaskKw))
            return [new Cons(TaskKw, new Cons(Immediate, GetTaskBody(reduction)))];
        if (ReferenceEquals(first, Ordered))
            // (append (list :ordered ordered-term) (rest (rest reduction))): the tail is shared.
            return [.. ForceImmediate(Second(reduction)).Select(term => (object)new Cons(Ordered, new Cons(term, Cddr(reduction))))];
        if (ReferenceEquals(first, Unordered))
            return [.. ForceImmediateUnordered(Cdr(reduction), []).Select(r => (object)new Cons(Unordered, r))];
        return []; // the COND falls through: NIL
    }

    /// <summary>ALREADY-IMMEDIATE-P (:427).</summary>
    static bool AlreadyImmediate(object reduction)
    {
        if (IsNil(reduction)) return false;
        var first = Car(reduction);
        if (ReferenceEquals(first, TaskKw)) return ReferenceEquals(Second(reduction), Immediate);
        if (ReferenceEquals(first, Ordered)) return AlreadyImmediate(Second(reduction));
        if (ReferenceEquals(first, Unordered)) return Lisp.Iterate(Cdr(reduction)).Any(AlreadyImmediate);
        return false;
    }

    /// <summary>FORCE-IMMEDIATE-UNORDERED (:437): one unordered body per immediate choice, in order.</summary>
    static List<object> ForceImmediateUnordered(object unorderedList, List<object> previous)
    {
        var result = new List<object>();
        // Iterative form of the Lisp recursion (append (mapcar ...) (force-immediate-unordered (rest ...) ...)).
        while (unorderedList is Cons c)
        {
            foreach (var term in ForceImmediate(c.Car))
                result.Add(ListOf([.. previous, term], c.Cdr)); // `(,@previous ,term ,@(rest unordered-list))
            previous = [.. previous, c.Car];
            unorderedList = c.Cdr;
        }
        return result;
    }

    // ---- strip-NOPs (:481) ----

    /// <summary>
    /// STRIP-NOPS (:481): drops SHOP3's own <c>!!inop</c> steps (and their costs) from a plan; a domain's own
    /// <c>!!inop</c> operator is kept.
    /// </summary>
    public static List<PlanStep> StripNops(IEnumerable<PlanStep> plan) =>
        [.. plan.Where(s => !(s.Action is Cons { Car: var head } && ReferenceEquals(head, Inop)))];

    // ---- task-list bookkeeping (:496-703) ----

    /// <summary>GET-TOP-TASKS (:496).</summary>
    public static object GetTopTasks(object l) => ListOf(TopTasks(l));

    static List<object> TopTasks(object l)
    {
        if (IsNil(l)) return [];
        var head = Car(l);
        if (ReferenceEquals(head, Unordered))
        {
            var result = new List<object>(); // (mapcan #'get-top-tasks (cdr L))
            foreach (var sub in Lisp.Iterate(Cdr(l))) result.AddRange(TopTasks(sub));
            return result;
        }
        if (ReferenceEquals(head, Ordered)) return TopTasks(Second(l));
        if (ReferenceEquals(head, TaskKw)) return [l];
        throw EcaseError(l);
    }

    /// <summary><c>(remove item list :count 1 :test #'equal)</c> as a fresh list.</summary>
    static List<object> RemoveFirstEqual(object list, object item)
    {
        var result = new List<object>();
        bool removed = false;
        foreach (var x in Lisp.Iterate(list))
        {
            if (!removed && Lisp.Equal(item, x)) { removed = true; continue; }
            result.Add(x);
        }
        return result;
    }

    /// <summary>REPLACE-TASK-TOP-LIST (:513).</summary>
    public static object ReplaceTaskTopList(object l, object t1, object t2) =>
        ListOf([.. RemoveFirstEqual(l, t1), .. TopTasks(t2)]);

    /// <summary>REPLACE-TASK-MAIN-LIST (:519): returns the new main list and whether <paramref name="t1"/> was found.</summary>
    public static (object List, bool Found) ReplaceTaskMainList(object ml, object t1, object t2)
    {
        if (IsNil(t1) || IsNil(ml)) return (ml, false);
        if (Lisp.Equal(ml, t1)) return (t2, true); // t1 is the whole list: return the reduction
        var head = Car(ml);
        if (ReferenceEquals(head, Unordered))
        {
            var answer = new List<object> { Unordered };
            bool found = false;
            foreach (var sub in Lisp.Iterate(Cdr(ml)))
            {
                if (found) { answer.Add(sub); continue; }
                var (temp, tempFound) = ReplaceTaskMainList(sub, t1, t2);
                if (tempFound) { t1 = Nil; t2 = Nil; found = true; }
                answer.Add(temp);
            }
            return (ListOf(answer), found);
        }
        if (ReferenceEquals(head, Ordered))
        {
            var (temp, found) = ReplaceTaskMainList(Second(ml), t1, t2);
            return (new Cons(Ordered, new Cons(temp, Cddr(ml))), found); // (append (reverse answer) (cddr ML))
        }
        if (ReferenceEquals(head, TaskKw)) return (ml, false);
        throw EcaseError(ml);
    }

    /// <summary>
    /// DELETE-TASK-TOP-LIST (:564): removes <paramref name="task"/> from the top list and from a copy of the main
    /// list, adding the tasks that become top tasks. Returns (top-tasks1, tasks1).
    /// </summary>
    public static (object TopTasks, object Tasks) DeleteTaskTopList(object l, object ml, object task)
    {
        var tempMl = CopyTaskTree(ml);
        var l1 = ListOf([.. RemoveFirstEqual(l, task), .. Lisp.Iterate(FindNextMainList(task, tempMl).Answer)]);
        DeleteTaskMainList(tempMl, task, Nil);
        if (IsNil(Car(l1))) l1 = Cdr(l1); // (unless (car L1) (setq L1 (cdr L1)))
        return (l1, tempMl);
    }

    /// <summary>COPY-TASK-TREE (:580): copies conses, but a list headed by :TASK is shared, not copied.</summary>
    static object CopyTaskTree(object tt)
    {
        if (tt is not Cons c) return tt;
        if (ReferenceEquals(c.Car, TaskKw)) return tt;
        return new Cons(CopyTaskTree(c.Car), CopyTaskTree(c.Cdr));
    }

    /// <summary>FIND-NEXT-MAIN-LIST (:592): (answer, found, goNext).</summary>
    static (object Answer, bool Found, bool GoNext) FindNextMainList(object task, object l)
    {
        if (IsNil(l)) return (Nil, false, true);
        var head = Car(l);
        if (ReferenceEquals(head, Unordered))
        {
            foreach (var sub in Lisp.Iterate(Cdr(l)))
            {
                if (Lisp.Equal(sub, task))
                    // found the task: in an :unordered list it has no direct child
                    return ListLength(l) <= 2 ? (Nil, true, true) : (Nil, true, false);
                var (answer, found, goNext) = FindNextMainList(task, sub);
                if (found)
                    return goNext && ListLength(l) <= 2 ? (answer, true, true) : (answer, true, false);
            }
            return (Nil, false, true);
        }
        if (ReferenceEquals(head, Ordered))
        {
            if (Lisp.Equal(Second(l), task))
                return ListLength(l) <= 2 ? (Nil, true, true) : (GetTopTasks(Third(l)), true, false);
            var (answer, found, goNext) = FindNextMainList(task, Second(l));
            if (!found) return (Nil, false, false); // the Lisp IF has no else branch: a single NIL value
            if (!goNext) return (answer, true, false);
            return ListLength(l) <= 2 ? (answer, true, true) : (GetTopTasks(Third(l)), true, false);
        }
        if (ReferenceEquals(head, TaskKw)) return (Nil, false, true);
        throw EcaseError(l);
    }

    /// <summary>
    /// DELETE-TASK-MAIN-LIST (:649). Destructive on <paramref name="l"/> (a COPY-TASK-TREE copy). Returns NIL, T,
    /// or :TASK (the latter when <paramref name="l"/> is the task itself).
    /// </summary>
    static object DeleteTaskMainList(object l, object task, object deleted)
    {
        if (IsNil(l)) return Nil;
        var templist = Cdr(l);
        var head = Car(l);
        if (ReferenceEquals(head, Unordered))
        {
            while (templist is Cons tc && !IsNil(tc.Car))
            {
                var subTask = tc.Car;
                var currentDeleted = DeleteTaskMainList(subTask, task, deleted);
                deleted = !IsNil(deleted) || !IsNil(currentDeleted) ? Symbol.T : Nil;
                if (ListLength(subTask) <= 1 || ReferenceEquals(currentDeleted, TaskKw))
                    SpliceOut(tc); // remove sub-task from L
                else
                    templist = tc.Cdr;
            }
            DropTrailingNil(l);
            return deleted;
        }
        if (ReferenceEquals(head, Ordered))
        {
            var subTask = Car(templist);
            var currentDeleted = DeleteTaskMainList(subTask, task, deleted);
            deleted = !IsNil(deleted) || !IsNil(currentDeleted) ? Symbol.T : Nil;
            if (ListLength(subTask) <= 1 || ReferenceEquals(currentDeleted, TaskKw))
                SpliceOut(templist as Cons ?? throw new ShopPlanningException("cannot delete from an empty :ordered task list"));
            DropTrailingNil(l);
            return deleted;
        }
        if (ReferenceEquals(head, TaskKw))
            return IsNil(deleted) && Lisp.Equal(task, l) ? TaskKw : Nil;
        throw EcaseError(l);
    }

    /// <summary><c>(setf (car templist) (second templist) (cdr templist) (cddr templist))</c>.</summary>
    static void SpliceOut(Cons templist)
    {
        templist.Car = Second(templist);
        templist.Cdr = Cddr(templist);
    }

    /// <summary>Removes a trailing NIL element: <c>(rplacd (nthcdr (- (list-length L) 2) L) nil)</c>.</summary>
    static void DropTrailingNil(object l)
    {
        int n = ListLength(l);
        if (n <= 1) return;
        object last = l;
        for (int i = 0; i < n - 1; i++) last = Cdr(last);
        if (!IsNil(Car(last))) return;
        object cell = l;
        for (int i = 0; i < n - 2; i++) cell = Cdr(cell);
        ((Cons)cell).Cdr = Nil;
    }

    // ---- apply-method (:262-372) ----

    /// <summary>
    /// APPLY-METHOD (:262): the reductions of the first branch whose precondition holds — one per satisfier and
    /// FORCE-IMMEDIATE choice, duplicates removed (:351) — with their unifiers. Empty when no branch applies.
    /// </summary>
    public static (List<(Symbol Label, object Reduction)> Answers, List<Substitution?> Unifiers) ApplyMethod(
        TheoremProver prover, MixedState state, object taskBody, MethodDef method, Substitution? inUnifier)
    {
        // (standardize method): one renaming for head, preconditions and task nets together.
        var parts = new List<object> { method.Head };
        foreach (var b in method.Branches) { parts.Add(b.Precondition); parts.Add(b.TaskNet); }
        var standardized = Lisp.Iterate(Unifier.Standardize(ListOf(parts))).ToList();
        var methodHead = standardized[0];

        if (Lisp.IsList(methodHead) && Lisp.IsList(taskBody) && Lisp.Length(methodHead) != Lisp.Length(taskBody))
            throw new ShopPlanningException(
                $"task arity mismatch: task {SExprPrinter.Prin1(taskBody)} does not match method head {SExprPrinter.Prin1(method.Head)}");

        // :281 (unify method-head (apply-substitution task-body in-unifier))
        var headUnifier = Unifier.Unify(methodHead, Substitution.Apply(taskBody, inUnifier), Bindings.Empty);
        if (headUnifier is null) return ([], []);
        // :291 (compose-substitutions in-unifier task-unifier)
        var taskUnifier = Substitution.Compose(inUnifier, Substitution.From(headUnifier));

        for (int i = 0; i < method.Branches.Count; i++)
        {
            var label = method.Branches[i].Label;
            var kind = TaskNet.EvaluationKind(method.Branches[i].TaskNet);
            var pre = Substitution.Apply(standardized[1 + 2 * i], taskUnifier);   // :298
            var tail = Substitution.Apply(standardized[2 + 2 * i], taskUnifier);  // :299
            var stateUnifiers = prover.FindSatisfiers(pre, state, Bindings.Empty, justOne: false); // :318
            if (stateUnifiers.Count == 0) continue;

            var answers = new List<(Symbol, object)>();
            var unifiers = new List<Substitution?>();
            foreach (var su in stateUnifiers)
            {
                // :339 (compose-substitutions (copy-tree unifier) task-unifier). COPY-TREE copies only the list spine,
                // the binding structs stay shared; Substitution.From already makes this answer's own cells.
                var unifier = Substitution.Compose(Substitution.From(su), taskUnifier);
                // :347 (force-immediate-reduction (eval (apply-substitution tail unifier)))
                var net = EvaluateTaskNet(prover.Evaluator, kind, Substitution.Apply(tail, unifier));
                foreach (var reduction in ForceImmediate(net))
                {
                    // :351 (remove-duplicates ... :key #'car :test #'equal :from-end t): keep the first occurrence.
                    if (answers.Any(a => ReferenceEquals(a.Item1, label) && Lisp.Equal(a.Item2, reduction))) continue;
                    answers.Add((label, reduction));
                    unifiers.Add(unifier);
                }
            }
            return (answers, unifiers); // :364 return-from apply-method, even when every reduction was NIL
        }
        return ([], []);
    }

    // ---- task-net evaluation: (eval tail) where tail is (quote net), `net or (simple-backquote net) ----

    /// <summary>
    /// The EVAL of a substituted method task net (task-reductions.lisp:335/:348), by how input.lisp
    /// (process-method, massage-task-net) wrapped it: plain nets are data, QUOTE strips the quote, BACKQUOTE
    /// evaluates the unquoted forms, SIMPLE-BACKQUOTE evaluates the <c>call</c>/<c>eval</c> forms (decls.lisp QUOTIFY).
    /// </summary>
    internal static object EvaluateTaskNet(Evaluator evaluator, TaskNetEvaluation kind, object tail) => kind switch
    {
        TaskNetEvaluation.None => tail,
        TaskNetEvaluation.Quote => Second(tail),
        TaskNetEvaluation.Backquote => ExpandBackquote(evaluator, Second(tail)),
        TaskNetEvaluation.SimpleBackquote => EvalQuotified(evaluator, Second(tail)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>
    /// Value of <c>(quotify x)</c> (decls.lisp:207): atoms are data; a <c>(call ...)</c> or <c>(eval ...)</c> form is
    /// evaluated; any other list is rebuilt as <c>(list* ...)</c>, whose last argument — the list's final CDR, NIL
    /// for a proper list — is not quoted and so is evaluated.
    /// </summary>
    static object EvalQuotified(Evaluator ev, object x)
    {
        if (x is not Cons c) return x;
        if (c.Car is Symbol { IsKeyword: false } s && (ReferenceEquals(s, Call) || ReferenceEquals(s, EvalSym)))
            return ReferenceEquals(s, Call) ? ev.Eval(c) : ev.Eval(ev.Eval(Second(c)));
        var items = new List<object> { EvalQuotified(ev, c.Car) };
        object y = c;
        while (((Cons)y).Cdr is Cons next) { items.Add(EvalQuotified(ev, next.Car)); y = next; }
        return ListOf(items, ev.Eval(((Cons)y).Cdr));
    }

    /// <summary>Value of a backquoted template: <c>,x</c> and <c>,@x</c> (and a dotted <c>. ,x</c>) are evaluated.</summary>
    static object ExpandBackquote(Evaluator ev, object x)
    {
        if (x is not Cons c) return x;
        if (ReferenceEquals(c.Car, Unquote)) return ev.Eval(Second(c));
        if (ReferenceEquals(c.Car, Backquote))
            throw new NotSupportedException("nested backquote in a method task network is not supported");
        var items = new List<object>();
        object cur = c;
        object tail = Nil;
        while (cur is Cons cc)
        {
            if (!ReferenceEquals(cur, c) && ReferenceEquals(cc.Car, Unquote)) { tail = ev.Eval(Second(cc)); cur = Nil; break; }
            if (cc.Car is Cons { Car: var h } spl && ReferenceEquals(h, UnquoteSplicing))
            {
                var value = ev.Eval(Second(spl));
                if (IsNil(cc.Cdr)) { tail = value; cur = Nil; break; } // last ,@ is the tail (APPEND does not copy it)
                items.AddRange(Lisp.Iterate(value));
            }
            else items.Add(ExpandBackquote(ev, cc.Car));
            cur = cc.Cdr;
        }
        if (!IsNil(cur)) tail = cur;
        return ListOf(items, tail);
    }
}
