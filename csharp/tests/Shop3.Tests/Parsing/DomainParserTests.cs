using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Parsing;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Parsing;

public class DomainParserTests
{
    static string P(object x) => SExprPrinter.Prin1(x);
    static Symbol S(string n) => Symbol.Intern(n);
    static Domain Parse(string text, Func<object, IReadOnlyList<object>>? inc = null) =>
        DomainParser.Parse(R(text), new Evaluator(new FunctionRegistry()), inc);

    static string DeliveryDomainText()
    {
        var text = File.ReadAllText(Repo("../docs/getting-started/delivery.lisp"));
        var forms = SExprReader.ReadAll(text, "delivery.lisp");
        return SExprPrinter.Prin1(forms.First(f => f is Cons { Car: Symbol { Name: "DEFDOMAIN" } }));
    }

    [Fact] public void OperatorForms()
    {
        var d = Parse("(defdomain d ((:operator (!a) () ()) (:operator (!b) () () 5) (:operator (!c ?x) ((p ?x)) () ()) (:operator (!d ?x) () () () (* 2 ?x))))");
        Assert.Equal("1.0", P(d.Operators[S("!A")].Cost));
        Assert.Equal("5", P(d.Operators[S("!B")].Cost));
        Assert.Equal("(* 2 ?X)", P(d.Operators[S("!D")].Cost));
        Assert.True(d.Operators.ContainsKey(Symbol.ShopInop));
    }

    [Fact] public void OperatorShapes()
    {
        var d = Parse("(defdomain d ((:operator (!a) () ()) (:operator (!b ?x) ((p ?x)) ((q ?x)) ((r ?x))) (:operator (!c) () () 5)))");
        var a = d.Operators[S("!A")];
        Assert.Equal("NIL", P(a.Precondition));
        Assert.Equal("NIL", P(a.Delete));
        var b = d.Operators[S("!B")];
        Assert.Equal("(!B ?X)", P(b.Head));
        Assert.Equal("((P ?X))", P(b.Precondition));
        Assert.Equal("((Q ?X))", P(b.Delete));
        Assert.Equal("((R ?X))", P(b.Add));
        Assert.Equal("NIL", P(d.Operators[S("!C")].Precondition));
    }

    [Fact] public void InopCostIsIntegerZero()
    {
        var d = Parse("(defdomain d ())");
        Assert.Equal(0L, d.Operators[Symbol.ShopInop].Cost);
        Assert.Equal("(!!INOP)", P(d.Operators[Symbol.ShopInop].Head));
    }

    [Fact] public void OpKeywordForm()
    {
        var d = Parse("(defdomain d ((:op (!x ?a) :precond ((p ?a)) :delete ((q ?a)) :add ((r ?a)) :cost 3)))");
        var x = d.Operators[S("!X")];
        Assert.Equal("(P ?A)", P(x.Precondition));
        Assert.Equal("((Q ?A))", P(x.Delete));
        Assert.Equal("((R ?A))", P(x.Add));
        Assert.Equal("3", P(x.Cost));
    }

    [Fact] public void OpDefaultCost()
    {
        var d = Parse("(defdomain d ((:op (!x) :add ((r)))))");
        Assert.Equal("1.0", P(d.Operators[S("!X")].Cost));
    }

    [Fact] public void MethodBranchesAndLabels()
    {
        var d = Parse(DeliveryDomainText());
        var goTo = d.MethodsFor(S("GO-TO")).Single();
        Assert.Equal(new[] { "ALREADY-THERE", "ONE-STEP", "VIA-HALL" }, goTo.Branches.Select(b => b.Label.Name));
        Assert.Equal("(:ORDERED (:TASK !!INOP))", P(goTo.Branches[0].TaskNet));
        Assert.Equal("(:ORDERED (:TASK !MOVE ?ROBOT ?FROM ?TO))", P(goTo.Branches[1].TaskNet));
        Assert.Equal("((AT ?ROBOT ?TO))", P(goTo.Branches[0].Precondition));
        Assert.Equal("(GO-TO ?ROBOT ?TO)", P(goTo.Head));
    }

    [Fact] public void UnlabeledSingletonMethodGetsGeneratedId()
    {
        var d = Parse(DeliveryDomainText());
        var deliver = d.MethodsFor(S("DELIVER")).Single();
        Assert.StartsWith("METH-DELIVER", deliver.Id!.Name);
        Assert.True(deliver.Id.Name.Length > "METH-DELIVER".Length);
        var b = Assert.Single(deliver.Branches);
        // an unlabeled (pre net) tail is not a "singleton" in get-method-name, so the branch gets a generated name
        Assert.StartsWith(deliver.Id.Name + "0--", b.Label.Name);
    }

    [Fact] public void SingleLabeledBranchUsesLabelAsId()
    {
        var d = Parse("(defdomain d ((:method (m ?x) lbl ((p ?x)) ((a ?x)))))");
        var m = d.MethodsFor(S("M")).Single();
        Assert.Equal("LBL", m.Id!.Name);
        Assert.Equal("LBL", m.Branches[0].Label.Name);
    }

    [Fact] public void ExplicitMethodIdForm()
    {
        var d = Parse("(defdomain d ((:method mid (m ?x) ((p ?x)) ((a ?x)) ((q ?x)) ((b ?x)))))");
        var m = d.MethodsFor(S("M")).Single();
        Assert.Equal("MID", m.Id!.Name);
        Assert.Equal(2, m.Branches.Count);
        Assert.NotEqual(m.Branches[0].Label, m.Branches[1].Label);
    }

    [Fact] public void MethodsKeptInSourceOrder()
    {
        var d = Parse("(defdomain d ((:method (m) first () ((a))) (:method (m) second () ((b))) (:method (m) third () ((c)))))");
        Assert.Equal(new[] { "FIRST", "SECOND", "THIRD" }, d.MethodsFor(S("M")).Select(x => x.Branches[0].Label.Name));
    }

    [Fact] public void AxiomsKeptInSourceOrder()
    {
        var d = Parse("(defdomain d ((:- (p ?x) ((q ?x))) (:- (p ?x) ((r ?x))) (:- (s ?x) ((t ?x)))))");
        var ps = d.AxiomsFor(S("P"));
        Assert.Equal(2, ps.Count);
        Assert.Equal("((Q ?X))", P(ps[0].Branches[0].Body));
        Assert.Equal("((R ?X))", P(ps[1].Branches[0].Body));
        Assert.Single(d.AxiomsFor(S("S")));
        Assert.Empty(d.AxiomsFor(S("NOPE")));
    }

    [Fact] public void AxiomLabelsRegularized()
    {
        var d = Parse("(defdomain d ((:- (p ?x) l1 ((q ?x)) l2 ((r ?x))) (:- (s ?x) ((t ?x)) ((u ?x)))))");
        var p = d.AxiomsFor(S("P")).Single();
        Assert.Equal(new[] { "L1", "L2" }, p.Branches.Select(b => b.Label.Name));
        var s = d.AxiomsFor(S("S")).Single();
        Assert.Equal(2, s.Branches.Count);
        Assert.Equal("((T ?X))", P(s.Branches[0].Body));
        Assert.Equal("((U ?X))", P(s.Branches[1].Body));
    }

    [Fact] public void TaskNet_Quote_Backquote_Call()
    {
        var d = Parse("(defdomain d ((:method (m ?x) a () '((t1)) b () ((t2) (call < ?x ?x))) (:method (n) c () ((t2) (t3)))))");
        // a, b are labeled branches of one method
        var m = d.MethodsFor(S("M")).Single();
        Assert.Equal("(QUOTE (:ORDERED (:TASK T1)))", P(m.Branches[0].TaskNet));
        Assert.True(TaskNet.NeedsEvaluation(m.Branches[1].TaskNet));
        Assert.Equal("SIMPLE-BACKQUOTE", ((Symbol)((Cons)m.Branches[1].TaskNet).Car).Name);
        Assert.False(TaskNet.NeedsEvaluation(d.MethodsFor(S("N")).Single().Branches[0].TaskNet));
    }

    [Fact] public void AnonymousVariablesUniquified()
    {
        var d = Parse("(defdomain d ((:operator (!a ?x) ((p ?_ ?_ ?x)) () ())))");
        var pre = (Cons)Lisp.Iterate(d.Operators[S("!A")].Precondition).Single();
        var vars = Lisp.Iterate(pre.Cdr).Cast<Symbol>().ToList();
        Assert.NotSame(vars[0], vars[1]);
        Assert.True(vars[0].IsVariable && vars[1].IsVariable);
        Assert.Same(S("?X"), vars[2]);
    }

    [Fact] public void ForallVariablesRenamedInPrecondition()
    {
        var d = Parse("(defdomain d ((:operator (!a) (forall (?y) ((p ?y)) ((q ?y))) () ())))");
        var pre = (Cons)d.Operators[S("!A")].Precondition;
        Assert.Equal("FORALL", ((Symbol)pre.Car).Name);
        var parts = Lisp.Iterate(pre.Cdr).ToList();
        var newVar = (Symbol)((Cons)parts[0]).Car;
        Assert.NotSame(S("?Y"), newVar);
        Assert.True(newVar.IsVariable);
        Assert.Same(newVar, ((Cons)((Cons)parts[1]).Car).Cdr is Cons c ? c.Car : null);
        Assert.Same(newVar, ((Cons)((Cons)((Cons)parts[2]).Car).Cdr).Car);
    }

    [Fact] public void ForallRenamedInAddList()
    {
        var d = Parse("(defdomain d ((:operator (!a) () () (forall (?y) ((p ?y)) ((q ?y))))))");
        var add = (Cons)d.Operators[S("!A")].Add;
        var newVar = (Symbol)((Cons)((Cons)add.Cdr).Car).Car;
        Assert.NotSame(S("?Y"), newVar);
    }

    [Fact] public void MalformedForall_Throws() =>
        Assert.Throws<DomainParseException>(() => Parse("(defdomain d ((:operator (!a) (forall (?y) ((p ?y))) () ())))"));

    [Fact] public void ForallNonVariableList_Throws() =>
        Assert.Throws<DomainParseException>(() => Parse("(defdomain d ((:operator (!a) (forall (y) ((p)) ((q))) () ())))"));

    [Fact] public void DuplicateOperator_Throws() => Assert.Throws<DomainParseException>(() => Parse("(defdomain d ((:operator (!a) () ()) (:operator (!a) () ())))"));

    [Fact] public void DuplicateOperatorAcrossOpForms_Throws() =>
        Assert.Throws<DomainParseException>(() => Parse("(defdomain d ((:operator (!a) () ()) (:op (!a) :add ((x)))))"));

    [Fact] public void MalformedOperator_Throws() =>
        Assert.Throws<DomainParseException>(() => Parse("(defdomain d ((:operator (!a))))"));

    [Fact] public void UnknownItemKeyword_Throws() =>
        Assert.Throws<DomainParseException>(() => Parse("(defdomain d ((:wat (x))))"));

    const string DupBody = " ((:method (m) l () ((a))) (:method (n) l () ((b)))))";

    [Fact] public void DuplicateBranchLabel_AcceptedByDefault() => Assert.Single(Parse("(defdomain d" + DupBody).MethodsFor(S("M")));
    [Fact] public void DuplicateBranchLabel_AcceptedWhenOptionNil() => Assert.Single(Parse("(defdomain (d :unique-method-names nil)" + DupBody).MethodsFor(S("N")));
    [Fact] public void DuplicateBranchLabel_AcceptedWhenWarn() => Assert.Single(Parse("(defdomain (d :unique-method-names :warn)" + DupBody).MethodsFor(S("N")));
    [Fact] public void DuplicateBranchLabel_ThrowsWhenOptionT() =>
        Assert.Throws<DomainParseException>(() => Parse("(defdomain (d :unique-method-names t)" + DupBody));

    static void Rejects(string text) =>
        Assert.Throws<UnsupportedLispException>(() => DomainParser.Parse(R(text), new Evaluator(new FunctionRegistry())));

    [Fact] public void Backquote_UnquoteValidated() =>
        Rejects("(defdomain d ((:method (m ?x) () `((a ,(setf z 1))))))");
    [Fact] public void Backquote_UnquoteSplicingValidated() =>
        Rejects("(defdomain d ((:method (m ?x) () `((a) ,@(setf z 1)))))");
    [Fact] public void Backquote_LiteralCallWithoutCommaNotValidated() =>
        Assert.Single(Parse("(defdomain d ((:method (m ?x) () `((a) (call unknown-fn ?x)))))").MethodsFor(S("M")));
    [Fact] public void SimpleBackquote_EvalFormValidated() =>
        Rejects("(defdomain d ((:method (m ?x) () ((a) (call < ?x ?x) (eval (setf z 1))))))");
    [Fact] public void SimpleBackquote_CallFormValidated() =>
        Rejects("(defdomain d ((:method (m ?x) () ((a) (call unknown-fn ?x)))))");
    [Fact] public void ForallConditionInAddListValidated() =>
        Rejects("(defdomain d ((:operator (!a) () () ((forall (?y) ((p ?y) (eval (setf z 1))) ((q ?y)))))))");
    [Fact] public void ForallConditionInDeleteListValidated() =>
        Rejects("(defdomain d ((:operator (!a) () ((forall (?y) ((p ?y) (eval (setf z 1))) ((q ?y)))) ())))");
    [Fact] public void ForallConditionInOpAddListValidated() =>
        Rejects("(defdomain d ((:op (!a) :add ((forall (?y) ((p ?y) (eval (setf z 1))) ((q ?y)))))))");

    [Fact] public void ErrorsCarryFileAndLine()
    {
        var form = SExprReader.ReadAll("(defdomain d (\n (:operator (!a) () ())\n (:operator (!a) () ())))", "x.lisp")[0];
        var ex = Assert.Throws<DomainParseException>(() => DomainParser.Parse(form, new Evaluator(new FunctionRegistry())));
        Assert.Equal("x.lisp", ex.File);
        Assert.Equal(2, ex.Line); // reverse processing: the later duplicate is processed first, the earlier one is the offender
    }

    [Fact] public void UnsupportedLispInCost_RejectedWithPosition()
    {
        var form = SExprReader.ReadAll("(defdomain d (\n (:operator (!a ?x) () () () (let ((y 1)) y))))", "y.lisp")[0];
        var ex = Assert.Throws<UnsupportedLispException>(() => DomainParser.Parse(form, new Evaluator(new FunctionRegistry())));
        Assert.Equal("y.lisp", ex.File);
        Assert.Equal(2, ex.Line);
    }

    [Fact] public void UnsupportedLispInPrecondition_Rejected()
    {
        var form = SExprReader.ReadAll("(defdomain d (\n (:method (m ?x)\n   ((assign ?y (setf z 1)))\n   ((a)))))", "z.lisp")[0];
        var ex = Assert.Throws<UnsupportedLispException>(() => DomainParser.Parse(form, new Evaluator(new FunctionRegistry())));
        Assert.Equal(3, ex.Line);
    }

    [Fact] public void UnsupportedLispInCallTaskNet_Rejected()
    {
        var form = SExprReader.ReadAll("(defdomain d (\n (:method (m ?x) ()\n   ((a) (call (lambda (x) x) ?x)))))", "w.lisp")[0];
        Assert.Throws<UnsupportedLispException>(() => DomainParser.Parse(form, new Evaluator(new FunctionRegistry())));
    }

    [Fact] public void SupportedEvalForms_Accepted()
    {
        var d = Parse("(defdomain d ((:method (m ?x) ((eval (> ?x 1)) (assign ?y (+ ?x 1)) (call < ?x 5) (:sort-by ?x (p ?x))) ((a ?y)))))");
        Assert.Single(d.MethodsFor(S("M")));
    }

    [Fact] public void SortByWithFunction_Accepted()
    {
        var d = Parse("(defdomain d ((:method (m ?x) (:sort-by ?c #'< (cost ?x ?c)) ((a ?x)))))");
        Assert.Single(d.MethodsFor(S("M")));
    }

    [Fact] public void HeaderOptionsStored()
    {
        var d = Parse("(defdomain (dd :redefine-ok t :type domain) ())");
        Assert.Equal("DD", d.Name);
        Assert.Equal("(:REDEFINE-OK T :TYPE DOMAIN)", P(d.Options));
        Assert.Equal("D", Parse("(defdomain d ())").Name);
        Assert.Equal("NIL", P(Parse("(defdomain d ())").Options));
    }

    [Fact] public void IncludeDirectiveExpandedByResolver()
    {
        var d = Parse("(defdomain d ((:include other) (:operator (!a) () ())))",
            item => Lisp.Iterate(R("((:operator (!z) () ()))")).ToList());
        Assert.True(d.Operators.ContainsKey(S("!Z")));
        Assert.True(d.Operators.ContainsKey(S("!A")));
    }

    [Fact] public void IncludeWithoutResolver_Throws() =>
        Assert.Throws<DomainParseException>(() => Parse("(defdomain d ((:include other)))"));

    [Fact] public void LocalFunctionsPresent() =>
        Assert.NotNull(Parse("(defdomain d ())").LocalFunctions);
}
