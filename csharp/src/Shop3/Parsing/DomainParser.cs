using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Parsing;

/// <summary>
/// Turns a <c>defdomain</c> form into a <see cref="Domain"/>. Mirrors <c>make-domain</c>/<c>parse-domain-items</c>
/// and the <c>process-*</c> functions of <c>shop3/io/input.lisp</c>.
/// </summary>
internal static class DomainParser
{
    public static Domain Parse(object defdomainForm, Evaluator validator, Func<object, IReadOnlyList<object>>? includeResolver = null)
    {
        if (defdomainForm is not Cons { Car: Symbol { IsKeyword: false, Name: "DEFDOMAIN" } } form || Lisp.Length(form) != 3)
            throw Fail(defdomainForm, "expected (defdomain name-and-options items)");
        var parts = Lisp.Iterate(form).ToList();

        // (defdomain name-and-options items): name-and-options is a symbol or (name . options).
        Symbol name;
        object options;
        if (parts[1] is Cons nc && nc.Car is Symbol n) { name = n; options = nc.Cdr; }
        else if (parts[1] is Symbol s) { name = s; options = Symbol.Nil; }
        else throw Fail(form, "the domain name must be a symbol");

        if (!Lisp.IsList(parts[2])) throw Fail(form, "the domain items must be a list");
        var items = Lisp.Iterate(parts[2]).ToList();
        // (pushnew '(:operator (!!inop) () () () 0) items :test 'equalp), read in package SHOP: SHOP::!!INOP, never
        // EQUALP to a domain's own (!!inop) operator.
        object inop = Lisp.List(Symbol.Keyword("OPERATOR"), Lisp.List(Symbol.ShopInop), Symbol.Nil, Symbol.Nil, Symbol.Nil, 0L);
        if (!items.Any(i => Lisp.EqualP(inop, i))) items.Insert(0, inop);

        var ctx = new Context(new Domain(name.Name, options), validator, UniqueMethodNames(options));
        items = ExpandIncludes(items, includeResolver, form);
        // pddl.lisp parse-domain-items :around (pddl-typing-mixin): the (first) :types item moves to the end, so it is
        // parsed first and its axioms come after every user axiom for the same predicate.
        if (items.FindIndex(IsTypesItem) is var ti and >= 0)
        {
            var types = items[ti];
            items.RemoveAt(ti);
            items.Add(types);
        }

        // parse-domain-items: (dolist (x (reverse items)) ...)
        for (int i = items.Count - 1; i >= 0; i--) ctx.ParseItem(items[i], form);
        return ctx.Domain;
    }

    static string? UniqueMethodNames(object options)
    {
        var l = Lisp.Iterate(options).ToList();
        for (int i = 0; i + 1 < l.Count; i += 2)
            if (l[i] is Symbol { IsKeyword: true, Name: "UNIQUE-METHOD-NAMES" }) return l[i + 1] is Symbol v ? v.Name : null;
        return null;
    }

    static bool IsTypesItem(object item) => item is Cons { Car: Symbol { IsKeyword: true, Name: "TYPES" } };

    static bool IsIncludeItem(object item) => item is Cons { Car: Symbol { IsKeyword: true, Name: "INCLUDE" } };

    static List<object> ExpandIncludes(List<object> items, Func<object, IReadOnlyList<object>>? resolver, object enclosing)
    {
        if (!items.Any(IsIncludeItem)) return items;
        var result = new List<object>();
        foreach (var item in items)
        {
            if (!IsIncludeItem(item)) { result.Add(item); continue; }
            if (resolver is null) throw Fail(item, "(:include ...) found, but no include resolver was supplied", enclosing);
            result.AddRange(ExpandIncludes([.. resolver(item)], resolver, enclosing));
        }
        return result;
    }

    internal static DomainParseException Fail(object? at, string message, object? enclosing = null)
    {
        if (at is not null && SourcePositions.TryGet(at, out var p)) return new(message, p.File, p.Line);
        if (enclosing is not null && SourcePositions.TryGet(enclosing, out var q)) return new(message, q.File, q.Line);
        return new(message, null, 0);
    }

    sealed class Context(Domain domain, Evaluator validator, string? uniqueMethodNames)
    {
        public Domain Domain { get; } = domain;
        readonly HashSet<Symbol> methodIds = [];
        readonly HashSet<Symbol> branchNames = []; // *all-method-names*
        static long gensymCounter;

        static Symbol Gensym(string prefix) =>
            Symbol.MakeUninterned(prefix + Interlocked.Increment(ref gensymCounter));

        // ---- items ----

        public void ParseItem(object item, object enclosing)
        {
            if (item is not Cons { Car: Symbol { IsKeyword: true } key } c || !Lisp.IsList(item))
                throw Fail(item, $"ill-formed domain item: {SExprPrinter.Prin1(item)}", enclosing);
            try
            {
                switch (key.Name)
                {
                    case "METHOD": ParseMethod(c); break;
                    case "OPERATOR": ParseOperator(c); break;
                    case "%ACTION": ParseOperator(c, OperatorKind.Action); break; // internal: emitted by DomainBuilder.Action
                    case "OP": ParseOp(c); break;
                    case "-": ParseAxiom(c); break;
                    // PDDL items (pddl.lisp), accepted whatever the domain's :type option.
                    case "ACTION": ParseAction(c); break;
                    case "TYPES":
                        // Each axiom is parsed in turn and pushed, as the Lisp :types loop does.
                        foreach (var axiom in PddlAction.TypeAxioms(c)) ParseAxiom((Cons)axiom);
                        break;
                    case "PREDICATES": break; // ignored, as in the Lisp original
                    case "REQUIREMENTS": break; // ignored, as in the Lisp original (simple-pddl-domain)
                    default: throw Fail(item, $"unsupported domain item: :{key.Name}");
                }
            }
            catch (DomainParseException e) when (e.File is null && e.Line == 0)
            {
                throw Fail(item, e.Message, enclosing);
            }
            catch (InvalidCastException)
            {
                throw Fail(item, $"ill-formed domain item: {SExprPrinter.Prin1(item)}", enclosing);
            }
        }

        // ---- operators (input.lisp :506-537, :539-574, :923-935) ----

        void ParseOperator(Cons item, OperatorKind kind = OperatorKind.Operator)
        {
            var l = Lisp.Iterate(item).ToList();
            if (l.Count < 3 || l[1] is not Cons { Car: Symbol opName } head)
                throw Fail(item, $"mal-formed operator {SExprPrinter.Prin1(item)} in process-operator");
            if (Domain.HasOperator(opName)) throw Fail(item, $"There is more than one operator named {SExprPrinter.Prin1(opName)}");

            object cost;
            object pre, del, add;
            switch (l.Count)
            {
                case 4: pre = Symbol.Nil; del = l[2]; add = l[3]; cost = 1.0f; break;
                case 5 when Numbers.IsNumber(l[4]): pre = Symbol.Nil; del = l[2]; add = l[3]; cost = l[4]; break;
                case 5: pre = l[2]; del = l[3]; add = l[4]; cost = 1.0f; break;
                case 6: pre = l[2]; del = l[3]; add = l[4]; cost = l[5]; break;
                default: throw Fail(item, $"mal-formed operator {SExprPrinter.Prin1(item)} in process-operator");
            }
            if (kind == OperatorKind.Action)
            {
                try { PddlAction.CheckActionRules(head, pre, del, add, cost); }
                catch (PddlAction.RuleViolation e) { throw Fail(item, $"action {SExprPrinter.Prin1(opName)}: {e.Message}"); }
            }
            ValidateLogical(pre);
            ValidateLogical(del); // forall conditions in effect lists are logical expressions
            ValidateLogical(add);
            ValidateCost(cost, item);
            var u = Unifier.UniquifyAnonymousVariables;
            Domain.AddOperator(opName, new OperatorDef(
                u(head),
                ProcessPre(u(pre)),
                ProcessAddOrDelete(u(del)),
                ProcessAddOrDelete(u(add)),
                ProcessPre(u(cost)))
            { Kind = kind });
        }

        void ParseOp(Cons item)
        {
            var l = Lisp.Iterate(item).ToList();
            if (l.Count < 2 || l[1] is not Cons { Car: Symbol opName } head)
                throw Fail(item, $"mal-formed operator {SExprPrinter.Prin1(item)} in process-op");
            if (Domain.HasOperator(opName)) throw Fail(item, $"There is more than one operator named {SExprPrinter.Prin1(opName)}");

            // (destructuring-bind (keyword task &key add delete precond (cost 1.0) &allow-other-keys) ...)
            object add = Symbol.Nil, del = Symbol.Nil, precond = Symbol.Nil, cost = 1.0f;
            var rest = l.Skip(2).ToList();
            if (rest.Count % 2 != 0) throw Fail(item, $"odd number of keyword arguments in {SExprPrinter.Prin1(item)}");
            var seen = new HashSet<string>();
            for (int i = 0; i < rest.Count; i += 2)
            {
                if (rest[i] is not Symbol { IsKeyword: true } k) throw Fail(item, $"malformed keyword argument in {SExprPrinter.Prin1(item)}");
                if (!seen.Add(k.Name)) continue; // first occurrence wins
                switch (k.Name)
                {
                    case "ADD": add = rest[i + 1]; break;
                    case "DELETE": del = rest[i + 1]; break;
                    case "PRECOND": precond = rest[i + 1]; break;
                    case "COST": cost = rest[i + 1]; break;
                }
            }
            ValidateLogical(precond);
            ValidateLogical(del);
            ValidateLogical(add);
            ValidateCost(cost, item);
            var u = Unifier.UniquifyAnonymousVariables;
            precond = u(precond);
            if (precond is Cons { Car: Cons { Car: Symbol } } pc) // deprecated implicit conjunction
                precond = Lisp.IsNil(pc.Cdr) ? pc.Car : new Cons(Symbol.Intern("AND"), precond);
            Domain.AddOperator(opName, new OperatorDef(
                u(head),
                ProcessPre(precond),
                ProcessAddOrDelete(u(del)),
                ProcessAddOrDelete(u(add)),
                u(cost)));
        }

        // ---- PDDL actions (pddl.lisp parse-domain-item :action, process-action) ----

        void ParseAction(Cons item)
        {
            var raw = PddlAction.Translate(item, out var opName);
            if (Domain.HasOperator(opName)) throw Fail(item, $"There is more than one operator named {SExprPrinter.Prin1(opName)}");
            ValidateLogical(raw.Precondition);
            ValidateLogical(raw.Delete);
            ValidateLogical(raw.Add);
            ValidateCost(raw.Cost, item);
            var u = Unifier.UniquifyAnonymousVariables;
            Domain.AddOperator(opName, raw with
            {
                Head = u(raw.Head),
                Precondition = ProcessPre(u(raw.Precondition)),
                Delete = ProcessAddOrDelete(u(raw.Delete)),
                Add = ProcessAddOrDelete(u(raw.Add)),
                Cost = ProcessPre(u(raw.Cost)),
            });
        }

        // ---- axioms (input.lisp :89-115, :945-969) ----

        void ParseAxiom(Cons item)
        {
            var l = Lisp.Iterate(item).ToList();
            if (l.Count < 2 || l[1] is not Cons { Car: Symbol predicate } head)
                throw Fail(item, $"mal-formed axiom {SExprPrinter.Prin1(item)}");
            var branches = RegularizeAxiom(l, predicate.Name);
            var result = new List<AxiomBranch>();
            foreach (var (label, body) in branches)
            {
                ValidateLogical(body);
                result.Add(new AxiomBranch(label, Unifier.UniquifyAnonymousVariables(body)));
            }
            Domain.PushAxiom(predicate, new AxiomDef(Unifier.UniquifyAnonymousVariables(head), result));
        }

        static List<(Symbol Label, object Body)> RegularizeAxiom(List<object> ax, string axName)
        {
            var tail = ax.Skip(2).ToList();
            var result = new List<(Symbol, object)>();
            if (Shop2AxiomP(ax))
            {
                for (int i = 0; i < tail.Count; i += 2)
                    result.Add((tail[i] as Symbol ?? throw new DomainParseException("axiom branch label must be a symbol", null, 0),
                        i + 1 < tail.Count ? tail[i + 1] : Symbol.Nil));
                return result;
            }
            int counter = 0, idx = 0;
            while (idx < tail.Count)
            {
                counter++;
                if (IsListObj(tail[idx])) // no label on this branch
                    result.Add((Gensym($"{axName}{counter}--"), tail[idx++]));
                else
                {
                    var label = (Symbol)tail[idx++];
                    result.Add((label, idx < tail.Count ? tail[idx++] : Symbol.Nil));
                }
            }
            return result;
        }

        static bool IsListObj(object x) => x is Cons || Lisp.IsNil(x);

        static bool Shop2AxiomP(List<object> ax) => ax.Count > 3 && RestShop2AxiomP(ax, 2);

        static bool RestShop2AxiomP(List<object> ax, int from)
        {
            while (true)
            {
                int lax = ax.Count - from;
                if (lax < 2) return false;
                if (lax == 2) return IsAtom(ax[from]) && IsListObj(ax[from + 1]);
                if (lax == 3) return false;
                if (!(IsAtom(ax[from]) && IsListObj(ax[from + 1]))) return false;
                from += 2;
            }
        }

        static bool IsAtom(object x) => x is not Cons;

        // ---- methods (input.lisp :295-454) ----

        sealed record RawBranch(object? Label, object Pre, object Net);

        static bool IsPlainSymbol(object x) => x is Symbol s && !s.IsVariable;

        /// <summary>Splits a method item into (label?, head, id-candidate-info, branches) without side effects.</summary>
        static (bool HasLabel, object Head, List<object> Tail) SplitMethod(List<object> m, Cons item)
        {
            bool hasLabel = m.Count > 1 && m[1] is Symbol; // (symbolp (second method))
            int headIdx = hasLabel ? 2 : 1;
            if (m.Count <= headIdx || m[headIdx] is not Cons { Car: Symbol })
                throw Fail(item, $"mal-formed method head in {SExprPrinter.Prin1(item)}");
            return (hasLabel, m[headIdx], m.Skip(headIdx + 1).ToList());
        }

        static int CountMethodBranches(List<object> body)
        {
            int count = 0, i = 0;
            while (i < body.Count)
            {
                i += body[i] is Symbol s && !Lisp.IsNil(s) ? 3 : 2;
                count++;
            }
            return count;
        }

        Symbol ExtractMethodId(List<object> m, bool hasLabel, Symbol taskName, Cons item)
        {
            if (hasLabel)
            {
                var label = (Symbol)m[1];
                if (methodIds.Contains(label))
                    throw Fail(item, $"Supplied method identifier {SExprPrinter.Prin1(label)} is not unique in its domain.");
                return label;
            }
            if (m.Count > 2 && m[2] is Symbol cand && !Lisp.IsNil(cand) && CountMethodBranches(m.Skip(2).ToList()) == 1)
                return methodIds.Contains(cand) ? Gensym($"{taskName.Name}-{taskName.Name}") : cand;
            return Gensym("METH-" + taskName.Name);
        }

        static bool IsLabel(object x) => x is Symbol s && !Lisp.IsNil(s) && !s.IsVariable;

        /// <summary>The label/precondition/task-net triples of a method tail (the loop of process-method, minus naming).</summary>
        static List<(Symbol? Label, object Pre, object Net)> SplitBranches(List<object> tail)
        {
            var result = new List<(Symbol?, object, object)>();
            int pos = 0;
            while (pos < tail.Count)
            {
                Symbol? label = null;
                if (IsLabel(tail[pos])) label = (Symbol)tail[pos++];
                object pre = pos < tail.Count ? tail[pos++] : Symbol.Nil;
                object net = pos < tail.Count ? tail[pos++] : Symbol.Nil;
                result.Add((label, pre, net));
            }
            return result;
        }

        /// <summary>get-method-name: an explicit label, else the method id (singleton), else a generated name.</summary>
        Symbol NameBranch(Symbol? label, Symbol methodId, int branchCounter, bool singleton, Cons item)
        {
            var name = label ?? (singleton ? methodId : Gensym($"{methodId.Name}{branchCounter}--"));
            if (branchNames.Contains(name) && uniqueMethodNames == "T")
                throw Fail(item, $"Method name {SExprPrinter.Prin1(name)} is not unique in the domain");
            branchNames.Add(name);
            return name;
        }

        void ParseMethod(Cons item)
        {
            var original = Lisp.Iterate(item).ToList();
            var (hasLabel, _, origTail) = SplitMethod(original, item);

            // Validate evaluated positions against the original (position-carrying) forms.
            foreach (var (_, pre, net) in SplitBranches(origTail))
            {
                ValidateLogical(pre);
                ValidateNet(net);
            }

            // Everything below works on the anonymous-variable-uniquified copy (process-method).
            var m = Lisp.Iterate(Unifier.UniquifyAnonymousVariables(item)).ToList();
            var (_, head, tail) = SplitMethod(m, item);
            var taskName = (Symbol)((Cons)head).Car;
            var methodId = ExtractMethodId(m, hasLabel, taskName, item);

            bool singleton = IsSingleton(tail);
            var branches = new List<MethodBranch>();
            int counter = 0;
            foreach (var (label, pre, net) in SplitBranches(tail))
                branches.Add(new MethodBranch(NameBranch(label, methodId, counter++, singleton, item), ProcessPre(pre), MassageTaskNet(net)));

            methodIds.Add(methodId);
            Domain.PushMethod(taskName, new MethodDef(methodId, head, branches));
        }

        static bool IsSingleton(List<object> tail) =>
            tail.Count == 1 || (tail.Count == 2 && IsPlainSymbol(tail[0]));

        static object MassageTaskNet(object clause)
        {
            object first = clause is Cons c ? c.Car : Symbol.Nil;
            if (first is Symbol { IsKeyword: false, Name: "QUOTE" or "BACKQUOTE" } q)
            {
                object inner = clause is Cons { Cdr: Cons { Car: var x } } ? x : Symbol.Nil;
                return Lisp.List(q, TaskNet.Normalize(inner));
            }
            if (TaskNet.SearchTree("CALL", clause))
                return Lisp.List(Symbol.Intern("SIMPLE-BACKQUOTE"), TaskNet.Normalize(clause));
            return TaskNet.Normalize(clause);
        }

        // ---- validation of evaluated positions ----

        void ValidateCost(object cost, object item) => validator.Validate(cost, "operator cost", item);

        /// <summary>Validates the evaluated sub-forms of a logical expression: call, eval, assign, assign*, :sort-by.</summary>
        void ValidateLogical(object expr)
        {
            if (expr is not Cons c) return;
            if (c.Car is Symbol { IsKeyword: false } h)
            {
                switch (h.Name)
                {
                    case "CALL":
                        validator.Validate(c, "call in logical expression");
                        return;
                    case "EVAL":
                        foreach (var a in Lisp.Iterate(c.Cdr)) validator.Validate(a, "eval in logical expression", c);
                        return;
                    case "ASSIGN" or "ASSIGN*":
                        if (c.Cdr is Cons { Cdr: Cons { Car: var v } }) validator.Validate(v, $"{h.Name.ToLowerInvariant()} in logical expression", c);
                        return;
                }
            }
            else if (c.Car is Symbol { IsKeyword: true, Name: "SORT-BY" })
            {
                var args = Lisp.Iterate(c.Cdr).ToList();
                if (args.Count >= 1) validator.Validate(args[0], ":sort-by key", c);
                if (args.Count == 3) validator.Validate(args[1], ":sort-by predicate", c);
                if (args.Count >= 2) ValidateLogical(args[^1]);
                return;
            }
            foreach (var e in Lisp.Iterate(c)) ValidateLogical(e);
        }

        /// <summary>Validates the evaluated parts of a task net, according to how Lisp will evaluate it.</summary>
        void ValidateNet(object net)
        {
            switch (TaskNet.EvaluationKind(net))
            {
                case TaskNetEvaluation.Quote:
                    return; // never evaluated
                case TaskNetEvaluation.Backquote:
                    ValidateUnquotes(((Cons)net).Cdr is Cons { Car: var inner } ? inner : Symbol.Nil);
                    return;
                case TaskNetEvaluation.SimpleBackquote:
                    ValidateCallAndEval(net);
                    return;
            }
        }

        /// <summary>Only comma forms are evaluated in a backquote; a literal <c>call</c> without a comma is data.</summary>
        void ValidateUnquotes(object tree)
        {
            if (tree is not Cons c) return;
            if (c.Car is Symbol { IsKeyword: false, Name: "UNQUOTE" or "UNQUOTE-SPLICING" })
            {
                foreach (var a in Lisp.Iterate(c.Cdr)) validator.Validate(a, "unquote in task network", c);
                return;
            }
            for (object t = c; t is Cons n; t = n.Cdr) ValidateUnquotes(n.Car);
        }

        /// <summary>Lisp <c>quotify</c> evaluates <c>call</c> and <c>eval</c> sub-forms.</summary>
        void ValidateCallAndEval(object tree)
        {
            if (tree is not Cons c) return;
            if (c.Car is Symbol { IsKeyword: false, Name: "CALL" }) { validator.Validate(c, "call in task network"); return; }
            if (c.Car is Symbol { IsKeyword: false, Name: "EVAL" })
            {
                foreach (var a in Lisp.Iterate(c.Cdr)) validator.Validate(a, "eval in task network", c);
                return;
            }
            for (object t = c; t is Cons n; t = n.Cdr) ValidateCallAndEval(n.Car);
        }

        // ---- process-pre / process-add-or-delete (input.lisp :237-293) ----

        static bool IsSym(object x, string name) => x is Symbol { IsKeyword: false } s && s.Name == name;

        static Symbol FreshVariable(Symbol v) => (Symbol)Unifier.Standardize(v);

        /// <summary>Common forall handling: check shape, rename bound variables. Returns (forall-symbol, vlist, condition, consequent).</summary>
        static (object Op, object VList, object Cond, object Conseq) RenameForall(Cons expr)
        {
            var l = Lisp.Iterate(expr).ToList();
            object second = l.Count > 1 ? l[1] : Symbol.Nil;
            if (!(Lisp.IsList(second) && Lisp.Iterate(second).All(x => x is Symbol { IsVariable: true })))
                throw new DomainParseException($"The first argument to a FORALL expression should be a LIST of variables in {SExprPrinter.Prin1(expr)}", null, 0);
            if (l.Count != 4)
                throw new DomainParseException($"Ill-formed FORALL expression: {SExprPrinter.Prin1(expr)}", null, 0);
            var vars = Lisp.Iterate(second).Cast<Symbol>().ToList();
            var fresh = vars.Select(FreshVariable).ToList();
            var alist = Bindings.Empty;
            for (int i = vars.Count - 1; i >= 0; i--) alist = alist.Bind(vars[i], fresh[i]); // first occurrence shadows, as ASSOC does
            return (l[0], Lisp.List([.. fresh]), Unifier.Substitute(l[2], alist), Unifier.Substitute(l[3], alist));
        }

        static object ProcessPre(object pre)
        {
            if (pre is not Cons c) return pre;
            object pre1 = c.Car;
            // The Lisp source computes (cons (process-pre pre1) (process-pre (cdr pre))) and discards it;
            // only its error-signalling side effect is observable, so it is reproduced here.
            if (pre1 is Cons || Lisp.IsNil(pre1)) { ProcessPre(pre1); ProcessPre(c.Cdr); }
            if (pre1 is Symbol s)
            {
                if (!s.IsKeyword)
                    switch (s.Name)
                    {
                        case "OR":
                            return new Cons(s, ProcessPre(c.Cdr));
                        case "IMPLY":
                            if (Lisp.Length(pre) != 3) throw new DomainParseException($"Ill-formed IMPLY expression: {SExprPrinter.Prin1(pre)}", null, 0);
                            return new Cons(s, ProcessPre(c.Cdr));
                        // input.lisp's (shop-forall forall) case names SHOP3.THEOREM-PROVER:SHOP-FORALL, which a
                        // SHOP-USER domain cannot write unqualified: only FORALL is a connective here.
                        case "FORALL":
                        {
                            var (op, vlist, cond, conseq) = RenameForall(c);
                            return Lisp.List(op, vlist, ProcessPre(cond), ProcessPre(conseq));
                        }
                    }
                else if (s.Name == "FIRST")
                    return new Cons(s, ProcessPre(c.Cdr));
            }
            return pre;
        }

        static object ProcessAddOrDelete(object expr)
        {
            if (expr is not Cons c) return expr; // atom: meta predicates such as ASSERT
            object expr1 = c.Car;
            if (expr1 is Cons || Lisp.IsNil(expr1)) { ProcessAddOrDelete(expr1); ProcessAddOrDelete(c.Cdr); } // discarded in Lisp
            if (expr1 is Symbol { IsKeyword: false, Name: "FORALL" }) // SHOP-FORALL: see ProcessPre
            {
                var (op, vlist, cond, conseq) = RenameForall(c);
                return Lisp.List(op, vlist, ProcessPre(cond), ProcessAddOrDelete(conseq));
            }
            return expr;
        }
    }
}
