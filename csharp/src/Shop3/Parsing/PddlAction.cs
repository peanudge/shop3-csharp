using Shop3.Model;
using Shop3.Syntax;

namespace Shop3.Parsing;

/// <summary>
/// PDDL <c>:action</c> and <c>:types</c> domain items (pddl.lisp <c>parse-domain-item :action</c>,
/// <c>process-action</c>, <c>translate-precondition</c>, <c>translate-effect</c>, <c>parse-domain-item :types</c>),
/// translated to SHOP3 operator form, and the ActionSchema rules R1/R2/R3a (spec §4.3).
/// <para>
/// Deliberate difference from the Lisp original: a typed parameter <c>?x - t</c> becomes the plain atom
/// <c>(t ?x)</c> at the front of the precondition, not an <c>enforce</c>, so an ill-typed call makes the action
/// inapplicable instead of signalling an error.
/// </para>
/// </summary>
internal static class PddlAction
{
    /// <summary>An ActionSchema rule violation. Each caller maps it to its own exception type.</summary>
    internal sealed class RuleViolation(string message) : Exception(message);

    static readonly Symbol And = Symbol.Intern("AND"), Or = Symbol.Intern("OR"), Not = Symbol.Intern("NOT"),
        Imply = Symbol.Intern("IMPLY"), Exists = Symbol.Intern("EXISTS"), Forall = Symbol.Intern("FORALL"),
        Object = Symbol.Intern("OBJECT"), Either = Symbol.Intern("EITHER"), X = Symbol.Intern("?X");

    static readonly HashSet<string> ForbiddenPlain =
        ["EVAL", "CALL", "ASSIGN", "ASSIGN*", "SETOF", "BAGOF", "SORT-BY", "%CUT%", "ENFORCE"];

    static readonly HashSet<string> ForbiddenKeyword = ["EXTERNAL", "SORT-BY", "FIRST", "RANDOM"];

    static readonly HashSet<string> ForbiddenEffect = ["WHEN", "ASSIGN"];

    /// <summary>
    /// Comparison atoms. SHOP3 gives them no built-in meaning in a precondition (upstream <c>pddl-domain</c> adds an
    /// equality axiom), so an action rejects them rather than silently treating them as facts.
    /// </summary>
    static readonly HashSet<string> Comparisons = ["=", "<", ">", "<=", ">="];

    /// <summary>PDDL numeric-fluent updates: SHOP3 operators have no counterpart.</summary>
    static readonly HashSet<string> FluentUpdates = ["INCREASE", "DECREASE", "SCALE-UP", "SCALE-DOWN"];

    static DomainParseException Error(string message) => new(message, null, 0);

    static string P(object x) => SExprPrinter.Prin1(x);

    // ---- :action ----

    /// <summary>
    /// Translates <c>(:action name :parameters … :precondition … :effect … [:cost …])</c> into an
    /// <see cref="OperatorDef"/> of kind <see cref="OperatorKind.Action"/>, in the raw form a <c>:operator</c> item
    /// has before <c>process-operator</c>. <paramref name="name"/> gets <c>!</c> prepended when missing.
    /// </summary>
    public static OperatorDef Translate(object actionItem, out Symbol name)
    {
        var l = Lisp.Iterate(actionItem).ToList();
        if (l.Count < 2 || l[1] is not Symbol { IsKeyword: false, IsVariable: false } raw || Lisp.IsNil(raw))
            throw Error($"mal-formed action {P(actionItem)}: expected (:action name :parameters ... :precondition ... :effect ...)");
        name = raw.Name.StartsWith('!') ? raw : Symbol.Intern("!" + raw.Name);

        object parameters = Symbol.Nil, precondition = Symbol.Nil, effect = Symbol.Nil, cost = 1.0f;
        var rest = l.Skip(2).ToList();
        if (rest.Count % 2 != 0) throw Error($"odd number of keyword arguments in {P(actionItem)}");
        var seen = new HashSet<string>();
        for (int i = 0; i < rest.Count; i += 2)
        {
            if (rest[i] is not Symbol { IsKeyword: true } k) throw Error($"malformed keyword argument {P(rest[i])} in {P(actionItem)}");
            if (!seen.Add(k.Name)) continue; // first occurrence wins, as in a Lisp &key list
            switch (k.Name)
            {
                case "PARAMETERS": parameters = rest[i + 1]; break;
                case "PRECONDITION": precondition = rest[i + 1]; break;
                case "EFFECT": effect = rest[i + 1]; break;
                case "COST": cost = rest[i + 1]; break;
                default: throw Error($"unknown keyword :{k.Name} in action {P(name)}; expected :parameters, :precondition, :effect or :cost");
            }
        }

        var typed = ParseTypedList(parameters, "parameter");
        var paramVars = new List<object>();
        var pre = new List<object>();
        foreach (var (v, type) in typed)
        {
            if (v is not Symbol { IsVariable: true } pv) throw Error($"action parameter {P(v)} of {P(name)} is not a variable");
            if (paramVars.Contains(pv)) throw Error($"action parameter {P(pv)} of {P(name)} appears twice");
            paramVars.Add(pv);
            if (TypeAtom(pv, type) is { } atom) pre.Add(atom);
        }
        pre.AddRange(Conjuncts(TranslatePre(precondition)));

        var del = new List<object>();
        var add = new List<object>();
        TranslateEffect(effect, del, add, insideForall: false);

        var head = new Cons(name, Lisp.List([.. paramVars]));
        object preList = Lisp.List([.. pre]), delList = Lisp.List([.. del]), addList = Lisp.List([.. add]);
        try
        {
            CheckActionRules(head, preList, delList, addList, cost);
        }
        catch (RuleViolation e)
        {
            throw Error($"action {P(name)}: {e.Message}");
        }
        return new OperatorDef(head, preList, delList, addList, cost) { Kind = OperatorKind.Action };
    }

    /// <summary>pddl.lisp <c>parse-typed-list</c>: items, each with its type, or null when untyped.</summary>
    static List<(object Item, Symbol? Type)> ParseTypedList(object typedList, string what)
    {
        if (!Lisp.IsList(typedList)) throw Error($"expected a typed list of {what}s, got {P(typedList)}");
        var l = Lisp.Iterate(typedList).ToList();
        var result = new List<(object, Symbol?)>();
        int pending = 0;
        for (int i = 0; i < l.Count; i++)
        {
            if (l[i] is Symbol { IsKeyword: false, Name: "-" })
            {
                if (i + 1 >= l.Count) throw Error($"missing type after - in {P(typedList)}");
                var t = l[++i];
                if (t is Cons { Car: var h } && ReferenceEquals(h, Either))
                    throw Error($"(EITHER ...) types are not supported: {P(t)}");
                if (t is not Symbol { IsKeyword: false, IsVariable: false } type || Lisp.IsNil(type))
                    throw Error($"a type must be a symbol, got {P(t)} in {P(typedList)}");
                for (int j = result.Count - pending; j < result.Count; j++) result[j] = (result[j].Item1, type);
                pending = 0;
            }
            else
            {
                result.Add((l[i], null));
                pending++;
            }
        }
        return result;
    }

    /// <summary>pddl.lisp <c>of-type-exprs</c>: <c>(t ?x)</c>; none for an untyped or <c>object</c> item.</summary>
    static object? TypeAtom(Symbol v, Symbol? type) =>
        type is null || ReferenceEquals(type, Object) ? null : Lisp.List(type, v);

    /// <summary>The bounds of a quantifier: one type atom, <c>(and atoms…)</c>, or <c>(and)</c> when untyped.</summary>
    static (object Vars, object Bounds, List<object> Atoms) Quantified(Cons expr)
    {
        var parts = Lisp.Iterate(expr).ToList();
        if (parts.Count != 3) throw Error($"ill-formed {P(parts[0])} expression {P(expr)}: expected ({P(parts[0])} (typed variables) body)");
        var vars = new List<object>();
        var atoms = new List<object>();
        foreach (var (v, type) in ParseTypedList(parts[1], "quantified variable"))
        {
            if (v is not Symbol { IsVariable: true } sv) throw Error($"{P(v)} in {P(expr)} is not a variable");
            vars.Add(sv);
            if (TypeAtom(sv, type) is { } atom) atoms.Add(atom);
        }
        object bounds = atoms.Count == 1 ? atoms[0] : new Cons(And, Lisp.List([.. atoms]));
        return (Lisp.List([.. vars]), bounds, atoms);
    }

    /// <summary>translate-precondition: PDDL and/or/not/imply/exists/forall are SHOP3 connectives of the same shape.</summary>
    static object TranslatePre(object expr)
    {
        if (Lisp.IsNil(expr)) return Symbol.Nil;
        if (expr is not Cons { Car: var h } c) throw Error($"ill-formed precondition {P(expr)}");
        if (ReferenceEquals(h, And) || ReferenceEquals(h, Or))
            return new Cons(h, Lisp.List([.. Lisp.Iterate(c.Cdr).Select(TranslatePre)]));
        if (ReferenceEquals(h, Not))
        {
            if (Lisp.Length(c) != 2) throw Error($"ill-formed NOT expression {P(expr)}");
            return Lisp.List(Not, TranslatePre(((Cons)c.Cdr).Car));
        }
        if (ReferenceEquals(h, Imply))
        {
            if (Lisp.Length(c) != 3) throw Error($"ill-formed IMPLY expression {P(expr)}");
            var args = Lisp.Iterate(c.Cdr).ToList();
            return Lisp.List(Imply, TranslatePre(args[0]), TranslatePre(args[1]));
        }
        if (ReferenceEquals(h, Exists) || ReferenceEquals(h, Forall))
        {
            var (vars, bounds, atoms) = Quantified(c);
            if (ReferenceEquals(h, Forall) && atoms.Count != Lisp.Length(vars))
                throw Error($"every FORALL variable needs a type (other than object) to bound it: {P(expr)}");
            return Lisp.List(h, vars, bounds, TranslatePre(Lisp.Iterate(c).ElementAt(2)));
        }
        return expr; // an atom, or a construct that CheckActionRules rejects
    }

    /// <summary>The top-level conjuncts of a translated precondition, with nested <c>and</c> flattened.</summary>
    static IEnumerable<object> Conjuncts(object pre)
    {
        if (Lisp.IsNil(pre)) yield break;
        if (pre is Cons { Car: var h } c && ReferenceEquals(h, And))
        {
            foreach (var a in Lisp.Iterate(c.Cdr))
                foreach (var x in Conjuncts(a)) yield return x;
            yield break;
        }
        yield return pre;
    }

    /// <summary>translate-effect, split into SHOP3 delete and add lists.</summary>
    static void TranslateEffect(object expr, List<object> del, List<object> add, bool insideForall)
    {
        if (Lisp.IsNil(expr)) return;
        if (expr is not Cons { Car: var h } c) throw Error($"ill-formed effect {P(expr)}");
        if (ReferenceEquals(h, And))
        {
            foreach (var e in Lisp.Iterate(c.Cdr)) TranslateEffect(e, del, add, insideForall);
            return;
        }
        if (ReferenceEquals(h, Not))
        {
            if (Lisp.Length(c) != 2 || ((Cons)c.Cdr).Car is not Cons { Car: Symbol s } atom || IsConnective(s))
                throw Error($"NOT in an effect must wrap a single atom: {P(expr)}");
            del.Add(atom);
            return;
        }
        if (ReferenceEquals(h, Forall))
        {
            if (insideForall) throw Error($"nested FORALL effects are not supported: {P(expr)}");
            var (vars, bounds, atoms) = Quantified(c);
            if (atoms.Count != Lisp.Length(vars))
                throw Error($"every FORALL variable in an effect needs a type (other than object) to bound it: {P(expr)}");
            var innerDel = new List<object>();
            var innerAdd = new List<object>();
            TranslateEffect(Lisp.Iterate(c).ElementAt(2), innerDel, innerAdd, insideForall: true);
            if (innerDel.Count > 0) del.Add(Lisp.List(Forall, vars, bounds, Lisp.List([.. innerDel])));
            if (innerAdd.Count > 0) add.Add(Lisp.List(Forall, vars, bounds, Lisp.List([.. innerAdd])));
            return;
        }
        if (h is Symbol { IsKeyword: false } f && FluentUpdates.Contains(f.Name))
            throw Error($"numeric fluent updates ({f.Name}) are not supported in an action effect: {P(expr)}");
        add.Add(expr); // an atom, or a construct that CheckActionRules rejects
    }

    static bool IsConnective(Symbol s) =>
        ReferenceEquals(s, And) || ReferenceEquals(s, Or) || ReferenceEquals(s, Not) || ReferenceEquals(s, Imply)
        || ReferenceEquals(s, Exists) || ReferenceEquals(s, Forall);

    // ---- ActionSchema rules ----

    /// <summary>
    /// The definition-time ActionSchema rules (spec §4.3) on an action in SHOP3 operator form: R3a (no evaluated,
    /// external, ordering or cut forms, no variable predicate, no <c>when</c>/<c>assign</c> effect), R1 (every
    /// free variable is a parameter) and R2 (every parameter occurs in a positive top-level atom of the
    /// precondition; comparison atoms do not count, and R3a rejects them anyway). The cost expression is checked
    /// by R1 too. The head's name must not start with <c>!!</c> (an internal operator) and must list each
    /// parameter once. Throws <see cref="RuleViolation"/>.
    /// </summary>
    internal static void CheckActionRules(object head, object pre, object del, object add, object? cost = null)
    {
        if (head is not Cons { Car: Symbol { IsKeyword: false } name } hc)
            throw new RuleViolation($"the head {P(head)} must be (name ?param ...)");
        if (name.Name.StartsWith("!!", StringComparison.Ordinal))
            throw new RuleViolation($"an action name must not start with !! ({P(name)}): !! marks an internal operator, which the goal-task solver never uses");
        var parameters = new HashSet<Symbol>();
        foreach (var p in Lisp.Iterate(hc.Cdr))
        {
            if (p is not Symbol { IsVariable: true } v)
                throw new RuleViolation($"the head {P(head)} must list only parameter variables, not {P(p)}");
            if (!parameters.Add(v))
                throw new RuleViolation($"parameter {P(v)} appears twice in the head {P(head)}");
        }

        // R3a, collecting free variables for R1 along the way.
        var free = new List<Symbol>();
        CheckLogical(pre, [], free);
        foreach (var list in new[] { del, add }) CheckEffects(list, free);
        if (cost is not null) CollectVariables(cost, [], free);

        // R1
        var unbound = free.Where(v => !parameters.Contains(v)).Distinct().ToList();
        if (unbound.Count > 0)
            throw new RuleViolation(
                $"{string.Join(" ", unbound.Select(P))} {(unbound.Count > 1 ? "are not parameters" : "is not a parameter")}; "
                + "every variable must be a parameter, or be introduced by EXISTS or FORALL");

        // R2
        var looked = new HashSet<Symbol>();
        foreach (var g in TopGoals(pre))
            if (g is Cons { Car: Symbol s } atom && !s.IsVariable && !s.IsKeyword && !IsConnective(s)
                && !ForbiddenPlain.Contains(s.Name) && !Comparisons.Contains(s.Name))
                CollectVariables(atom.Cdr, [], looked);
        var missing = Lisp.Iterate(hc.Cdr).Cast<Symbol>().Where(v => !looked.Contains(v)).ToList();
        if (missing.Count > 0)
            throw new RuleViolation(
                $"parameter{(missing.Count > 1 ? "s" : "")} {string.Join(" ", missing.Select(P))} "
                + $"{(missing.Count > 1 ? "do" : "does")} not appear in a positive atom of the precondition's top-level conjunction: give it a type, or add an atom that looks it up");
    }

    /// <summary>The goals of a precondition's top-level conjunction: a goal list or <c>(and …)</c>, flattened.</summary>
    static IEnumerable<object> TopGoals(object pre)
    {
        if (Lisp.IsNil(pre)) yield break;
        if (pre is Cons { Car: Cons })
        {
            foreach (var g in Lisp.Iterate(pre))
                foreach (var x in TopGoals(g)) yield return x;
            yield break;
        }
        if (pre is Cons { Car: var h } c && ReferenceEquals(h, And))
        {
            foreach (var g in Lisp.Iterate(c.Cdr))
                foreach (var x in TopGoals(g)) yield return x;
            yield break;
        }
        yield return pre;
    }

    static void CheckLogical(object expr, HashSet<Symbol> bound, List<Symbol> free)
    {
        if (Lisp.IsNil(expr)) return;
        if (expr is not Cons c) throw new RuleViolation($"ill-formed precondition {P(expr)}");
        if (c.Car is Cons || Lisp.IsNil(c.Car)) // an implicit conjunction (goal list)
        {
            foreach (var g in Lisp.Iterate(c)) CheckLogical(g, bound, free);
            return;
        }
        if (c.Car is not Symbol s) throw new RuleViolation($"ill-formed precondition {P(expr)}");
        CheckForbidden(s, expr);
        if (!s.IsKeyword && Comparisons.Contains(s.Name))
            throw new RuleViolation(
                $"the comparison {P(expr)} is not allowed in an action precondition: SHOP3 gives {P(s)} no built-in meaning here. "
                + "Use a static fact instead, e.g. (different ?a ?b) listed in the problem for each pair that differs");
        if (ReferenceEquals(s, Imply))
            throw new RuleViolation(
                $"IMPLY is not allowed in an action precondition: the classical solver cannot plan with it. "
                + $"Write (imply a b) as (or (not a) b), with each NOT around a single atom: {P(expr)}");
        if (ReferenceEquals(s, Not)
            && (Lisp.Length(c) != 2 || ((Cons)c.Cdr).Car is not Cons { Car: Symbol { IsKeyword: false } a } || IsConnective(a)))
            throw new RuleViolation(
                $"NOT in an action precondition may only wrap a single atom, as the classical solver negates only atoms; "
                + $"move the NOT inward (e.g. (not (and a b)) as (or (not a) (not b))): {P(expr)}");
        if (ReferenceEquals(s, And) || ReferenceEquals(s, Or) || ReferenceEquals(s, Not))
        {
            foreach (var g in Lisp.Iterate(c.Cdr)) CheckLogical(g, bound, free);
            return;
        }
        if (ReferenceEquals(s, Exists) || ReferenceEquals(s, Forall))
        {
            var parts = Lisp.Iterate(c).ToList();
            if (parts.Count != 4 || !Lisp.IsList(parts[1]) || !Lisp.Iterate(parts[1]).All(v => v is Symbol { IsVariable: true }))
                throw new RuleViolation($"ill-formed {s.Name} expression {P(expr)}: expected ({s.Name} (?vars) bounds condition)");
            var inner = new HashSet<Symbol>(bound);
            foreach (Symbol v in Lisp.Iterate(parts[1])) inner.Add(v);
            CheckLogical(parts[2], inner, free);
            CheckLogical(parts[3], inner, free);
            return;
        }
        CollectVariables(c.Cdr, bound, free);
    }

    static void CheckEffects(object list, List<Symbol> free)
    {
        if (!Lisp.IsList(list)) throw new RuleViolation($"an effect list must be a list of atoms, got {P(list)}");
        foreach (var e in Lisp.Iterate(list))
        {
            if (e is not Cons { Car: Symbol s } c) throw new RuleViolation($"ill-formed effect {P(e)}");
            if (!s.IsKeyword && ForbiddenEffect.Contains(s.Name))
                throw new RuleViolation($"{s.Name} effects are not allowed in an action: {P(e)}");
            if (ReferenceEquals(s, Forall))
            {
                var parts = Lisp.Iterate(c).ToList();
                if (parts.Count != 4 || !Lisp.IsList(parts[1]) || !Lisp.Iterate(parts[1]).All(v => v is Symbol { IsVariable: true }))
                    throw new RuleViolation($"ill-formed FORALL effect {P(e)}: expected (FORALL (?vars) bounds (atoms...))");
                var bound = new HashSet<Symbol>(Lisp.Iterate(parts[1]).Cast<Symbol>());
                CheckLogical(parts[2], bound, free);
                if (!Lisp.IsList(parts[3])) throw new RuleViolation($"ill-formed FORALL effect {P(e)}: the last part must be a list of atoms");
                foreach (var a in Lisp.Iterate(parts[3]))
                {
                    if (a is not Cons { Car: Symbol inner } ac || inner.IsKeyword || IsConnective(inner) || ForbiddenEffect.Contains(inner.Name))
                        throw new RuleViolation($"a FORALL effect may contain only atoms, not {P(a)}");
                    CheckForbidden(inner, a);
                    CollectVariables(ac.Cdr, bound, free);
                }
                continue;
            }
            if (IsConnective(s)) throw new RuleViolation($"{s.Name} is not allowed as an effect: {P(e)}");
            CheckForbidden(s, e);
            CollectVariables(c.Cdr, [], free);
        }
    }

    static void CheckForbidden(Symbol s, object expr)
    {
        if (s.IsVariable)
            throw new RuleViolation($"variable predicate {P(s)} is not allowed in an action: {P(expr)}");
        if (s.IsKeyword ? ForbiddenKeyword.Contains(s.Name) : ForbiddenPlain.Contains(s.Name))
            throw new RuleViolation($"{P(s)} is not allowed in an action (only fixed facts): {P(expr)}");
    }

    static void CollectVariables<T>(object tree, HashSet<Symbol> bound, T into) where T : ICollection<Symbol>
    {
        switch (tree)
        {
            case Symbol { IsVariable: true } v when !bound.Contains(v):
                into.Add(v);
                break;
            case Cons c:
                CollectVariables(c.Car, bound, into);
                CollectVariables(c.Cdr, bound, into);
                break;
        }
    }

    // ---- :types ----

    /// <summary>
    /// pddl.lisp <c>parse-domain-item :types</c>: <c>(:types a b - c …)</c> yields <c>(:- (c ?x) (a ?x))</c> for
    /// each subtype, in source order. A supertype of <c>object</c> and an untyped trailing name yield nothing.
    /// </summary>
    public static IEnumerable<object> TypeAxioms(object typesItem)
    {
        var rest = typesItem is Cons c ? c.Cdr : Symbol.Nil;
        if (!Lisp.Iterate(rest).All(x => x is Symbol { IsKeyword: false, IsVariable: false }))
            throw Error($"every element of {P(typesItem)} must be a type name");
        var result = new List<object>();
        foreach (var (type, super) in ParseTypedList(rest, "type"))
            if (super is not null && !ReferenceEquals(super, Object))
                result.Add(Lisp.List(Symbol.Keyword("-"), Lisp.List(super, X), Lisp.List(type, X)));
        return result;
    }
}
