using System.Text;
using Shop3.Syntax;

namespace Shop3.Evaluation;

/// <summary>Evaluates the supported Lisp subset; validates that domain expressions stay within it.</summary>
internal sealed class Evaluator(FunctionRegistry functions)
{
    static readonly HashSet<string> SpecialForms =
        ["QUOTE", "FUNCTION", "IF", "WHEN", "UNLESS", "AND", "OR", "PROGN", "CALL"];

    static readonly HashSet<string> Forbidden =
        ["LET", "LET*", "SETF", "SETQ", "DEFUN", "DEFPARAMETER", "DEFVAR", "LAMBDA", "LOOP"];

    static readonly Dictionary<string, LispFunction> Builtins = BuildBuiltins();

    public FunctionRegistry Functions { get; } = functions;

    /// <summary>Names the evaluator handles itself (built-ins, special and forbidden forms): a registered function by that name is never called.</summary>
    internal static bool IsReservedName(string upperName) =>
        Builtins.ContainsKey(upperName) || SpecialForms.Contains(upperName) || Forbidden.Contains(upperName)
        || upperName is "FUNCALL" or "APPLY";

    /// <summary>
    /// Names a domain may call as Lisp built-ins: the built-in functions, <c>FUNCALL</c>/<c>APPLY</c> and the allowed
    /// special forms. Unlike <see cref="IsReservedName"/>, forbidden forms (<c>SETF</c>, <c>LET</c>, ...) are excluded.
    /// </summary>
    internal static bool IsCallableName(string upperName) => IsReservedName(upperName) && !Forbidden.Contains(upperName);

    static object Truth(bool b) => b ? Symbol.T : Symbol.Nil;
    static bool IsTrue(object x) => !ReferenceEquals(x, Symbol.Nil);

    bool TryResolve(Symbol name, out LispFunction fn)
    {
        if (!name.IsKeyword && Builtins.TryGetValue(name.Name, out fn!)) return true;
        if (!name.IsKeyword && (name.Name is "FUNCALL" or "APPLY"))
        {
            fn = name.Name == "FUNCALL"
                ? args => Funcall(NeedArg("FUNCALL", args, 0), args[1..])
                : args => Funcall(NeedArg("APPLY", args, 0), SpreadApply(args));
            return true;
        }
        return Functions.TryGet(name, out fn!);
    }

    static object NeedArg(string name, object[] args, int i) =>
        i < args.Length ? args[i] : throw new ShopEvaluationException($"{name}: too few arguments");

    static object[] SpreadApply(object[] args)
    {
        if (args.Length < 2) throw new ShopEvaluationException("APPLY: too few arguments");
        var list = new List<object>(args[1..^1]);
        object last = args[^1];
        if (!Lisp.IsList(last)) throw new ShopEvaluationException("APPLY: last argument must be a list");
        list.AddRange(Lisp.Iterate(last));
        return [.. list];
    }

    /// <summary>Calls a function designator: a callable from <c>#'f</c>, or a symbol naming a function.</summary>
    public object Funcall(object fn, params object[] args)
    {
        switch (fn)
        {
            case LispFunction f: return f(args);
            case Symbol s when TryResolve(s, out var g): return g(args);
            case Symbol s: throw new ShopEvaluationException($"undefined function: {s.Name}");
            default: throw new ShopEvaluationException($"not a function: {SExprPrinter.Print(fn)}");
        }
    }

    public object Eval(object expr)
    {
        switch (expr)
        {
            case Symbol s:
                // A variable left after substitution is unbound: SBCL signals "The variable ?X is unbound" (final review C2).
                // A quoted variable never gets here: QUOTE returns its argument unevaluated.
                if (s.IsKeyword || ReferenceEquals(s, Symbol.T) || ReferenceEquals(s, Symbol.Nil)) return s;
                throw new ShopEvaluationException($"unbound variable: {s.Name}");
            case Cons c:
                return EvalCons(c);
            default:
                return expr;
        }
    }

    object EvalCons(Cons c)
    {
        if (c.Car is not Symbol head) throw new ShopEvaluationException($"invalid function form: {SExprPrinter.Print(c)}");
        var args = c.Cdr;
        switch (head.IsKeyword ? "" : head.Name)
        {
            case "QUOTE": return ((Cons)args).Car;
            case "FUNCTION": return FunctionObject(((Cons)args).Car);
            case "IF":
            {
                var a = (Cons)args;
                var rest = (Cons)a.Cdr;
                if (IsTrue(Eval(a.Car))) return Eval(rest.Car);
                return rest.Cdr is Cons e ? Eval(e.Car) : Symbol.Nil;
            }
            case "WHEN":
            {
                var a = (Cons)args;
                return IsTrue(Eval(a.Car)) ? EvalBody(a.Cdr) : Symbol.Nil;
            }
            case "UNLESS":
            {
                var a = (Cons)args;
                return IsTrue(Eval(a.Car)) ? Symbol.Nil : EvalBody(a.Cdr);
            }
            case "AND":
            {
                object r = Symbol.T;
                foreach (var f in Lisp.Iterate(args)) { r = Eval(f); if (!IsTrue(r)) return r; }
                return r;
            }
            case "OR":
                foreach (var f in Lisp.Iterate(args)) { var r = Eval(f); if (IsTrue(r)) return r; }
                return Symbol.Nil;
            case "PROGN": return EvalBody(args);
            case "CALL":
            {
                var a = (Cons)args;
                object fn = a.Car is Symbol { IsVariable: false, IsKeyword: false } s ? s : Eval(a.Car);
                return Funcall(fn, EvalArgs(a.Cdr));
            }
        }
        if (!TryResolve(head, out var fun)) throw new ShopEvaluationException($"undefined function: {head.Name}");
        return fun(EvalArgs(args));
    }

    object EvalBody(object forms)
    {
        object r = Symbol.Nil;
        foreach (var f in Lisp.Iterate(forms)) r = Eval(f);
        return r;
    }

    object[] EvalArgs(object args) => [.. Lisp.Iterate(args).Select(Eval)];

    object FunctionObject(object designator)
    {
        if (designator is Symbol s && TryResolve(s, out var f)) return f;
        throw new ShopEvaluationException($"undefined function: {SExprPrinter.Print(designator)}");
    }

    // ---- validation ----

    /// <summary>
    /// Checks that <paramref name="expr"/> is in the supported subset. A failure reports the source position of the
    /// offending form or, for an atom (which has none), of <paramref name="enclosing"/>.
    /// </summary>
    public void Validate(object expr, string context, object? enclosing = null)
    {
        switch (expr)
        {
            case Symbol s:
                if (s.IsVariable || s.IsKeyword || ReferenceEquals(s, Symbol.T) || ReferenceEquals(s, Symbol.Nil)) return;
                throw Fail($"unsupported Lisp form: symbol {s.Name} (only variables, keywords, T and NIL may be evaluated)", context, expr, enclosing);
            case Cons c:
                ValidateCons(c, context, enclosing);
                return;
        }
    }

    void ValidateCons(Cons c, string context, object? enclosing)
    {
        if (!Lisp.IsList(c)) throw Fail("unsupported Lisp form: dotted list", context, c, enclosing);
        if (c.Car is not Symbol { IsKeyword: false } head)
            throw Fail($"unsupported Lisp form: {SExprPrinter.Print(c)}", context, c, enclosing);
        object? here = SourcePositions.TryGet(c, out _) ? c : enclosing;
        string name = head.Name;
        var args = Lisp.Iterate(c.Cdr).ToList();
        if (Forbidden.Contains(name)) throw Fail($"unsupported Lisp form: {name}", context, c, enclosing);
        switch (name)
        {
            case "QUOTE":
                Arity(name, args.Count, 1, 1, context, c, enclosing);
                return;
            case "FUNCTION":
                Arity(name, args.Count, 1, 1, context, c, enclosing);
                if (args[0] is not Symbol fs || !(IsKnown(fs)))
                    throw Fail($"unsupported Lisp form: (FUNCTION {SExprPrinter.Print(args[0])}) names an unknown function", context, c, enclosing);
                return;
            case "IF":
                Arity(name, args.Count, 2, 3, context, c, enclosing);
                break;
            case "WHEN": case "UNLESS":
                Arity(name, args.Count, 1, int.MaxValue, context, c, enclosing);
                break;
            case "CALL":
                Arity(name, args.Count, 1, int.MaxValue, context, c, enclosing);
                if (args[0] is Symbol { IsVariable: false, IsKeyword: false } fn)
                {
                    if (!IsKnown(fn)) throw Fail($"unknown function: {fn.Name}", context, c, enclosing);
                }
                else Validate(args[0], context, here);
                foreach (var a in args.Skip(1)) Validate(a, context, here);
                return;
            case "AND": case "OR": case "PROGN":
                break;
            case "FORMAT": case "ERROR":
                CheckFormat(name, args, context, c, enclosing);
                break;
            default:
                if (!IsKnown(head)) throw Fail($"unknown function: {name}", context, c, enclosing);
                break;
        }
        foreach (var a in args) Validate(a, context, here);
    }

    bool IsKnown(Symbol s) => !s.IsKeyword && (SpecialForms.Contains(s.Name) ? s.Name == "CALL" : TryResolve(s, out _));

    static void CheckFormat(string name, List<object> args, string context, Cons form, object? enclosing)
    {
        int ci = name == "FORMAT" ? 1 : 0;
        if (args.Count <= ci) throw Fail($"unsupported Lisp form: {name} needs a control string", context, form, enclosing);
        var ctl = args[ci];
        if (ctl is Symbol { IsVariable: true }) return;
        // (error 'condition-type initargs...): a condition type designator instead of a control string.
        if (name == "ERROR" && ctl is Cons { Car: Symbol { Name: "QUOTE" }, Cdr: Cons { Car: Symbol { IsKeyword: false } } }) return;
        if (ctl is not string fmt)
            throw Fail($"unsupported Lisp form: {name} control string must be a string literal", context, form, enclosing);
        int needed = 0;
        for (int i = 0; i < fmt.Length; i++)
        {
            if (fmt[i] != '~') continue;
            if (++i >= fmt.Length) throw Fail("unsupported Lisp form: format control string ends with ~", context, form, enclosing);
            switch (char.ToUpperInvariant(fmt[i]))
            {
                case 'A': case 'S': case 'D': needed++; break;
                case '%': case '~': break;
                default: throw Fail($"unsupported Lisp form: format directive ~{fmt[i]} (supported: ~A ~S ~D ~% ~~)", context, form, enclosing);
            }
        }
        if (args.Count - ci - 1 < needed)
            throw Fail($"unsupported Lisp form: {name} control string needs {needed} argument(s), got {args.Count - ci - 1}", context, form, enclosing);
    }

    static void Arity(string name, int n, int min, int max, string context, object form, object? enclosing)
    {
        if (n < min || n > max)
            throw Fail($"unsupported Lisp form: wrong number of arguments to {name}", context, form, enclosing);
    }

    static UnsupportedLispException Fail(string message, string context, object form, object? enclosing)
    {
        string? file = null;
        int line = 0;
        if (SourcePositions.TryGet(form, out var p) || (enclosing != null && SourcePositions.TryGet(enclosing, out p)))
            (file, line) = p;
        return new UnsupportedLispException($"{message} (in {context})", file, line);
    }

    // ---- builtins ----

    static Dictionary<string, LispFunction> BuildBuiltins()
    {
        var d = new Dictionary<string, LispFunction>();
        void Def(string n, LispFunction f) => d[n.ToUpperInvariant()] = f;

        Def("+", a => a.Length == 0 ? 0L : a.Skip(1).Aggregate(Num(a[0]), Numbers.Add));
        Def("*", a => a.Length == 0 ? 1L : a.Skip(1).Aggregate(Num(a[0]), Numbers.Mul));
        Def("-", a => a.Length switch
        {
            0 => throw new ShopEvaluationException("-: too few arguments"),
            1 => Numbers.Negate(Num(a[0])),
            _ => a.Skip(1).Aggregate(Num(a[0]), Numbers.Sub),
        });
        Def("/", a => a.Length switch
        {
            0 => throw new ShopEvaluationException("/: too few arguments"),
            1 => Numbers.Div(1L, Num(a[0])),
            _ => a.Skip(1).Aggregate(Num(a[0]), Numbers.Div),
        });
        Def("1+", a => Numbers.Add(Num(One("1+", a)), 1L));
        Def("1-", a => Numbers.Sub(Num(One("1-", a)), 1L));
        Def("max", a => Extremum("MAX", a, 1));
        Def("min", a => Extremum("MIN", a, -1));
        Def("float", a => Numbers.ToFloat(Num(One("FLOAT", a))));
        Def("abs", a => { var x = Num(One("ABS", a)); return Numbers.Compare(x, 0L) < 0 ? Numbers.Negate(x) : x; });

        Def("<", a => Chain("<", a, c => c < 0));
        Def("<=", a => Chain("<=", a, c => c <= 0));
        Def(">", a => Chain(">", a, c => c > 0));
        Def(">=", a => Chain(">=", a, c => c >= 0));
        Def("=", a => Chain("=", a, c => c == 0));
        Def("/=", a =>
        {
            if (a.Length == 0) throw new ShopEvaluationException("/=: too few arguments");
            foreach (var x in a) Num(x);
            for (int i = 0; i < a.Length; i++)
                for (int j = i + 1; j < a.Length; j++)
                    if (Numbers.NumEquals(a[i], a[j])) return Symbol.Nil;
            return Symbol.T;
        });

        Def("eq", a => Truth(Eq(Two("EQ", a, out var y), y)));
        Def("eql", a => Truth(Lisp.Eql(Two("EQL", a, out var y), y)));
        Def("equal", a => Truth(Lisp.Equal(Two("EQUAL", a, out var y), y)));
        Def("equalp", a => Truth(Lisp.EqualP(Two("EQUALP", a, out var y), y)));
        Def("not", a => Truth(!IsTrue(One("NOT", a))));
        Def("null", a => Truth(!IsTrue(One("NULL", a))));

        Def("member", a =>
        {
            var item = Two("MEMBER", a, out var list);
            for (object l = list; l is Cons c; l = c.Cdr)
                if (Lisp.Eql(item, c.Car)) return c;
            return Symbol.Nil;
        });
        Def("cons", a => { var x = Two("CONS", a, out var y); return new Cons(x, y); });
        Def("list", a => Lisp.List(a));
        Def("list*", a => a.Length == 0 ? throw new ShopEvaluationException("LIST*: too few arguments") : Lisp.ListStar(a));
        Def("car", a => Car("CAR", One("CAR", a)));
        Def("cdr", a => Cdr("CDR", One("CDR", a)));
        Def("first", a => Car("FIRST", One("FIRST", a)));
        Def("second", a => Car("SECOND", Cdr("SECOND", One("SECOND", a))));
        Def("third", a => Car("THIRD", Cdr("THIRD", Cdr("THIRD", One("THIRD", a)))));
        Def("rest", a => Cdr("REST", One("REST", a)));
        Def("length", a => One("LENGTH", a) switch
        {
            string s => (long)s.Length,
            var l when Lisp.IsList(l) => (long)Lisp.Length(l),
            var l => throw new ShopEvaluationException($"LENGTH: not a sequence: {SExprPrinter.Print(l)}"),
        });
        Def("append", a =>
        {
            if (a.Length == 0) return Symbol.Nil;
            object result = a[^1];
            for (int i = a.Length - 2; i >= 0; i--)
            {
                if (!Lisp.IsList(a[i])) throw new ShopEvaluationException($"APPEND: not a list: {SExprPrinter.Print(a[i])}");
                foreach (var x in Lisp.Iterate(a[i]).Reverse()) result = new Cons(x, result);
            }
            return result;
        });
        Def("reverse", a =>
        {
            var l = One("REVERSE", a);
            return Lisp.IsList(l) ? Lisp.Reverse(l) : throw new ShopEvaluationException($"REVERSE: not a list: {SExprPrinter.Print(l)}");
        });
        Def("nth", a =>
        {
            var n = Two("NTH", a, out var list);
            if (n is not long idx || idx < 0) throw new ShopEvaluationException("NTH: index must be a non-negative integer");
            for (; idx > 0; idx--) list = Cdr("NTH", list);
            return Car("NTH", list);
        });
        Def("format", Format);
        Def("error", a =>
        {
            // (error 'type ...) signals a condition of that type; its :report function is not run.
            if (a.Length > 0 && a[0] is Symbol { IsKeyword: false } type && !ReferenceEquals(type, Symbol.Nil))
                throw new ShopEvaluationException($"error of type {type.Name}");
            if (a.Length == 0 || a[0] is not string fmt) throw new ShopEvaluationException("ERROR");
            throw new ShopEvaluationException(FormatString(fmt, a[1..]));
        });
        return d;
    }

    static object Num(object x) => Numbers.IsNumber(x) ? x : throw new ShopEvaluationException($"not a number: {SExprPrinter.Print(x)}");

    static object One(string n, object[] a) =>
        a.Length == 1 ? a[0] : throw new ShopEvaluationException($"{n}: expected 1 argument, got {a.Length}");

    static object Two(string n, object[] a, out object second)
    {
        if (a.Length != 2) throw new ShopEvaluationException($"{n}: expected 2 arguments, got {a.Length}");
        second = a[1];
        return a[0];
    }

    static bool Eq(object a, object b) => ReferenceEquals(a, b) || (a is long x && b is long y && x == y);

    static object Car(string n, object x) => x switch
    {
        Cons c => c.Car,
        Symbol s when ReferenceEquals(s, Symbol.Nil) => Symbol.Nil,
        _ => throw new ShopEvaluationException($"{n}: not a list: {SExprPrinter.Print(x)}"),
    };

    static object Cdr(string n, object x) => x switch
    {
        Cons c => c.Cdr,
        Symbol s when ReferenceEquals(s, Symbol.Nil) => Symbol.Nil,
        _ => throw new ShopEvaluationException($"{n}: not a list: {SExprPrinter.Print(x)}"),
    };

    static object Chain(string n, object[] a, Func<int, bool> ok)
    {
        if (a.Length == 0) throw new ShopEvaluationException($"{n}: too few arguments");
        foreach (var x in a) Num(x);
        for (int i = 0; i + 1 < a.Length; i++)
            if (!ok(Numbers.Compare(a[i], a[i + 1]))) return Symbol.Nil;
        return Symbol.T;
    }

    static object Extremum(string n, object[] a, int sign)
    {
        if (a.Length == 0) throw new ShopEvaluationException($"{n}: too few arguments");
        var best = Num(a[0]);
        foreach (var x in a.Skip(1))
            if (Numbers.Compare(Num(x), best) * sign > 0) best = x;
        return best;
    }

    static object Format(object[] a)
    {
        if (a.Length < 2 || a[1] is not string fmt) throw new ShopEvaluationException("FORMAT: expected destination and control string");
        string s = FormatString(fmt, a[2..]);
        if (ReferenceEquals(a[0], Symbol.Nil)) return s;
        if (ReferenceEquals(a[0], Symbol.T)) { Console.Out.Write(s); return Symbol.Nil; }
        throw new ShopEvaluationException("FORMAT: unsupported destination");
    }

    /// <summary>Formats a control string with the supported directives (~A ~S ~D ~% ~~), as FORMAT NIL does.</summary>
    public static string FormatControl(string control, params object[] args) => FormatString(control, args);

    static string FormatString(string fmt, object[] args)
    {
        var sb = new StringBuilder();
        int next = 0;
        object Arg() => next < args.Length ? args[next++] : throw new ShopEvaluationException("FORMAT: too few arguments");
        for (int i = 0; i < fmt.Length; i++)
        {
            char ch = fmt[i];
            if (ch != '~') { sb.Append(ch); continue; }
            if (++i >= fmt.Length) throw new ShopEvaluationException("FORMAT: dangling ~");
            switch (char.ToUpperInvariant(fmt[i]))
            {
                case 'A': sb.Append(SExprPrinter.Print(Arg())); break;
                case 'S': sb.Append(SExprPrinter.Prin1(Arg())); break;
                case 'D': sb.Append(SExprPrinter.Print(Arg())); break;
                case '%': sb.Append('\n'); break;
                case '~': sb.Append('~'); break;
                default: throw new ShopEvaluationException($"FORMAT: unsupported directive ~{fmt[i]}");
            }
        }
        return sb.ToString();
    }
}
