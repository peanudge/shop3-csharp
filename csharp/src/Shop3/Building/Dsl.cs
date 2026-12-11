using System.Collections;
using System.Runtime.CompilerServices;
using Shop3.Evaluation;
using Shop3.Syntax;
using L = Shop3.Syntax.Lisp;

namespace Shop3.Building;

// The builder wrappers. Each holds the S-expression it denotes (exactly what the text reader would produce for the
// same construct), so a built domain goes through the same parser pipeline as a .lisp one. A wrapper's Sexpr may
// contain C# lambdas (LambdaRef) until DomainBuilder.Build names them.

/// <summary>
/// A term: a symbol, number, string, variable or list. Implicit conversions: <c>string</c> → symbol (upper-cased;
/// a leading <c>:</c> makes a keyword), <c>int</c>/<c>long</c> → Lisp integer, <c>float</c> (<c>1f</c>) → Lisp
/// single-float (the text <c>1.0</c>), <c>double</c> (<c>1.0</c>) → Lisp double-float (the text <c>1.0d0</c>).
/// Use <see cref="Dsl.Var"/> for variables and <see cref="Dsl.Str"/> for Lisp strings.
/// <para>Limitation: an unsuffixed C# literal such as <c>2.5</c> is a <c>double</c>, i.e. the text <c>2.5d0</c>, not
/// the text <c>2.5</c>; costs and comparisons then differ in precision from a .lisp domain that writes <c>2.5</c>.
/// Write <c>2.5f</c> to mirror the text.</para>
/// </summary>
public readonly record struct Term(object Sexpr)
{
    /// <summary>A symbol (upper-cased); <c>":name"</c> is a keyword. A leading <c>?</c> is rejected: use <see cref="Dsl.Var"/>.</summary>
    public static implicit operator Term(string symbol) => new(Dsl.ToSymbol(symbol, "symbol"));
    /// <summary>A Lisp integer.</summary>
    public static implicit operator Term(long n) => new(n);
    /// <summary>A Lisp integer.</summary>
    public static implicit operator Term(int n) => new((long)n);
    /// <summary>A Lisp double-float (text <c>1.0d0</c>).</summary>
    public static implicit operator Term(double n) => new(n);
    /// <summary>A Lisp single-float (text <c>1.0</c>, SBCL's default float).</summary>
    public static implicit operator Term(float n) => new(n);

    /// <summary>The type of a variable made by <see cref="Dsl.Var(string, TypeSpec)"/>; builder-only, never printed (ADR-026).</summary>
    internal TypeSpec? Type { get; init; }

    /// <summary>Equal when the S-expressions are equal: a typed and an untyped <c>?X</c> are the same term.</summary>
    public bool Equals(Term other) => EqualityComparer<object>.Default.Equals(Sexpr, other.Sexpr);
    public override int GetHashCode() => EqualityComparer<object>.Default.GetHashCode(Sexpr!);
}

/// <summary>A logical atom <c>(predicate args...)</c>, made by <see cref="Dsl.Fact"/>. Usable as a condition, an effect or a fact.</summary>
public readonly record struct Atom(object Sexpr);

/// <summary>A condition (precondition, axiom body, ...). An <see cref="Atom"/> converts to one.</summary>
public readonly record struct Cond(object Sexpr)
{
    /// <summary>The atom as a condition.</summary>
    public static implicit operator Cond(Atom a) => new(a.Sexpr);
}

/// <summary>A task <c>(name args...)</c> or a task network (<see cref="Dsl.Ordered"/>, <see cref="Dsl.Unordered"/>, <see cref="Dsl.Immediate"/>).</summary>
public readonly record struct TaskExpr(object Sexpr)
{
    static readonly IReadOnlyList<(Symbol Var, TypeSpec Type)> NoTypes = [];

    /// <summary>The typed variables among the task's arguments, in order, once each; builder-only (ADR-026).</summary>
    internal IReadOnlyList<(Symbol Var, TypeSpec Type)> ParamTypes { get => field ?? NoTypes; init; }

    /// <summary>Equal when the S-expressions are equal; argument types are not compared.</summary>
    public bool Equals(TaskExpr other) => EqualityComparer<object>.Default.Equals(Sexpr, other.Sexpr);
    public override int GetHashCode() => EqualityComparer<object>.Default.GetHashCode(Sexpr!);
}

/// <summary>
/// A Lisp expression evaluated at plan time (cost, <c>assign</c>, <c>eval</c>, <c>call</c> arguments). Terms and
/// C# literals convert to one, with the number mapping of <see cref="Term"/>.
/// <para><c>new Expr(sexpr)</c> is always an evaluated expression: as a lambda argument its value is passed, so a
/// symbol in it is a Lisp variable reference and a list a function call. To pass data, convert a <see cref="Term"/>
/// (implicitly, or <c>(Expr)term</c>) or use <see cref="Dsl.Quote"/>.</para>
/// </summary>
public readonly record struct Expr(object Sexpr)
{
    /// <summary>
    /// True when the expression came from a <see cref="Term"/> (a variable, symbol or list written as data), not
    /// from a function application. Lambda arguments that are terms are passed as data (see <see cref="Dsl.Test{T1}"/>).
    /// </summary>
    internal bool IsTerm { get; init; }

    /// <summary>The term as an expression (variables are substituted before evaluation).</summary>
    public static implicit operator Expr(Term t) => new(t.Sexpr) { IsTerm = true };
    /// <summary>A symbol (see <see cref="Term"/>).</summary>
    public static implicit operator Expr(string symbol) => new(Dsl.ToSymbol(symbol, "symbol")) { IsTerm = true };
    /// <summary>A Lisp integer.</summary>
    public static implicit operator Expr(long n) => new(n);
    /// <summary>A Lisp integer.</summary>
    public static implicit operator Expr(int n) => new((long)n);
    /// <summary>A Lisp double-float (<c>1.0d0</c>).</summary>
    public static implicit operator Expr(double n) => new(n);
    /// <summary>A Lisp single-float (<c>1.0</c>).</summary>
    public static implicit operator Expr(float n) => new(n);
}

/// <summary>One element of an operator's delete or add list: an atom, a <see cref="Dsl.Protect"/> or a <see cref="Dsl.ForallEffect"/>.</summary>
public readonly record struct Effect(object Sexpr)
{
    /// <summary>The atom as an effect.</summary>
    public static implicit operator Effect(Atom a) => new(a.Sexpr);
}

/// <summary>
/// An operator's delete or add list: write a collection expression (<c>add: [Fact("at", r, to)]</c>), or pass a
/// variable whose value at plan time is the whole list (<c>add: g</c>, the text <c>?g</c>).
/// </summary>
[CollectionBuilder(typeof(Effects), nameof(Create))]
public sealed class Effects : IEnumerable<Effect>
{
    readonly Effect[] items;

    Effects(Effect[] items, object sexpr)
    {
        this.items = items;
        Sexpr = sexpr;
    }

    /// <summary>The list as an S-expression (a list, or a variable).</summary>
    public object Sexpr { get; }

    /// <summary>Collection-expression factory.</summary>
    public static Effects Create(ReadOnlySpan<Effect> items)
    {
        var copy = items.ToArray();
        return new(copy, Lisp.List([.. copy.Select(e => Dsl.Req(e.Sexpr, "effect"))]));
    }

    /// <summary>The effects as a list.</summary>
    public static implicit operator Effects(Effect[] items) => Create(items);

    /// <summary>A variable bound, at plan time, to the whole list of atoms.</summary>
    public static implicit operator Effects(Term listVariable) =>
        new([], Dsl.RequireVariable(listVariable, "an effect list given as a term"));

    /// <inheritdoc/>
    public IEnumerator<Effect> GetEnumerator() => ((IEnumerable<Effect>)items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>One branch of a method: optional label, precondition and subtasks. Made by <see cref="Dsl.Branch(string, Cond, TaskExpr[])"/>.</summary>
public sealed class MethodBranchSpec
{
    internal MethodBranchSpec(Symbol? label, object precondition, object taskNet)
    {
        Label = label;
        Precondition = precondition;
        TaskNet = taskNet;
    }

    internal Symbol? Label { get; }
    internal object Precondition { get; }
    internal object TaskNet { get; }
}

/// <summary>One branch of an axiom: optional label and body. Made by <see cref="Dsl.AxiomBranch(string, Cond)"/>.</summary>
public sealed class AxiomBranchSpec
{
    internal AxiomBranchSpec(Symbol? label, object body)
    {
        Label = label;
        Body = body;
    }

    internal Symbol? Label { get; }
    internal object Body { get; }
}

/// <summary>A C# lambda inside an S-expression; <see cref="DomainBuilder.Build"/> names it <c>%LAMBDA-n</c>.</summary>
internal sealed class LambdaRef(Delegate fn, string file, int line)
{
    public Delegate Fn { get; } = fn;

    /// <summary>Where the lambda was written (<c>File.cs:42</c>), for error messages.</summary>
    public string Location { get; } = $"{Path.GetFileName(file)}:{line}";

    public override string ToString() => "#<C# lambda>";
}

/// <summary>
/// The domain-definition vocabulary. Use with <c>using static Shop3.Building.Dsl;</c>. Every function returns the
/// S-expression the SHOP3 text syntax would have, e.g. <c>And(Fact("at", r, x), Not(Fact("busy", r)))</c> is
/// <c>(and (at ?r ?x) (not (busy ?r)))</c>. Names (predicates, tasks, symbols) are upper-cased like the Lisp reader.
/// </summary>
public static class Dsl
{
    static readonly Symbol
        AndS = Symbol.Intern("AND"), OrS = Symbol.Intern("OR"), NotS = Symbol.Intern("NOT"), ImplyS = Symbol.Intern("IMPLY"),
        ForallS = Symbol.Intern("FORALL"), ExistsS = Symbol.Intern("EXISTS"), SetofS = Symbol.Intern("SETOF"),
        BagofS = Symbol.Intern("BAGOF"), AssignS = Symbol.Intern("ASSIGN"), AssignStarS = Symbol.Intern("ASSIGN*"),
        CallS = Symbol.Intern("CALL"), EvalS = Symbol.Intern("EVAL"), EnforceS = Symbol.Intern("ENFORCE"),
        QuoteS = Symbol.Intern("QUOTE"), FunctionS = Symbol.Intern("FUNCTION"),
        FirstK = Symbol.Keyword("FIRST"), SortByK = Symbol.Keyword("SORT-BY"), RandomK = Symbol.Keyword("RANDOM"),
        ExternalK = Symbol.Keyword("EXTERNAL"), OrderedK = Symbol.Keyword("ORDERED"), UnorderedK = Symbol.Keyword("UNORDERED"),
        ImmediateK = Symbol.Keyword("IMMEDIATE"), ProtectionK = Symbol.Keyword("PROTECTION");

    // ---- terms ----

    /// <summary>The variable <c>?NAME</c>. Keep it in a C# local (<c>var robot = Var("robot")</c>) so a typo is a compile error.</summary>
    public static Term Var(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("variable name must not be empty", nameof(name));
        if (name.StartsWith('?'))
            throw new ArgumentException($"variable name '{name}' must not start with '?': Var adds it (write Var(\"{name.TrimStart('?')}\"))", nameof(name));
        CheckSymbolChars(name, "variable name");
        return new(Symbol.Intern("?" + name.ToUpperInvariant()));
    }

    /// <summary>
    /// The variable <c>?NAME</c> of type <paramref name="type"/> (ADR-026). It prints like <see cref="Var(string)"/>;
    /// where it is bound (an action/operator/method head, a <c>Forall</c>/<c>Exists</c>/<c>ForallEffect</c> variable
    /// list) the builder puts <c>(type ?NAME)</c> first in the condition. Elsewhere it is a plain variable.
    /// </summary>
    public static Term Var(string name, TypeSpec type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Var(name) with { Type = type };
    }

    /// <summary>An anonymous variable <c>?_</c>: each occurrence is a distinct variable.</summary>
    public static Term AnonVar() => new(Symbol.Intern("?_"));

    /// <summary>A Lisp string (case preserved), e.g. for <c>format</c>/<c>error</c> control strings.</summary>
    public static Term Str(string text) => new(text ?? throw new ArgumentNullException(nameof(text)));

    /// <summary>A list term, e.g. <c>List("<=", x, y)</c> is <c>(&lt;= ?x ?y)</c>; <c>List()</c> is NIL.</summary>
    public static Term List(params Term[] items) => new(ListOf(items.Select(t => Req(t.Sexpr, "list element"))));

    /// <summary>The symbol NIL (also the empty list).</summary>
    public static Term Nil => new(Symbol.Nil);

    // ---- atoms and conditions ----

    /// <summary>The atom <c>(predicate args...)</c>.</summary>
    public static Atom Fact(string predicate, params Term[] args) =>
        new(new Cons(Name(predicate, "predicate"), ListOf(args.Select(a => Req(a.Sexpr, "argument")))));

    /// <summary>The empty condition (always true): the text <c>()</c>.</summary>
    public static Cond Always => new(Symbol.Nil);

    /// <summary><c>(and c...)</c>. As a whole precondition it is written as the text's plain list <c>(c1 c2 ...)</c>.</summary>
    public static Cond And(params Cond[] conds)
    {
        var parts = conds.Select(c => Nested(c, "And")).Where(c => !L.IsNil(c)).ToList();
        return parts.Count == 0 ? Always : new(new Cons(AndS, ListOf(parts)));
    }

    /// <summary><c>(or c...)</c>.</summary>
    public static Cond Or(params Cond[] conds) => new(new Cons(OrS, ListOf(conds.Select(c => Nested(c, "Or")))));

    /// <summary><c>(not c)</c>.</summary>
    public static Cond Not(Cond c) => new(L.List(NotS, Nested(c, "Not")));

    /// <summary><c>(imply a b)</c>: if <paramref name="a"/> holds then <paramref name="b"/> must (a must be ground).</summary>
    public static Cond Imply(Cond a, Cond b) => new(L.List(ImplyS, Nested(a, "Imply"), Nested(b, "Imply")));

    /// <summary><c>(forall (vars) bounds cond)</c>: every binding of <paramref name="bounds"/> satisfies <paramref name="cond"/>.</summary>
    public static Cond Forall(Term[] vars, Cond bounds, Cond cond) =>
        new(TypeAtoms.Quantifier(ForallS, vars, VarList(vars, "forall"), GoalList(bounds), GoalList(new(Nested(cond, "Forall")))));

    /// <summary><c>(exists (vars) bounds cond)</c>: some binding of <paramref name="bounds"/> satisfies <paramref name="cond"/>.</summary>
    public static Cond Exists(Term[] vars, Cond bounds, Cond cond) =>
        new(TypeAtoms.Quantifier(ExistsS, vars, VarList(vars, "exists"), GoalList(bounds), GoalList(new(Nested(cond, "Exists")))));

    /// <summary><c>(setof term cond result)</c>: binds <paramref name="result"/> to the distinct values of <paramref name="term"/>.</summary>
    public static Cond SetOf(Term term, Cond cond, Term result) =>
        new(L.List(SetofS, Req(term.Sexpr, "term"), Nested(cond, "SetOf"), RequireVariable(result, "setof result")));

    /// <summary><c>(bagof term cond result)</c>: like <see cref="SetOf"/>, keeping duplicates.</summary>
    public static Cond BagOf(Term term, Cond cond, Term result) =>
        new(L.List(BagofS, Req(term.Sexpr, "term"), Nested(cond, "BagOf"), RequireVariable(result, "bagof result")));

    /// <summary><c>(assign ?v expr)</c>: binds the variable to the value of the expression.</summary>
    public static Cond Assign(Term variable, Expr value) =>
        new(L.List(AssignS, RequireVariable(variable, "assign"), Req(value.Sexpr, "expression")));

    /// <summary><c>(assign* ?v expr)</c>: binds the variable to each element of the list value, one per answer.</summary>
    public static Cond AssignStar(Term variable, Expr value) =>
        new(L.List(AssignStarS, RequireVariable(variable, "assign*"), Req(value.Sexpr, "expression")));

    /// <summary><c>(call fn args...)</c>: true when the named function returns non-NIL. For a C# lambda use <see cref="Test{T1}"/>.</summary>
    public static Cond Call(string function, params Expr[] args) =>
        new(new Cons(CallS, new Cons(Name(function, "function name"), Exprs(args))));

    /// <summary><c>(eval expr)</c>: true when the expression is non-NIL.</summary>
    public static Cond Eval(Expr e) => new(L.List(EvalS, Req(e.Sexpr, "expression")));

    /// <summary><c>(enforce goal error-args...)</c>: like <paramref name="goal"/>, but signals an error when it has no answer.</summary>
    public static Cond Enforce(Cond goal, params Expr[] errorArgs) =>
        new(new Cons(EnforceS, new Cons(Nested(goal, "Enforce"), Exprs(errorArgs))));

    /// <summary><c>(:first ...)</c>: only the first answer of the precondition. Use as a whole precondition.</summary>
    public static Cond First(Cond cond) => new(new Cons(FirstK, GoalList(new(Nested(cond, "First")))));

    /// <summary><c>(:sort-by key [#'&gt;] goals)</c>: answers sorted by <paramref name="key"/>, ascending (#'&lt;) or descending (#'&gt;). Use as a whole precondition.</summary>
    public static Cond SortBy(Expr key, Cond cond, bool descending = false) =>
        new(descending
            ? L.List(SortByK, Req(key.Sexpr, "key"), L.List(FunctionS, Symbol.Intern(">")), GoalList(new(Nested(cond, "SortBy"))))
            : L.List(SortByK, Req(key.Sexpr, "key"), GoalList(new(Nested(cond, "SortBy")))));

    /// <summary><c>(:sort-by key comparator goals)</c> with a comparator such as <c>Function("&gt;")</c> or a lambda <see cref="Function{T1,T2}"/>.</summary>
    public static Cond SortBy(Expr key, Expr comparator, Cond cond) =>
        new(L.List(SortByK, Req(key.Sexpr, "key"), Req(comparator.Sexpr, "comparator"), GoalList(new(Nested(cond, "SortBy")))));

    /// <summary><c>(:random goal)</c>: one answer chosen at random. Use as a whole precondition.</summary>
    public static Cond PickRandom(Cond cond) => new(L.List(RandomK, Nested(cond, "PickRandom")));

    /// <summary><c>(:external goals)</c>: proven like the goals (the port has no external query source).</summary>
    public static Cond External(Cond cond) => new(new Cons(ExternalK, GoalList(new(Nested(cond, "External")))));

    // Lambda arguments: a term argument (variable, symbol or list — anything written with Var/strings/List) is
    // passed as data, i.e. quoted after variable substitution, so a lambda over ?robot bound to R1 receives the
    // symbol R1 (as a string or Symbol parameter) instead of Lisp evaluating R1 as a variable. Numbers, strings
    // and keywords are passed as they are. Function applications (Fn, Invoke, Add, LispExpr, ...) are evaluated
    // and the lambda receives their value. Unlike call/eval in the text syntax (which evaluate their arguments),
    // this has no Lisp twin. The caller's file and line are recorded for error messages.

    /// <summary>
    /// A C# predicate as a condition (<c>(call %LAMBDA-n 'a)</c>); registered with the domain at build time. Term
    /// arguments reach the lambda as data (a symbol-valued variable as its name or <see cref="Syntax.Symbol"/>);
    /// function applications are evaluated first. Exceptions it throws during planning name this call site.
    /// <para>Symbols arrive by their Lisp name, which the reader upper-cases: <c>Fact("robot", "r1")</c> reaches
    /// a <c>string</c> parameter as <c>"R1"</c>. Compare with <see cref="StringComparison.OrdinalIgnoreCase"/> or
    /// against upper-case names.</para>
    /// </summary>
    public static Cond Test<T1>(Func<T1, bool> predicate, Expr a,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => LambdaCall(Lambda(predicate, file, line), a);

    /// <summary>A two-argument C# predicate as a condition (arguments as in <see cref="Test{T1}"/>).</summary>
    public static Cond Test<T1, T2>(Func<T1, T2, bool> predicate, Expr a, Expr b,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => LambdaCall(Lambda(predicate, file, line), a, b);

    /// <summary>A three-argument C# predicate as a condition (arguments as in <see cref="Test{T1}"/>).</summary>
    public static Cond Test<T1, T2, T3>(Func<T1, T2, T3, bool> predicate, Expr a, Expr b, Expr c,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => LambdaCall(Lambda(predicate, file, line), a, b, c);

    // Non-generic overloads over string parameters: a method group (Test(CanReach, robot, pos)) or an untyped
    // lambda (Test((r, p) => ..., robot, pos)) cannot infer the generic ones' type arguments, so these take them.

    /// <summary>
    /// A C# predicate over a symbol's or string's name as a condition; a method group works (<c>Test(IsRack, pos)</c>).
    /// See <see cref="Test{T1}"/>. An untyped lambda (<c>Test((a, b) =&gt; a == b, x, y)</c>) binds to these string
    /// overloads, so a number argument fails at plan time (numbers are not names). For numbers, type the parameters:
    /// <c>Test((long a, long b) =&gt; a == b, x, y)</c> (Lisp integers arrive as <c>long</c>).
    /// </summary>
    public static Cond Test(Func<string, bool> predicate, Expr a,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => LambdaCall(Lambda(predicate, file, line), a);

    /// <summary>A two-argument predicate over names (<c>Test(CanReach, robot, pos)</c>). See <see cref="Test{T1}"/>.</summary>
    public static Cond Test(Func<string, string, bool> predicate, Expr a, Expr b,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => LambdaCall(Lambda(predicate, file, line), a, b);

    /// <summary>A three-argument predicate over names. See <see cref="Test{T1}"/>.</summary>
    public static Cond Test(Func<string, string, string, bool> predicate, Expr a, Expr b, Expr c,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => LambdaCall(Lambda(predicate, file, line), a, b, c);

    // ---- expressions ----

    /// <summary>A C# function as an expression (<c>(%LAMBDA-n)</c>), e.g. a cost.</summary>
    public static Expr Fn<TR>(Func<TR> f, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        LambdaApply(Lambda(f, file, line));

    /// <summary>
    /// A one-argument C# function applied to <paramref name="a"/>, e.g. <c>cost: Fn((long d) =&gt; d * 2, dist)</c>.
    /// Arguments as in <see cref="Test{T1}"/>: terms as data, applications evaluated; symbols arrive upper-cased
    /// (<c>"R1"</c>), and a returned string becomes an upper-cased symbol.
    /// </summary>
    public static Expr Fn<T1, TR>(Func<T1, TR> f, Expr a, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        LambdaApply(Lambda(f, file, line), a);

    /// <summary>A two-argument C# function as an expression.</summary>
    public static Expr Fn<T1, T2, TR>(Func<T1, T2, TR> f, Expr a, Expr b,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => LambdaApply(Lambda(f, file, line), a, b);

    /// <summary>A three-argument C# function as an expression.</summary>
    public static Expr Fn<T1, T2, T3, TR>(Func<T1, T2, T3, TR> f, Expr a, Expr b, Expr c,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => LambdaApply(Lambda(f, file, line), a, b, c);

    /// <summary><c>(fn args...)</c>: a built-in Lisp function or a function registered by name.</summary>
    public static Expr Invoke(string function, params Expr[] args) => new(new Cons(Name(function, "function name"), Exprs(args)));

    /// <summary><c>(+ args...)</c>.</summary>
    public static Expr Add(params Expr[] args) => Invoke("+", args);

    /// <summary><c>(- args...)</c>.</summary>
    public static Expr Sub(params Expr[] args) => Invoke("-", args);

    /// <summary><c>(* args...)</c>.</summary>
    public static Expr Mul(params Expr[] args) => Invoke("*", args);

    /// <summary><c>(/ args...)</c> (integer division gives a ratio, as in Lisp).</summary>
    public static Expr Div(params Expr[] args) => Invoke("/", args);

    /// <summary><c>(quote x)</c>: <paramref name="x"/> unevaluated (after variable substitution).</summary>
    public static Expr Quote(Expr x) => new(L.List(QuoteS, Req(x.Sexpr, "expression")));

    /// <summary><c>#'name</c>: a function designator, e.g. a <c>:sort-by</c> comparator.</summary>
    public static Expr Function(string name) => new(L.List(FunctionS, Name(name, "function name")));

    /// <summary><c>#'%LAMBDA-n</c>: a C# comparator for <see cref="SortBy(Expr, Expr, Cond)"/> (true when a sorts before b).</summary>
    public static Expr Function<T1, T2>(Func<T1, T2, bool> less, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        new(L.List(FunctionS, Lambda(less, file, line)));

    /// <summary>Escape hatch: one S-expression in SHOP3 text syntax, as an expression. Validated when the domain is built.</summary>
    public static Expr LispExpr(string text) => new(ReadOne(text));

    /// <summary>Escape hatch: one S-expression in SHOP3 text syntax, as a condition.</summary>
    public static Cond LispCond(string text) => new(ReadOne(text));

    // ---- tasks ----

    /// <summary>The task <c>(name args...)</c>; a name starting with <c>!</c> is primitive (an operator).</summary>
    public static TaskExpr Task(string name, params Term[] args)
    {
        var s = Name(name, "task name");
        if (s.IsKeyword) throw new ArgumentException($"task name '{name}' must not be a keyword", nameof(name));
        return new(new Cons(s, ListOf(args.Select(a => Req(a.Sexpr, "task argument"))))) { ParamTypes = TypedVars(args, $"task {s.Name}") };
    }

    /// <summary>The typed variables of <paramref name="vars"/>, in order, once each; one variable with two types is an error.</summary>
    internal static List<(Symbol Var, TypeSpec Type)> TypedVars(IEnumerable<Term> vars, string where)
    {
        var typed = new List<(Symbol Var, TypeSpec Type)>();
        foreach (var t in vars)
        {
            if (t.Type is not { } type || t.Sexpr is not Symbol v) continue;
            var i = typed.FindIndex(p => ReferenceEquals(p.Var, v));
            if (i < 0) typed.Add((v, type));
            else if (typed[i].Type != type)
                throw new ArgumentException($"{where}: variable {v.Name} has two types, {typed[i].Type.Name} and {type.Name}");
        }
        return typed;
    }

    /// <summary><c>(:immediate name args...)</c>: the task is expanded before any other pending task.</summary>
    public static TaskExpr Immediate(TaskExpr task)
    {
        if (Req(task.Sexpr, "task") is not Cons { Car: Symbol { IsKeyword: false } } t)
            throw new ArgumentException("Immediate takes a single task, not a task network", nameof(task));
        return new(new Cons(ImmediateK, t));
    }

    /// <summary><c>(:ordered t...)</c>: the subtasks in this order.</summary>
    public static TaskExpr Ordered(params TaskExpr[] tasks) => new(new Cons(OrderedK, Tasks(tasks)));

    /// <summary><c>(:unordered t...)</c>: the subtasks in any order (interleaved).</summary>
    public static TaskExpr Unordered(params TaskExpr[] tasks) => new(new Cons(UnorderedK, Tasks(tasks)));

    /// <summary>
    /// A task argument computed when the method is expanded: <c>Computed(Add(x, 1))</c> is <c>(call + ?x 1)</c>.
    /// The expression must be a function application (<see cref="Invoke"/>, <see cref="Fn{T1,TR}"/>, <see cref="Add"/>, ...).
    /// </summary>
    public static Term Computed(Expr application)
    {
        if (Req(application.Sexpr, "expression") is not Cons { Car: Symbol { IsKeyword: false } or LambdaRef } c
            || c.Car is Symbol { Name: "QUOTE" or "FUNCTION" })
            throw new ArgumentException("Computed takes a function application such as Add(x, 1) or Fn(f, x)", nameof(application));
        return new(new Cons(CallS, c));
    }

    // ---- methods and axioms ----

    /// <summary>A labeled method branch: when <paramref name="precondition"/> holds, do <paramref name="subtasks"/> in order.</summary>
    public static MethodBranchSpec Branch(string label, Cond precondition, params TaskExpr[] subtasks) =>
        new(Label(label), GoalList(precondition), Net(subtasks));

    /// <summary>A labeled method branch with no precondition.</summary>
    public static MethodBranchSpec Branch(string label, params TaskExpr[] subtasks) => new(Label(label), Symbol.Nil, Net(subtasks));

    /// <summary>An unlabeled method branch (SHOP3 generates its name).</summary>
    public static MethodBranchSpec Branch(Cond precondition, params TaskExpr[] subtasks) => new(null, GoalList(precondition), Net(subtasks));

    /// <summary>An unlabeled method branch with no precondition.</summary>
    public static MethodBranchSpec Branch(params TaskExpr[] subtasks) => new(null, Symbol.Nil, Net(subtasks));

    /// <summary>A labeled axiom branch: the head holds when <paramref name="body"/> does (later branches are tried only if it fails).</summary>
    public static AxiomBranchSpec AxiomBranch(string label, Cond body) => new(Label(label), GoalList(body));

    /// <summary>An unlabeled axiom branch.</summary>
    public static AxiomBranchSpec AxiomBranch(Cond body) => new(null, GoalList(body));

    // ---- effects ----

    /// <summary><c>(:protection c)</c>: in an add list, protects the condition from later operators; in a delete list, removes the protection.</summary>
    public static Effect Protect(Cond c) => new(L.List(ProtectionK, Nested(c, "Protect")));

    /// <summary><c>(forall (vars) bounds (effects...))</c>: the effects once for every binding of <paramref name="bounds"/>.</summary>
    public static Effect ForallEffect(Term[] vars, Cond bounds, params Atom[] effects) =>
        new(TypeAtoms.Quantifier(ForallS, vars, VarList(vars, "forall"), GoalList(bounds), ListOf(effects.Select(e => Req(e.Sexpr, "effect")))));

    // ---- internals ----

    internal static object Req(object? sexpr, string what) =>
        sexpr ?? throw new ArgumentException($"uninitialized {what} (a default struct value was passed)");

    internal static Symbol RequireVariable(Term t, string what) =>
        Req(t.Sexpr, what) is Symbol { IsVariable: true } v
            ? v
            : throw new ArgumentException($"{what} needs a variable (Var(\"name\")), got {SExprPrinter.Prin1(t.Sexpr)}");

    /// <summary>A name as a symbol: upper-cased, <c>:x</c> is a keyword, <c>?x</c> is rejected.</summary>
    internal static Symbol ToSymbol(string text, string what)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException($"{what} must not be empty");
        if (text.StartsWith('?'))
            throw new ArgumentException($"{what} '{text}' starts with '?': use Var(\"{text.TrimStart('?')}\") for variables");
        CheckSymbolChars(text, what);
        if (text.StartsWith(':'))
        {
            if (text.Length == 1) throw new ArgumentException($"{what} ':' has no name");
            return Symbol.Keyword(text[1..].ToUpperInvariant());
        }
        return Symbol.Intern(text.ToUpperInvariant());
    }

    static Symbol Name(string text, string what) => ToSymbol(text, what);

    static Symbol Label(string label)
    {
        var s = ToSymbol(label, "branch label");
        if (s.IsKeyword || L.IsNil(s)) throw new ArgumentException($"branch label '{label}' must be a plain symbol");
        return s;
    }

    static void CheckSymbolChars(string text, string what)
    {
        foreach (var ch in text)
            if (char.IsWhiteSpace(ch) || ch is '(' or ')' or '"' or ';' or '\'' or '`' or ',' or '|' or '#' or '\\')
                throw new ArgumentException($"{what} '{text}' contains '{ch}', which the SHOP3 reader does not allow in a symbol");
    }

    static object ListOf(IEnumerable<object> items) => L.List([.. items]);

    static object Exprs(Expr[] args) => ListOf(args.Select(a => Req(a.Sexpr, "argument")));

    static object Tasks(TaskExpr[] tasks) => ListOf(tasks.Select(t => Req(t.Sexpr, "task")));

    static object VarList(Term[] vars, string what) => ListOf(vars.Select(v => (object)RequireVariable(v, what + " variable")));

    /// <summary>
    /// A condition in a goal-list position (precondition, axiom body, forall bounds): the text's plain list. An
    /// <c>(and ...)</c> becomes its conjuncts, a query prefix (:first, :sort-by, :random) stays, NIL stays, and any
    /// other condition is wrapped in a one-element list — what a .lisp author writes.
    /// </summary>
    internal static object GoalList(Cond c)
    {
        var x = Req(c.Sexpr, "condition");
        if (L.IsNil(x)) return x;
        if (x is Cons { Car: var head } cons)
        {
            if (ReferenceEquals(head, AndS)) return cons.Cdr;
            if (ReferenceEquals(head, FirstK) || ReferenceEquals(head, SortByK) || ReferenceEquals(head, RandomK)) return x;
        }
        return L.List(x);
    }

    /// <summary>Subtasks as a task net: none is NIL, a single :ordered/:unordered net is used as is, else a list (ordered).</summary>
    static object Net(TaskExpr[] subtasks)
    {
        if (subtasks.Length == 1 && Req(subtasks[0].Sexpr, "task") is Cons { Car: var h }
            && (ReferenceEquals(h, OrderedK) || ReferenceEquals(h, UnorderedK)))
            return subtasks[0].Sexpr;
        return Tasks(subtasks);
    }

    static object ReadOne(string text)
    {
        IReadOnlyList<object> forms;
        try { forms = SExprReader.ReadAll(text ?? throw new ArgumentNullException(nameof(text))); }
        catch (ReaderException e) { throw new ArgumentException($"Lisp text \"{text}\": {e.Message}", nameof(text), e); }
        if (forms.Count != 1) throw new ArgumentException($"Lisp text \"{text}\" must contain exactly one form, found {forms.Count}", nameof(text));
        return forms[0];
    }

    /// <summary>Wraps a C# function, checking now that its parameter and return types are supported.</summary>
    static LambdaRef Lambda(Delegate f, string file, int line)
    {
        ArgumentNullException.ThrowIfNull(f);
        new FunctionRegistry().Register("LAMBDA", f); // throws ArgumentException for unsupported types
        return new LambdaRef(f, file, line);
    }

    static Cond LambdaCall(LambdaRef f, params Expr[] args) => new(new Cons(CallS, new Cons(f, LambdaArgs(args))));

    static Expr LambdaApply(LambdaRef f, params Expr[] args) => new(new Cons(f, LambdaArgs(args)));

    static object LambdaArgs(Expr[] args) => ListOf(args.Select(LambdaArg));

    /// <summary>A term argument as data: <c>(quote x)</c> for symbols (incl. variables) and lists; see the rule above <see cref="Test{T1}"/>.</summary>
    static object LambdaArg(Expr e)
    {
        var x = Req(e.Sexpr, "argument");
        if (!e.IsTerm) return x;
        return x switch
        {
            Symbol { IsKeyword: false } => L.List(QuoteS, x),
            Cons { Car: Symbol { IsKeyword: false, Name: "CALL" } } => x, // Computed(...): an application
            Cons => L.List(QuoteS, x),
            _ => x,
        };
    }

    /// <summary>M5: a query prefix (:first, :sort-by, :random) only works as a whole precondition.</summary>
    static object Nested(Cond c, string where)
    {
        var x = Req(c.Sexpr, "condition");
        if (x is Cons { Car: var h } && (ReferenceEquals(h, FirstK) || ReferenceEquals(h, SortByK) || ReferenceEquals(h, RandomK)))
            throw new ArgumentException(
                $"{((Symbol)h).Name} (First/SortBy/PickRandom) must be a whole precondition; it cannot be nested inside {where}");
        return x;
    }
}
