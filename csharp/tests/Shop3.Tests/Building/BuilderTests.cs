using System.Text;
using Shop3.Building;
using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Building.Dsl;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Building;

/// <summary>
/// The C# builder (spec §6.7, §10.3). A C# domain must denote the same model as the equivalent .lisp domain and
/// yield the oracle's plans. Variables are C# locals (<c>var robot = Var("robot")</c>), so a misspelt variable
/// (<c>robto</c>) is a compile error (CS0103) rather than a silently fresh Lisp variable; that check cannot be a
/// runnable test.
/// </summary>
public class BuilderTests
{
    // ---- structural equivalence with the parser ----

    [Fact] public void DeliveryBuiltInCSharp_EqualsParsedDomain()
    {
        Domain built = DeliveryDomain.Build();
        Domain parsed = LoadLib("../docs/getting-started/delivery.lisp").GetDomain("delivery");
        Assert.Equal(DumpDomain(parsed), DumpDomain(built));
    }

    [Fact] public void DeliveryProblemBuiltInCSharp_EqualsParsedProblem()
    {
        var parsed = LoadLib("../docs/getting-started/delivery.lisp").GetProblem("morning-mail");
        var built = DeliveryDomain.MorningMail();
        Assert.Equal(parsed.Name, built.Name);
        Assert.Equal(parsed.DomainName, built.DomainName);
        Assert.Equal(P(Lisp.List([.. parsed.State])), P(Lisp.List([.. built.State])));
        Assert.Equal(P(parsed.Tasks), P(built.Tasks));
    }

    [Fact] public void DeliveryBuiltInCSharp_SamePlanAsOracle()
    {
        var lib = new Shop3Library();
        lib.AddDomain(DeliveryDomain.Build());
        lib.AddProblem(DeliveryDomain.MorningMail());
        Assert.Equal(File.ReadAllText(Repo("tests/fixtures/getting-started/delivery.first.expected")),
                     PlanFormatter.FormatOracle(lib.FindPlans("morning-mail")));
    }

    // Beyond delivery: :unordered, :immediate, multi-branch unlabeled methods, integer costs, the domain's own !!inop.
    [Fact] public void UserInopBuiltInCSharp_EqualsParsedDomain() =>
        Assert.Equal(DumpDomain(LoadLib("tests/fixtures/examples/user-inop.lisp").GetDomain("unord")), DumpDomain(UserInopDomain.Build()));

    [Theory]
    [InlineData("user-inop.unord-p-first")]
    [InlineData("user-inop.unord-p-all")]
    [InlineData("user-inop.unord-p-all-tree")]
    [InlineData("user-inop.unord-q-first")]
    [InlineData("user-inop.unord-q-all")]
    [InlineData("user-inop.unord-q-first-tree-explanation")]
    [InlineData("user-inop.unord-r-first")]
    [InlineData("user-inop.unord-r-all")]
    [InlineData("user-inop.unord-r-all-tree")]
    public void UserInopBuiltInCSharp_MatchesOracle(string fixtureCase) =>
        AssertOracle(fixtureCase, UserInopDomain.Build(), UserInopDomain.Problems());

    // :protection (also negated), two methods for one task, an :ordered/:unordered problem.
    [Fact] public void ProtectionBuiltInCSharp_EqualsParsedDomain() =>
        Assert.Equal(DumpDomain(LoadLib("tests/fixtures/examples/protection-test.lisp").GetDomain("protection-test-domain")),
                     DumpDomain(ProtectionDomain.Build()));

    [Theory]
    [InlineData("protection-test.p-violation-first")]
    [InlineData("protection-test.p-neg-violation-first")]
    [InlineData("protection-test.p-count-twice-once-first")]
    [InlineData("protection-test.p-backtrack-method-all-tree")]
    [InlineData("protection-test.p-backtrack-unordered-first")]
    [InlineData("protection-test.p-backtrack-unordered-all-explanation")]
    [InlineData("protection-test.p-backtrack-bindings-all")]
    public void ProtectionBuiltInCSharp_MatchesOracle(string fixtureCase) =>
        AssertOracle(fixtureCase, ProtectionDomain.Build(), ProtectionDomain.Problems());

    // Axioms (labeled, unlabeled, ground with an empty body), keyword predicates, call, eval, nested list terms.
    // Methods are left out: the file writes single-task nets bare, (!operator), which normalizes to (:task !operator);
    // Branch(..., Task(...)) writes the list ((!operator)), i.e. (:ordered (:task !operator)), which plans the same
    // (the oracle cases below include plan trees).
    [Fact] public void AxiomElseBugBuiltInCSharp_OperatorsAndAxiomsEqualParsed() =>
        Assert.Equal(DumpDomain(LoadLib("tests/fixtures/examples/axiom-else-bug.lisp").GetDomain("test-axiom-else-branch"), methods: false),
                     DumpDomain(AxiomElseBugDomain.Build(), methods: false));

    [Theory]
    [InlineData("axiom-else-bug.is-domain-ok-first")]
    [InlineData("axiom-else-bug.is-domain-ok-all")]
    [InlineData("axiom-else-bug.testing-labeled-axioms-first")]
    [InlineData("axiom-else-bug.testing-labeled-axioms-all-tree")]
    public void AxiomElseBugBuiltInCSharp_MatchesOracle(string fixtureCase) =>
        AssertOracle(fixtureCase, AxiomElseBugDomain.Build(), AxiomElseBugDomain.Problems());

    // forall effects in delete and add lists, variable-valued effect lists, internal (!!) operators.
    [Theory]
    [InlineData("effects.p-forall-first")]
    [InlineData("effects.p-forall-all-tree")]
    [InlineData("effects.p-forall-none-first")]
    [InlineData("effects.p-assert-first")]
    [InlineData("effects.p-assert-retract-first")]
    public void EffectsBuiltInCSharp_MatchesOracle(string fixtureCase) =>
        AssertOracle(fixtureCase, EffectsDomain.Build(), EffectsDomain.Problems());

    [Fact] public void EffectsBuiltInCSharp_OperatorsEqualParsed()
    {
        var parsed = LoadLib("tests/fixtures/examples/effects.lisp").GetDomain("effects");
        var built = EffectsDomain.Build();
        foreach (var op in new[] { "!CLEAR-ALL", "!!ASSERT", "!!RETRACT", "!CHECK" })
            Assert.Equal(DumpOperator(parsed.Operators[Symbol.Intern(op)]), DumpOperator(built.Operators[Symbol.Intern(op)]));
    }

    // ---- lambdas ----

    [Fact] public void LambdaCondition_Works()
    {
        var x = Var("x");
        var d = new DomainBuilder("d").Operator(Task("!ok", x), pre: And(Fact("n", x), Test((long v) => v > 2, x))).Build();
        var p = new ProblemBuilder("p", "d").Facts(Fact("n", 1), Fact("n", 5)).Tasks(Task("!ok", x)).Build();
        Assert.Equal(["(!OK 5)"], FirstPlan(d, p));
    }

    [Fact] public void LambdaCost_Works()
    {
        var x = Var("x");
        var d = new DomainBuilder("d")
            .Operator(Task("!weigh", x), cost: Fn((long v) => v * 10, x))
            .Build();
        var p = new ProblemBuilder("p", "d").Tasks(Task("!weigh", 3), Task("!weigh", 4)).Build();
        var lib = new Shop3Library();
        lib.AddDomain(d);
        var r = lib.FindPlans(p);
        Assert.Equal("70.00", Numbers.FormatCost(r.Plans[0].Cost));
        Assert.Equal(30L, r.Plans[0].Steps[0].Cost);
    }

    [Fact] public void LambdaInAssign_AndInSortByComparator()
    {
        var x = Var("x");
        var y = Var("y");
        var d = new DomainBuilder("d")
            .Operator(Task("!use", x, y))
            .Method(Task("pick"),
                Branch("closest",
                    SortBy(y, Function((long a, long b) => a < b),
                        And(Fact("slot", x), Assign(y, Fn((long v) => Math.Abs(v - 10), x)))),
                    Task("!use", x, y)))
            .Build();
        var p = new ProblemBuilder("p", "d").Facts(Fact("slot", 1), Fact("slot", 12), Fact("slot", 30)).Tasks(Task("pick")).Build();
        Assert.Equal(["(!USE 12 2)"], FirstPlan(d, p));
    }

    [Fact] public void Lambdas_TwoDomainsInOneLibrary_DoNotCollide()
    {
        var x = Var("x");
        Domain Make(string name, Func<long, bool> f) =>
            new DomainBuilder(name).Operator(Task("!ok", x), pre: And(Fact("n", x), Test(f, x))).Build();
        var small = Make("small", v => v < 3);
        var large = Make("large", v => v > 3);
        var lib = new Shop3Library();
        lib.AddDomain(small);
        lib.AddDomain(large);
        Problem Prob(string dom) => new ProblemBuilder("p-" + dom, dom).Facts(Fact("n", 1), Fact("n", 5)).Tasks(Task("!ok", x)).Build();
        Assert.Equal("(!OK 1)", P(lib.FindPlans(Prob("small")).Plans[0].Steps[0].Action));
        Assert.Equal("(!OK 5)", P(lib.FindPlans(Prob("large")).Plans[0].Steps[0].Action));
        Assert.NotEqual(LambdaNames(small).Single(), LambdaNames(large).Single());
    }

    [Fact] public void Lambda_IsRegisteredInDomainLocalFunctions_UnderGeneratedName()
    {
        var x = Var("x");
        var d = new DomainBuilder("d").Operator(Task("!ok", x), pre: Test((long v) => v > 2, x)).Build();
        var name = Assert.Single(LambdaNames(d));
        Assert.StartsWith("%LAMBDA-", name);
        Assert.True(d.LocalFunctions.TryGet(Symbol.Intern(name), out _));
    }

    [Fact] public void LibraryFunction_UsedByBuiltDomain_ResolvesThroughLibrary()
    {
        var lib = new Shop3Library();
        lib.Functions.Register("double-it", (Func<long, long>)(v => v * 2));
        var x = Var("x");
        var d = new DomainBuilder("d").Operator(Task("!go", x), cost: Invoke("double-it", x)).Build(lib.Functions);
        lib.AddDomain(d);
        var r = lib.FindPlans(new ProblemBuilder("p", "d").Tasks(Task("!go", 21)).Build());
        Assert.Equal("42.00", Numbers.FormatCost(r.Plans[0].Cost));
    }

    [Fact] public void UnknownFunction_FailsAtBuild_LikeLoadFile() =>
        Assert.ThrowsAny<Exception>(() => new DomainBuilder("d").Operator(Task("!go"), cost: Invoke("no-such-fn", 1)).Build());

    [Fact] public void Lambda_UnsupportedParameterType_ThrowsArgumentException() =>
        Assert.Throws<ArgumentException>(() => Test((DateTime t) => true, Var("x")));

    // ---- fix round 1, I-1: lambda arguments are data ----

    [Fact] public void Lambda_OverSymbolValuedVariable_StringParameter()
    {
        var lw = Var("lw");
        var d = new DomainBuilder("d")
            .Operator(Task("!grip", lw), pre: And(Fact("n", lw), Test((string id) => id.StartsWith("PLATE"), lw)))
            .Build();
        var p = new ProblemBuilder("p", "d").Facts(Fact("n", "tube1"), Fact("n", "plate1")).Tasks(Task("!grip", lw)).Build();
        Assert.Equal(["(!GRIP PLATE1)"], FirstPlan(d, p));
    }

    // Fix round 1 (Task 19, M3): method groups and untyped lambdas bind to the non-generic string overloads.
    static bool IsPlate(string id) => id.StartsWith("PLATE", StringComparison.Ordinal);
    static bool SameRack(string a, string b) => a.Split('-')[1] == b.Split('-')[1];
    static bool AllPlates(string a, string b, string c) => IsPlate(a) && IsPlate(b) && IsPlate(c);

    [Fact] public void Test_AcceptsMethodGroups_OneTwoThreeArguments()
    {
        var (x, y, z) = (Var("x"), Var("y"), Var("z"));
        var d = new DomainBuilder("d")
            .Operator(Task("!one", x), pre: And(Fact("n", x), Test(IsPlate, x)))
            .Operator(Task("!two", x, y), pre: And(Fact("pair", x, y), Test(SameRack, x, y)))
            .Operator(Task("!three", x), pre: And(Fact("n", x), Test(AllPlates, x, x, x)))
            .Build();
        Assert.Equal(["(!ONE PLATE1)"], FirstPlan(d, new ProblemBuilder("p", "d").Facts(Fact("n", "tube1"), Fact("n", "plate1")).Tasks(Task("!one", x)).Build()));
        Assert.Equal(["(!TWO P-2-1 P-2-2)"], FirstPlan(d, new ProblemBuilder("p", "d")
            .Facts(Fact("pair", "p-1-1", "p-2-1"), Fact("pair", "p-2-1", "p-2-2"))
            .Tasks(Task("!two", x, y)).Build()));
        Assert.Equal(["(!THREE PLATE1)"], FirstPlan(d, new ProblemBuilder("p", "d").Facts(Fact("n", "tube1"), Fact("n", "plate1")).Tasks(Task("!three", x)).Build()));
    }

    [Fact] public void Test_UntypedLambda_GetsUpperCasedSymbolName()
    {
        var x = Var("x");
        var d = new DomainBuilder("d").Operator(Task("!ok", x), pre: And(Fact("n", x), Test(name => name == "R1", x))).Build();
        Assert.Equal(["(!OK R1)"], FirstPlan(d, new ProblemBuilder("p", "d").Facts(Fact("n", "r2"), Fact("n", "r1")).Tasks(Task("!ok", x)).Build()));
    }

    [Fact] public void Lambda_OverSymbolValuedVariables_SymbolParameters()
    {
        var robot = Var("robot");
        var pos = Var("pos");
        var d = new DomainBuilder("d")
            .Operator(Task("!go", robot, pos),
                pre: And(Fact("robot", robot), Fact("pos", pos), Test((Symbol r, Symbol q) => r.Name == "R2" && q.Name == "DECK3", robot, pos)))
            .Build();
        var p = new ProblemBuilder("p", "d")
            .Facts(Fact("robot", "r1"), Fact("robot", "r2"), Fact("pos", "deck1"), Fact("pos", "deck3"))
            .Tasks(Task("!go", robot, pos)).Build();
        Assert.Equal(["(!GO R2 DECK3)"], FirstPlan(d, p));
    }

    [Fact] public void Lambda_OverNumberValuedVariable_AndSymbolLiteral()
    {
        var x = Var("x");
        var d = new DomainBuilder("d")
            .Operator(Task("!ok", x), pre: And(Fact("n", x), Test((long v, string tag) => v > 2 && tag == "BIG", x, "big")))
            .Build();
        var p = new ProblemBuilder("p", "d").Facts(Fact("n", 1), Fact("n", 5)).Tasks(Task("!ok", x)).Build();
        Assert.Equal(["(!OK 5)"], FirstPlan(d, p));
    }

    [Fact] public void Lambda_OverNestedFnExpression_IsEvaluated()
    {
        var x = Var("x");
        var name = Var("name");
        var d = new DomainBuilder("d")
            .Operator(Task("!ok", name, x),
                pre: And(Fact("n", name, x), Test((long v) => v == 12, Fn((long a, string label) => a * label.Length, x, name))))
            .Build();
        var p = new ProblemBuilder("p", "d").Facts(Fact("n", "ab", 5), Fact("n", "abc", 4)).Tasks(Task("!ok", name, x)).Build();
        Assert.Equal(["(!OK ABC 4)"], FirstPlan(d, p));
    }

    [Fact] public void Lambda_TermArgumentsAreQuoted_ApplicationsAreNot()
    {
        var x = Var("x");
        var d = new DomainBuilder("d").Operator(Task("!ok", x), pre: Test((long a, long b) => a < b, x, Add(x, 1))).Build();
        var pre = P(d.Operators[Symbol.Intern("!OK")].Precondition);
        Assert.Matches(@"^\(\(CALL %LAMBDA-\d+ \(QUOTE \?X\) \(\+ \?X 1\)\)\)$", pre);
    }

    // ---- fix round 1, M1: error locations ----

    [Fact] public void Lambda_ThrowingDuringPlanning_NamesSourceLineAndOperator()
    {
        var x = Var("x");
        var d = new DomainBuilder("d")
            .Operator(Task("!ok", x), pre: And(Fact("n", x), Test((long v) => throw new InvalidOperationException("sensor offline"), x)))
            .Build();
        var p = new ProblemBuilder("p", "d").Facts(Fact("n", 1)).Tasks(Task("!ok", x)).Build();
        var e = Assert.Throws<ShopEvaluationException>(() => FirstPlan(d, p));
        Assert.Matches(@"C# lambda at BuilderTests\.cs:\d+ \(in operator \(!OK \?X\)\): sensor offline", e.Message);
        Assert.IsType<InvalidOperationException>(e.InnerException);
    }

    [Fact] public void Lambda_ArgumentConversionError_NamesSourceLine()
    {
        var x = Var("x");
        var d = new DomainBuilder("d").Operator(Task("!ok", x), pre: And(Fact("n", x), Test((long v) => v > 0, x))).Build();
        var p = new ProblemBuilder("p", "d").Facts(Fact("n", "plate1")).Tasks(Task("!ok", x)).Build();
        var e = Assert.Throws<ShopEvaluationException>(() => FirstPlan(d, p));
        Assert.Matches(@"C# lambda at BuilderTests\.cs:\d+ \(in operator \(!OK \?X\)\): %LAMBDA-\d+: argument PLATE1 is not a number", e.Message);
    }

    [Fact] public void UnknownFunction_BuildError_NamesItem()
    {
        var e = Assert.ThrowsAny<Exception>(() => new DomainBuilder("d")
            .Operator(Task("!fine"))
            .Method(Task("go"), Branch("b", Eval(Invoke("no-such-fn", 1)), Task("!fine")))
            .Build());
        Assert.Contains("unknown function: NO-SUCH-FN", e.Message);
        Assert.Contains("(in method (GO))", e.Message);
        var c = Assert.ThrowsAny<Exception>(() => new DomainBuilder("d").Operator(Task("!go"), cost: Invoke("my-fn", 1)).Build());
        Assert.Contains("(in operator (!GO))", c.Message);
    }

    // ---- fix round 1, M2-M5 ----

    [Fact] public void LocalFunctions_ReadOnlyAfterBuild()
    {
        var x = Var("x");
        var d = new DomainBuilder("d").Operator(Task("!ok", x), pre: Test((long v) => v > 2, x)).Build();
        Assert.True(d.LocalFunctions.IsReadOnly);
        var name = LambdaNames(d).Single();
        Assert.Throws<InvalidOperationException>(() => d.LocalFunctions.Register(name, (Func<long, bool>)(_ => true)));
        Assert.Throws<InvalidOperationException>(() => d.LocalFunctions.Register("other", (Func<long, bool>)(_ => true)));
        Assert.Throws<InvalidOperationException>(() => d.LocalFunctions.Parent = new FunctionRegistry());
    }

    [Theory]
    [InlineData("max")]
    [InlineData("+")]
    [InlineData("list")]
    [InlineData("call")]
    [InlineData("funcall")]
    [InlineData("%lambda-7")]
    public void DomainFunction_ReservedName_Throws(string name) =>
        Assert.Throws<ArgumentException>(() => new DomainBuilder("d").Function(name, (Func<long, long>)(v => v)));

    [Fact] public void DomainFunction_OwnName_Works()
    {
        var x = Var("x");
        var d = new DomainBuilder("d").Function("triple", (Func<long, long>)(v => v * 3))
            .Operator(Task("!go", x), cost: Invoke("triple", x)).Build();
        var lib = new Shop3Library();
        lib.AddDomain(d);
        Assert.Equal("6.00", Numbers.FormatCost(lib.FindPlans(new ProblemBuilder("p", "d").Tasks(Task("!go", 2)).Build()).Plans[0].Cost));
    }

    [Fact] public void ProblemBuilder_RejectsLambdas()
    {
        Assert.Throws<ArgumentException>(() => new ProblemBuilder("p", "d").Tasks(Task("!a", Computed(Fn((long v) => v + 1, 1)))));
        Assert.Throws<ArgumentException>(() => new ProblemBuilder("p", "d").Tasks(Ordered(Task("!b"), Task("!a", Computed(Fn(() => 1L))))));
        Assert.Throws<ArgumentException>(() => new ProblemBuilder("p", "d").Facts(Fact("n", Computed(Fn(() => 1L)))));
    }

    [Fact] public void QueryPrefixes_NestedInsideConnectives_Throw()
    {
        var x = Var("x");
        var a = Fact("a", x);
        Assert.Throws<ArgumentException>(() => And(First(a), Fact("b", x)));
        Assert.Throws<ArgumentException>(() => And(SortBy(x, a)));
        Assert.Throws<ArgumentException>(() => Or(PickRandom(a), a));
        Assert.Throws<ArgumentException>(() => Not(First(a)));
        Assert.Throws<ArgumentException>(() => First(SortBy(x, a)));
        Assert.Throws<ArgumentException>(() => SetOf(x, First(a), Var("l")));
        // as a whole precondition they are fine
        var d = new DomainBuilder("d").Operator(Task("!ok", x), pre: SortBy(x, a, descending: true)).Build();
        Assert.Equal("(:SORT-BY ?X (FUNCTION >) ((A ?X)))", SExprPrinter.Prin1(d.Operators[Symbol.Intern("!OK")].Precondition));
    }

    // ---- numbers ----

    [Fact] public void Numbers_MapToLispTypes()
    {
        Assert.IsType<long>(((Term)1).Sexpr);
        Assert.IsType<long>(((Term)1L).Sexpr);
        Assert.IsType<float>(((Term)1f).Sexpr);   // Lisp 1.0 (single-float)
        Assert.IsType<double>(((Term)1.0).Sexpr); // Lisp 1.0d0
        Assert.Equal("STR", ((Term)"str").Sexpr is Symbol s ? s.Name : null);
        Assert.Equal("hello", Str("hello").Sexpr);
        Assert.Same(Symbol.Keyword("FOO"), ((Term)":foo").Sexpr);
    }

    [Fact] public void FloatCost_PrintsLikeLisp()
    {
        var d = new DomainBuilder("d").Operator(Task("!a"), cost: 2.5f).Operator(Task("!b"), cost: 0.5).Build();
        Assert.Equal("(OPERATOR (!A) NIL NIL NIL 2.5)", DumpOperator(d.Operators[Symbol.Intern("!A")]));
        Assert.Equal("(OPERATOR (!B) NIL NIL NIL 0.5d0)", DumpOperator(d.Operators[Symbol.Intern("!B")]));
    }

    // ---- every connective renders as the text syntax ----

    [Fact] public void Conditions_RenderAsTextSyntax()
    {
        var x = Var("x");
        var y = Var("y");
        var l = Var("l");
        Assert.Equal("(OR (A ?X) (NOT (B ?X)))", P(Or(Fact("a", x), Not(Fact("b", x))).Sexpr));
        Assert.Equal("(IMPLY (A ?X) (B ?X))", P(Imply(Fact("a", x), Fact("b", x)).Sexpr));
        Assert.Equal("(FORALL (?X) ((A ?X)) ((B ?X)))", P(Forall([x], Fact("a", x), Fact("b", x)).Sexpr));
        Assert.Equal("(EXISTS (?X) ((A ?X)) ((B ?X) (C ?X)))", P(Exists([x], Fact("a", x), And(Fact("b", x), Fact("c", x))).Sexpr));
        Assert.Equal("(SETOF ?X (A ?X) ?L)", P(SetOf(x, Fact("a", x), l).Sexpr));
        Assert.Equal("(BAGOF ?X (A ?X) ?L)", P(BagOf(x, Fact("a", x), l).Sexpr));
        Assert.Equal("(ASSIGN ?Y (+ ?X 1))", P(Assign(y, Add(x, 1)).Sexpr));
        Assert.Equal("(ASSIGN* ?Y (LIST 1 2))", P(AssignStar(y, Invoke("list", 1, 2)).Sexpr));
        Assert.Equal("(CALL < ?X 3)", P(Call("<", x, 3).Sexpr));
        Assert.Equal("(EVAL (> ?X 3))", P(Eval(Invoke(">", x, 3)).Sexpr));
        Assert.Equal("(ENFORCE (A ?X) no ~A ?X)", P(Enforce(Fact("a", x), Str("no ~A"), x).Sexpr));
        Assert.Equal("(FIRST (A ?X) (B ?X))", P(First(And(Fact("a", x), Fact("b", x))).Sexpr));
        Assert.Equal("(SORT-BY ?X ((A ?X)))", P(SortBy(x, Fact("a", x)).Sexpr));
        Assert.Equal("(SORT-BY ?X (FUNCTION >) ((A ?X)))", P(SortBy(x, Fact("a", x), descending: true).Sexpr));
        Assert.Equal("(RANDOM (A ?X))", P(PickRandom(Fact("a", x)).Sexpr));
        Assert.Equal("(EXTERNAL (A ?X))", P(External(Fact("a", x)).Sexpr));
        Assert.Equal("(- (* ?X 2) (/ ?Y 3))", P(Sub(Mul(x, 2), Div(y, 3)).Sexpr));
        Assert.Equal("(QUOTE ?X)", P(Quote(x).Sexpr));
        Assert.Equal("(AT ?X (1 2))", P(Fact("at", x, List(1, 2)).Sexpr));
        Assert.Equal("NIL", P(Always.Sexpr));
    }

    [Fact] public void Tasks_RenderAsTextSyntax()
    {
        var x = Var("x");
        Assert.Equal("(:ORDERED (!A ?X) (:UNORDERED (B) (C)))", Prin1(Ordered(Task("!a", x), Unordered(Task("b"), Task("c"))).Sexpr));
        Assert.Equal("(:IMMEDIATE SINGLE E)", Prin1(Immediate(Task("single", "e")).Sexpr));
        Assert.Equal("(!MOVE (CALL + ?X 1))", P(Task("!move", Computed(Add(x, 1))).Sexpr));
    }

    [Fact] public void ComputedTaskArgument_IsEvaluatedAtExpansion()
    {
        var x = Var("x");
        var d = new DomainBuilder("d")
            .Operator(Task("!step", x))
            .Method(Task("next", x), Branch("go", Task("!step", Computed(Fn((long v) => v + 1, x)))))
            .Build();
        Assert.Equal(["(!STEP 8)"], FirstPlan(d, new ProblemBuilder("p", "d").Tasks(Task("next", 7)).Build()));
    }

    [Fact] public void ForallPrecondition_AndSetOf_Plan()
    {
        var x = Var("x");
        var all = Var("all");
        var d = new DomainBuilder("d")
            .Operator(Task("!report", all), pre: And(Forall([x], Fact("plate", x), Fact("sealed", x)), SetOf(x, Fact("plate", x), all)))
            .Build();
        var p = new ProblemBuilder("p", "d")
            .Facts(Fact("plate", "p1"), Fact("plate", "p2"), Fact("sealed", "p1"), Fact("sealed", "p2"))
            .Tasks(Task("!report", all)).Build();
        // scripts/lisp/plan.sh on the equivalent .lisp domain: (!REPORT (P1 P2))
        Assert.Equal(["(!REPORT (P1 P2))"], FirstPlan(d, p));
    }

    // ---- misuse ----

    [Theory]
    [InlineData("?x")]
    [InlineData("")]
    [InlineData("a b")]
    public void Var_BadName_Throws(string name) => Assert.Throws<ArgumentException>(() => Var(name));

    [Fact] public void Task_EmptyName_Throws() => Assert.Throws<ArgumentException>(() => Task(""));

    [Fact] public void Task_VariableName_Throws() => Assert.Throws<ArgumentException>(() => Task("?t"));

    [Fact] public void Symbol_FromQuestionMarkString_Throws() => Assert.Throws<ArgumentException>(() => Fact("at", "?x"));

    [Fact] public void Operator_NonPrimitiveHead_Throws() =>
        Assert.Throws<ArgumentException>(() => new DomainBuilder("d").Operator(Task("move")));

    [Fact] public void Method_PrimitiveHead_Throws() =>
        Assert.Throws<ArgumentException>(() => new DomainBuilder("d").Method(Task("!move"), Branch("b")));

    // ---- single-branch methods without Branch(...) ----

    // Method(head, pre, subtasks...) is (:method head pre subtasks); with an id it is (:method id head pre subtasks).
    [Fact] public void Method_WithoutBranch_EqualsParsedDomain()
    {
        var light = Var("light");
        Domain built = new DomainBuilder("lights")
            .Operator(
                head: Task("!turn-on", light),
                pre: Fact("off", light),
                delete: [Fact("off", light)],
                add: [Fact("on", light)])
            .Method(
                head: Task("make-on", light),
                precondition: Fact("off", light),
                subtasks: Task("!turn-on", light))
            .Method(
                id: "all-on-next",
                head: Task("all-on"),
                precondition: Fact("off", light),
                subtasks: [Task("!turn-on", light), Task("all-on")])
            .Method(
                id: "all-on-done",
                head: Task("all-on"),
                precondition: Not(Fact("off", light)))
            .Method(
                head: Task("nothing"),
                precondition: Always)
            .Build();

        var lib = new Shop3Library();
        lib.LoadText("""
            (defdomain lights
              ((:operator (!turn-on ?light) ((off ?light)) ((off ?light)) ((on ?light)))
               (:method (make-on ?light) ((off ?light)) ((!turn-on ?light)))
               (:method all-on-next (all-on) ((off ?light)) ((!turn-on ?light) (all-on)))
               (:method all-on-done (all-on) ((not (off ?light))) ())
               (:method (nothing) () ())))
            """);
        Assert.Equal(DumpDomain(lib.GetDomain("lights")), DumpDomain(built));
    }

    [Fact] public void Method_WithoutBranch_PrimitiveHead_Throws() =>
        Assert.Throws<ArgumentException>(() => new DomainBuilder("d").Method(Task("!move"), Always));

    [Fact] public void Method_WithoutBranch_SameTask_MethodsAreAlternatives()
    {
        var light = Var("light");
        Domain d = new DomainBuilder("lights")
            .Operator(
                head: Task("!turn-on", light),
                pre: Fact("off", light),
                delete: [Fact("off", light)],
                add: [Fact("on", light)])
            .Method(
                id: "all-on-next",
                head: Task("all-on"),
                precondition: Fact("off", light),
                subtasks: [Task("!turn-on", light), Task("all-on")])
            .Method(
                id: "all-on-done",
                head: Task("all-on"),
                precondition: Not(Fact("off", light)))
            .Build();
        Problem p = new ProblemBuilder("p", "lights")
            .Facts(Fact("off", "lamp"), Fact("on", "desk"), Fact("off", "ceiling")).Tasks(Task("all-on")).Build();

        Assert.Equal(["(!TURN-ON LAMP)", "(!TURN-ON CEILING)"], FirstPlan(d, p));
    }

    [Fact] public void DomainBuilder_EmptyName_Throws() => Assert.Throws<ArgumentException>(() => new DomainBuilder(" "));

    [Fact] public void Assign_ToNonVariable_Throws() => Assert.Throws<ArgumentException>(() => Assign("x", 1));

    [Fact] public void DefaultStruct_Throws() => Assert.Throws<ArgumentException>(() => Fact("at", default(Term)));

    [Fact] public void Lisp_EscapeHatch_ParsesOneForm()
    {
        Assert.Equal("(+ ?X 1)", P(LispExpr("(+ ?x 1)").Sexpr));
        Assert.Throws<ArgumentException>(() => LispExpr("(+ 1"));
    }

    [Fact] public void Build_TwiceGivesEqualIndependentDomains()
    {
        var b = new DomainBuilder("d").Operator(Task("!a"));
        var d1 = b.Build();
        b.Operator(Task("!b"));
        var d2 = b.Build();
        Assert.Equal(2, d1.Operators.Count); // !A and SHOP3's !!INOP
        Assert.Equal(3, d2.Operators.Count);
    }

    // ---- helpers ----

    static Shop3Library LoadLib(string rel)
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo(rel));
        return lib;
    }

    static string Prin1(object x) => SExprPrinter.Prin1(x);

    static string[] FirstPlan(Domain d, Problem p)
    {
        var lib = new Shop3Library();
        lib.AddDomain(d);
        var r = lib.FindPlans(p);
        Assert.NotEmpty(r.Plans);
        return [.. r.Plans[0].Steps.Select(s => P(s.Action))];
    }

    static IEnumerable<string> LambdaNames(Domain d) =>
        LambdaSymbols(d).Select(s => s.Name).Distinct();

    static IEnumerable<Symbol> LambdaSymbols(Domain d)
    {
        IEnumerable<Symbol> Walk(object x) => x switch
        {
            Symbol { Name: var n } s when n.StartsWith("%LAMBDA-", StringComparison.Ordinal) => [s],
            Cons c => Walk(c.Car).Concat(Walk(c.Cdr)),
            _ => [],
        };
        foreach (var op in d.Operators.Values)
            foreach (var s in Walk(op.Precondition).Concat(Walk(op.Cost))) yield return s;
        foreach (var t in d.MethodTasks)
            foreach (var m in d.MethodsFor(t))
                foreach (var br in m.Branches)
                    foreach (var s in Walk(br.Precondition).Concat(Walk(br.TaskNet))) yield return s;
    }

    static void AssertOracle(string fixtureCase, Domain domain, IEnumerable<Problem> problems)
    {
        var dir = Repo("tests/fixtures/examples");
        var expected = File.ReadAllText(Path.Combine(dir, fixtureCase + ".expected"));
        var options = PlanOptions.FromPlist(SExprReader.ReadOne(File.ReadAllText(Path.Combine(dir, fixtureCase + ".options"))), out var problemName);
        var lib = new Shop3Library();
        lib.AddDomain(domain);
        foreach (var p in problems) lib.AddProblem(p);
        var problem = problemName is null ? lib.LastProblem! : lib.GetProblem(problemName);
        Assert.Equal(expected, PlanFormatter.FormatOracle(lib.FindPlans(problem, options)));
    }

    /// <summary>
    /// The domain as S-expressions: operators by name, then methods and axioms per task/predicate in definition
    /// order. Uninterned symbols (generated labels, standardized variables) are numbered by first appearance, since
    /// their counters differ between two loads; numbers carry their C# type.
    /// </summary>
    internal static string DumpDomain(Domain d, bool methods = true)
    {
        var names = new Dictionary<Symbol, int>(ReferenceEqualityComparer.Instance);
        var sb = new StringBuilder();
        sb.Append("DOMAIN ").Append(d.Name).Append(' ').Append(Dump(d.Options, names)).Append('\n');
        foreach (var (name, op) in d.Operators.OrderBy(kv => kv.Key.Name, StringComparer.Ordinal))
            sb.Append(Dump(Lisp.List(Symbol.Intern("OPERATOR"), op.Head, op.Precondition, op.Delete, op.Add, op.Cost), names)).Append('\n');
        foreach (var task in methods ? d.MethodTasks.OrderBy(s => s.Name, StringComparer.Ordinal) : Enumerable.Empty<Symbol>())
            foreach (var m in d.MethodsFor(task))
            {
                sb.Append("METHOD ").Append(Dump((object?)m.Id ?? Symbol.Nil, names)).Append(' ').Append(Dump(m.Head, names)).Append('\n');
                foreach (var b in m.Branches)
                    sb.Append("  ").Append(Dump(Lisp.List(b.Label, b.Precondition, b.TaskNet), names)).Append('\n');
            }
        foreach (var pred in d.AxiomPredicates.OrderBy(s => s.Name, StringComparer.Ordinal))
            foreach (var a in d.AxiomsFor(pred))
            {
                sb.Append("AXIOM ").Append(Dump(a.Head, names)).Append('\n');
                foreach (var b in a.Branches)
                    sb.Append("  ").Append(Dump(Lisp.List(b.Label, b.Body), names)).Append('\n');
            }
        return sb.ToString();
    }

    internal static string DumpOperator(OperatorDef op) =>
        Dump(Lisp.List(Symbol.Intern("OPERATOR"), op.Head, op.Precondition, op.Delete, op.Add, op.Cost),
             new Dictionary<Symbol, int>(ReferenceEqualityComparer.Instance));

    static string Dump(object x, Dictionary<Symbol, int> names)
    {
        switch (x)
        {
            case Symbol { IsInterned: false } s:
                if (!names.TryGetValue(s, out var n)) names[s] = n = names.Count + 1;
                return $"#:G{n}";
            case Cons:
                var parts = new List<string>();
                object t = x;
                for (; t is Cons c; t = c.Cdr) parts.Add(Dump(c.Car, names));
                return "(" + string.Join(' ', parts) + (Lisp.IsNil(t) ? "" : " . " + Dump(t, names)) + ")";
            case long or int:
                return SExprPrinter.Prin1(x);
            case float or double:
                return SExprPrinter.Prin1(x);
            default:
                return SExprPrinter.Prin1(x, gensymPrefix: true);
        }
    }
}

// ---- C# mirrors of .lisp domains (each mirrors its file item for item) ----

/// <summary>docs/getting-started/delivery.lisp.</summary>
static class DeliveryDomain
{
    public static Domain Build()
    {
        var robot = Var("robot");
        var src = Var("from");
        var to = Var("to");
        var pkg = Var("pkg");
        var room = Var("room");

        return new DomainBuilder("delivery")
            .Operator(Task("!move", robot, src, to),
                pre: And(Fact("at", robot, src), Fact("connected", src, to)),
                delete: [Fact("at", robot, src)],
                add: [Fact("at", robot, to)])
            .Operator(Task("!pick-up", robot, pkg, room),
                pre: And(Fact("at", robot, room), Fact("at", pkg, room), Fact("hand-empty", robot)),
                delete: [Fact("at", pkg, room), Fact("hand-empty", robot)],
                add: [Fact("holding", robot, pkg)])
            .Operator(Task("!drop", robot, pkg, room),
                pre: And(Fact("at", robot, room), Fact("holding", robot, pkg)),
                delete: [Fact("holding", robot, pkg)],
                add: [Fact("at", pkg, room), Fact("hand-empty", robot)])

            .Method(Task("go-to", robot, to),
                Branch("already-there", Fact("at", robot, to)),
                Branch("one-step", And(Fact("at", robot, src), Fact("connected", src, to)),
                    Task("!move", robot, src, to)),
                Branch("via-hall", And(Fact("at", robot, src), Fact("connected", src, "hall"), Fact("connected", "hall", to)),
                    Task("!move", robot, src, "hall"), Task("!move", robot, "hall", to)))

            .Method(Task("deliver", pkg, to),
                Branch(And(Fact("at", pkg, src), Fact("robot", robot)),
                    Task("go-to", robot, src),
                    Task("!pick-up", robot, pkg, src),
                    Task("go-to", robot, to),
                    Task("!drop", robot, pkg, to)))

            .Method(Task("deliver-all"),
                Branch("next", And(Fact("destination", pkg, to), Not(Fact("at", pkg, to))),
                    Task("deliver", pkg, to), Task("deliver-all")),
                Branch("done"))
            .Build();
    }

    public static Problem MorningMail() =>
        new ProblemBuilder("morning-mail", "delivery")
            .Facts(Fact("robot", "r1"), Fact("at", "r1", "hall"), Fact("hand-empty", "r1"),
                   Fact("connected", "hall", "office"), Fact("connected", "office", "hall"),
                   Fact("connected", "hall", "lab"), Fact("connected", "lab", "hall"),
                   Fact("connected", "hall", "kitchen"), Fact("connected", "kitchen", "hall"),
                   Fact("at", "letter", "office"), Fact("destination", "letter", "lab"),
                   Fact("at", "parcel", "kitchen"), Fact("destination", "parcel", "office"))
            .Tasks(Task("deliver-all"))
            .Build();
}

/// <summary>tests/fixtures/examples/user-inop.lisp.</summary>
static class UserInopDomain
{
    public static Domain Build()
    {
        var x = Var("x");
        var y = Var("y");
        var z = Var("z");
        return new DomainBuilder("unord")
            .Operator(Task("!put", x), pre: Fact("free", x), delete: [Fact("free", x)], add: [Fact("placed", x)])
            .Operator(Task("!need", x, y), pre: And(Fact("placed", x), Fact("placed", y)), add: [Fact("ok", x, y)])
            .Operator(Task("!mark", x), add: [Fact("marked", x)], cost: 2)
            .Operator(Task("!!inop"), cost: 0)
            .Method(Task("top"),
                Branch(Unordered(Task("pair", "a", "b"), Ordered(Task("single", "c"), Task("pair", "c", "d")), Immediate(Task("single", "e")))))
            .Method(Task("pair", x, y),
                Branch(Fact("free", x), Ordered(Task("!put", x), Task("finish", x, y))),
                Branch(Fact("placed", x), Unordered(Task("!mark", x), Task("finish", x, y))))
            .Method(Task("finish", x, y),
                Branch(Fact("free", y), Task("!put", y), Task("!need", x, y)),
                Branch(Task("!!inop")))
            .Method(Task("single", x),
                Branch(Fact("free", x), Task("!put", x)),
                Branch(Task("!mark", x)))
            .Method(Task("choose"), Branch(Fact("cand", z), Unordered(Task("!mark", z), Task("single", z))))
            .Method(Task("two"), Branch(Unordered(Task("choose"), Task("choose"), Task("pair", "b", "c"))))
            .Build();
    }

    public static IEnumerable<Problem> Problems() =>
    [
        new ProblemBuilder("unord-q", "unord")
            .Facts(Fact("free", "b"), Fact("free", "c"), Fact("cand", "x"), Fact("cand", "b"), Fact("cand", "y"))
            .Tasks(Task("two"), Task("top")).Build(),
        new ProblemBuilder("unord-r", "unord")
            .Facts(Fact("free", "d"), Fact("cand", "d"), Fact("cand", "c"))
            .Tasks(Unordered(Task("two"), Ordered(Task("choose"), Task("pair", "d", "c")))).Build(),
        new ProblemBuilder("unord-p", "unord")
            .Facts(Fact("free", "a"), Fact("free", "b"), Fact("free", "c"), Fact("free", "e"))
            .Tasks(Task("top")).Build(),
    ];
}

/// <summary>tests/fixtures/examples/protection-test.lisp.</summary>
static class ProtectionDomain
{
    public static Domain Build()
    {
        var x = Var("x");
        var prop = Fact("prop");
        return new DomainBuilder("protection-test-domain")
            .Operator(Task("!positive-op"), add: [prop])
            .Operator(Task("!negative-op"), delete: [prop])
            .Operator(Task("!add-protect"), add: [Protect(prop)])
            .Operator(Task("!remove-protect"), delete: [Protect(prop)])
            .Operator(Task("!add-neg-protect"), add: [Protect(Not(prop))])
            .Operator(Task("!remove-neg-protect"), delete: [Protect(Not(prop))])
            .Operator(Task("!refresh"), pre: prop, delete: [prop], add: [prop])
            .Operator(Task("!protect-at", x), pre: Fact("at", x), add: [Protect(Fact("at", x))])
            .Operator(Task("!unprotect-at", x), delete: [Protect(Fact("at", x))])
            .Operator(Task("!leave", x), pre: Fact("at", x), delete: [Fact("at", x)], add: [Fact("left", x)])
            .Method(Task("toggle"), Branch(Task("!negative-op")))
            .Method(Task("toggle"), Branch(Task("!refresh")))
            .Method(Task("guard-and-leave"),
                Branch(Fact("at", x), Ordered(Task("!protect-at", x), Task("!leave", "b"), Task("!unprotect-at", x))))
            .Build();
    }

    public static IEnumerable<Problem> Problems()
    {
        const string D = "protection-test-domain";
        Problem P(string name, Atom[] facts, params TaskExpr[] tasks) => new ProblemBuilder(name, D).Facts(facts).Tasks(tasks).Build();
        TaskExpr T(string n) => Task(n);
        var prop = Fact("prop");
        return
        [
            P("p-add-remove", [], T("!positive-op"), T("!add-protect"), T("!remove-protect"), T("!negative-op")),
            P("p-violation", [], T("!positive-op"), T("!add-protect"), T("!negative-op")),
            P("p-neg-violation", [], T("!add-neg-protect"), T("!positive-op")),
            P("p-neg-add-remove", [], T("!add-neg-protect"), T("!remove-neg-protect"), T("!positive-op")),
            P("p-count-twice-once", [], T("!positive-op"), T("!add-protect"), T("!add-protect"), T("!remove-protect"), T("!negative-op")),
            P("p-count-twice-twice", [], T("!positive-op"), T("!add-protect"), T("!add-protect"), T("!remove-protect"), T("!remove-protect"), T("!negative-op")),
            P("p-neg-count-twice-once", [], T("!add-neg-protect"), T("!add-neg-protect"), T("!remove-neg-protect"), T("!positive-op")),
            P("p-neg-count-twice-twice", [], T("!add-neg-protect"), T("!add-neg-protect"), T("!remove-neg-protect"), T("!remove-neg-protect"), T("!positive-op")),
            P("p-remove-unprotected", [prop], T("!remove-protect"), T("!negative-op")),
            P("p-refresh", [], T("!positive-op"), T("!add-protect"), T("!refresh"), T("!remove-protect")),
            P("p-backtrack-method", [], T("!positive-op"), T("!add-protect"), T("toggle"), T("!remove-protect")),
            P("p-backtrack-unordered", [prop], Ordered(T("!add-protect"), Unordered(T("!negative-op"), T("!remove-protect")))),
            P("p-backtrack-bindings", [Fact("at", "a"), Fact("at", "b")], T("guard-and-leave")),
        ];
    }
}

/// <summary>tests/fixtures/examples/axiom-else-bug.lisp.</summary>
static class AxiomElseBugDomain
{
    public static Domain Build()
    {
        var x = Var("x");
        var y = Var("y");
        var unreachable = Eval(Invoke("error", Str("should not have reached this branch!")));
        return new DomainBuilder("test-axiom-else-branch")
            .Method(Task("simple-test"), Branch(Fact("ok-precondition", 12), Task("!operator")))
            .Method(Task("test"), Branch(Fact("labeled-precondition", 12), Task("!operator")))
            .Method(Task("second-test"),
                Branch(And(Fact("check-constraint", List("<=", ":unbound", ":unbound")), Fact(":unbound", 12)), Task("!operator")))
            .Method(Task("test-patch"), Branch(Ordered(Task("!establish-bad-axiom"), Task("!check-bad-axiom"))))
            .Operator(Task("!operator"))
            .Axiom(Fact("ok-precondition", x),
                AxiomBranch(Call("=", x, 12)),
                AxiomBranch(unreachable))
            .Axiom(Fact("bad-axiom", x), AxiomBranch(Call("=", x, 12)))
            // Upstream writes the add list as the bare atom (bad-axiom 22), i.e. a list of the two "effects" BAD-AXIOM
            // and 22; mirrored literally with raw Effect values.
            .Operator(Task("!establish-bad-axiom"), add: [new Effect(Symbol.Intern("BAD-AXIOM")), new Effect(22L)])
            .Operator(Task("!check-bad-axiom"), pre: Fact("bad-axiom", 22))
            .Axiom(Fact("labeled-precondition", x),
                AxiomBranch("branch1", Call("=", x, 12)),
                AxiomBranch("branch2", unreachable))
            .Axiom(Fact("check-constraint", List("<=", x, y)),
                AxiomBranch("arg1-unbound", Fact(":unbound", x)),
                AxiomBranch("arg2-unbound", Fact(":unbound", y)),
                AxiomBranch("tested", Call("<=", x, y)))
            .Axiom(Fact(":unbound", ":unbound"), AxiomBranch(Always))
            .Build();
    }

    public static IEnumerable<Problem> Problems() =>
    [
        new ProblemBuilder("is-domain-ok", "").Tasks(Task("simple-test")).Build(),
        new ProblemBuilder("testing-labeled-axioms", "").Tasks(Task("test")).Build(),
    ];
}

/// <summary>tests/fixtures/examples/effects.lisp, without its <c>!with-fail</c> operator (FAIL tokens).</summary>
static class EffectsDomain
{
    public static Domain Build()
    {
        var x = Var("x");
        var y = Var("y");
        var b = Var("b");
        var g = Var("g");
        var atoms = Var("atoms");
        return new DomainBuilder("effects")
            .Operator(Task("!clear-all", x),
                delete: [ForallEffect([b], Fact("on", b, x), Fact("on", b, x))],
                add: [ForallEffect([b], Fact("on", b, x), Fact("clear", b), Fact("was-on", b, x))])
            .Operator(Task("!!assert", g), add: g)
            .Operator(Task("!!retract", g), delete: g)
            .Operator(Task("!check", x), pre: Fact("clear", x), add: [Fact("checked", x)])
            .Operator(Task("!report", x, y), pre: Fact("was-on", x, y))
            .Operator(Task("!need-new", x), pre: And(Fact("new", x), Not(Fact("old", x))))
            .Method(Task("sweep", x), Branch(Fact("on", b, x), Ordered(Task("!clear-all", x), Task("!check", b), Task("!report", b, x))))
            .Method(Task("assert-then-check", atoms, x), Branch(Ordered(Task("!!assert", atoms), Task("!check", x))))
            .Method(Task("assert-retract", atoms, x), Branch(Ordered(Task("!!assert", atoms), Task("!!retract", atoms), Task("!check", x))))
            .Build();
    }

    public static IEnumerable<Problem> Problems() =>
    [
        new ProblemBuilder("p-forall", "effects")
            .Facts(Fact("on", "a", "t"), Fact("on", "b", "t"), Fact("on", "c", "d"))
            .Tasks(Task("sweep", "t"), Task("!check", "a"), Task("!check", "b")).Build(),
        new ProblemBuilder("p-forall-none", "effects").Facts(Fact("on", "c", "d")).Tasks(Task("!clear-all", "t")).Build(),
        new ProblemBuilder("p-assert", "effects")
            .Tasks(Task("assert-then-check", List(List("clear", "z"), List("other", "z")), "z")).Build(),
        new ProblemBuilder("p-assert-retract", "effects")
            .Tasks(Task("assert-retract", List(List("clear", "z")), "z")).Build(),
    ];
}
